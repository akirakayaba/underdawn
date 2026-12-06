//Name:			EnemyVariants.cs
//Description:	Extra enemy behaviour (same Enemy class as Enemy.cs, split out
//				so that file doesnt get too long)
//				second attack	enemies with an "attack2" animation sometimes use it,
//								it can hit more than once (attack2HitTimes)
//				enrage			below 40% health the enemy gets faster, attacks more
//								often and uses its second attack more
//				elite			bigger and stronger version with a gold glow,
//								the spawner makes some enemies elite
//				boss			mini boss (BossLevel 1) or final boss (BossLevel 2),
//								much bigger, lots of health, always chases the player,
//								barely gets knocked back (spawned by WaveManager.cs)

using Godot;

public abstract partial class Enemy
{
	[Export] protected int attack2Damage = 10;
	[Export] protected float[] attack2HitTimes = System.Array.Empty<float>();
	[Export] protected float attack2Chance = 0.3f;

	[Export] public bool IsElite { get; set; }
	public bool IsEnraged { get; private set; }

	/*0 = normal, 1 = mini boss, 2 = final boss. set before adding to the tree*/
	[Export] public int BossLevel { get; set; }
	public string BossName { get; set; } = "";
	public int Health => health;
	public int MaxHealth => maxHealth;

	/*how far away the enemy notices the player, the wave manager makes wave
	  enemies hunt the player from further away*/
	public float DetectRange { get => detectRange; set => detectRange = value; }

	private const float BossKnockbackTaken = 0.25f;
	private static readonly float[] BossHealthMultiplier = { 1f, 5f, 9f };
	private static readonly float[] BossDamageMultiplier = { 1f, 1.4f, 1.7f };
	private static readonly float[] BossScale = { 1f, 1.6f, 2f };
	private static readonly Color MiniBossColor = new(0.75f, 0.35f, 1f);
	private static readonly Color FinalBossColor = new(1f, 0.15f, 0.25f);

	private const float EnrageHealth = 0.4f;
	private const float EliteScale = 1.3f;
	private static readonly Color EliteColor = new(1f, 0.8f, 0.2f);
	private static readonly Color EnrageColor = new(1f, 0.25f, 0.2f);

	/*picks the attack to use: animation name, damage and when each hit lands*/
	private (string name, int damage, float[] hitTimes) ChooseAttack()
	{
		bool hasSecondAttack = animatedSprite != null && animatedSprite.SpriteFrames.HasAnimation("attack2") && attack2HitTimes.Length > 0;
		float chance = IsEnraged ? attack2Chance * 2.3f : attack2Chance;
		if (hasSecondAttack && GD.Randf() < chance)
			return ("attack2", attack2Damage, attack2HitTimes);
		return ("attack", attackDamage, new[] { attackHitTime });
	}

	/*called before the enemy sets up its health, so the elite stats are used*/
	private void ApplyElite()
	{
		if (BossLevel > 0)
		{
			ApplyBoss();
			return;
		}
		if (!IsElite)
			return;
		maxHealth = Mathf.RoundToInt(maxHealth * 2.5f);
		attackDamage = Mathf.RoundToInt(attackDamage * 1.5f);
		attack2Damage = Mathf.RoundToInt(attack2Damage * 1.5f);
		speed *= 1.1f;
		shadowWidth *= EliteScale;
		shadowOffsetY *= EliteScale;

		var spriteNode = GetNodeOrNull<Node2D>("AnimatedSprite2D");
		if (spriteNode != null)
			spriteNode.Scale *= EliteScale;
		/*move the health bar up so it isnt on top of the bigger sprite*/
		var bar = GetNodeOrNull<Control>("HealthProgressBar");
		if (bar != null)
		{
			float raise = Mathf.Abs(bar.OffsetTop) * (EliteScale - 1f);
			bar.OffsetTop -= raise;
			bar.OffsetBottom -= raise;
		}
	}

	private void ApplyBoss()
	{
		int level = Mathf.Clamp(BossLevel, 1, 2);
		IsElite = false;
		maxHealth = Mathf.RoundToInt(maxHealth * BossHealthMultiplier[level]);
		attackDamage = Mathf.RoundToInt(attackDamage * BossDamageMultiplier[level]);
		attack2Damage = Mathf.RoundToInt(attack2Damage * BossDamageMultiplier[level]);
		attackRange *= 1.4f;
		detectRange = 5000f;
		float scale = BossScale[level];
		shadowWidth = (shadowWidth > 0 ? shadowWidth : 24f) * scale;
		shadowOffsetY *= scale;

		var spriteNode = GetNodeOrNull<Node2D>("AnimatedSprite2D");
		if (spriteNode != null)
			spriteNode.Scale *= scale;
		/*bosses show their health on the hud instead (Hud.cs)*/
		var bar = GetNodeOrNull<Control>("HealthProgressBar");
		if (bar != null)
			bar.Visible = false;
		var collision = GetNodeOrNull<Node2D>("CollisionShape2D");
		if (collision != null)
			collision.Scale *= Mathf.Sqrt(scale);
	}

	private Color BossColor => BossLevel >= 2 ? FinalBossColor : MiniBossColor;

	private void CheckEnrage()
	{
		if (IsEnraged || IsDead || health > maxHealth * EnrageHealth)
			return;
		IsEnraged = true;
		speed *= 1.35f;
		attackCooldown *= 0.7f;
		FloatingText.Show(this, "Enraged!", EnrageColor, 14f);
		SpawnAura(EnrageColor);
	}

	/*pulsing glow under the enemy's feet*/
	private void SpawnAura(Color color)
	{
		var aura = Shadow.AddTo(this, shadowWidth > 0 ? shadowWidth * 1.5f : 30f, shadowOffsetY);
		aura.Color = new Color(color, 0.45f);
		var tween = aura.CreateTween().SetLoops();
		tween.TweenProperty(aura, "scale", Vector2.One * 1.15f, 0.4);
		tween.TweenProperty(aura, "scale", Vector2.One * 0.9f, 0.4);
	}
	/*extra wind-up before big attacks so the player has time to see the warning and dodge:
	  bosses always, elites and second attacks a bit less, normal attacks none*/
	private float WarningTime(string attackName)
	{
		if (BossLevel > 0)
			return 0.45f;
		if (IsElite || attackName == "attack2")
			return 0.25f;
		return 0f;
	}

	/*red circle on the ground where the attack will hit, it fills up until the hit lands*/
	private void ShowTelegraph(float time)
	{
		var center = GlobalPosition + new Vector2(facingLeft ? -attackRange / 2 : attackRange / 2, shadowOffsetY * 0.8f);
		var points = new Vector2[24];
		for (int i = 0; i < points.Length; i++)
		{
			var point = Vector2.Right.Rotated(Mathf.Tau * i / points.Length) * attackRange;
			points[i] = new Vector2(point.X, point.Y * 0.6f);
		}

		var warning = new Node2D();
		var fill = new Polygon2D { Polygon = points, Color = new Color(1f, 0.1f, 0.1f, 0.3f), Scale = Vector2.One * 0.1f };
		var outline = new Line2D { Points = points, Closed = true, Width = 1.5f, DefaultColor = new Color(1f, 0.25f, 0.2f, 0.85f) };
		warning.AddChild(fill);
		warning.AddChild(outline);
		Node parent = GetTree().CurrentScene is Level level ? level.GroundEffects : GetParent();
		parent.AddChild(warning);
		warning.GlobalPosition = center;

		var tween = warning.CreateTween();
		tween.TweenProperty(fill, "scale", Vector2.One, time);
		tween.TweenProperty(warning, "modulate:a", 0.0, 0.15);
		tween.TweenCallback(Callable.From(warning.QueueFree));
	}
}
