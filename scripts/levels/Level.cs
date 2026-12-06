//Name:			Level.cs
//Description:	Script on the root node of every map (grassland.tscn, undead.tscn)
//				- sets the player camera limits to the size of the map (so the
//				  player can't walk off it, see Player.KeepInsideCameraLimits)
//				- plays the map's song
//				- adds the look of the map: vignette, floating particles,
//				  an optional light around the player for dark maps
//				- fades in and shows the map name
//				- counts the run time and autosaves when the player arrives
//				  through a portal

using Godot;

public partial class Level : Node2D
{
	public enum AtmosphereType { None, Meadow, Crypt }

	public static Level Current { get; private set; }

	[Export] public string LevelName = "Grassland";
	[Export] public string Subtitle = "";
	[Export] public Vector2 MapSize = new(3264, 1632);
	[Export(PropertyHint.File, "*.ogg")] public string MusicTrack = MusicManager.GrasslandSong;

	/*clearing every wave on the final level wins the game (WaveManager.cs)*/
	[Export] public bool IsFinalLevel = false;

	[Export] public AtmosphereType Atmosphere = AtmosphereType.Meadow;
	[Export] public float VignetteStrength = 0.45f;
	[Export] public Color VignetteColor = new(0.02f, 0.03f, 0.02f);

	/*soft light that follows the player, for maps with a CanvasModulate darkness*/
	[Export] public bool PlayerLight = false;
	[Export] public Color PlayerLightColor = new(1f, 0.85f, 0.65f);

	private Player player;

	/*layer drawn on top of the ground but under every character and prop
	  (hazard patches, summoning circles), see WaveManager.cs*/
	public Node2D GroundEffects { get; private set; }

	public override void _Ready()
	{
		Current = this;
		GroundEffects = new Node2D { Name = "GroundEffects" };
		var objects = GetNodeOrNull<Node>("Objects");
		AddChild(GroundEffects);
		if (objects != null)
			MoveChild(GroundEffects, objects.GetIndex());
		/*weather + a shuffled layout so every run looks different (LevelVariation.cs)*/
		LevelVariation.Apply(this);
		player = GetTree().GetFirstNodeInGroup(Player.GroupName) as Player;
		if (player != null)
			SetupPlayer();

		MusicManager.Instance?.PlayTrack(MusicTrack);
		AddVignette();
		SceneManager.Instance?.FadeIn();

		/*a short delay so the hud is ready and the fade has started*/
		GetTree().CreateTimer(0.6).Timeout += () =>
		{
			if (IsInstanceValid(this) && player != null && IsInstanceValid(player))
				player.GetNodeOrNull<Hud>("Hud")?.ShowBanner(LevelName, Subtitle);
		};

		if (SaveManager.Instance != null && SaveManager.Instance.AutoSaveOnArrival)
		{
			SaveManager.Instance.AutoSaveOnArrival = false;
			CallDeferred(MethodName.AutoSave);
		}
	}

	public override void _ExitTree()
	{
		if (Current == this)
			Current = null;
	}

	public override void _Process(double delta)
	{
		if (player != null && IsInstanceValid(player) && !player.IsDead && !GetTree().Paused)
			RunStats.Time += (float)delta;
	}

	private void AutoSave()
	{
		if (player != null && IsInstanceValid(player) && !player.IsDead)
			SaveManager.Instance.SaveRun(player);
	}

	private void SetupPlayer()
	{
		var camera = player.GetNodeOrNull<Camera2D>("PlayerCamera");
		if (camera != null)
		{
			camera.LimitLeft = 0;
			camera.LimitTop = 0;
			camera.LimitRight = (int)MapSize.X;
			camera.LimitBottom = (int)MapSize.Y;
			camera.PositionSmoothingEnabled = true;
			camera.PositionSmoothingSpeed = 6f;
			camera.ResetSmoothing();
			AddAmbientParticles(camera);
		}

		if (PlayerLight)
		{
			player.AddChild(new PointLight2D
			{
				Name = "PlayerLight",
				Texture = SoftCircle(256),
				TextureScale = 1.6f,
				Color = PlayerLightColor,
				Energy = 0.9f,
				Position = new Vector2(0, -4)
			});
		}
	}

	/*darker corners of the screen, under the hud*/
	private void AddVignette()
	{
		if (VignetteStrength <= 0)
			return;
		var layer = new CanvasLayer { Name = "Vignette", Layer = 1 };
		AddChild(layer);
		var shader = new Shader
		{
			Code = @"shader_type canvas_item;
uniform float strength = 0.45;
uniform vec4 tint : source_color = vec4(0.0, 0.0, 0.0, 1.0);
void fragment() {
	vec2 uv = UV - vec2(0.5);
	uv.x *= 1.25;
	float d = length(uv);
	float v = smoothstep(0.38, 0.95, d);
	COLOR = vec4(tint.rgb, v * strength);
}"
		};
		var material = new ShaderMaterial { Shader = shader };
		material.SetShaderParameter("strength", VignetteStrength);
		material.SetShaderParameter("tint", VignetteColor);
		var rect = new ColorRect { Material = material, MouseFilter = Control.MouseFilterEnum.Ignore };
		rect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		layer.AddChild(rect);
	}

	/*particles that drift around the screen, attached to the camera so they
	  are always on screen, but drawn in the world so they move with it*/
	private void AddAmbientParticles(Camera2D camera)
	{
		var area = new Vector2(420, 260);
		var soft = SoftCircle(32);
		switch (Atmosphere)
		{
			case AtmosphereType.Meadow:
				/*pollen / fireflies*/
				camera.AddChild(MakeParticles(soft, 45, 7.0, area, new Vector2(6, -5), new Color(1f, 0.95f, 0.6f, 0.7f), 0.12f, 0.28f, 4f));
				/*a few slow leaves*/
				camera.AddChild(MakeParticles(soft, 10, 9.0, area, new Vector2(14, 8), new Color(0.75f, 0.9f, 0.45f, 0.55f), 0.18f, 0.3f, 12f));
				break;
			case AtmosphereType.Crypt:
				/*fog*/
				var fog = MakeParticles(soft, 26, 10.0, area * 1.2f, new Vector2(10, 0), new Color(0.6f, 0.7f, 0.85f, 0.08f), 2.5f, 5f, 6f);
				fog.ZIndex = 20;
				camera.AddChild(fog);
				/*spirit motes rising*/
				camera.AddChild(MakeParticles(soft, 35, 6.0, area, new Vector2(0, -10), new Color(0.55f, 1f, 0.85f, 0.85f), 0.1f, 0.22f, 3f));
				break;
		}
	}

	public static CpuParticles2D MakeParticles(Texture2D texture, int amount, double lifetime, Vector2 area, Vector2 drift,
		Color color, float minScale, float maxScale, float wobble)
	{
		var fade = new Gradient();
		fade.SetColor(0, new Color(1, 1, 1, 0));
		fade.SetColor(1, new Color(1, 1, 1, 0));
		fade.AddPoint(0.25f, Colors.White);
		fade.AddPoint(0.75f, Colors.White);
		return new CpuParticles2D
		{
			Texture = texture,
			Amount = amount,
			Lifetime = lifetime,
			Preprocess = lifetime,
			LocalCoords = false,
			EmissionShape = CpuParticles2D.EmissionShapeEnum.Rectangle,
			EmissionRectExtents = area,
			Direction = drift.Normalized(),
			Spread = 40f,
			Gravity = Vector2.Zero,
			InitialVelocityMin = drift.Length() * 0.5f,
			InitialVelocityMax = drift.Length() * 1.5f,
			TangentialAccelMin = -wobble,
			TangentialAccelMax = wobble,
			ScaleAmountMin = minScale,
			ScaleAmountMax = maxScale,
			Color = color,
			ColorRamp = fade,
			ZIndex = 15
		};
	}

	/*white circle that fades out to the edge (light texture / soft particle)*/
	public static GradientTexture2D SoftCircle(int size)
	{
		var gradient = new Gradient();
		gradient.SetColor(0, Colors.White);
		gradient.SetColor(1, new Color(1, 1, 1, 0));
		return new GradientTexture2D
		{
			Gradient = gradient,
			Width = size,
			Height = size,
			Fill = GradientTexture2D.FillEnum.Radial,
			FillFrom = new Vector2(0.5f, 0.5f),
			FillTo = new Vector2(1f, 0.5f)
		};
	}
}
