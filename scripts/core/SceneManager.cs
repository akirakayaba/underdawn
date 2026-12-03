//Name:			SceneManager.cs
//Description:	Gives the ability to change scenes in the game
//				ChangeScene			switches right away
//				ChangeSceneWithFade	fades to black, switches, then the new level
//									fades back in (portals, restart, new game)

using Godot;

public partial class SceneManager : Node
{
	//singleton static reference for global use
	public static SceneManager Instance { get; private set; }

	private const double FadeTime = 0.45;

	private CanvasLayer fadeLayer;
	private ColorRect fadeRect;
	private bool changing;

	public bool IsChanging => changing;

	public override void _Ready()
	{
		Instance = this;
		ProcessMode = ProcessModeEnum.Always;

		/*black rectangle on top of everything (even the pause menu)*/
		fadeLayer = new CanvasLayer { Layer = 128 };
		AddChild(fadeLayer);
		fadeRect = new ColorRect
		{
			Color = Colors.Black,
			Modulate = new Color(1, 1, 1, 0),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		fadeRect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		fadeLayer.AddChild(fadeRect);
	}

	public void ChangeScene(string scenePath)
	{
		GetTree().ChangeSceneToFile(scenePath);
	}

	public async void ChangeSceneWithFade(string scenePath)
	{
		if (changing)
			return;
		changing = true;
		var tween = CreateFadeTween();
		tween.TweenProperty(fadeRect, "modulate:a", 1.0, FadeTime);
		await ToSignal(tween, Tween.SignalName.Finished);

		GetTree().Paused = false;
		Engine.TimeScale = 1;
		GetTree().ChangeSceneToFile(scenePath);
		/*wait for the new scene before fading back in*/
		await ToSignal(GetTree(), SceneTree.SignalName.SceneChanged);
		changing = false;
		FadeIn();
	}

	/*the levels call this when they start so every level fades in*/
	public void FadeIn(double time = FadeTime)
	{
		if (changing)
			return;
		var tween = CreateFadeTween();
		tween.TweenProperty(fadeRect, "modulate:a", 0.0, time);
	}

	/*starts black right away (used when a level is opened directly)*/
	public void SetBlack()
	{
		fadeRect.Modulate = Colors.White;
	}

	private Tween CreateFadeTween()
	{
		var tween = CreateTween();
		tween.SetIgnoreTimeScale();
		tween.SetPauseMode(Tween.TweenPauseMode.Process);
		return tween;
	}
}
