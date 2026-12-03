//Name:			WaveManager.cs
//Description:	Runs the enemy waves on a map (one WaveManager per map, next to
//				the EnemySpawner, whose EnemyScenes and markers it uses).
//				each wave has an objective, picked at random from wave 2 on:
//					Defeat		defeat every enemy of the wave
//					Survive		stay alive until the timer runs out
//					Hunt		defeat the elite enemies (normal ones keep coming)
//					Boss		defeat the boss (mini boss / final boss waves)
//				from wave 2 on, random hazards (Hazard.cs) drop near the player.
//				enemies are summoned near the player (with a warning circle) in a
//				spot they can see the player from, so they don't get stuck behind walls.
//				between waves there is a short break, clearing a wave heals a bit.
//				clearing the last wave opens the way on (portal) or wins the game on
//				the final level (Level.IsFinalLevel). dying sends the player back to
//				the first wave of the first map (Hud.cs restart).
//				waits for the first tutorial steps (move, attack, jump/dash) before
//				the first wave starts.

using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class WaveManager : Node2D
{
	public enum Objective { Defeat, Survive, Hunt, Boss }
	private enum State { Waiting, Active, Break, Done }

	public static WaveManager Instance { get; private set; }

	[Signal] public delegate void WaveStartedEventHandler(int wave, int total, string objective);
	[Signal] public delegate void WaveClearedEventHandler(int wave, int total);
	[Signal] public delegate void AllWavesClearedEventHandler();
	[Signal] public delegate void BossSpawnedEventHandler(Enemy boss);

	[ExportGroup("Waves")]
	[Export] public int Waves = 3;
	[Export] public float StartDelay = 3f;
	[Export] public float BreakTime = 6f;
	[Export] public int WaveClearHeal = 15;

	[ExportGroup("Enemies")]
	[Export] public NodePath SpawnerPath = "../EnemySpawner";
	[Export] public int FirstWaveEnemies = 5;
	[Export] public int ExtraEnemiesPerWave = 3;
	[Export] public int MaxAlive = 4;
	[Export] public int MaxAliveGrowth = 1;
	[Export] public float SpawnInterval = 1.3f;
	[Export] public float EliteChance = 0.08f;
	[Export] public float EliteChanceGrowth = 0.04f;
	[Export] public float EnemyDetectRange = 700f;
	[Export] public float SpawnDistanceMin = 200f;
	[Export] public float SpawnDistanceMax = 340f;

	[ExportGroup("Objectives")]
	[Export] public float SurviveTime = 35f;
	[Export] public float SurviveTimeGrowth = 5f;
	[Export] public int HuntTargets = 2;

	[ExportGroup("Bosses")]
	/*1-based wave number with a mini boss, 0 = none*/
	[Export] public int MiniBossWave = 2;
	[Export] public PackedScene MiniBossScene;
	[Export] public string MiniBossName = "Mini Boss";
	[Export] public ElementType MiniBossElement = ElementType.EARTH;
	/*the last wave is a final boss fight*/
	[Export] public bool FinalBossOnLastWave = true;
	[Export] public PackedScene FinalBossScene;
	[Export] public string FinalBossName = "Boss";
	[Export] public ElementType FinalBossElement = ElementType.FIRE;

	[ExportGroup("Hazards")]
	/*which hazards this map can have (ticked boxes in the inspector)
	  bit 0 = fire, 1 = earth (falling rocks), 3 = lightning, 5 = ice, 6 = poison*/
	[Export(PropertyHint.Flags, "Fire,Falling Rocks,Water (unused),Lightning,Wind (unused),Frost,Poison")]
	public int HazardMask = 1 | 2 | 8 | 64;

	public ElementType[] HazardElements
	{
		get
		{
			var list = new List<ElementType>();
			foreach (var element in new[] { ElementType.FIRE, ElementType.EARTH, ElementType.LIGHTNING, ElementType.ICE, ElementType.POISON })
			{
				if ((HazardMask & (1 << ((int)element - 1))) != 0)
					list.Add(element);
			}
			return list.ToArray();
		}
	}
	[Export] public float HazardInterval = 5f;
	[Export] public int FirstHazardWave = 2;

	public int CurrentWave => waveIndex + 1;
	public int TotalWaves => Waves;
	public bool AllCleared => state == State.Done;
	public int WavesClearedHere => state == State.Done ? Waves : waveIndex;
	public Objective CurrentObjective { get; private set; }
	public IReadOnlyList<ElementType> CurrentHazards => hazards;
	public Enemy Boss { get; private set; }
	public bool IsActive => state == State.Active;
	public bool IsOnBreak => state == State.Break;

	/*the next wave uses this objective instead of a random one (tests / debugging)*/
	public Objective? NextObjectiveOverride { get; set; }

	/*the wave to start at when this run is continued (a wave in progress starts over)*/
	public int SaveableWave => Mathf.Clamp(waveIndex, 0, Waves);

	private State state = State.Waiting;
	private int waveIndex;
	private float timer;
	private float spawnTimer;
	private float hazardTimer;
	private int toSpawn;
	private int spawned;
	private int defeated;
	private int pendingSpawns;
	private int huntLeft;
	private float surviveLeft;
	private readonly List<Enemy> alive = new();
	private readonly List<ElementType> hazards = new();
	private EnemySpawner spawner;
	private Player player;
	private Hud hud;
	private RandomNumberGenerator rng = new();

	public override void _EnterTree() => Instance = this;

	public override void _ExitTree()
	{
		if (Instance == this)
			Instance = null;
	}

	public override void _Ready()
	{
		rng.Randomize();
		spawner = GetNodeOrNull<EnemySpawner>(SpawnerPath);
		player = GetTree().GetFirstNodeInGroup(Player.GroupName) as Player;
		hud = player?.GetNodeOrNull<Hud>("Hud");

		int resume = SaveManager.Instance?.TakePendingWave() ?? -1;
		if (resume > 0)
			waveIndex = Mathf.Min(resume, Waves);
		if (waveIndex >= Waves)
		{
			FinishAll(false);
			return;
		}
		timer = StartDelay;
		hud?.SetWaveInfo($"Wave {CurrentWave}/{Waves}", "Get ready...", -1);
	}

	public override void _PhysicsProcess(double delta)
	{
		float dt = (float)delta;
		if (player == null || !IsInstanceValid(player) || player.IsDead)
			return;
		alive.RemoveAll(enemy => !IsInstanceValid(enemy) || enemy.IsDead);

		switch (state)
		{
			case State.Waiting:
				/*let the tutorial teach the controls before enemies show up*/
				if (Tutorial.Current != null && IsInstanceValid(Tutorial.Current) && Tutorial.Current.Step < Tutorial.FirstCombatStep)
				{
					hud?.SetWaveInfo($"Wave {CurrentWave}/{Waves}", "Learn the basics first", -1);
					return;
				}
				timer -= dt;
				if (timer <= 0)
					StartWave();
				break;
			case State.Break:
				timer -= dt;
				hud?.SetWaveInfo($"Wave {CurrentWave}/{Waves}", $"Next wave in {Mathf.CeilToInt(timer)}...", -1);
				if (timer <= 0)
					StartWave();
				break;
			case State.Active:
				UpdateWave(dt);
				break;
		}
	}

	// ---- wave flow ----

	public void StartWave()
	{
		state = State.Active;
		spawned = 0;
		defeated = 0;
		pendingSpawns = 0;
		Boss = null;
		spawnTimer = 0.5f;
		CurrentObjective = PickObjective();
		toSpawn = FirstWaveEnemies + ExtraEnemiesPerWave * waveIndex;
		surviveLeft = SurviveTime + SurviveTimeGrowth * waveIndex;
		huntLeft = 0;
		PickHazards();
		hazardTimer = HazardInterval;

		if (CurrentObjective == Objective.Hunt)
		{
			huntLeft = HuntTargets + waveIndex / 2;
			for (int i = 0; i < huntLeft; i++)
				Summon(elite: true, hunt: true, delay: 0.3f + i * 0.6f);
		}
		else if (CurrentObjective == Objective.Boss)
		{
			bool final = IsFinalBossWave(waveIndex);
			GetTree().CreateTimer(1.5).Timeout += () => SummonBoss(final);
		}

		string title = CurrentObjective == Objective.Boss ? (IsFinalBossWave(waveIndex) ? "Final Wave" : $"Wave {CurrentWave}") : $"Wave {CurrentWave}";
		string hazardText = hazards.Count > 0 ? "Hazards: " + string.Join(", ", hazards.Select(Hazard.GetName)) : "";
		hud?.ShowBanner(title, ObjectiveTitle() + (hazardText != "" ? "\n" + hazardText : ""));
		SfxManager.Play("wave_start", 0f);
		EmitSignal(SignalName.WaveStarted, CurrentWave, Waves, CurrentObjective.ToString());
		UpdateHud();
	}

	private void UpdateWave(float dt)
	{
		/*spawning*/
		int cap = MaxAlive + MaxAliveGrowth * waveIndex;
		spawnTimer -= dt;
		bool wantsMore = CurrentObjective switch
		{
			Objective.Defeat => spawned + pendingSpawns < toSpawn,
			Objective.Boss => true,
			_ => true
		};
		if (CurrentObjective == Objective.Boss)
			cap = Mathf.Max(2, cap / 2);
		if (wantsMore && spawnTimer <= 0 && alive.Count + pendingSpawns < cap)
		{
			spawnTimer = CurrentObjective == Objective.Boss ? SpawnInterval * 3f : SpawnInterval;
			Summon();
		}

		/*hazards*/
		if (hazards.Count > 0)
		{
			hazardTimer -= dt;
			if (hazardTimer <= 0)
			{
				hazardTimer = HazardInterval * Mathf.Pow(0.9f, waveIndex - FirstHazardWave + 1);
				DropHazard();
			}
		}

		/*objective*/
		bool done = CurrentObjective switch
		{
			Objective.Defeat => defeated >= toSpawn,
			Objective.Survive => (surviveLeft -= dt) <= 0,
			Objective.Hunt => huntLeft <= 0,
			Objective.Boss => Boss != null && (!IsInstanceValid(Boss) || Boss.IsDead),
			_ => false
		};
		UpdateHud();
		if (done)
			ClearWave();
	}

	private void ClearWave()
	{
		RunStats.WavesCleared++;
		/*whatever is left runs away*/
		foreach (var enemy in alive.ToList())
			Banish(enemy);
		alive.Clear();
		foreach (var hazard in GroundLayer.GetChildren().OfType<Hazard>())
			hazard.QueueFree();

		EmitSignal(SignalName.WaveCleared, CurrentWave, Waves);
		player.Heal(WaveClearHeal);
		waveIndex++;
		if (waveIndex >= Waves)
		{
			FinishAll(true);
			return;
		}
		SfxManager.Play("wave_clear", 0f);
		hud?.ShowBanner("Wave Cleared!", "Take a breath...");
		state = State.Break;
		timer = BreakTime;
	}

	private void FinishAll(bool justCleared)
	{
		state = State.Done;
		waveIndex = Waves;
		bool final = Level.Current != null && Level.Current.IsFinalLevel;
		if (justCleared)
			EmitSignal(SignalName.AllWavesCleared);

		if (final)
		{
			hud?.SetWaveInfo("Victory", "Every wave cleared", 1f);
			if (justCleared)
				GetTree().CreateTimer(2.5).Timeout += () =>
				{
					if (IsInstanceValid(this) && hud != null && IsInstanceValid(hud))
						hud.ShowVictory();
				};
			return;
		}
		hud?.SetWaveInfo("Area cleared", "Find the portal and step in", 1f);
		if (justCleared)
		{
			SfxManager.Play("wave_clear", 0f);
			hud?.ShowBanner("Area Cleared!", "A portal hums somewhere nearby...");
		}
	}

	private Objective PickObjective()
	{
		if (NextObjectiveOverride is Objective forced)
		{
			NextObjectiveOverride = null;
			return forced;
		}
		if (IsFinalBossWave(waveIndex) || CurrentWave == MiniBossWave)
			return Objective.Boss;
		/*the first wave of the run is always a plain fight (tutorial friendly)*/
		if (waveIndex == 0 && GetTree().CurrentScene?.SceneFilePath == Tutorial.FirstLevel)
			return Objective.Defeat;
		var options = new[] { Objective.Defeat, Objective.Survive, Objective.Hunt };
		return options[rng.RandiRange(0, options.Length - 1)];
	}

	private bool IsFinalBossWave(int index) => FinalBossOnLastWave && index == Waves - 1;

	private void PickHazards()
	{
		hazards.Clear();
		if (CurrentWave < FirstHazardWave || HazardElements.Length == 0)
			return;
		int count = CurrentObjective == Objective.Boss || CurrentWave >= FirstHazardWave + 2 ? 2 : 1;
		var pool = HazardElements.ToList();
		for (int i = 0; i < count && pool.Count > 0; i++)
		{
			int pick = rng.RandiRange(0, pool.Count - 1);
			hazards.Add(pool[pick]);
			pool.RemoveAt(pick);
		}
	}

	private string ObjectiveTitle() => CurrentObjective switch
	{
		Objective.Defeat => $"Defeat {toSpawn} enemies",
		Objective.Survive => $"Survive for {Mathf.RoundToInt(surviveLeft)} seconds",
		Objective.Hunt => $"Hunt down {huntLeft} elite enemies",
		Objective.Boss => "Defeat " + (IsFinalBossWave(waveIndex) ? FinalBossName : MiniBossName),
		_ => ""
	};

	private void UpdateHud()
	{
		if (hud == null)
			return;
		string text;
		float progress;
		switch (CurrentObjective)
		{
			case Objective.Defeat:
				text = $"Defeat enemies  {defeated}/{toSpawn}";
				progress = (float)defeated / Mathf.Max(toSpawn, 1);
				break;
			case Objective.Survive:
				float total = SurviveTime + SurviveTimeGrowth * waveIndex;
				int left = Mathf.CeilToInt(Mathf.Max(surviveLeft, 0));
				text = $"Survive  {left / 60}:{left % 60:00}";
				progress = 1f - Mathf.Max(surviveLeft, 0) / total;
				break;
			case Objective.Hunt:
				int targets = HuntTargets + waveIndex / 2;
				text = $"Defeat the elites  {targets - huntLeft}/{targets}";
				progress = (float)(targets - huntLeft) / Mathf.Max(targets, 1);
				break;
			default:
				text = "Defeat " + (IsFinalBossWave(waveIndex) ? FinalBossName : MiniBossName);
				progress = Boss != null && IsInstanceValid(Boss) ? 1f - (float)Boss.Health / Mathf.Max(Boss.MaxHealth, 1) : 0f;
				break;
		}
		hud.SetWaveInfo($"Wave {CurrentWave}/{Waves}", text, progress);
	}

	private Node GroundLayer => Level.Current?.GroundEffects ?? GetParent();

	// ---- spawning ----

	/*shows a summoning circle, then the enemy appears there*/
	private void Summon(bool elite = false, bool hunt = false, float delay = 0f)
	{
		if (spawner == null || spawner.EnemyScenes.Length == 0)
			return;
		var scene = spawner.EnemyScenes[rng.RandiRange(0, spawner.EnemyScenes.Length - 1)];
		var position = FindSpawnPoint();
		pendingSpawns++;
		SpawnCircle(position, hunt ? new Color(1f, 0.8f, 0.2f) : new Color(0.6f, 0.2f, 0.9f), 0.8f + delay, () =>
		{
			pendingSpawns--;
			if (state != State.Active)
				return;
			var enemy = scene.Instantiate<Enemy>();
			enemy.IsElite = elite || rng.Randf() < EliteChance + EliteChanceGrowth * waveIndex;
			enemy.SetElement((ElementType)rng.RandiRange(1, 7));
			enemy.DetectRange = EnemyDetectRange;
			enemy.Defeated += defeatedEnemy => OnEnemyDefeated(defeatedEnemy, hunt);
			AddEnemy(enemy, position);
		});
	}

	private void SummonBoss(bool final)
	{
		if (state != State.Active || !IsInstanceValid(this))
			return;
		var scene = final ? FinalBossScene : MiniBossScene;
		scene ??= spawner?.EnemyScenes.LastOrDefault();
		if (scene == null)
			return;
		var position = FindSpawnPoint(160f, 260f);
		pendingSpawns++;
		SpawnCircle(position, final ? new Color(1f, 0.15f, 0.2f) : new Color(0.75f, 0.35f, 1f), 1.6f, () =>
		{
			pendingSpawns--;
			if (state != State.Active)
				return;
			var boss = scene.Instantiate<Enemy>();
			boss.BossLevel = final ? 2 : 1;
			boss.BossName = final ? FinalBossName : MiniBossName;
			boss.SetElement(final ? FinalBossElement : MiniBossElement);
			boss.Defeated += defeatedEnemy => OnEnemyDefeated(defeatedEnemy, false);
			AddEnemy(boss, position);
			Boss = boss;
			SfxManager.Play("boss_roar", 0f);
			HitEffects.Shake(player.GetNodeOrNull<Camera2D>("PlayerCamera"), 5f, 0.6f);
			hud?.ShowBoss(boss, final);
			EmitSignal(SignalName.BossSpawned, boss);
		}, 2f);
	}

	private void AddEnemy(Enemy enemy, Vector2 globalPosition)
	{
		var parent = GetParent<Node2D>();
		enemy.Position = parent.ToLocal(globalPosition);
		parent.AddChild(enemy);
		alive.Add(enemy);
		spawned++;
		/*pops in*/
		enemy.Modulate = new Color(1, 1, 1, 0);
		enemy.CreateTween().TweenProperty(enemy, "modulate:a", 1f, 0.25);
	}

	private void OnEnemyDefeated(Enemy enemy, bool hunt)
	{
		alive.Remove(enemy);
		if (state != State.Active)
			return;
		defeated++;
		if (hunt)
			huntLeft--;
	}

	/*a random open spot around the player that can see the player*/
	private Vector2 FindSpawnPoint(float minDistance = -1, float maxDistance = -1)
	{
		if (minDistance < 0) minDistance = SpawnDistanceMin;
		if (maxDistance < 0) maxDistance = SpawnDistanceMax;
		var space = GetWorld2D().DirectSpaceState;
		Vector2 origin = player.GlobalPosition;
		Vector2 mapSize = Level.Current?.MapSize ?? new Vector2(100000, 100000);

		for (int attempt = 0; attempt < 40; attempt++)
		{
			float distance = rng.RandfRange(minDistance, maxDistance) * (attempt < 25 ? 1f : 0.6f);
			var point = origin + Vector2.Right.Rotated(rng.RandfRange(0, Mathf.Tau)) * distance;
			if (point.X < 24 || point.Y < 24 || point.X > mapSize.X - 24 || point.Y > mapSize.Y - 24)
				continue;
			if (IsOpen(space, point) && CanSee(space, origin, point))
				return point;
		}

		/*fall back to the spawner's markers*/
		if (spawner != null)
		{
			var markers = spawner.GetChildren().OfType<Marker2D>().Select(marker => marker.GlobalPosition)
				.Where(point => point.DistanceTo(origin) >= minDistance * 0.7f).OrderBy(point => point.DistanceTo(origin)).ToList();
			if (markers.Count > 0)
				return markers[0];
		}
		return origin + new Vector2(0, -minDistance * 0.6f);
	}

	private bool IsOpen(PhysicsDirectSpaceState2D space, Vector2 point)
	{
		var query = new PhysicsShapeQueryParameters2D
		{
			Shape = new CircleShape2D { Radius = 14f },
			Transform = new Transform2D(0, point),
			CollisionMask = Player.WorldLayer
		};
		return space.IntersectShape(query, 1).Count == 0;
	}

	private bool CanSee(PhysicsDirectSpaceState2D space, Vector2 from, Vector2 to)
	{
		var query = PhysicsRayQueryParameters2D.Create(from, to, Player.WorldLayer);
		if (player != null)
			query.Exclude = new Godot.Collections.Array<Rid> { player.GetRid() };
		return space.IntersectRay(query).Count == 0;
	}

	private void SpawnCircle(Vector2 position, Color color, float time, System.Action done, float size = 1f)
	{
		var circle = new Node2D { Scale = new Vector2(0.2f, 0.12f) * size };
		var points = new Vector2[20];
		for (int i = 0; i < points.Length; i++)
			points[i] = Vector2.Right.Rotated(Mathf.Tau * i / points.Length) * 16f;
		circle.AddChild(new Polygon2D { Polygon = points, Color = new Color(color, 0.35f) });
		circle.AddChild(new Line2D { Points = points.Append(points[0]).ToArray(), Width = 2f, DefaultColor = color });
		circle.AddChild(new CpuParticles2D
		{
			Amount = 10,
			Lifetime = 0.6,
			Texture = Level.SoftCircle(16),
			EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere,
			EmissionSphereRadius = 12f,
			Gravity = new Vector2(0, -60),
			ScaleAmountMin = 0.15f,
			ScaleAmountMax = 0.3f,
			Color = color
		});
		GroundLayer.AddChild(circle);
		circle.GlobalPosition = position;
		var tween = circle.CreateTween();
		tween.TweenProperty(circle, "scale", new Vector2(1f, 0.6f) * size, time).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		tween.TweenCallback(Callable.From(done));
		tween.TweenProperty(circle, "modulate:a", 0.0, 0.3);
		tween.TweenCallback(Callable.From(circle.QueueFree));
	}

	private void DropHazard()
	{
		var element = hazards[rng.RandiRange(0, hazards.Count - 1)];
		bool strike = element is ElementType.LIGHTNING or ElementType.EARTH;
		int count = strike ? rng.RandiRange(1, 3) : 1;
		var space = GetWorld2D().DirectSpaceState;
		for (int i = 0; i < count; i++)
		{
			/*strikes aim close to the player, patches land around them*/
			Vector2 position = player.GlobalPosition;
			for (int attempt = 0; attempt < 8; attempt++)
			{
				var candidate = player.GlobalPosition + Vector2.Right.Rotated(rng.RandfRange(0, Mathf.Tau)) * rng.RandfRange(strike ? 0f : 30f, strike ? 70f : 110f);
				if (IsOpen(space, candidate) && CanSee(space, player.GlobalPosition, candidate))
				{
					position = candidate;
					break;
				}
			}
			var hazard = new Hazard
			{
				Element = element,
				Radius = strike ? 28f : rng.RandfRange(32f, 46f),
				WarningTime = strike ? 1.0f + i * 0.25f : 1.2f
			};
			GroundLayer.AddChild(hazard);
			hazard.GlobalPosition = position;
		}
	}

	/*enemies left over when a wave ends fade away (no orb)*/
	private static void Banish(Enemy enemy)
	{
		if (!IsInstanceValid(enemy) || enemy.IsDead)
			return;
		enemy.RemoveFromGroup(Enemy.GroupName);
		enemy.ProcessMode = ProcessModeEnum.Disabled;
		enemy.CollisionLayer = 0;
		/*the tween belongs to the parent because the enemy itself is disabled now*/
		var tween = enemy.GetParent().CreateTween();
		tween.TweenProperty(enemy, "modulate", new Color(0.4f, 0.2f, 0.6f, 0f), 0.6);
		tween.TweenCallback(Callable.From(enemy.QueueFree));
	}
}
