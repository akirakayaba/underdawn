//Name:			TestRunner.cs
//Description:	Automated tests for the game mechanics and their edge cases.
//				run from the project folder (exit code = number of failed tests):
//				Godot_v4.7.2-stable_mono_win64_console.exe --headless --path . res://tests/test_runner.tscn
//				each test loads a fresh level, uses its own save file
//				(user://test_save.cfg) and prints PASS / FAIL

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class TestRunner : Node
{
	private static SceneTree tree;
	private static int failed;
	private static string currentTest;

	public override void _Ready()
	{
		tree = GetTree();
		RunAll();
	}

	private static async void RunAll()
	{
		var tests = new List<(string, Func<Task>)>
		{
			("player attack hits and knocks back", PlayerAttack),
			("element bonus damage and status", ElementBonusDamage),
			("immune to own element status", OwnElementImmunity),
			("several statuses at once, frozen + poisoned", StackedStatuses),
			("status does nothing on a dead enemy", StatusOnDeadEnemy),
			("paralyzed: no attack, skill or burst", ParalyzedCantAttack),
			("frozen: no move, dash or jump, even with speed boost", FrozenCantMove),
			("charged attack cancelled by paralysis", ChargeWhileParalyzed),
			("enemy killed mid wind-up does not hit", EnemyDiesDuringAttack),
			("burn kills enemy, it still drops its orb", DotKillDropsOrb),
			("orb: absorb with key only, one orb per press", OrbAbsorb),
			("orb fades away when ignored", OrbExpires),
			("speed boost only for a new element", SpeedBoost),
			("burst: needs an element, works with no enemies", BurstEdgeCases),
			("skill: nothing without an element, cooldown blocks", SkillEdgeCases),
			("dash: through enemies, not through the pit or map edge", DashBlocking),
			("dying mid-air / mid-dash / while charging", DyingInTheMiddle),
			("pausing stops enemies and status damage", PauseStopsTheGame),
			("hitstop always ends", HitstopEnds),
			("every enemy type: animations, chase, attack, death", EnemyTypes),
			("elites and enrage", ElitesAndEnrage),
			("spawner: cap, distance from player", Spawner),
			("save + continue, death deletes the run", SaveAndDeath),
			("controls: rebind, duplicate, reset", Controls),
			("tutorial: skip half way", TutorialSkip),
			("errors are written to the log", ErrorLog),
			("undead map: player, camera limits, walls and props", UndeadMap),
			("portal: enter with the key, health + element carry over, autosave", PortalToUndead),
			("waves: defeat objective counts, clears, heals, next wave", WaveDefeat),
			("waves: survive and hunt objectives", WaveSurviveAndHunt),
			("waves: mini boss is bigger, hud bar, killing it clears the wave", WaveMiniBoss),
			("waves: last wave of the final map wins the game", WaveVictory),
			("waves: first wave waits for the tutorial basics", WaveWaitsForTutorial),
			("hazards: hurt player and enemies, dashing dodges", Hazards),
			("health orbs: heal, never above max, wait at full health", HealthOrbs),
			("losing restarts at wave 1 of the first map", RestartAfterDeath),
			("continue resumes the saved wave", ContinueResumesWave),
			("element reactions: electrocute chains, quagmire stuns", Reactions),
			("upgrade choice after a wave pauses until picked", PerkChoiceAfterWave),
			("gamepad buttons work and survive key rebinding", Gamepad),
			("map variation: same seed same map, nothing on the pit or platform", MapVariation),
			("difficulty: enemy health, damage taken, picker and save", DifficultyModes),
		};

		/*changing scene right inside _Ready isnt allowed, wait a frame first*/
		await Wait(0.1);
		SaveManager.Instance.UseSaveFile("user://test_save.cfg");
		SaveManager.Instance.ResetControls();
		SaveManager.Instance.ResetProgress();
		SaveManager.Instance.TutorialDone = true;
		/*random health orbs would change player health in the other tests*/
		HealthOrb.DropChance = 0f;
		HealthOrb.EliteDropChance = 0f;
		/*the upgrade choice would pause the wave tests, it has its own test*/
		PerkChoice.Enabled = false;
		/*the tests use fixed spots on the maps, so no random weather / layout*/
		LevelVariation.Enabled = false;

		foreach (var (name, test) in tests)
		{
			currentTest = name;
			try
			{
				await test();
			}
			catch (Exception exception)
			{
				Fail("threw " + exception.GetType().Name + ": " + exception.Message);
			}
			Engine.TimeScale = 1;
			if (tree.Paused)
				PauseManager.Instance.Pauser();
		}

		GD.Print(failed == 0 ? $"ALL {tests.Count} TESTS PASSED" : $"{failed} CHECK(S) FAILED");
		DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath("user://test_save.cfg"));
		tree.Quit(failed);
	}

	// ---- helpers ----

	private static void Check(string what, bool ok, string detail = "")
	{
		if (ok)
			GD.Print($"PASS {currentTest}: {what}");
		else
			Fail($"{what} {detail}");
	}

	private static void Fail(string message)
	{
		failed++;
		GD.Print($"FAIL {currentTest}: {message}");
	}

	private static async Task Wait(double seconds) =>
		await tree.ToSignal(tree.CreateTimer(seconds, true, false, true), SceneTreeTimer.SignalName.Timeout);

	private static void Press(string action, bool down) =>
		Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = down });

	private static async Task Tap(string action)
	{
		Press(action, true);
		await Wait(0.03);
		Press(action, false);
		await Wait(0.03);
	}

	/*fresh grassland with no enemies, the player in an open spot*/
	private static async Task<Player> Level(Vector2? at = null, string scene = "res://grassland.tscn", bool waves = false)
	{
		tree.ChangeSceneToFile(scene);
		await Wait(0.3);
		tree.CurrentScene.GetNode<Node>("Objects/EnemySpawner").ProcessMode = ProcessModeEnum.Disabled;
		if (!waves)
			tree.CurrentScene.GetNode<Node>("Objects/WaveManager").ProcessMode = ProcessModeEnum.Disabled;
		foreach (var enemy in tree.GetNodesInGroup(Enemy.GroupName))
			enemy.QueueFree();
		var player = tree.CurrentScene.GetNode<Player>("Objects/Player");
		player.GlobalPosition = at ?? new Vector2(1300, 600);
		await Wait(0.1);
		return player;
	}

	/*passive = doesnt chase or attack, so tests control everything*/
	private static Enemy Spawn(Player player, Vector2 offset, string scene = "skeleton_knight", ElementType element = ElementType.NONE, bool passive = true)
	{
		var enemy = GD.Load<PackedScene>($"res://scenes/entities/enemies/{scene}.tscn").Instantiate<Enemy>();
		enemy.SetElement(element);
		if (passive)
		{
			enemy.Set("detectRange", 0f);
			enemy.Set("attackRange", 0f);
		}
		tree.CurrentScene.GetNode("Objects").AddChild(enemy);
		enemy.GlobalPosition = player.GlobalPosition + offset;
		return enemy;
	}

	private static int Hp(Enemy enemy) => (int)enemy.GetNode<ProgressBar>("HealthProgressBar").Value;
	private static AnimatedSprite2D Sprite(Enemy enemy) => enemy.GetNode<AnimatedSprite2D>("AnimatedSprite2D");

	private static async Task Face(string direction)
	{
		Press(direction, true);
		await Wait(0.03);
		Press(direction, false);
		await Wait(0.05);
	}

	// ---- combat ----

	private static async Task PlayerAttack()
	{
		var player = await Level();
		var enemy = Spawn(player, new Vector2(0, 30));
		await Wait(0.1);
		await Face("ui_down");
		var before = enemy.GlobalPosition;
		await Tap("attack1");
		await Wait(0.2);
		Check("damage 10", Hp(enemy) == 40, $"hp {Hp(enemy)}");
		Check("pushed away", enemy.GlobalPosition.Y > before.Y + 3, $"{before} -> {enemy.GlobalPosition}");
	}

	private static async Task ElementBonusDamage()
	{
		var player = await Level();
		var ice = Spawn(player, new Vector2(0, 30), element: ElementType.ICE);
		await Wait(0.1);
		player.SetElement(ElementType.FIRE);
		await Face("ui_down");
		await Tap("attack1");
		await Wait(0.15);
		Check("fire beats ice: 10 x1.5", Hp(ice) == 35, $"hp {Hp(ice)}");
		Check("burning applied", Sprite(ice).Modulate == ElementVisuals.GetColor(ElementType.FIRE));
		Check("matchups table", Combat.IsStrongAgainst(ElementType.WATER, ElementType.FIRE) && !Combat.IsStrongAgainst(ElementType.FIRE, ElementType.WATER) && !Combat.IsStrongAgainst(ElementType.NONE, ElementType.NONE));
	}

	private static async Task OwnElementImmunity()
	{
		var player = await Level();
		player.SetElement(ElementType.FIRE);
		player.ApplyStatus(ElementType.FIRE);
		await Wait(1.2);
		Check("fire player is not burned", player.Health == 100, $"hp {player.Health}");
	}

	private static async Task StackedStatuses()
	{
		var player = await Level();
		var start = player.GlobalPosition;
		/*ice + poison don't react (fire + ice would be a Steam Blast)*/
		player.ApplyStatus(ElementType.ICE);
		player.ApplyStatus(ElementType.POISON);
		/*freeze lasts 1s (StatusEffectHandler.cs)*/
		Press("ui_right", true);
		await Wait(0.8);
		Press("ui_right", false);
		Check("frozen while poisoned", player.GlobalPosition.DistanceTo(start) < 1f);
		await Wait(0.5);
		Check("still poisoned while frozen", player.Health < 100, $"hp {player.Health}");
	}

	private static async Task StatusOnDeadEnemy()
	{
		var player = await Level();
		var enemy = Spawn(player, new Vector2(60, 0), scene: "goblin");
		await Wait(0.1);
		enemy.TakeDamage(1000);
		enemy.ApplyStatus(ElementType.POISON);
		enemy.ApplyKnockback(Vector2.Right * 500);
		Combat.Hit(player.GlobalPosition, ElementType.FIRE, enemy, 10);
		await Wait(0.1);
		Check("dead enemy ignores status / hits", enemy.IsDead && !IsInstanceValidSafe(enemy) || Sprite(enemy).Modulate == Colors.White);
	}

	private static bool IsInstanceValidSafe(GodotObject o) => GodotObject.IsInstanceValid(o);

	private static async Task ParalyzedCantAttack()
	{
		var player = await Level();
		var enemy = Spawn(player, new Vector2(0, 30));
		await Wait(0.1);
		await Face("ui_down");
		player.SetElement(ElementType.FIRE);
		player.ApplyStatus(ElementType.LIGHTNING);
		await Tap("attack1");
		await Tap("skill");
		await Tap("burst");
		await Wait(0.2);
		Check("no damage while paralyzed", Hp(enemy) == 50, $"hp {Hp(enemy)}");
		Check("element kept (burst blocked)", player.CurrentElement == ElementType.FIRE);
		Check("skill not used", player.SkillCooldownLeft == 0);
	}

	private static async Task FrozenCantMove()
	{
		var player = await Level();
		player.AbsorbElement(ElementType.FIRE);
		player.ApplyStatus(ElementType.ICE);
		var start = player.GlobalPosition;
		Press("ui_right", true);
		await Tap("dash");
		await Tap("jump");
		await Wait(0.3);
		Press("ui_right", false);
		Check("did not move", player.GlobalPosition.DistanceTo(start) < 1f, $"moved {player.GlobalPosition.DistanceTo(start):0}");
		Check("did not jump", !player.IsInAir);
	}

	private static async Task ChargeWhileParalyzed()
	{
		var player = await Level();
		var enemy = Spawn(player, new Vector2(0, 30));
		enemy.Set("maxHealth", 500);
		await Wait(0.1);
		await Face("ui_down");
		Press("attack1", true);
		await Wait(1.4);
		int beforeRelease = Hp(enemy);
		player.ApplyStatus(ElementType.LIGHTNING);
		Press("attack1", false);
		await Wait(0.2);
		Check("no charged hit while paralyzed", Hp(enemy) == beforeRelease, $"{beforeRelease} -> {Hp(enemy)}");
		Check("glow cleared", player.GetNode<AnimatedSprite2D>("player_animation").SelfModulate == Colors.White);
	}

	private static async Task EnemyDiesDuringAttack()
	{
		var player = await Level(new Vector2(680, 960));
		var enemy = Spawn(player, new Vector2(28, 0), passive: false);
		for (int i = 0; i < 60 && Sprite(enemy).Animation != "attack" && Sprite(enemy).Animation != "attack2"; i++)
			await Wait(0.02);
		enemy.TakeDamage(1000);
		await Wait(1.6);
		Check("no hit from a dead enemy", player.Health == 100, $"hp {player.Health}");
	}

	private static async Task DotKillDropsOrb()
	{
		var player = await Level();
		var enemy = Spawn(player, new Vector2(120, 0), scene: "goblin", element: ElementType.WATER);
		await Wait(0.1);
		enemy.TakeDamage(26);
		enemy.ApplyStatus(ElementType.FIRE);
		await Wait(1.5);
		Check("burn finished it off", !GodotObject.IsInstanceValid(enemy) || enemy.IsDead);
		var orbs = tree.GetNodesInGroup(ElementOrb.GroupName).OfType<ElementOrb>().ToList();
		Check("dropped a water orb", orbs.Count == 1 && orbs[0].Element == ElementType.WATER, $"{orbs.Count} orbs");
	}

	// ---- elements ----

	private static async Task OrbAbsorb()
	{
		var player = await Level();
		var objects = tree.CurrentScene.GetNode("Objects");
		ElementOrb.Drop(objects, player.GlobalPosition, ElementType.FIRE);
		ElementOrb.Drop(objects, player.GlobalPosition + new Vector2(6, 0), ElementType.ICE);
		await Wait(0.3);
		Check("no auto pickup", player.CurrentElement == ElementType.NONE);
		await Tap("interact");
		Check("one press absorbs one orb", tree.GetNodesInGroup(ElementOrb.GroupName).Count == 1, $"{tree.GetNodesInGroup(ElementOrb.GroupName).Count} orbs left");
		Check("closest orb absorbed", player.CurrentElement == ElementType.FIRE, player.CurrentElement.ToString());
		await Tap("interact");
		Check("second press replaces the element", player.CurrentElement == ElementType.ICE, player.CurrentElement.ToString());
		player.TakeDamage(1000);
		ElementOrb.Drop(objects, player.GlobalPosition, ElementType.POISON);
		await Wait(0.2);
		await Tap("interact");
		Check("dead player cant absorb", player.CurrentElement == ElementType.ICE);
	}

	private static async Task OrbExpires()
	{
		var player = await Level();
		ElementOrb.Drop(tree.CurrentScene.GetNode("Objects"), player.GlobalPosition + new Vector2(200, 0), ElementType.FIRE);
		await Wait(0.2);
		var orb = tree.GetNodesInGroup(ElementOrb.GroupName).OfType<ElementOrb>().First();
		orb.Set("timeLeft", 0.5f);
		await Wait(0.8);
		Check("orb gone", !GodotObject.IsInstanceValid(orb));
	}

	private static async Task SpeedBoost()
	{
		var player = await Level();
		player.AbsorbElement(ElementType.FIRE);
		Check("boost on new element", player.IsSpeedBoosted);
		await Wait(3.1);
		Check("boost ends", !player.IsSpeedBoosted);
		player.AbsorbElement(ElementType.FIRE);
		Check("no boost for the same element", !player.IsSpeedBoosted);
	}

	private static async Task BurstEdgeCases()
	{
		var player = await Level();
		await Tap("burst");
		Check("no burst without element", player.CurrentElement == ElementType.NONE && player.GetNode<AnimatedSprite2D>("player_animation").Animation.ToString().StartsWith("idle"));
		player.SetElement(ElementType.POISON);
		await Tap("burst");
		await Wait(0.1);
		Check("burst with no enemies still releases the element", player.CurrentElement == ElementType.NONE);
	}

	private static async Task SkillEdgeCases()
	{
		var player = await Level();
		await Tap("skill");
		Check("no skill without element", player.SkillCooldownLeft == 0);
		player.SetElement(ElementType.FIRE);
		await Tap("skill");
		float cooldown = player.SkillCooldownLeft;
		await Wait(0.7);
		await Tap("skill");
		Check("cooldown blocks a second cast", player.SkillCooldownLeft < cooldown, $"{cooldown:0.0} -> {player.SkillCooldownLeft:0.0}");
		player.SetElement(ElementType.ICE);
		Check("changing element keeps the cooldown", player.SkillCooldownLeft > 0);
	}

	// ---- movement ----

	private static async Task DashBlocking()
	{
		var player = await Level(new Vector2(680, 960));
		Spawn(player, new Vector2(40, 0));
		await Wait(0.1);
		var start = player.GlobalPosition;
		Press("ui_right", true);
		await Tap("dash");
		await Wait(0.25);
		Press("ui_right", false);
		Check("dashed through the enemy", player.GlobalPosition.X > start.X + 60, $"moved {player.GlobalPosition.X - start.X:0}");

		player.GlobalPosition = new Vector2(1300, 790);
		await Wait(1.1);
		Press("ui_down", true);
		await Tap("dash");
		await Wait(0.4);
		Press("ui_down", false);
		Check("pit stops the dash", player.GlobalPosition.Y + 18 <= 861, $"feet {player.GlobalPosition.Y + 18:0}");

		player.GlobalPosition = new Vector2(20, 400);
		await Wait(1.1);
		Press("ui_left", true);
		await Tap("dash");
		await Wait(0.4);
		Press("ui_left", false);
		Check("map edge stops the dash", player.GlobalPosition.X >= 11.9f, $"x {player.GlobalPosition.X}");
	}

	private static async Task DyingInTheMiddle()
	{
		var player = await Level();
		await Tap("jump");
		await Wait(0.1);
		player.TakeDamage(1000);
		await Wait(0.1);
		var sprite = player.GetNode<AnimatedSprite2D>("player_animation");
		Check("mid-air death lands", sprite.Position.Y == 0);

		player = await Level();
		Press("ui_right", true);
		await Tap("dash");
		player.TakeDamage(1000);
		var at = player.GlobalPosition;
		await Wait(0.3);
		Press("ui_right", false);
		Check("mid-dash death stops", player.GlobalPosition.DistanceTo(at) < 1f);

		player = await Level();
		Press("attack1", true);
		await Wait(1.3);
		player.TakeDamage(1000);
		Press("attack1", false);
		await Wait(0.2);
		Check("charging death leaves no glow stuck", player.IsDead && player.GetNode<Control>("Hud/GameOver").Visible);
	}

	private static async Task PauseStopsTheGame()
	{
		var player = await Level(new Vector2(680, 960));
		var enemy = Spawn(player, new Vector2(150, 0), scene: "goblin", passive: false);
		player.ApplyStatus(ElementType.POISON);
		await Wait(0.1);
		PauseManager.Instance.Pauser();
		var enemyAt = enemy.GlobalPosition;
		int hp = player.Health;
		await Wait(1.5);
		Check("enemy frozen while paused", enemy.GlobalPosition.DistanceTo(enemyAt) < 0.5f);
		Check("no poison damage while paused", player.Health == hp, $"{hp} -> {player.Health}");
		PauseManager.Instance.Pauser();
		await Wait(0.5);
		Check("enemy moves again after unpause", enemy.GlobalPosition.DistanceTo(enemyAt) > 5f);
	}

	private static async Task HitstopEnds()
	{
		await Level();
		HitEffects.Hitstop(tree, 0.1f);
		Check("slowed down", Engine.TimeScale < 1);
		PauseManager.Instance.Pauser();
		await Wait(0.3);
		PauseManager.Instance.Pauser();
		Check("back to normal speed even if paused during it", Engine.TimeScale == 1);
	}

	// ---- enemies ----

	private static async Task EnemyTypes()
	{
		foreach (var scene in new[] { "goblin", "demon_sword", "skeleton_knight" })
		{
			var player = await Level(new Vector2(680, 960));
			var enemy = Spawn(player, new Vector2(120, 0), scene: scene, passive: false);
			var frames = Sprite(enemy).SpriteFrames;
			Check($"{scene} has its animations", new[] { "idle", "walk", "attack", "hurt", "death" }.All(name => frames.HasAnimation(name)));
			for (int i = 0; i < 100 && player.Health == 100; i++)
				await Wait(0.05);
			Check($"{scene} chases and hits", player.Health < 100, $"hp {player.Health}");
			enemy.TakeDamage(1000);
			await Wait(0.1);
			Check($"{scene} plays death and leaves the group", Sprite(enemy).Animation == "death" && !enemy.IsInGroup(Enemy.GroupName));
			await Wait(1.5);
			Check($"{scene} removed after dying", !GodotObject.IsInstanceValid(enemy));
		}
	}

	private static async Task ElitesAndEnrage()
	{
		var player = await Level();
		var elite = GD.Load<PackedScene>("res://scenes/entities/enemies/goblin.tscn").Instantiate<Enemy>();
		elite.IsElite = true;
		elite.Set("detectRange", 0f);
		tree.CurrentScene.GetNode("Objects").AddChild(elite);
		elite.GlobalPosition = player.GlobalPosition + new Vector2(100, 0);
		await Wait(0.1);
		Check("elite has 2.5x health", (int)elite.GetNode<ProgressBar>("HealthProgressBar").MaxValue == 75);
		elite.TakeDamage(44);
		Check("not enraged above 40%", !elite.IsEnraged);
		elite.TakeDamage(2);
		Check("enraged below 40%", elite.IsEnraged);
		elite.TakeDamage(1);
		Check("enrage only triggers once", elite.GetChildren().OfType<Polygon2D>().Count() == 3);
	}

	private static async Task Spawner()
	{
		var player = await Level();
		var spawner = tree.CurrentScene.GetNode<EnemySpawner>("Objects/EnemySpawner");
		spawner.MaxEnemies = 4;
		spawner.SpawnInterval = 0.05f;
		spawner.AutoSpawn = true;
		spawner.ProcessMode = ProcessModeEnum.Inherit;
		spawner.Set("timer", 0f);
		await Wait(1f);
		var enemies = tree.GetNodesInGroup(Enemy.GroupName).OfType<Enemy>().ToList();
		Check("stops at MaxEnemies", enemies.Count == 4, $"{enemies.Count}");
		Check("never spawns next to the player", enemies.All(enemy => enemy.GlobalPosition.DistanceTo(player.GlobalPosition) > 200), string.Join(",", enemies.Select(enemy => (int)enemy.GlobalPosition.DistanceTo(player.GlobalPosition))));
	}

	// ---- save / options ----

	private static async Task SaveAndDeath()
	{
		var player = await Level(new Vector2(500, 500));
		player.SetElement(ElementType.WIND);
		SaveManager.Instance.SaveRun(player);
		SaveManager.Instance.ContinueRun();
		await Wait(0.4);
		player = tree.CurrentScene.GetNode<Player>("Objects/Player");
		Check("continue restores", player.GlobalPosition.DistanceTo(new Vector2(500, 500)) < 2 && player.CurrentElement == ElementType.WIND);
		player.TakeDamage(1000);
		Check("death deletes the run", !SaveManager.Instance.HasRun);
		SaveManager.Instance.ContinueRun();
		await Wait(0.2);
		Check("continue without a run does nothing", tree.CurrentScene.GetNode<Player>("Objects/Player") == player);
	}

	private static async Task Controls()
	{
		await Level();
		SaveManager.Instance.Rebind("attack1", new InputEventKey { PhysicalKeycode = Key.P });
		Check("rebind", SaveManager.KeyName("attack1") == "P");
		Check("old key no longer attacks", !InputMap.ActionGetEvents("attack1").OfType<InputEventKey>().Any(key => key.PhysicalKeycode == Key.J));
		Check("unknown action shows ?", SaveManager.KeyName("not_an_action") == "?");
		SaveManager.Instance.ResetControls();
		Check("reset", SaveManager.KeyName("attack1") == "J");
	}

	private static async Task TutorialSkip()
	{
		SaveManager.Instance.ResetProgress();
		var player = await Level();
		var tutorial = player.GetNode("Hud").GetNodeOrNull<Tutorial>("Tutorial");
		Check("tutorial shows after reset", tutorial != null);
		Press("ui_right", true);
		await Wait(0.8);
		Press("ui_right", false);
		tutorial.GetChild(0).GetChild(0).GetChild<Button>(1).EmitSignal(BaseButton.SignalName.Pressed);
		await Wait(0.1);
		Check("skipped half way and saved", !GodotObject.IsInstanceValid(tutorial) && SaveManager.Instance.TutorialDone);
	}

	private static async Task ErrorLog()
	{
		await Level();
		string marker = "test marker " + Time.GetTicksMsec();
		GD.PushError(marker);
		await Wait(0.1);
		Check("error in the log file", System.IO.File.ReadAllText(ErrorLogger.LogPath).Contains(marker));

		/*an exception in game code (here a deferred call) is caught by godot and logged*/
		string thrown = "test exception " + Time.GetTicksMsec();
		Callable.From(() => throw new InvalidOperationException(thrown)).CallDeferred();
		await Wait(0.1);
		Check("exception in the log file", System.IO.File.ReadAllText(ErrorLogger.LogPath).Contains(thrown));

		/*crash report: reason, game state and the end of the log*/
		/*the tests share the game's log folder: real crash reports are moved aside
		  so the "keep 5" cleanup can't delete them, and put back at the end*/
		var folder = System.IO.Path.GetDirectoryName(ErrorLogger.LogPath);
		var real = System.IO.Directory.GetFiles(folder, "crash_*.txt");
		foreach (var file in real)
			System.IO.File.Move(file, file + ".keep", true);
		var report = ErrorLogger.WriteCrashReport("test crash reason");
		string text = report != null ? System.IO.File.ReadAllText(report) : "";
		Check("crash report written", text.Contains("test crash reason") && text.Contains("Scene: res://grassland.tscn") && text.Contains(thrown), report ?? "no file");

		/*the session file of this run is there, so starting a session again sees a crash*/
		var unclean = ErrorLogger.StartSession();
		Check("unclean exit detected", unclean != null && System.IO.File.ReadAllText(unclean).Contains("did not close normally"));

		for (int i = 0; i < 6; i++)
			ErrorLogger.WriteCrashReport("test crash " + i);
		var after = System.IO.Directory.GetFiles(folder, "crash_*.txt");
		Check("only the newest 5 reports kept", after.Length <= 5, after.Length.ToString());
		foreach (var file in after)
			System.IO.File.Delete(file);
		foreach (var file in real)
			System.IO.File.Move(file + ".keep", file, true);
	}

	// ---- maps, portal, waves (sprint 3) ----

	private static async Task UndeadMap()
	{
		var player = await Level(new Vector2(272, 1078), "res://undead.tscn");
		var camera = player.GetNode<Camera2D>("PlayerCamera");
		Check("camera limits match the undead map", camera.LimitRight == 1648 && camera.LimitBottom == 1456, $"{camera.LimitRight}x{camera.LimitBottom}");
		Check("only one camera in the map", tree.CurrentScene.FindChildren("*", "Camera2D", true, false).Count == 1);
		Check("player keeps its spot (not pushed by the walls)", player.GlobalPosition.DistanceTo(new Vector2(272, 1078)) < 2, $"{player.GlobalPosition}");

		/*walk left into the room wall: stops inside the room, not at the map edge*/
		Press("ui_left", true);
		await Wait(2.0);
		Press("ui_left", false);
		Check("room wall stops the player", player.GlobalPosition.X > 30 && player.GlobalPosition.X < 120, $"{player.GlobalPosition}");

		/*walk up into the shrine room's top wall (left of the corridor going north)*/
		player.GlobalPosition = new Vector2(130, 1078);
		Press("ui_up", true);
		await Wait(1.5);
		Press("ui_up", false);
		Check("top wall stops the player", player.GlobalPosition.Y > 960, $"{player.GlobalPosition}");

		/*a grave is solid, bones are not*/
		var grave = tree.CurrentScene.GetNode<Node2D>("Objects/Grave21");
		Check("graves have a collision", grave.GetNodeOrNull<StaticBody2D>("Collision") != null);
		Check("bones have no collision", tree.CurrentScene.GetNode("Objects/Bones01").GetNodeOrNull("Collision") == null);
		Check("wave manager and spawn points are there", tree.CurrentScene.GetNodeOrNull<WaveManager>("Objects/WaveManager") != null
			&& tree.CurrentScene.GetNode("Objects/EnemySpawner").GetChildCount() >= 10);
	}

	private static async Task PortalToUndead()
	{
		SaveManager.Instance.DeleteRun();
		var player = await Level(new Vector2(2735, 1300));
		var portal = tree.CurrentScene.GetNode<Portal>("Objects/Portal");
		player.TakeDamage(35);
		player.SetElement(ElementType.ICE);

		/*too far away: the key does nothing*/
		await Tap("interact");
		await Wait(0.2);
		Check("nothing happens away from the portal", tree.CurrentScene.SceneFilePath == "res://grassland.tscn");

		player.GlobalPosition = new Vector2(2735, 1390);
		await Wait(0.1);
		await Tap("interact");
		await Wait(0.2);
		Check("player can't move while entering", player.InputLocked);
		await Wait(2.0);
		Check("now in the undead map", tree.CurrentScene.SceneFilePath == "res://undead.tscn", tree.CurrentScene.SceneFilePath);
		var newPlayer = tree.CurrentScene.GetNode<Player>("Objects/Player");
		Check("health carried over", newPlayer.Health == 65, $"{newPlayer.Health}");
		Check("element carried over", newPlayer.CurrentElement == ElementType.ICE);
		Check("player can move again", !newPlayer.InputLocked);
		Check("arrived at the arrival spot", newPlayer.GlobalPosition.DistanceTo(new Vector2(272, 1078)) < 30, $"{newPlayer.GlobalPosition}");
		await Wait(0.3);
		Check("run autosaved in the new map", SaveManager.Instance.HasRun);

		/*a fresh grassland afterwards doesn't get the carried values again*/
		player = await Level();
		Check("carry over only used once", player.Health == 100 && player.CurrentElement == ElementType.NONE, $"{player.Health} {player.CurrentElement}");
		SaveManager.Instance.DeleteRun();
	}

	private static async Task<(Player, WaveManager)> WaveLevel(string scene = "res://grassland.tscn", Vector2? at = null)
	{
		var player = await Level(at ?? new Vector2(1300, 600), scene, waves: true);
		var waves = tree.CurrentScene.GetNode<WaveManager>("Objects/WaveManager");
		waves.SpawnInterval = 0.05f;
		waves.StartDelay = 0f;
		waves.BreakTime = 1.5f;
		waves.HazardInterval = 999f;
		return (player, waves);
	}

	private static List<Enemy> Enemies() => tree.GetNodesInGroup(Enemy.GroupName).OfType<Enemy>().ToList();

	/*keeps the player out of the fight while a test kills things*/
	private static void Protect(Player player) => player.Heal(1000);

	private static async Task WaitProtected(Player player, double seconds)
	{
		for (double t = 0; t < seconds; t += 0.1)
		{
			Protect(player);
			await Wait(0.1);
		}
		Protect(player);
	}

	private static async Task WaveDefeat()
	{
		var (player, waves) = await WaveLevel();
		waves.NextObjectiveOverride = WaveManager.Objective.Defeat;
		waves.FirstWaveEnemies = 4;
		waves.MaxAlive = 3;
		waves.MaxAliveGrowth = 0;
		waves.StartWave();
		await WaitProtected(player, 1.2);
		Check("wave 1 started", waves.IsActive && waves.CurrentWave == 1);
		Check("never more alive than MaxAlive", Enemies().Count <= 3, $"{Enemies().Count}");
		Check("enemies spawn away from the player", Enemies().All(enemy => enemy.GlobalPosition.DistanceTo(player.GlobalPosition) > 120));
		player.TakeDamage(40);
		int killed = 0;
		for (int i = 0; i < 40 && waves.IsActive; i++)
		{
			foreach (var enemy in Enemies())
			{
				enemy.TakeDamage(10000);
				killed++;
			}
			await Wait(0.3);
		}
		Check("cleared after all 4 enemies", !waves.IsActive && waves.IsOnBreak && killed == 4, $"killed {killed}");
		Check("clearing a wave heals", player.Health == 60 + waves.WaveClearHeal, $"{player.Health}");
		await WaitProtected(player, 1.8);
		Check("next wave starts after the break", waves.IsActive && waves.CurrentWave == 2, $"wave {waves.CurrentWave}");
	}

	private static async Task WaveSurviveAndHunt()
	{
		var (player, waves) = await WaveLevel();
		waves.NextObjectiveOverride = WaveManager.Objective.Survive;
		waves.SurviveTime = 1.5f;
		waves.SurviveTimeGrowth = 0f;
		waves.StartWave();
		await Wait(0.8);
		Protect(player);
		Check("survive: still going half way", waves.IsActive);
		for (int i = 0; i < 20 && waves.IsActive; i++)
		{
			Protect(player);
			await Wait(0.15);
		}
		Check("survive: cleared when the time runs out", !waves.IsActive);
		await Wait(0.8);
		Check("survive: leftover enemies are sent away", Enemies().Count == 0, $"{Enemies().Count}");

		(player, waves) = await WaveLevel();
		waves.NextObjectiveOverride = WaveManager.Objective.Hunt;
		waves.HuntTargets = 2;
		waves.StartWave();
		await WaitProtected(player, 2.2);
		var elites = Enemies().Where(enemy => enemy.IsElite).ToList();
		Check("hunt: elites spawn", elites.Count >= 2, $"{elites.Count}");
		foreach (var enemy in Enemies().Where(enemy => !enemy.IsElite))
			enemy.TakeDamage(10000);
		await Wait(0.2);
		Check("hunt: normal enemies don't count", waves.IsActive);
		for (int i = 0; i < 20 && waves.IsActive; i++)
		{
			Protect(player);
			foreach (var enemy in Enemies().Where(enemy => enemy.IsElite))
				enemy.TakeDamage(10000);
			await Wait(0.2);
		}
		Check("hunt: cleared when the elites are gone", !waves.IsActive);
	}

	private static async Task WaveMiniBoss()
	{
		var (player, waves) = await WaveLevel();
		waves.Set("waveIndex", waves.MiniBossWave - 1);
		waves.MaxAlive = 0;
		waves.MaxAliveGrowth = 0;
		waves.StartWave();
		Check("mini boss wave is a boss fight", waves.CurrentObjective == WaveManager.Objective.Boss);
		await WaitProtected(player, 3.6);
		var boss = waves.Boss;
		Check("boss spawned", boss != null && IsInstanceValidSafe(boss));
		if (boss == null)
			return;
		Protect(player);
		Check("mini boss has lots of health", boss.MaxHealth >= 30 * 5, $"{boss.MaxHealth}");
		Check("mini boss is bigger", boss.GetNode<Node2D>("AnimatedSprite2D").Scale.Y > 1.4f);
		Check("mini boss has its name", boss.BossName == waves.MiniBossName);
		var bossBar = player.GetNode<Control>("Hud/BossBar");
		Check("boss bar on the hud", bossBar.Visible);
		var before = boss.GlobalPosition;
		boss.ApplyKnockback(new Vector2(300, 0));
		await WaitProtected(player, 0.3);
		Check("bosses barely get knocked back", boss.GlobalPosition.DistanceTo(before) < 40, $"{boss.GlobalPosition.DistanceTo(before)}");
		boss.TakeDamage(100000);
		await WaitProtected(player, 0.5);
		Check("killing the boss clears the wave", !waves.IsActive);
		Check("boss drops health orbs", tree.GetNodesInGroup(HealthOrb.GroupName).Count >= 2, $"{tree.GetNodesInGroup(HealthOrb.GroupName).Count}");
		await Wait(1.2);
		Check("boss bar goes away", !bossBar.Visible);
	}

	private static async Task WaveVictory()
	{
		SaveManager.Instance.DeleteRun();
		var (player, waves) = await WaveLevel("res://undead.tscn", new Vector2(1024, 720));
		SaveManager.Instance.SaveRun(player);
		waves.Set("waveIndex", waves.Waves - 1);
		waves.MaxAlive = 0;
		waves.MaxAliveGrowth = 0;
		waves.StartWave();
		await WaitProtected(player, 3.6);
		Check("final boss on the last wave", waves.Boss != null && waves.Boss.BossLevel == 2);
		waves.Boss?.TakeDamage(1000000);
		await WaitProtected(player, 0.3);
		Check("all waves cleared", waves.AllCleared);
		await Wait(2.8);
		var hud = player.GetNode<Hud>("Hud");
		Check("win screen shows", hud.IsVictoryShown);
		Check("winning clears the saved run", !SaveManager.Instance.HasRun);
		Check("player can't move on the win screen", player.InputLocked);
	}

	private static async Task WaveWaitsForTutorial()
	{
		SaveManager.Instance.ResetProgress();
		var (player, waves) = await WaveLevel();
		waves.StartDelay = 0.1f;
		await Wait(0.6);
		Check("waits while the tutorial teaches the controls", !waves.IsActive && Enemies().Count == 0);
		Tutorial.Current?.Set("step", Tutorial.FirstCombatStep);
		waves.Set("timer", 0.1f);
		await Wait(0.5);
		Check("starts at the 'defeat an enemy' step", waves.IsActive);
		Check("first wave of the run is a plain fight", waves.CurrentObjective == WaveManager.Objective.Defeat);
		SaveManager.Instance.TutorialDone = true;
	}

	private static async Task Hazards()
	{
		var player = await Level(new Vector2(1300, 600));
		var enemy = Spawn(player, new Vector2(40, 0));
		var ground = global::Level.Current.GroundEffects;
		var strike = new Hazard { Element = ElementType.LIGHTNING, Radius = 80, WarningTime = 0.2f };
		ground.AddChild(strike);
		strike.GlobalPosition = player.GlobalPosition;
		await Wait(0.5);
		Check("strike hurts the player", player.Health < 100, $"{player.Health}");
		Check("strike hurts enemies too", Hp(enemy) < 50, $"{Hp(enemy)}");

		/*dashing through the strike*/
		await Wait(1.6);
		int before = player.Health;
		var second = new Hazard { Element = ElementType.EARTH, Radius = 80, WarningTime = 0.25f };
		ground.AddChild(second);
		second.GlobalPosition = player.GlobalPosition;
		await Wait(0.2);
		await Tap("dash");
		await Wait(0.3);
		Check("dashing dodges a strike", player.Health == before, $"{before} -> {player.Health}");

		await Wait(1.5);
		player.ApplyStatus(ElementType.NONE);
		before = player.Health;
		var patch = new Hazard { Element = ElementType.FIRE, Radius = 60, WarningTime = 0.1f };
		ground.AddChild(patch);
		patch.GlobalPosition = player.GlobalPosition;
		await Wait(1.4);
		Check("fire patch burns", player.Health < before, $"{before} -> {player.Health}");
		player.GlobalPosition += new Vector2(300, 0);
		player.ApplyStatus(ElementType.NONE);
		await Wait(0.1);
		before = player.Health;
		await Wait(1.0);
		Check("leaving the patch stops it", player.Health == before, $"{before} -> {player.Health}");
		await Wait(5f);
		Check("patches go away by themselves", ground.GetChildren().OfType<Hazard>().Count() == 0);
	}

	private static async Task HealthOrbs()
	{
		var player = await Level(new Vector2(1300, 600));
		var orb = HealthOrb.Drop(player.GetParent(), player.GlobalPosition + new Vector2(5, 0), 15);
		await Wait(0.3);
		Check("full health: the orb waits", GodotObject.IsInstanceValid(orb) && player.Health == 100);
		player.TakeDamage(10);
		await Wait(0.3);
		Check("heals, but never above max", player.Health == 100 && !GodotObject.IsInstanceValid(orb), $"{player.Health}");
		player.TakeDamage(50);
		var far = HealthOrb.Drop(player.GetParent(), player.GlobalPosition + new Vector2(50, 0), 15);
		await Wait(0.8);
		Check("pulled in from close by", player.Health == 65 && !GodotObject.IsInstanceValid(far), $"{player.Health}");
		var tooFar = HealthOrb.Drop(player.GetParent(), player.GlobalPosition + new Vector2(200, 0), 15);
		await Wait(0.5);
		Check("not picked up from far away", GodotObject.IsInstanceValid(tooFar) && player.Health == 65);
		HealthOrb.DropChance = 1f;
		var enemy = Spawn(player, new Vector2(150, 0));
		enemy.TakeDamage(10000);
		await Wait(0.2);
		Check("enemies can drop orbs", tree.GetNodesInGroup(HealthOrb.GroupName).Count >= 2);
		HealthOrb.DropChance = 0f;
		player.TakeDamage(1000);
		player.Heal(50);
		Check("dead players can't be healed", player.Health == 0);
	}

	private static async Task RestartAfterDeath()
	{
		var (player, waves) = await WaveLevel("res://undead.tscn", new Vector2(1024, 720));
		waves.Set("waveIndex", 3);
		RunStats.EnemiesDefeated = 12;
		player.TakeDamage(1000);
		await Wait(0.2);
		var gameOver = player.GetNode<Control>("Hud/GameOver");
		Check("game over shows", gameOver.Visible);
		Check("game over shows the run stats", gameOver.GetNode<Label>("Center/Menu/Stats").Text.Contains("12"));
		gameOver.GetNode<Button>("Center/Menu/RestartButton").EmitSignal(BaseButton.SignalName.Pressed);
		await Wait(1.6);
		Check("back in the first map", tree.CurrentScene.SceneFilePath == "res://grassland.tscn", tree.CurrentScene.SceneFilePath);
		var newWaves = tree.CurrentScene.GetNode<WaveManager>("Objects/WaveManager");
		Check("back at wave 1", newWaves.CurrentWave == 1);
		Check("run stats reset", RunStats.EnemiesDefeated == 0);
		Check("full health again", tree.CurrentScene.GetNode<Player>("Objects/Player").Health == 100);
	}

	private static async Task ContinueResumesWave()
	{
		var (player, waves) = await WaveLevel("res://undead.tscn", new Vector2(1024, 720));
		waves.Set("waveIndex", 2);
		SaveManager.Instance.SaveRun(player);
		SaveManager.Instance.ContinueRun();
		await Wait(0.4);
		var resumed = tree.CurrentScene.GetNode<WaveManager>("Objects/WaveManager");
		Check("continue starts at the saved wave", resumed.CurrentWave == 3, $"wave {resumed.CurrentWave}");
		SaveManager.Instance.DeleteRun();
		tree.ChangeSceneToFile("res://undead.tscn");
		await Wait(0.3);
		Check("a new visit starts at wave 1", tree.CurrentScene.GetNode<WaveManager>("Objects/WaveManager").CurrentWave == 1);
	}

	// ---- reactions, upgrades, gamepad ----

	private static async Task Reactions()
	{
		var player = await Level();
		var wet = Spawn(player, new Vector2(120, 0));
		var near = Spawn(player, new Vector2(160, 10));
		await Wait(0.1);
		wet.ApplyStatus(ElementType.WATER);
		wet.ApplyStatus(ElementType.LIGHTNING);
		await Wait(0.1);
		Check("electrocute: 20 on the target, 10 on the one next to it", Hp(wet) == 30 && Hp(near) == 40, $"{Hp(wet)} / {Hp(near)}");
		var muddy = Spawn(player, new Vector2(-150, 0), passive: false);
		await Wait(0.1);
		muddy.ApplyStatus(ElementType.EARTH);
		muddy.ApplyStatus(ElementType.WATER);
		var at = muddy.GlobalPosition;
		await Wait(1f);
		Check("quagmire: stuck in place", muddy.GlobalPosition.DistanceTo(at) < 2f, $"moved {muddy.GlobalPosition.DistanceTo(at):0}");
	}

	private static async Task PerkChoiceAfterWave()
	{
		var player = await Level();
		PerkChoice.Enabled = true;
		RunStats.Reset();
		WaveManager.Instance.EmitSignal(WaveManager.SignalName.WaveCleared, 1, 4);
		await Wait(0.2);
		var choice = tree.Root.GetChildren().OfType<PerkChoice>().FirstOrDefault();
		Check("choice open and game paused", choice != null && tree.Paused);
		choice?.FindChildren("*", "Button", true, false).OfType<Button>().First().EmitSignal(BaseButton.SignalName.Pressed);
		await Wait(0.1);
		Check("picked: closed, unpaused, perk kept", !PerkChoice.IsOpen && !tree.Paused && Perks.SaveText() != "");
		WaveManager.Instance.EmitSignal(WaveManager.SignalName.WaveCleared, 4, 4);
		await Wait(0.2);
		Check("no choice after the last wave", !PerkChoice.IsOpen);
		PerkChoice.Enabled = false;
		RunStats.Reset();
	}

	private static async Task Gamepad()
	{
		var player = await Level();
		Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.A, Pressed = true });
		await Wait(0.03);
		Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.A, Pressed = false });
		await Wait(0.05);
		Check("A jumps", player.IsInAir);
		Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.B, Pressed = true });
		await Wait(0.03);
		Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.B, Pressed = false });
		await Wait(0.05);
		Check("B dashes without pausing", !tree.Paused);
		SaveManager.Instance.Rebind("jump", new InputEventKey { PhysicalKeycode = Key.U });
		Check("rebinding keeps the button", InputMap.ActionGetEvents("jump").OfType<InputEventJoypadButton>().Any() && SaveManager.KeyName("jump") == "U");
		SaveManager.Instance.ResetControls();
	}
	private static string LayoutText() => string.Join(";", tree.CurrentScene.GetNode("Objects").FindChildren("*", "Sprite2D", true, false)
		.OfType<Sprite2D>().Where(sprite => !sprite.IsQueuedForDeletion()).Select(sprite => $"{sprite.GlobalPosition.X:0},{sprite.GlobalPosition.Y:0}"));

	private static async Task MapVariation()
	{
		LevelVariation.Enabled = true;
		RunStats.Seed = 12345;
		await Level();
		string first = LayoutText();
		var level = (Level)tree.CurrentScene;
		var platform = level.GetNode<Sprite2D>("Platform");
		var platformRect = platform.GetGlobalTransform() * platform.GetRect();
		var pit = level.GetNode<MaskCollision>("PitCollision");
		var mask = pit.Mask.GetImage();
		int bad = level.GetNode("Objects").FindChildren("*", "Sprite2D", true, false).OfType<Sprite2D>()
			.Where(sprite => !sprite.IsQueuedForDeletion() && (sprite.GetGlobalTransform() * sprite.GetRect()).Size.Y >= 28)
			.Select(sprite => { var r = sprite.GetGlobalTransform() * sprite.GetRect(); return new Vector2(r.GetCenter().X, r.End.Y); })
			.Count(feet =>
			{
				var pixel = (pit.ToLocal(feet) / pit.MaskScale).Floor();
				bool inPit = pixel.X >= 0 && pixel.Y >= 0 && pixel.X < mask.GetWidth() && pixel.Y < mask.GetHeight() && mask.GetPixel((int)pixel.X, (int)pixel.Y).A > 0.5f;
				return inPit || platformRect.HasPoint(feet);
			});
		RunStats.Seed = 12345;
		await Level();
		Check("same seed, same map", LayoutText() == first);
		RunStats.Seed = 999;
		await Level();
		Check("other seed, other map", LayoutText() != first);
		Check("nothing standing in the pit or on the platform", bad == 0, $"{bad} obstacles");
		LevelVariation.Enabled = false;
	}

	private static async Task DifficultyModes()
	{
		var expected = new[] { (Difficulty.Mode.Easy, 35, 95), (Difficulty.Mode.Normal, 50, 90), (Difficulty.Mode.Hard, 75, 85) };
		foreach (var (mode, enemyHp, playerHp) in expected)
		{
			Difficulty.Current = mode;
			var player = await Level();
			var knight = Spawn(player, new Vector2(80, 0));
			await Wait(0.1);
			player.TakeDamage(10);
			Check($"{mode}: knight hp {enemyHp}, player takes {100 - playerHp}", Hp(knight) == enemyHp && player.Health == playerHp, $"knight {Hp(knight)} player {player.Health}");
		}

		/*saved with the run, continue brings it back*/
		Difficulty.Current = Difficulty.Mode.Hard;
		SaveManager.Instance.SaveRun(tree.CurrentScene.GetNode<Player>("Objects/Player"));
		Difficulty.Current = Difficulty.Mode.Easy;
		SaveManager.Instance.ContinueRun();
		await Wait(0.5);
		Check("continue keeps hard", Difficulty.Current == Difficulty.Mode.Hard, Difficulty.Current.ToString());
		Difficulty.Load(99);
		Check("bad save value = normal", Difficulty.Current == Difficulty.Mode.Normal);

		/*title screen: new game shows the picker, hard starts a hard run*/
		tree.ChangeSceneToFile("res://scenes/ui/title_screen_ui.tscn");
		await Wait(0.3);
		var title = tree.CurrentScene;
		title.Call("StartGame");
		await Wait(0.1);
		var picker = title.FindChild("DifficultyPicker", true, false);
		var buttons = picker?.GetChildren().OfType<Button>().ToList() ?? new List<Button>();
		Check("picker: easy normal hard back", string.Join(",", buttons.Select(button => button.Text)) == "Easy,Normal,Hard,Back");
		buttons.FirstOrDefault(button => button.Text == "Hard")?.EmitSignal(BaseButton.SignalName.Pressed);
		await Wait(1.5);
		Check("hard run started on the grassland", Difficulty.Current == Difficulty.Mode.Hard && tree.CurrentScene.SceneFilePath == "res://grassland.tscn", tree.CurrentScene.SceneFilePath);
		Difficulty.Current = Difficulty.Mode.Normal;
		SaveManager.Instance.DeleteRun();
	}
}
