//Name:			Hazard.cs
//Description:	Environmental hazards the wave manager drops near the player
//				(WaveManager.cs picks random ones for each wave).
//				every hazard first shows a warning circle on the ground, then:
//				FIRE		Fire patch		burning ground for a few seconds
//				POISON		Poison pool		poisons anything standing in it
//				LIGHTNING	Lightning strike	one big hit, paralyzes
//				EARTH		Falling rock	one big hit, tremor
//				ICE			Frost patch		freezes anything standing in it now and then
//				hazards hurt enemies too, and dashing / jumping dodges them
//				like any other hit (IsInvincible)

using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class Hazard : Node2D
{
	public ElementType Element { get; set; } = ElementType.FIRE;
	public float Radius { get; set; } = 34f;
	public float WarningTime { get; set; } = 1.1f;

	/*damage numbers here so balancing is in one place*/
	private const int StrikeDamage = 16;
	private const int PatchDamage = 3;
	private const float PatchTick = 0.6f;
	private const float FrostTick = 2.2f;

	private Node2D ground;
	private Polygon2D fill;
	private Line2D ring;
	private float timer;
	private float tickTimer;
	private bool active;
	private float activeTime;
	private Tween pulse;

	public static string GetName(ElementType element) => element switch
	{
		ElementType.FIRE => "Fire patches",
		ElementType.POISON => "Poison pools",
		ElementType.LIGHTNING => "Lightning strikes",
		ElementType.EARTH => "Falling rocks",
		ElementType.ICE => "Frost patches",
		_ => ""
	};

	private bool IsStrike => Element is ElementType.LIGHTNING or ElementType.EARTH;

	public override void _Ready()
	{
		activeTime = Element switch
		{
			ElementType.FIRE => 5f,
			ElementType.POISON => 7f,
			ElementType.ICE => 6f,
			_ => 0.35f
		};
		var color = ElementVisuals.GetColor(Element);

		ground = new Node2D { Scale = new Vector2(1f, 0.6f) };
		AddChild(ground);
		fill = new Polygon2D { Polygon = Circle(Radius), Color = new Color(color, 0.0f) };
		ground.AddChild(fill);
		ring = new Line2D { Points = Circle(Radius, true), Width = 2f, DefaultColor = new Color(color, 0.9f) };
		ground.AddChild(ring);

		/*warning: the ring pulses and the inside fills up until it goes off*/
		var tween = CreateTween();
		tween.TweenProperty(fill, "color", new Color(color, 0.35f), WarningTime);
		pulse = ring.CreateTween().SetLoops();
		pulse.TweenProperty(ring, "modulate:a", 0.3f, 0.15);
		pulse.TweenProperty(ring, "modulate:a", 1f, 0.15);
		SfxManager.Play("hazard_warn", 0.02f);
	}

	public override void _PhysicsProcess(double delta)
	{
		timer += (float)delta;
		if (!active)
		{
			if (timer >= WarningTime)
				GoOff();
			return;
		}

		if (!IsStrike)
		{
			tickTimer -= (float)delta;
			if (tickTimer <= 0)
			{
				tickTimer = Element == ElementType.ICE ? FrostTick : PatchTick;
				foreach (var target in TargetsInside())
				{
					target.ApplyStatus(Element);
					if (Element != ElementType.ICE)
						target.TakeDamage(PatchDamage);
				}
			}
		}

		if (timer >= WarningTime + activeTime)
			FadeOut();
	}

	private void GoOff()
	{
		active = true;
		timer = WarningTime;
		pulse?.Kill();
		var color = ElementVisuals.GetColor(Element);

		if (IsStrike)
		{
			foreach (var target in TargetsInside())
				Combat.Hit(GlobalPosition + new Vector2(0, -1), Element, target, StrikeDamage);
			if (Element == ElementType.LIGHTNING)
			{
				SpawnBolt(color);
				SfxManager.Play("lightning");
			}
			else
			{
				SpawnRock();
				SfxManager.Play("rock_fall");
			}
			Shake(Element == ElementType.EARTH ? 4f : 3f);
			HitEffects.Dust(GetParent(), GlobalPosition);
			return;
		}

		/*lasting patch: solid color + particles*/
		fill.Color = new Color(color, Element == ElementType.ICE ? 0.45f : 0.4f);
		ring.DefaultColor = new Color(color.Lightened(0.2f), 0.8f);
		ring.Modulate = Colors.White;
		AddChild(new CpuParticles2D
		{
			Amount = Element == ElementType.FIRE ? 26 : 14,
			Lifetime = Element == ElementType.FIRE ? 0.7 : 1.4,
			Texture = Level.SoftCircle(16),
			EmissionShape = CpuParticles2D.EmissionShapeEnum.Rectangle,
			EmissionRectExtents = new Vector2(Radius * 0.8f, Radius * 0.4f),
			Gravity = new Vector2(0, Element == ElementType.FIRE ? -70 : Element == ElementType.ICE ? -10 : -25),
			ScaleAmountMin = 0.2f,
			ScaleAmountMax = Element == ElementType.FIRE ? 0.55f : 0.4f,
			Color = color.Lightened(0.15f),
			ColorRamp = FadeRamp()
		});
		SfxManager.Play(Element switch { ElementType.FIRE => "fire_whoosh", ElementType.POISON => "poison_bubble", _ => "ice_crack" });
	}

	private void FadeOut()
	{
		SetPhysicsProcess(false);
		var tween = CreateTween();
		tween.TweenProperty(this, "modulate:a", 0.0, 0.4);
		tween.TweenCallback(Callable.From(QueueFree));
	}

	/*the player and every enemy inside the circle (the circle is squashed like the ground)*/
	private IEnumerable<ICombatant> TargetsInside()
	{
		var targets = GetTree().GetNodesInGroup(Player.GroupName).Cast<Node>()
			.Concat(GetTree().GetNodesInGroup(Enemy.GroupName).Cast<Node>())
			.OfType<ICombatant>()
			.Where(target => !target.IsDead && !target.IsInvincible);
		foreach (var target in targets.ToList())
		{
			var d = target.GlobalPosition - GlobalPosition;
			if (new Vector2(d.X, d.Y / 0.6f).Length() <= Radius + 6f)
				yield return target;
		}
	}

	private void SpawnBolt(Color color)
	{
		var points = new List<Vector2>();
		float x = 0;
		for (float y = -260; y <= 0; y += 26)
		{
			points.Add(new Vector2(x, y));
			x = (float)GD.RandRange(-12.0, 12.0);
		}
		points[^1] = Vector2.Zero;
		var bolt = new Line2D { Points = points.ToArray(), Width = 5f, DefaultColor = Colors.White, ZIndex = 40 };
		var inner = new Line2D { Points = points.ToArray(), Width = 11f, DefaultColor = new Color(color, 0.45f), ZIndex = 39 };
		AddChild(inner);
		AddChild(bolt);
		var light = new PointLight2D { Texture = Level.SoftCircle(128), TextureScale = 1.6f, Color = color, Energy = 0.9f };
		AddChild(light);
		var tween = CreateTween().SetParallel();
		tween.TweenProperty(bolt, "modulate:a", 0.0, 0.3);
		tween.TweenProperty(inner, "modulate:a", 0.0, 0.3);
		tween.TweenProperty(light, "energy", 0.0, 0.35);
	}

	private void SpawnRock()
	{
		var shape = new Vector2[] { new(-11, -6), new(-5, -12), new(6, -11), new(12, -3), new(9, 6), new(-3, 8), new(-12, 3) };
		var rock = new Polygon2D { Polygon = shape, Color = new Color(0.45f, 0.38f, 0.3f), Position = new Vector2(0, -240), ZIndex = 40 };
		rock.AddChild(new Polygon2D { Polygon = shape.Select(p => p * 0.6f + new Vector2(-2, -2)).ToArray(), Color = new Color(0.6f, 0.52f, 0.42f) });
		AddChild(rock);
		var tween = CreateTween();
		tween.TweenProperty(rock, "position", Vector2.Zero, 0.12).SetEase(Tween.EaseType.In);
		tween.TweenInterval(0.25);
		tween.TweenProperty(rock, "modulate:a", 0.0, 0.3);
	}

	private void Shake(float strength)
	{
		if (GetTree().GetFirstNodeInGroup(Player.GroupName) is Player player && player.GlobalPosition.DistanceTo(GlobalPosition) < 260)
			HitEffects.Shake(player.GetNodeOrNull<Camera2D>("PlayerCamera"), strength, 0.2f);
	}

	private static Gradient FadeRamp()
	{
		var ramp = new Gradient();
		ramp.SetColor(0, new Color(1, 1, 1, 0.9f));
		ramp.SetColor(1, new Color(1, 1, 1, 0));
		return ramp;
	}

	private static Vector2[] Circle(float radius, bool closed = false)
	{
		int count = 24;
		var points = new Vector2[closed ? count + 1 : count];
		for (int i = 0; i < points.Length; i++)
			points[i] = Vector2.Right.Rotated(Mathf.Tau * i / count) * radius;
		return points;
	}
}
