//Name:			MaskCollision.cs
//Description:	Makes collisions from a mask image, anything not transparent
//				in the mask is blocked (used for the black pit in grassland)
//				the mask can be smaller than the map, MaskScale stretches it
//				to fit (grassland_pit_mask.png is 1/4 the size of the ground)
//				OutlineOnly: only the edges of the mask are solid (thin walls). needed
//				when the blocked area wraps around the walkable area (undead map:
//				the void goes all the way around the rooms), because a filled
//				polygon would then cover the whole map

using Godot;

public partial class MaskCollision : Node2D
{
	[Export] public Texture2D Mask;
	[Export] public float MaskScale = 4f;

	/*higher = simpler collision shapes but less exact edges*/
	[Export] public float Simplify = 1.5f;

	[Export] public bool OutlineOnly = false;

	public override void _Ready()
	{
		if (Mask == null)
			return;

		var bitmap = new Bitmap();
		bitmap.CreateFromImageAlpha(Mask.GetImage());
		var rect = new Rect2I(Vector2I.Zero, bitmap.GetSize());
		var polygons = new System.Collections.Generic.List<Vector2[]>(bitmap.OpaqueToPolygons(rect, Simplify));

		/*OpaqueToPolygons only gives the outside edge of each blocked area, so for
		  outlines the edge of the walkable area is traced too (that is where the
		  rooms are when the blocked area wraps around them)*/
		if (OutlineOnly)
		{
			var walkable = new Bitmap();
			walkable.Create(bitmap.GetSize());
			for (int y = 0; y < bitmap.GetSize().Y; y++)
			{
				for (int x = 0; x < bitmap.GetSize().X; x++)
					walkable.SetBit(x, y, !bitmap.GetBit(x, y));
			}
			polygons.AddRange(walkable.OpaqueToPolygons(rect, Simplify));
		}

		var body = new StaticBody2D();
		foreach (Vector2[] polygon in polygons)
		{
			for (int i = 0; i < polygon.Length; i++)
				polygon[i] *= MaskScale;
			body.AddChild(new CollisionPolygon2D
			{
				Polygon = polygon,
				BuildMode = OutlineOnly ? CollisionPolygon2D.BuildModeEnum.Segments : CollisionPolygon2D.BuildModeEnum.Solids
			});
		}
		AddChild(body);
	}
}
