//Name:			TitleMenu.cs
//Description:	Functionality for title menu buttons
//				(continue only shows up when there is a saved playthrough)

using System.Linq;
using Godot;

public partial class TitleMenu : Control
{
	private const string FirstLevel = "res://grassland.tscn";

	public override void _Ready()
	{
		MusicManager.Instance?.PlayTrack(MusicManager.GrasslandSong);
		var continueButton = GetNode<Button>("VBoxContainer/ContinueButton");
		continueButton.Visible = SaveManager.Instance.HasRun;
		(continueButton.Visible ? continueButton : GetNode<Button>("VBoxContainer/StartButton")).GrabFocus();
		AddAtmosphere();
		ShowCrashNotice();
	}

	/*after a crash the player is told where the report is, to send it to us*/
	private void ShowCrashNotice()
	{
		var report = ErrorLogger.TakePreviousCrashReport();
		if (report == null)
			return;
		var notice = new Label
		{
			Name = "CrashNotice",
			Text = "The game closed unexpectedly last time. A crash report was saved to:\n" + report,
			HorizontalAlignment = HorizontalAlignment.Center,
			Modulate = new Color(1f, 0.75f, 0.6f),
			AnchorLeft = 0,
			AnchorRight = 1,
			AnchorTop = 1,
			AnchorBottom = 1,
			OffsetTop = -90,
			OffsetBottom = -40
		};
		notice.AddThemeFontSizeOverride("font_size", 14);
		AddChild(notice);
	}

	/*the background slowly drifts and embers float up (title screen look)*/
	private void AddAtmosphere()
	{
		var background = GetNodeOrNull<Control>("Background");
		if (background != null)
		{
			var pan = background.CreateTween().SetLoops();
			pan.TweenProperty(background, "position:x", background.Position.X - 70f, 14.0).SetTrans(Tween.TransitionType.Sine);
			pan.TweenProperty(background, "position:x", background.Position.X + 70f, 14.0).SetTrans(Tween.TransitionType.Sine);
		}

		var fade = new Gradient();
		fade.SetColor(0, new Color(1, 1, 1, 0));
		fade.SetColor(1, new Color(1, 1, 1, 0));
		fade.AddPoint(0.2f, Colors.White);
		var embers = new CpuParticles2D
		{
			Amount = 50,
			Lifetime = 7,
			Preprocess = 7,
			Texture = Level.SoftCircle(32),
			EmissionShape = CpuParticles2D.EmissionShapeEnum.Rectangle,
			EmissionRectExtents = new Vector2(700, 10),
			Direction = Vector2.Up,
			Spread = 25f,
			Gravity = Vector2.Zero,
			InitialVelocityMin = 25f,
			InitialVelocityMax = 70f,
			TangentialAccelMin = -8f,
			TangentialAccelMax = 8f,
			ScaleAmountMin = 0.15f,
			ScaleAmountMax = 0.4f,
			Color = new Color(1f, 0.7f, 0.4f, 0.8f),
			ColorRamp = fade
		};
		AddChild(embers);
		MoveChild(embers, 2);
		embers.Position = new Vector2(GetViewportRect().Size.X / 2, GetViewportRect().Size.Y + 20);

		var title = GetNode<Control>("VBoxContainer/UnderdawnLabel");
		title.Modulate = new Color(1, 1, 1, 0);
		title.CreateTween().TweenProperty(title, "modulate:a", 1.0, 1.2);
	}

	private void ContinueGame()
	{
		SaveManager.Instance.ContinueRun();
	}

	/*new game first asks for the difficulty (Difficulty.cs): the menu buttons
	  are swapped for one button per difficulty and a back button*/
	private void StartGame()
	{
		var menu = GetNode<VBoxContainer>("VBoxContainer");
		var mainButtons = menu.GetChildren().OfType<Button>().Where(button => button.Visible).ToList();
		mainButtons.ForEach(button => button.Hide());

		var picker = new VBoxContainer { Name = "DifficultyPicker", SizeFlagsVertical = SizeFlags.ExpandFill };
		picker.AddThemeConstantOverride("separation", 10);
		menu.AddChild(picker);
		var description = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };

		foreach (var setting in Difficulty.All)
		{
			var button = new Button { Text = setting.Name, SizeFlagsVertical = SizeFlags.ExpandFill, TextureFilter = TextureFilterEnum.Nearest };
			button.FocusEntered += () => description.Text = setting.Description;
			button.MouseEntered += () => description.Text = setting.Description;
			button.Pressed += () => BeginRun(setting.Mode);
			picker.AddChild(button);
			if (setting.Mode == Difficulty.Current)
				button.CallDeferred(Control.MethodName.GrabFocus);
		}
		picker.AddChild(description);

		var back = new Button { Text = "Back", SizeFlagsVertical = SizeFlags.ExpandFill, TextureFilter = TextureFilterEnum.Nearest };
		back.Pressed += () =>
		{
			picker.QueueFree();
			mainButtons.ForEach(button => button.Show());
			GetNode<Button>("VBoxContainer/StartButton").GrabFocus();
		};
		picker.AddChild(back);
	}

	/*a new game throws away the saved playthrough*/
	private void BeginRun(Difficulty.Mode mode)
	{
		Difficulty.Current = mode;
		SaveManager.Instance.DeleteRun();
		SaveManager.Instance.ClearCarryOver();
		RunStats.Reset();
		SceneManager.Instance.ChangeSceneWithFade(FirstLevel);
	}

	private void Options()
	{
		OptionsMenu.Open(GetNode<Button>("VBoxContainer/OptionsButton"));
	}

	private void QuitGame()
	{
		GetTree().Quit();
	}
}
