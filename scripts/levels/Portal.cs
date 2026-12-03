//Name:			Portal.cs
//Description:	Portal the player can step into to go to another map.
//				standing next to it shows a prompt, pressing the interact key
//				(F by default) pulls the player in, fades out and loads TargetScene.
//				health and element come along to the next map (SaveManager carry over)
//				and the run is saved once the next map has loaded.
//				LockedUntilWavesCleared: when on, the portal stays sealed until every
//				wave on the map is cleared (WaveManager.cs). off by default.
//				an empty TargetScene makes it an arrival portal: it plays when the
//				level starts and then closes (the portal the player came out of)

using Godot;

public partial class Portal : AnimatedSprite2D
{
	[Export(PropertyHint.File, "*.tscn")] public string TargetScene = "";
	[Export] public string Destination = "the next area";
	[Export] public float ActivationRange = 56f;
	[Export] public bool LockedUntilWavesCleared = false;

	/*where the player stands to use it (the steps), and the middle of the ring,
	  both in the portal's own (unscaled) space*/
	[Export] public Vector2 Base = new(0, -14);
	[Export] public Vector2 RingCenter = new(0, -60);

	[Export] public Color GlowColor = new(0.55f, 0.75f, 1f);
	[Export] public float GlowEnergy = 0.5f;

	private Label prompt;
	private PointLight2D glow;
	private CpuParticles2D swirl;
	private bool used;
	private float humTimer;

	private bool IsArrival => string.IsNullOrEmpty(TargetScene);
	private Vector2 BasePosition => GlobalPosition + Base * Scale;

	public bool IsLocked => LockedUntilWavesCleared && WaveManager.Instance != null && IsInstanceValid(WaveManager.Instance) && !WaveManager.Instance.AllCleared;

	public override void _Ready()
	{
		Play();
		AddGlow();
		if (IsArrival)
		{
			CloseAfterArrival();
			return;
		}

		prompt = new Label
		{
			Visible = false,
			ZIndex = 30,
			HorizontalAlignment = HorizontalAlignment.Center,
			Size = new Vector2(220, 40),
			/*the label is a child of the scaled portal, so undo the scale*/
			Scale = Vector2.One / Scale,
		};
		prompt.Position = Base + new Vector2(-110, 58) / Scale;
		prompt.AddThemeFontSizeOverride("font_size", 11);
		prompt.AddThemeConstantOverride("line_spacing", -4);
		prompt.AddThemeConstantOverride("outline_size", 5);
		prompt.AddThemeColorOverride("font_outline_color", Colors.Black);
		AddChild(prompt);
	}

	public override void _PhysicsProcess(double delta)
	{
		if (IsArrival || used)
			return;
		var player = GetTree().GetFirstNodeInGroup(Player.GroupName) as Player;
		bool near = player != null && !player.IsDead && player.GlobalPosition.DistanceTo(BasePosition) <= ActivationRange;
		prompt.Visible = near;

		/*sealed portals look dim*/
		bool locked = IsLocked;
		SelfModulate = locked ? new Color(0.45f, 0.45f, 0.55f) : Colors.White;
		glow.Energy = locked ? GlowEnergy * 0.3f : GlowEnergy * (1f + 0.15f * Mathf.Sin((float)Time.GetTicksMsec() / 300f));
		swirl.Emitting = !locked;

		if (near && !locked)
		{
			humTimer -= (float)delta;
			if (humTimer <= 0)
			{
				humTimer = 1.4f;
				SfxManager.Play("portal_hum", 0f);
			}
		}

		if (!near)
			return;
		if (locked)
		{
			int left = WaveManager.Instance.TotalWaves - WaveManager.Instance.WavesClearedHere;
			prompt.Text = $"The portal is sealed\nClear the waves first ({left} left)";
			prompt.Modulate = new Color(1f, 0.6f, 0.5f);
			return;
		}
		prompt.Text = $"[{SaveManager.KeyName("interact")}] Enter portal\nto {Destination}";
		prompt.Modulate = Colors.White;
		if (Input.IsActionJustPressed("interact"))
			Enter(player);
	}

	/*pulls the player into the portal, then changes map*/
	public void Enter(Player player)
	{
		if (used || IsArrival)
			return;
		used = true;
		prompt.Visible = false;
		player.InputLocked = true;
		SfxManager.Play("portal", 0f);

		SaveManager.Instance?.SetCarryOver(player.Health, player.CurrentElement);
		if (SaveManager.Instance != null)
			SaveManager.Instance.AutoSaveOnArrival = true;

		var sprite = player.GetNode<Node2D>("player_animation");
		var tween = player.CreateTween().SetParallel();
		tween.TweenProperty(player, "global_position", GlobalPosition + RingCenter * Scale + new Vector2(0, 16), 0.6).SetTrans(Tween.TransitionType.Sine);
		tween.TweenProperty(sprite, "scale", new Vector2(0.2f, 1.6f), 0.6).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.In);
		tween.TweenProperty(sprite, "modulate", new Color(0.6f, 0.8f, 1.5f, 0f), 0.6);
		tween.TweenProperty(glow, "energy", GlowEnergy * 3f, 0.6);
		tween.Chain().TweenCallback(Callable.From(() => SceneManager.Instance.ChangeSceneWithFade(TargetScene)));
	}

	private void AddGlow()
	{
		glow = new PointLight2D
		{
			Texture = Level.SoftCircle(256),
			TextureScale = 0.9f / Mathf.Max(Scale.X, 0.01f),
			Color = GlowColor,
			Energy = GlowEnergy,
			Position = RingCenter
		};
		AddChild(glow);

		var fade = new Gradient();
		fade.SetColor(0, new Color(1, 1, 1, 0.9f));
		fade.SetColor(1, new Color(1, 1, 1, 0));
		swirl = new CpuParticles2D
		{
			Amount = 28,
			Lifetime = 1.4,
			Texture = Level.SoftCircle(16),
			EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere,
			EmissionSphereRadius = 24f * Scale.X,
			Gravity = new Vector2(0, -30),
			OrbitVelocityMin = 0.25f,
			OrbitVelocityMax = 0.5f,
			RadialAccelMin = -30f,
			RadialAccelMax = -10f,
			ScaleAmountMin = 0.15f,
			ScaleAmountMax = 0.35f,
			Color = GlowColor.Lightened(0.3f),
			ColorRamp = fade,
			Position = RingCenter,
			Scale = Vector2.One / Scale,
			ZIndex = 1
		};
		AddChild(swirl);
	}

	/*arrival portals shrink away once the player is out*/
	private void CloseAfterArrival()
	{
		SfxManager.Play("portal", 0.05f);
		var tween = CreateTween();
		tween.TweenInterval(2.2);
		tween.Chain().TweenProperty(this, "scale", new Vector2(Scale.X * 0.1f, Scale.Y * 1.1f), 0.5).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.In);
		tween.Parallel().TweenProperty(this, "modulate:a", 0.0, 0.5);
		tween.Parallel().TweenProperty(glow, "energy", 0f, 0.5);
		tween.Chain().TweenCallback(Callable.From(QueueFree));
	}
}
