//Name:			Hud.cs
//Description:	Player hud (a child of the player scene):
//				- health bar with a damage trail and numbers, current element
//				- wave panel (wave number, objective, progress) fed by WaveManager.cs
//				- skill bar (dash + element skill + burst with their cooldowns)
//				- boss health bar, banners in the middle of the screen
//				- red screen edges when health is low
//				- game over screen (restart goes back to the first wave of the first map)
//				- win screen after the final boss (Victory)

using System.Collections.Generic;
using Godot;

public partial class Hud : CanvasLayer
{
	private static readonly Color DashColor = new(0.6f, 0.8f, 1f);
	private static readonly Color MiniBossFill = new(0.7f, 0.15f, 0.9f);
	private static readonly Color FinalBossFill = new(0.9f, 0.12f, 0.15f);
	private const float LowHealth = 0.3f;

	private Player player;
	private SkillSlot dashSlot;
	private SkillSlot elementSkillSlot;
	private SkillSlot burstSlot;
	private ProgressBar healthBar;
	private ProgressBar damageTrail;
	private Label healthValue;
	private Label elementLabel;
	private Panel elementDot;
	private Label waveLabel;
	private Label objectiveLabel;
	private ProgressBar waveProgress;
	private Control bossBar;
	private Label bossName;
	private ProgressBar bossHealth;
	private Control banner;
	private Label bannerTitle;
	private Label bannerSubtitle;
	private Control gameOver;
	private Control victory;
	private ColorRect lowHealthOverlay;
	private ShaderMaterial lowHealthMaterial;

	private Enemy boss;
	private Tween trailTween;
	private readonly Queue<(string title, string subtitle)> banners = new();
	private bool bannerShowing;

	public bool IsVictoryShown => victory.Visible;
	public string ObjectiveText => objectiveLabel.Text;

	public override void _Ready()
	{
		/*the wave manager is set up after the hud, so connect a frame later*/
		Callable.From(ConnectWaves).CallDeferred();
		healthBar = GetNode<ProgressBar>("StatusPanel/VBox/Bars/PlayerHealthBar");
		damageTrail = GetNode<ProgressBar>("StatusPanel/VBox/Bars/DamageTrail");
		healthValue = GetNode<Label>("StatusPanel/VBox/Header/HealthValue");
		elementLabel = GetNode<Label>("StatusPanel/VBox/ElementRow/ElementLabel");
		elementDot = GetNode<Panel>("StatusPanel/VBox/ElementRow/ElementDot");
		waveLabel = GetNode<Label>("WavePanel/VBox/WaveLabel");
		objectiveLabel = GetNode<Label>("WavePanel/VBox/ObjectiveLabel");
		waveProgress = GetNode<ProgressBar>("WavePanel/VBox/WaveProgress");
		bossBar = GetNode<Control>("BossBar");
		bossName = GetNode<Label>("BossBar/BossName");
		bossHealth = GetNode<ProgressBar>("BossBar/BossHealth");
		banner = GetNode<Control>("Banner");
		bannerTitle = GetNode<Label>("Banner/Title");
		bannerSubtitle = GetNode<Label>("Banner/Subtitle");
		gameOver = GetNode<Control>("GameOver");
		victory = GetNode<Control>("Victory");
		dashSlot = GetNode<SkillSlot>("SkillBar/DashSlot");
		elementSkillSlot = GetNode<SkillSlot>("SkillBar/ElementSkillSlot");
		burstSlot = GetNode<SkillSlot>("SkillBar/BurstSlot");
		player = GetParent<Player>();

		/*the element dot gets its own style so its color can change*/
		elementDot.AddThemeStyleboxOverride("panel", (StyleBox)elementDot.GetThemeStylebox("panel").Duplicate());
		/*no wave manager on this map (test area) = no wave panel*/
		GetNode<Control>("WavePanel").Visible = false;
		AddLowHealthOverlay();

		dashSlot.SetSkill("Dash", DashColor, true);
		if (Tutorial.ShouldShow(GetTree()))
			AddChild(new Tutorial(player) { Name = "Tutorial" });

		player.HealthChanged += OnHealthChanged;
		player.ElementChanged += element =>
		{
			var color = ElementVisuals.GetColor(element);
			elementLabel.Text = "Element: " + element.ToString().Capitalize();
			elementLabel.Modulate = color;
			((StyleBoxFlat)elementDot.GetThemeStylebox("panel")).BgColor = element == ElementType.NONE ? new Color(0.3f, 0.3f, 0.3f) : color;
			elementSkillSlot.SetSkill(Skills.GetName(element), color, element != ElementType.NONE);
			burstSlot.SetSkill(element != ElementType.NONE ? element.ToString().Capitalize() + " Burst" : "Burst", color, element != ElementType.NONE);
		};
		player.Died += () =>
		{
			GetNode<Label>("GameOver/Center/Menu/Stats").Text = StatsText();
			ShowScreen(gameOver);
			GetNode<Button>("GameOver/Center/Menu/RestartButton").GrabFocus();
		};

		GetNode<Button>("GameOver/Center/Menu/RestartButton").Pressed += Restart;
		GetNode<Button>("GameOver/Center/Menu/TitleButton").Pressed += () => PauseManager.Instance.MainMenu();
		GetNode<Button>("Victory/Center/Menu/PlayAgainButton").Pressed += Restart;
		GetNode<Button>("Victory/Center/Menu/TitleButton").Pressed += () => PauseManager.Instance.MainMenu();
	}

	public override void _Process(double delta)
	{
		dashSlot.SetCooldown(player.DashCooldownLeft, player.DashCooldown);
		elementSkillSlot.SetCooldown(player.SkillCooldownLeft, player.SkillCooldown);
		/*the burst has no cooldown (it uses up the element), this just keeps its key label up to date*/
		burstSlot.SetCooldown(0, 0);

		if (boss != null)
		{
			if (!IsInstanceValid(boss) || boss.IsDead)
			{
				boss = null;
				var tween = bossBar.CreateTween();
				tween.TweenProperty(bossBar, "modulate:a", 0.0, 0.6);
				tween.TweenCallback(Callable.From(() => bossBar.Visible = false));
			}
			else
			{
				bossHealth.MaxValue = boss.MaxHealth;
				bossHealth.Value = Mathf.Lerp((float)bossHealth.Value, boss.Health, 0.25f);
			}
		}

		/*low health: the red edges pulse*/
		float ratio = player.MaxHealth > 0 ? (float)player.Health / player.MaxHealth : 1f;
		float target = !player.IsDead && ratio <= LowHealth ? 0.35f + 0.2f * Mathf.Sin((float)Time.GetTicksMsec() / 180f) : 0f;
		float current = (float)lowHealthMaterial.GetShaderParameter("strength");
		lowHealthMaterial.SetShaderParameter("strength", Mathf.Lerp(current, target, 0.15f));
	}

	private void OnHealthChanged(int health, int maxHealth)
	{
		healthBar.MaxValue = maxHealth;
		damageTrail.MaxValue = maxHealth;
		healthBar.Value = health;
		healthValue.Text = $"{health} / {maxHealth}";
		trailTween?.Kill();
		if (health >= damageTrail.Value)
		{
			damageTrail.Value = health;
			return;
		}
		/*the light part of the bar catches up after a moment so you can see how much you lost*/
		trailTween = damageTrail.CreateTween();
		trailTween.TweenInterval(0.35);
		trailTween.TweenProperty(damageTrail, "value", (double)health, 0.4).SetEase(Tween.EaseType.Out);
	}

	// ---- waves ----

	/*progress < 0 hides the progress bar*/
	public void SetWaveInfo(string wave, string objective, float progress)
	{
		GetNode<Control>("WavePanel").Visible = true;
		waveLabel.Text = wave;
		objectiveLabel.Text = objective;
		waveProgress.Visible = progress >= 0;
		waveProgress.Value = Mathf.Clamp(progress, 0f, 1f);
	}

	/*big text in the middle of the screen, banners wait for the one before them*/
	public void ShowBanner(string title, string subtitle = "")
	{
		banners.Enqueue((title, subtitle));
		if (!bannerShowing)
			NextBanner();
	}

	private void NextBanner()
	{
		if (banners.Count == 0)
		{
			bannerShowing = false;
			banner.Visible = false;
			return;
		}
		bannerShowing = true;
		var (title, subtitle) = banners.Dequeue();
		bannerTitle.Text = title;
		bannerSubtitle.Text = subtitle;
		bannerSubtitle.Visible = subtitle != "";
		banner.Visible = true;
		banner.Modulate = new Color(1, 1, 1, 0);
		bannerTitle.PivotOffset = new Vector2(GetViewport().GetVisibleRect().Size.X / 2, 30);
		bannerTitle.Scale = new Vector2(1.25f, 1.25f);

		var tween = banner.CreateTween();
		tween.SetParallel();
		tween.TweenProperty(banner, "modulate:a", 1.0, 0.3);
		tween.TweenProperty(bannerTitle, "scale", Vector2.One, 0.35).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		tween.Chain().TweenInterval(2.2);
		tween.Chain().TweenProperty(banner, "modulate:a", 0.0, 0.4);
		tween.Chain().TweenCallback(Callable.From(NextBanner));
	}

	public void ShowBoss(Enemy newBoss, bool final)
	{
		boss = newBoss;
		bossName.Text = newBoss.BossName;
		var fill = (StyleBoxFlat)bossHealth.GetThemeStylebox("fill").Duplicate();
		fill.BgColor = final ? FinalBossFill : MiniBossFill;
		fill.BorderColor = fill.BgColor.Darkened(0.35f);
		bossHealth.AddThemeStyleboxOverride("fill", fill);
		bossHealth.MaxValue = newBoss.MaxHealth;
		bossHealth.Value = newBoss.MaxHealth;
		bossBar.Visible = true;
		bossBar.Modulate = new Color(1, 1, 1, 0);
		bossBar.CreateTween().TweenProperty(bossBar, "modulate:a", 1.0, 0.5);
	}

	// ---- end screens ----

	/*the run is won: the save is cleared so continue doesn't come back here*/
	public void ShowVictory()
	{
		if (player.IsDead || victory.Visible)
			return;
		player.InputLocked = true;
		SaveManager.Instance?.DeleteRun();
		GetNode<Label>("Victory/Center/Menu/Stats").Text = StatsText();
		SfxManager.Play("victory", 0f);
		ShowScreen(victory);
		GetNode<Button>("Victory/Center/Menu/PlayAgainButton").GrabFocus();
	}

	private void ShowScreen(Control screen)
	{
		banners.Clear();
		banner.Visible = false;
		bossBar.Visible = false;
		screen.Visible = true;
		screen.Modulate = new Color(1, 1, 1, 0);
		var tween = screen.CreateTween();
		tween.SetPauseMode(Tween.TweenPauseMode.Process);
		tween.TweenProperty(screen, "modulate:a", 1.0, 0.6);
		Input.MouseMode = Input.MouseModeEnum.Visible;
	}

	private static string StatsText() =>
		$"Time {RunStats.TimeText}     Enemies defeated {RunStats.EnemiesDefeated}     Waves cleared {RunStats.WavesCleared}     {Difficulty.Settings.Name}";

	/*losing (or playing again) starts the whole run over: first map, first wave*/
	/*after every wave but the last one the player picks an upgrade (PerkChoice.cs)*/
	private void ConnectWaves()
	{
		var waves = WaveManager.Instance;
		if (waves == null || !IsInstanceValid(waves) || !waves.IsInsideTree())
			return;
		waves.WaveCleared += (wave, total) =>
		{
			if (wave < total)
				PerkChoice.Open(GetParent<Player>());
		};
	}

	private void Restart()
	{
		if (PauseManager.Instance.isPaused)
			PauseManager.Instance.Pauser();
		SaveManager.Instance?.DeleteRun();
		SaveManager.Instance?.ClearCarryOver();
		RunStats.Reset();
		SceneManager.Instance.ChangeSceneWithFade(Tutorial.FirstLevel);
	}

	private void AddLowHealthOverlay()
	{
		var shader = new Shader
		{
			Code = @"shader_type canvas_item;
uniform float strength = 0.0;
void fragment() {
	vec2 uv = UV - vec2(0.5);
	uv.x *= 1.3;
	float v = smoothstep(0.3, 0.9, length(uv));
	COLOR = vec4(0.75, 0.0, 0.05, v * strength);
}"
		};
		lowHealthMaterial = new ShaderMaterial { Shader = shader };
		lowHealthMaterial.SetShaderParameter("strength", 0f);
		lowHealthOverlay = new ColorRect { Material = lowHealthMaterial, MouseFilter = Control.MouseFilterEnum.Ignore, Name = "LowHealth" };
		lowHealthOverlay.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		AddChild(lowHealthOverlay);
		MoveChild(lowHealthOverlay, 0);
	}
}
