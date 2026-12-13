//Name:			LevelVariation.cs
//Description:	Makes every run look different on the same hand made maps
//				(Level.cs calls Apply when a map loads):
//				- weather / time of day: a tint over the map, weather particles,
//				  and a light around the player at night. shown on the map banner
//				- layout: a few areas are cleared out, a few new groves / rock piles
//				  grow in open ground, a few more obstacles go missing here and
//				  there, and the rest are flipped and slightly recoloured.
//				  nothing is put in the pit, walls, on platforms or paths, or next
//				  to the start, portals or spawn points, and anything added keeps
//				  a gap around it so it can never block a way through.
//				  landmarks (the giant skeleton king) are never moved or copied
//				the random seed is saved with the run (RunStats.Seed), so continuing
//				a save looks the same, a new run looks different

using System.Collections.Generic;
using System.Linq;
using Godot;

public static class LevelVariation
{
	/*the automated tests turn this off, they need the maps to stay the same*/
	public static bool Enabled = true;

	/*for trying out one weather (its name), null = random*/
	public static string ForceWeather;

	private const float MinObstacleHeight = 28f;
	private const float RemoveChance = 0.12f;
	private const float ClearingRadius = 170f;
	private const float GroveRadius = 120f;
	private const float ObstacleSpacing = 70f;
	private const float KeepAwayDistance = 140f;
	/*free space left around the solid base of an added obstacle, wider than the player*/
	private const float PathGap = 40f;

	/*one of a kind props that stay exactly where they were placed by hand*/
	private static readonly string[] Landmarks = { "Lich" };

	private record Weather(string Name, Color Tint, string Particles, bool Night);

	private static readonly Weather[] MeadowWeather =
	{
		new("Clear Skies", Colors.White, "", false),
		new("Dusk", new Color(1f, 0.82f, 0.68f), "", false),
		new("Night", new Color(0.32f, 0.36f, 0.55f), "", true),
		new("Rain", new Color(0.72f, 0.78f, 0.88f), "rain", false),
		new("Fog", new Color(0.86f, 0.88f, 0.9f), "fog", false),
		new("Autumn", new Color(1f, 0.93f, 0.82f), "leaves", false),
	};

	private static readonly Weather[] CryptWeather =
	{
		new("", Colors.White, "", false),
		new("Green Mist", new Color(0.85f, 1f, 0.88f), "green fog", false),
		new("Blood Moon", new Color(1f, 0.6f, 0.6f), "embers", false),
		new("Pitch Black", new Color(0.55f, 0.55f, 0.65f), "", false),
		new("Restless Spirits", Colors.White, "spirits", false),
	};

	public static void Apply(Level level)
	{
		if (!Enabled)
			return;
		if (RunStats.Seed == 0)
			RunStats.NewSeed();
		/*same run + same map = same look*/
		var random = new RandomNumberGenerator { Seed = RunStats.Seed ^ level.SceneFilePath.Hash() };
		var weather = ApplyWeather(level, random);
		ShuffleLayout(level, random, weather);
	}

	// ---- weather ----

	private static Weather ApplyWeather(Level level, RandomNumberGenerator random)
	{
		var options = level.Atmosphere == Level.AtmosphereType.Crypt ? CryptWeather : MeadowWeather;
		var weather = options[random.RandiRange(0, options.Length - 1)];
		if (ForceWeather != null)
			weather = options.FirstOrDefault(option => option.Name == ForceWeather) ?? weather;
		if (!string.IsNullOrEmpty(weather.Name))
			level.Subtitle = string.IsNullOrEmpty(level.Subtitle) ? weather.Name : $"{level.Subtitle}  -  {weather.Name}";

		/*maps that are already dark keep their darkness and get the tint on top*/
		var tint = level.GetChildren().OfType<CanvasModulate>().FirstOrDefault();
		if (tint == null)
		{
			tint = new CanvasModulate { Name = "WeatherTint", Color = Colors.White };
			level.AddChild(tint);
		}
		tint.Color *= weather.Tint;

		if (weather.Night)
		{
			level.PlayerLight = true;
			level.PlayerLightColor = new Color(1f, 0.88f, 0.7f);
		}

		var camera = (level.GetTree().GetFirstNodeInGroup(Player.GroupName) as Node)?.GetNodeOrNull<Camera2D>("PlayerCamera");
		if (camera != null && weather.Particles != "")
			camera.AddChild(WeatherParticles(weather.Particles));
		return weather;
	}

	private static CpuParticles2D WeatherParticles(string kind)
	{
		var area = new Vector2(420, 260);
		var soft = Level.SoftCircle(32);
		CpuParticles2D particles = kind switch
		{
			"rain" => Rain(),
			"fog" => Level.MakeParticles(soft, 40, 12.0, area * 1.2f, new Vector2(8, 0), new Color(0.92f, 0.94f, 0.96f, 0.22f), 4f, 8f, 4f),
			"leaves" => Level.MakeParticles(soft, 28, 9.0, area, new Vector2(12, 26), new Color(0.95f, 0.5f, 0.2f, 0.8f), 0.16f, 0.3f, 22f),
			"green fog" => Level.MakeParticles(soft, 36, 12.0, area * 1.2f, new Vector2(6, 0), new Color(0.5f, 1f, 0.6f, 0.16f), 4f, 8f, 4f),
			"embers" => Level.MakeParticles(soft, 40, 5.0, area, new Vector2(0, -18), new Color(1f, 0.35f, 0.25f, 0.85f), 0.1f, 0.2f, 6f),
			_ => Level.MakeParticles(soft, 50, 6.0, area, new Vector2(0, -12), new Color(0.6f, 0.85f, 1f, 0.9f), 0.12f, 0.25f, 8f),
		};
		particles.ZIndex = 25;
		return particles;
	}

	/*thin streaks falling a bit sideways, lined up with the way they fall*/
	private static CpuParticles2D Rain()
	{
		var image = Image.CreateEmpty(2, 12, false, Image.Format.Rgba8);
		for (int y = 0; y < 12; y++)
		{
			image.SetPixel(0, y, new Color(1, 1, 1, y / 12f));
			image.SetPixel(1, y, new Color(1, 1, 1, y / 24f));
		}
		return new CpuParticles2D
		{
			Texture = ImageTexture.CreateFromImage(image),
			Amount = 300,
			Lifetime = 0.7,
			Preprocess = 0.7,
			LocalCoords = false,
			Position = new Vector2(0, -280),
			EmissionShape = CpuParticles2D.EmissionShapeEnum.Rectangle,
			EmissionRectExtents = new Vector2(460, 20),
			Direction = new Vector2(-0.25f, 1f),
			Spread = 3f,
			Gravity = Vector2.Zero,
			InitialVelocityMin = 650f,
			InitialVelocityMax = 800f,
			ParticleFlagAlignY = true,
			Color = new Color(0.8f, 0.88f, 1f, 0.7f)
		};
	}

	// ---- layout ----

	private static void ShuffleLayout(Level level, RandomNumberGenerator random, Weather weather)
	{
		var objects = level.GetNodeOrNull<Node2D>("Objects");
		if (objects == null)
			return;
		var obstacles = AllSprites(objects).Where(sprite => sprite.Texture != null && Bounds(sprite).Size.Y >= MinObstacleHeight
			&& !Landmarks.Any(name => sprite.Name.ToString().StartsWith(name))).ToList();
		if (obstacles.Count == 0)
			return;

		var keepAway = KeepAwayPoints(level);
		var ground = Ground(level);
		var masks = level.FindChildren("*", "", true, false).OfType<MaskCollision>().Where(mask => mask.Mask != null)
			.Select(mask => (mask, image: mask.Mask.GetImage())).ToList();
		var map = new Rect2(Vector2.Zero, level.MapSize).Grow(-60f);
		bool Open(Vector2 spot, List<Vector2> bases) => map.HasPoint(spot) && IsOpen(spot, bases, keepAway, masks, ground);

		/*clear out a few areas (most of what is inside them goes)*/
		int removed = 0;
		for (int clearing = random.RandiRange(2, 3); clearing > 0; clearing--)
		{
			var center = Base(obstacles[random.RandiRange(0, obstacles.Count - 1)]);
			foreach (var sprite in obstacles.Where(sprite => Base(sprite).DistanceTo(center) < ClearingRadius && random.Randf() < 0.85f).ToList())
			{
				sprite.QueueFree();
				obstacles.Remove(sprite);
				removed++;
			}
		}
		/*and a few more here and there*/
		foreach (var sprite in obstacles.Where(_ => random.Randf() < RemoveChance).ToList())
		{
			sprite.QueueFree();
			obstacles.Remove(sprite);
			removed++;
		}
		if (obstacles.Count == 0)
			return;

		/*flip and recolour the rest, trees go orange in autumn*/
		foreach (var sprite in obstacles)
			Restyle(sprite, random, weather);

		/*the solid bases that are staying (removed sprites are skipped), including
		  animated props and landmarks, which are not in the obstacle list*/
		var solids = objects.GetChildren().OfType<Node2D>()
			.SelectMany(node => node is Sprite2D or AnimatedSprite2D ? new[] { node } : node.GetChildren().OfType<Node2D>().ToArray())
			.Where(node => !node.IsQueuedForDeletion())
			.Select(SolidArea).OfType<Rect2>().ToList();

		/*new groves / piles: copies of one kind of obstacle bunched up in open ground*/
		var bases = obstacles.Select(Base).ToList();
		int toAdd = removed + random.RandiRange(6, 12);
		for (int tries = 0; tries < 200 && toAdd > 0; tries++)
		{
			var center = new Vector2(random.RandfRange(map.Position.X, map.End.X), random.RandfRange(map.Position.Y, map.End.Y));
			if (!Open(center, bases))
				continue;
			var template = obstacles[random.RandiRange(0, obstacles.Count - 1)];
			int size = random.RandiRange(3, 7);
			for (int attempt = 0; attempt < size * 8 && size > 0 && toAdd > 0; attempt++)
			{
				var spot = center + Vector2.Right.Rotated(random.RandfRange(0, Mathf.Tau)) * random.RandfRange(0, GroveRadius);
				if (!Open(spot, bases))
					continue;
				var solid = SolidArea(template);
				if (solid is Rect2 area)
				{
					/*where the base would end up if the copy was put on this spot*/
					area.Position += spot - Base(template);
					var room = area.Grow(PathGap);
					if (solids.Any(other => room.Intersects(other)) || TouchesWall(room, masks))
						continue;
					solids.Add(area);
				}
				Place(template, spot, random, weather);
				bases.Add(spot);
				size--;
				toAdd--;
			}
		}
	}

	/*the area a prop blocks (the collision added by PropCollisions / Trees /
	  AutoCollisions), null when it can be walked over*/
	private static Rect2? SolidArea(Node2D prop)
	{
		Rect2? area = null;
		foreach (var shape in prop.GetChildren().OfType<StaticBody2D>().SelectMany(body => body.GetChildren().OfType<CollisionShape2D>()))
		{
			var rect = shape.GetGlobalTransform() * shape.Shape.GetRect();
			area = area is Rect2 other ? other.Merge(rect) : rect;
		}
		return area;
	}

	/*true when any part of the area is inside a wall / the pit*/
	private static bool TouchesWall(Rect2 area, List<(MaskCollision mask, Image image)> masks)
	{
		foreach (var (mask, image) in masks)
		{
			/*steps of one mask pixel so thin walls are not skipped*/
			float step = mask.MaskScale;
			for (float y = area.Position.Y; y < area.End.Y + step; y += step)
			{
				for (float x = area.Position.X; x < area.End.X + step; x += step)
				{
					var pixel = (mask.ToLocal(new Vector2(Mathf.Min(x, area.End.X), Mathf.Min(y, area.End.Y))) / mask.MaskScale).Floor();
					if (pixel.X < 0 || pixel.Y < 0 || pixel.X >= image.GetWidth() || pixel.Y >= image.GetHeight())
						continue;
					if (image.GetPixel((int)pixel.X, (int)pixel.Y).A > 0.5f)
						return true;
				}
			}
		}
		return false;
	}

	private static void Place(Sprite2D template, Vector2 spot, RandomNumberGenerator random, Weather weather)
	{
		var copy = (Sprite2D)template.Duplicate();
		template.GetParent().AddChild(copy);
		copy.GlobalPosition = spot - (Base(template) - template.GlobalPosition);
		Restyle(copy, random, weather);
	}

	private static void Restyle(Sprite2D sprite, RandomNumberGenerator random, Weather weather)
	{
		/*a sprite drawn off-centre would move away from its collision if it was flipped*/
		if (Mathf.IsZeroApprox(sprite.Offset.X))
			sprite.FlipH = random.Randf() < 0.5f;
		float shade = random.RandfRange(0.88f, 1.05f);
		var color = new Color(shade, shade, shade);
		if (weather.Name == "Autumn" && sprite.GetParent()?.Name == "Trees")
			color *= new Color(1.1f, random.RandfRange(0.7f, 0.95f), 0.6f);
		sprite.Modulate = new Color(color, sprite.Modulate.A);
	}

	/*a spot is open when it is on solid ground (not the pit / walls), not too close to
	  another obstacle and not close to where the player starts, portals or spawn points*/
	private static bool IsOpen(Vector2 spot, List<Vector2> bases, List<Vector2> keepAway, List<(MaskCollision mask, Image image)> masks, GroundInfo ground)
	{
		if (bases.Any(other => other.DistanceTo(spot) < ObstacleSpacing) || keepAway.Any(point => point.DistanceTo(spot) < KeepAwayDistance))
			return false;
		var footprint = new[] { spot, spot + new Vector2(-24, 0), spot + new Vector2(24, 0), spot + new Vector2(0, -16), spot + new Vector2(0, 12) };
		if (footprint.Any(point => ground.IsPathOrPlatform(point)))
			return false;
		foreach (var (mask, image) in masks)
		{
			foreach (var point in footprint)
			{
				var pixel = (mask.ToLocal(point) / mask.MaskScale).Floor();
				if (pixel.X < 0 || pixel.Y < 0 || pixel.X >= image.GetWidth() || pixel.Y >= image.GetHeight())
					continue;
				if (image.GetPixel((int)pixel.X, (int)pixel.Y).A > 0.5f)
					return false;
			}
		}
		return true;
	}

	/*the map picture (to keep paths / sand clear) and the areas of extra pictures
	  laid over it like the grassland platform (nothing goes on those)*/
	private class GroundInfo
	{
		public Sprite2D Sprite;
		public Image Image;
		public List<Rect2> Platforms = new();

		public bool IsPathOrPlatform(Vector2 point)
		{
			if (Platforms.Any(rect => rect.HasPoint(point)))
				return true;
			if (Image == null)
				return false;
			var pixel = (Sprite.ToLocal(point) + (Sprite.Centered ? Sprite.Texture.GetSize() / 2 : Vector2.Zero)).Floor();
			if (pixel.X < 0 || pixel.Y < 0 || pixel.X >= Image.GetWidth() || pixel.Y >= Image.GetHeight())
				return false;
			/*paths and sand are light and not very green, grass is green and darker*/
			var color = Image.GetPixel((int)pixel.X, (int)pixel.Y);
			return color.V > 0.55f && color.G < color.R + 0.05f;
		}
	}

	private static GroundInfo Ground(Level level)
	{
		var info = new GroundInfo();
		var layers = level.GetChildren().OfType<Sprite2D>().Where(sprite => sprite.Texture != null)
			.OrderByDescending(sprite => Bounds(sprite).Area).ToList();
		if (layers.Count == 0)
			return info;
		info.Sprite = layers[0];
		info.Image = layers[0].Texture.GetImage();
		info.Platforms = layers.Skip(1).Select(sprite => Bounds(sprite).Grow(10f)).ToList();
		return info;
	}

	private static List<Vector2> KeepAwayPoints(Level level)
	{
		var points = new List<Vector2>();
		if (level.GetTree().GetFirstNodeInGroup(Player.GroupName) is Node2D player)
			points.Add(player.GlobalPosition);
		points.AddRange(level.FindChildren("*", "", true, false).OfType<Node2D>()
			.Where(node => node is Portal or Marker2D || node.Name.ToString().Contains("Spawn"))
			.Select(node => node.GlobalPosition));
		return points;
	}

	private static Rect2 Bounds(Sprite2D sprite) => sprite.GetGlobalTransform() * sprite.GetRect();

	/*bottom middle of the sprite, where it stands on the ground*/
	private static Vector2 Base(Sprite2D sprite)
	{
		var bounds = Bounds(sprite);
		return new Vector2(bounds.GetCenter().X, bounds.End.Y);
	}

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
