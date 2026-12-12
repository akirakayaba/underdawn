//Name:			Minimap.cs
//Description:	Minimap in the top right of the hud: the level's ground picture
//				scaled down, with the player, enemies (elites in gold, bosses
//				bigger), portals (grey while still locked) and orbs on the ground.
//				the map key (M by default) switches to a big map in the middle of
//				the screen. works on any level that has Sprite2Ds directly under
//				the level node (Ground, Platform...), hides itself otherwise

using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class Minimap : Control
{
	private const float SmallWidth = 220f;
	private const float LargeWidth = 640f;
	private const float SmallTop = 104f;
	private const float Margin = 14f;

	private static readonly Color Background = new(0.05f, 0.05f, 0.07f, 0.85f);
	private static readonly Color Border = new(0.75f, 0.68f, 0.5f);
	private static readonly Color PlayerColor = Colors.White;
	private static readonly Color EnemyColor = new(0.95f, 0.25f, 0.2f);
	private static readonly Color EliteColor = new(1f, 0.8f, 0.2f);
	private static readonly Color PortalColor = new(0.7f, 0.45f, 1f);
	private static readonly Color LockedColor = new(0.55f, 0.55f, 0.55f);
	private static readonly Color HealthOrbColor = new(0.35f, 0.95f, 0.45f);

	private readonly List<(Texture2D texture, Rect2 rect)> layers = new();
	private List<Portal> portals = new();
	private Rect2 world;
	private Node level;
	private bool large;
	private float time;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
	}

	public override void _Process(double delta)
	{
		time += (float)delta;
		if (GetTree().CurrentScene != level)
			Setup(GetTree().CurrentScene);
		if (Input.IsActionJustPressed("minimap"))
			large = !large;
		Layout();
		QueueRedraw();
	}

	/*the map picture is every Sprite2D right under the level node (ground, platform...)*/
	private void Setup(Node newLevel)
	{
		level = newLevel;
		layers.Clear();
		if (level != null)
		{
			foreach (var sprite in level.GetChildren().OfType<Sprite2D>().Where(sprite => sprite.Texture != null))
				layers.Add((sprite.Texture, sprite.GetGlobalTransform() * sprite.GetRect()));
		}
		Visible = layers.Count > 0;
		if (!Visible)
			return;
		world = layers.Select(layer => layer.rect).Aggregate((all, rect) => all.Merge(rect));
		/*arrival portals (no target) close right away, only show the ones you can use*/
		portals = level.FindChildren("*", "AnimatedSprite2D", true, false).OfType<Portal>()
			.Where(portal => !string.IsNullOrEmpty(portal.TargetScene)).ToList();
	}

	private void Layout()
	{
		var screen = GetViewportRect().Size;
		float width = large ? LargeWidth : SmallWidth;
		Size = new Vector2(width, width * world.Size.Y / Mathf.Max(world.Size.X, 1f));
		Position = large ? (screen - Size) / 2 : new Vector2(screen.X - Size.X - Margin, SmallTop);
	}

	public override void _Draw()
	{
		var area = new Rect2(Vector2.Zero, Size);
		DrawRect(area.Grow(4), Background);
		foreach (var (texture, rect) in layers)
			DrawTextureRect(texture, new Rect2(ToMap(rect.Position), rect.Size / world.Size * Size), false, new Color(1, 1, 1, 0.9f));

		float scale = large ? 1.8f : 1f;
		foreach (var orb in GetTree().GetNodesInGroup(ElementOrb.GroupName).OfType<ElementOrb>())
			DrawCircle(ToMap(orb.GlobalPosition), 2f * scale, ElementVisuals.GetColor(orb.Element));
		foreach (var orb in GetTree().GetNodesInGroup(HealthOrb.GroupName).OfType<Node2D>())
			DrawCircle(ToMap(orb.GlobalPosition), 2f * scale, HealthOrbColor);

		foreach (var portal in portals.Where(IsInstanceValid))
		{
			float pulse = 4.5f + Mathf.Sin(time * 4f) * 1f;
			var color = portal.IsLocked ? LockedColor : PortalColor;
			DrawArc(ToMap(portal.GlobalPosition), pulse * scale, 0, Mathf.Tau, 16, color, 2f);
		}

		foreach (var enemy in GetTree().GetNodesInGroup(Enemy.GroupName).OfType<Enemy>())
		{
			bool boss = enemy.BossLevel > 0;
			float radius = (boss ? 4.5f : enemy.IsElite ? 3f : 2.2f) * scale;
			var at = ToMap(enemy.GlobalPosition);
			if (boss)
				DrawCircle(at, radius + 1.5f, Colors.Black);
			DrawCircle(at, radius, enemy.IsElite && !boss ? EliteColor : EnemyColor);
		}

		if (GetTree().GetFirstNodeInGroup(Player.GroupName) is Player player)
		{
			var at = ToMap(player.GlobalPosition);
			DrawCircle(at, 4f * scale, Colors.Black);
			DrawCircle(at, 3f * scale, PlayerColor);
		}

		DrawRect(area, Border, false, 2f);
		DrawString(ThemeDB.FallbackFont, new Vector2(4, Size.Y - 4), $"[{SaveManager.KeyName("minimap")}] {(large ? "Close" : "Map")}",
			HorizontalAlignment.Left, -1, 10, new Color(1, 1, 1, 0.7f));
	}

	/*world position -> position on the minimap, kept inside the map*/
	private Vector2 ToMap(Vector2 worldPosition)
	{
		var at = (worldPosition - world.Position) / world.Size * Size;
		return at.Clamp(Vector2.Zero, Size);
	}
}
