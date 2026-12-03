//Name:			PropCollisions.cs
//Description:	Gives solid props a small collision at their base so the player
//				and enemies walk around them (used on the undead map's Objects node).
//				only children whose name starts with one of SolidPrefixes get one,
//				so bones, plants and other ground details stay walkable.
//				works for Sprite2D and AnimatedSprite2D children.

using System.Linq;
using Godot;

public partial class PropCollisions : Node2D
{
	[Export] public string[] SolidPrefixes = { "Grave", "Crystal", "Rock", "Ruin", "Lich", "Pilesculls", "Brokentree", "Deadtree", "DeadTree", "BigDeadTree", "SmallDeadTree", "FlameStatue", "SkullIdol", "Deadarm" };

	/*size of the base as a fraction of the sprite size*/
	[Export] public float WidthRatio = 0.75f;
	[Export] public float HeightRatio = 0.25f;
	[Export] public float MinHeight = 8f;

	public override void _Ready()
	{
		foreach (Node child in GetChildren())
		{
			if (child is not Node2D node || !SolidPrefixes.Any(prefix => node.Name.ToString().StartsWith(prefix)))
				continue;
			if (TryGetBase(node, out var center, out var size))
				AddCollision(node, center, size);
		}
	}

	/*solid part of each texture (pixels that are nearly opaque, so the soft drawn
	  shadow and empty padding are left out), worked out once per texture*/
	private static readonly System.Collections.Generic.Dictionary<Texture2D, Rect2> solidRects = new();

	private bool TryGetBase(Node2D node, out Vector2 center, out Vector2 size)
	{
		center = Vector2.Zero;
		size = Vector2.Zero;
		Texture2D texture;
		bool centered;
		Vector2 offset;
		bool flip = false;

		if (node is Sprite2D sprite && sprite.Texture != null)
		{
			texture = sprite.Texture;
			centered = sprite.Centered;
			offset = sprite.Offset;
			flip = sprite.FlipH;
		}
		else if (node is AnimatedSprite2D animated && animated.SpriteFrames != null)
		{
			texture = animated.SpriteFrames.GetFrameTexture(animated.Animation, 0);
			centered = animated.Centered;
			offset = animated.Offset;
			flip = animated.FlipH;
		}
		else
		{
			return false;
		}
		if (texture == null)
			return false;

		Vector2 textureSize = texture.GetSize();
		Rect2 solid = SolidRect(texture);
		if (flip)
			solid.Position = new Vector2(textureSize.X - solid.End.X, solid.Position.Y);
		/*top left corner of the picture in the node's space*/
		Vector2 topLeft = (centered ? -textureSize / 2f : Vector2.Zero) + offset;

		size = new Vector2(solid.Size.X * WidthRatio, Mathf.Max(solid.Size.Y * HeightRatio, MinHeight));
		center = topLeft + new Vector2(solid.Position.X + solid.Size.X / 2f, solid.End.Y - size.Y / 2f - 1f);
		return true;
	}

	private static Rect2 SolidRect(Texture2D texture)
	{
		if (solidRects.TryGetValue(texture, out var cached))
			return cached;
		var image = texture.GetImage();
		var rect = new Rect2(Vector2.Zero, texture.GetSize());
		if (image != null)
		{
			if (image.IsCompressed())
				image.Decompress();
			int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
			for (int y = 0; y < image.GetHeight(); y++)
			{
				for (int x = 0; x < image.GetWidth(); x++)
				{
					if (image.GetPixel(x, y).A < 0.85f)
						continue;
					minX = Mathf.Min(minX, x);
					maxX = Mathf.Max(maxX, x);
					minY = Mathf.Min(minY, y);
					maxY = Mathf.Max(maxY, y);
				}
			}
			if (maxX >= 0)
				rect = new Rect2(minX, minY, maxX - minX + 1, maxY - minY + 1);
		}
		solidRects[texture] = rect;
		return rect;
	}

	private static void AddCollision(Node2D node, Vector2 center, Vector2 size)
	{
		var body = new StaticBody2D { Name = "Collision" };
		body.AddChild(new CollisionShape2D { Shape = new RectangleShape2D { Size = size }, Position = center });
		node.AddChild(body);
	}
}
