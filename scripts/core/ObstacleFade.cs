//Name:			ObstacleFade.cs
//Description:	Autoload that makes trees, pillars, rocks... see-through (dithered,
//				see assets/shaders/see_through.gdshader) while the player or an
//				enemy is standing behind them, so they never get lost behind
//				the scenery. works on every level: it looks at the Sprite2Ds
//				under the level's "Objects" node that are tall enough to hide
//				someone. a character counts as hidden when it is behind the
//				sprite (higher up on screen) and the sprite has solid pixels
//				over its body.

using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class ObstacleFade : Node
{
	/*sprites shorter than this (in pixels) can't hide anyone, like bones or grass*/
	private const float MinHeight = 28f;
	private const float SeeThroughAlpha = 0.5f;
	private const float FadeSpeed = 4f;

	/*points on a character's body that are checked (characters' origin is the middle of their body)*/
	private static readonly Vector2[] BodyPoints = { new(0, -14), new(0, -2), new(-6, -6), new(6, -6), new(0, 10) };

	private readonly List<Obstacle> obstacles = new();
	private Node currentLevel;
	private ShaderMaterial seeThrough;

	private class Obstacle
	{
		public Sprite2D Sprite;
		public Rect2 Bounds;
		public float Alpha = 1f;
	}

	public override void _Ready()
	{
		seeThrough = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/see_through.gdshader") };
	}

	public override void _PhysicsProcess(double delta)
	{
		var level = GetTree().CurrentScene;
		if (level != currentLevel)
			FindObstacles(level);
		if (obstacles.Count == 0)
			return;

		var characters = GetTree().GetNodesInGroup(Player.GroupName).Concat(GetTree().GetNodesInGroup(Enemy.GroupName))
			.OfType<Node2D>().Select(character => character.GlobalPosition).ToList();
		float step = FadeSpeed * (float)delta;

		foreach (var obstacle in obstacles)
		{
			if (!IsInstanceValid(obstacle.Sprite))
				continue;
			float target = characters.Any(position => Hides(obstacle, position)) ? SeeThroughAlpha : 1f;
			if (Mathf.IsEqualApprox(obstacle.Alpha, target))
				continue;
			obstacle.Alpha = Mathf.MoveToward(obstacle.Alpha, target, step);
			var color = obstacle.Sprite.Modulate;
			obstacle.Sprite.Modulate = new Color(color, obstacle.Alpha);
		}
	}

	private static bool Hides(Obstacle obstacle, Vector2 character)
	{
		/*a character lower on screen than the obstacle is drawn in front of it (y-sort)*/
		if (character.Y >= obstacle.Sprite.GlobalPosition.Y || !obstacle.Bounds.Grow(16f).HasPoint(character))
			return false;
		return BodyPoints.Any(point => obstacle.Sprite.IsPixelOpaque(obstacle.Sprite.ToLocal(character + point)));
	}

	private void FindObstacles(Node level)
	{
		currentLevel = level;
		obstacles.Clear();
		var objects = level?.GetNodeOrNull("Objects");
		if (objects == null)
			return;

		foreach (var sprite in AllSprites(objects))
		{
			var bounds = sprite.GetGlobalTransform() * sprite.GetRect();
			/*keeps any material a sprite already has*/
			if (sprite.Texture == null || bounds.Size.Y < MinHeight || sprite.Material != null)
				continue;
			sprite.Material = seeThrough;
			obstacles.Add(new Obstacle { Sprite = sprite, Bounds = bounds });
		}
	}

	/*every Sprite2D under the node, but not the ones that belong to a character*/
	private static IEnumerable<Sprite2D> AllSprites(Node node)
	{
		foreach (var child in node.GetChildren())
		{
			if (child is CharacterBody2D)
				continue;
			if (child is Sprite2D sprite)
				yield return sprite;
			foreach (var inner in AllSprites(child))
				yield return inner;
		}
	}
}
