//Name:			HealthOrb.cs
//Description:	Green orb an enemy can drop when it is defeated. it floats
//				toward the player when they get close and heals on touch
//				(no key needed, unlike element orbs). fades after a while.
//				drop chances are here so they are easy to balance:
//				normal enemy 20%, elite 50%, mini boss 2 orbs, final boss 3 orbs

using Godot;

public partial class HealthOrb : Node2D
{
	public const string GroupName = "health_orbs";

	public static float DropChance = 0.2f;
	public static float EliteDropChance = 0.5f;
	public const int HealAmount = 15;

	private const float PickupRange = 14f;
	private const float MagnetRange = 64f;
	private const float MagnetSpeed = 180f;
	private const float Lifetime = 18f;

	public int Heal { get; set; } = HealAmount;

	private float timeLeft = Lifetime;
	private Node2D visual;

	public static void DropFor(Enemy enemy)
	{
		if (enemy.GetParent() == null)
			return;
		int count = enemy.BossLevel switch
		{
			>= 2 => 3,
			1 => 2,
			_ => GD.Randf() < (enemy.IsElite ? EliteDropChance : DropChance) ? 1 : 0
		};
		for (int i = 0; i < count; i++)
		{
			var offset = count == 1 ? new Vector2(8, 4) : Vector2.Right.Rotated(Mathf.Tau * i / count) * 18f;
			Drop(enemy.GetParent(), enemy.GlobalPosition + offset);
		}
	}

	public static HealthOrb Drop(Node parent, Vector2 globalPosition, int heal = HealAmount)
	{
		var orb = new HealthOrb { Heal = heal, Position = globalPosition };
		parent.CallDeferred(Node.MethodName.AddChild, orb);
		return orb;
	}

	public override void _Ready()
	{
		AddToGroup(GroupName);
		var color = new Color(0.35f, 1f, 0.45f);
		visual = new Node2D();
		/*a little cross inside a glowing circle*/
		visual.AddChild(new Polygon2D { Polygon = Circle(7f), Color = new Color(color, 0.35f) });
		visual.AddChild(new Polygon2D { Polygon = Circle(5f), Color = color });
		visual.AddChild(new Polygon2D { Polygon = new[] { new Vector2(-1, -3.5f), new Vector2(1, -3.5f), new Vector2(1, 3.5f), new Vector2(-1, 3.5f) }, Color = Colors.White });
		visual.AddChild(new Polygon2D { Polygon = new[] { new Vector2(-3.5f, -1), new Vector2(3.5f, -1), new Vector2(3.5f, 1), new Vector2(-3.5f, 1) }, Color = Colors.White });
		visual.AddChild(new CpuParticles2D
		{
			Amount = 6,
			Lifetime = 0.9,
			EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere,
			EmissionSphereRadius = 5f,
			Gravity = new Vector2(0, -25),
			ScaleAmountMin = 1f,
			ScaleAmountMax = 1.5f,
			Color = color
		});
		AddChild(visual);

		/*bobs up and down*/
		var tween = visual.CreateTween().SetLoops();
		tween.TweenProperty(visual, "position:y", -4f, 0.5).SetTrans(Tween.TransitionType.Sine);
		tween.TweenProperty(visual, "position:y", 0f, 0.5).SetTrans(Tween.TransitionType.Sine);
	}

	public override void _PhysicsProcess(double delta)
	{
		timeLeft -= (float)delta;
		if (timeLeft <= 0)
		{
			QueueFree();
			return;
		}
		/*blinks in the last 3 seconds*/
		Modulate = new Color(1, 1, 1, timeLeft > 3f ? 1f : (Mathf.Sin(timeLeft * 18f) > 0 ? 1f : 0.3f));

		if (GetTree().GetFirstNodeInGroup(Player.GroupName) is not Player player || player.IsDead)
			return;
		/*full health players leave it for later*/
		if (player.Health >= player.MaxHealth)
			return;

		float distance = GlobalPosition.DistanceTo(player.GlobalPosition);
		if (distance <= PickupRange)
		{
			player.Heal(Heal);
			QueueFree();
		}
		else if (distance <= MagnetRange)
		{
			GlobalPosition = GlobalPosition.MoveToward(player.GlobalPosition, MagnetSpeed * (float)delta);
		}
	}

	private static Vector2[] Circle(float radius)
	{
		var points = new Vector2[12];
		for (int i = 0; i < points.Length; i++)
			points[i] = Vector2.Right.Rotated(Mathf.Tau * i / points.Length) * radius;
		return points;
	}
}
