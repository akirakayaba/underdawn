//Name:			SaveManager.cs
//Description:	Autoload that saves to user://save.cfg
//				settings	music / sfx volume, fullscreen
//				controls	the key for every action the player remapped
//				run			the current playthrough (level, position, health, element, wave)
//				progress	whether the tutorial is done

using System.Collections.Generic;
using Godot;

public partial class SaveManager : Node
{
	public static SaveManager Instance { get; private set; }

	public const string DefaultSavePath = "user://save.cfg";
	public string SavePath { get; private set; } = DefaultSavePath;

	/*actions the player can remap in the options menu (shown name, action)*/
	public static readonly (string Label, string Action)[] RemappableActions =
	{
		("Move Up", "ui_up"), ("Move Down", "ui_down"), ("Move Left", "ui_left"), ("Move Right", "ui_right"),
		("Attack 1", "attack1"), ("Attack 2", "attack2"), ("Skill", "skill"), ("Burst", "burst"),
		("Absorb Element", "interact"), ("Jump", "jump"), ("Dash", "dash"), ("Map", "minimap")
	};

	private readonly ConfigFile config = new();
	private readonly Dictionary<string, Godot.Collections.Array<InputEvent>> defaultControls = new();
	private bool pendingRun;

	/*health / element carried through a portal to the next map (not written to disk)*/
	private bool hasCarryOver;
	private int carryHealth;
	private ElementType carryElement;

	/*set by a portal so the next level saves the run once it has loaded (Level.cs)*/
	public bool AutoSaveOnArrival { get; set; }

	/*wave to start at after continuing (WaveManager.cs), -1 = start from wave 1*/
	private int pendingWave = -1;

	public override void _Ready()
	{
		Instance = this;
		ProcessMode = ProcessModeEnum.Always;
		foreach (var (_, action) in RemappableActions)
		{
			if (InputMap.HasAction(action))
				defaultControls[action] = InputMap.ActionGetEvents(action);
		}

		LoadFile();
	}

	/*the tests use their own save file so they never touch the player's save*/
	public void UseSaveFile(string path)
	{
		SavePath = path;
		config.Clear();
		pendingRun = false;
		LoadFile();
	}

	private void LoadFile()
	{
		/*a missing save file is fine (first time playing)*/
		var error = config.Load(SavePath);
		if (error != Error.Ok && error != Error.FileNotFound)
			GD.PushError($"could not load {SavePath}: {error}");
		ApplySettings();
		ApplyControls();
	}

	private void Save()
	{
		var error = config.Save(SavePath);
		if (error != Error.Ok)
			GD.PushError($"could not save {SavePath}: {error}");
	}

	// ---- settings ----

	public float MusicVolume
	{
		get => (float)config.GetValue("settings", "music_volume", 0.8f);
		set => SetSetting("music_volume", Mathf.Clamp(value, 0f, 1f));
	}

	public float SfxVolume
	{
		get => (float)config.GetValue("settings", "sfx_volume", 0.8f);
		set => SetSetting("sfx_volume", Mathf.Clamp(value, 0f, 1f));
	}

	public bool Fullscreen
	{
		get => (bool)config.GetValue("settings", "fullscreen", false);
		set => SetSetting("fullscreen", value);
	}

	/*accessibility: camera shake and the short freeze on big hits can be turned off,
	  colorblind mode writes the element's name on enemies and orbs*/
	public bool ScreenShake
	{
		get => (bool)config.GetValue("settings", "screen_shake", true);
		set => SetSetting("screen_shake", value);
	}

	public bool Hitstop
	{
		get => (bool)config.GetValue("settings", "hitstop", true);
		set => SetSetting("hitstop", value);
	}

	public bool ColorblindMode
	{
		get => (bool)config.GetValue("settings", "colorblind", false);
		set => SetSetting("colorblind", value);
	}

	public static bool ShowElementNames => Instance != null && Instance.ColorblindMode;

	private void SetSetting(string key, Variant value)
	{
		config.SetValue("settings", key, value);
		ApplySettings();
		Save();
	}

	private void ApplySettings()
	{
		SetBusVolume("Music", MusicVolume);
		SetBusVolume("SFX", SfxVolume);
		if (DisplayServer.GetName() != "headless")
			DisplayServer.WindowSetMode(Fullscreen ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);
	}

	private static void SetBusVolume(string bus, float volume)
	{
		int index = AudioServer.GetBusIndex(bus);
		if (index < 0)
			return;
		AudioServer.SetBusVolumeDb(index, Mathf.LinearToDb(volume));
		AudioServer.SetBusMute(index, volume <= 0.001f);
	}

	// ---- controls ----

	/*replaces every key on the action with this one key*/
	public void Rebind(string action, InputEventKey key)
	{
		SetKey(action, key.PhysicalKeycode);
		config.SetValue("controls", action, (long)key.PhysicalKeycode);
		Save();
	}

	public void ResetControls()
	{
		foreach (var (action, events) in defaultControls)
		{
			InputMap.ActionEraseEvents(action);
			foreach (var inputEvent in events)
				InputMap.ActionAddEvent(action, inputEvent);
		}
		if (config.HasSection("controls"))
			config.EraseSection("controls");
		Save();
	}

	private void ApplyControls()
	{
		foreach (var (_, action) in RemappableActions)
		{
			if (!InputMap.HasAction(action) || !config.HasSectionKey("controls", action))
				continue;
			SetKey(action, (Key)(long)config.GetValue("controls", action));
		}
	}

	/*swaps the keyboard key of an action, gamepad buttons on it stay*/
	private static void SetKey(string action, Key key)
	{
		foreach (var inputEvent in InputMap.ActionGetEvents(action))
		{
			if (inputEvent is InputEventKey)
				InputMap.ActionEraseEvent(action, inputEvent);
		}
		InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
	}

	/*name of the first key on the action, for the hud / tutorial / options menu*/
	public static string KeyName(string action)
	{
		if (!InputMap.HasAction(action))
			return "?";
		foreach (var inputEvent in InputMap.ActionGetEvents(action))
		{
			if (inputEvent is InputEventKey key)
				return key.PhysicalKeycode != Key.None ? key.AsTextPhysicalKeycode() : key.AsTextKeycode();
		}
		return "?";
	}

	// ---- run (the current playthrough) ----

	public bool HasRun => config.HasSection("run");

	public void SaveRun(Player player)
	{
		config.SetValue("run", "scene", player.GetTree().CurrentScene.SceneFilePath);
		config.SetValue("run", "x", player.GlobalPosition.X);
		config.SetValue("run", "y", player.GlobalPosition.Y);
		config.SetValue("run", "health", player.Health);
		config.SetValue("run", "element", (int)player.CurrentElement);
		/*the wave the player is on, a wave in progress starts over when continuing*/
		config.SetValue("run", "wave", WaveManager.Instance != null && IsInstanceValid(WaveManager.Instance) ? WaveManager.Instance.SaveableWave : 0);
		config.SetValue("run", "time", RunStats.Time);
		config.SetValue("run", "kills", RunStats.EnemiesDefeated);
		config.SetValue("run", "perks", Perks.SaveText());
		config.SetValue("run", "seed", RunStats.Seed.ToString());
		config.SetValue("run", "difficulty", (int)Difficulty.Current);
		Save();
	}

	public void DeleteRun()
	{
		pendingRun = false;
		pendingWave = -1;
		if (!HasRun)
			return;
		config.EraseSection("run");
		Save();
	}

	/*loads the saved level, the player picks the rest up in its _Ready*/
	public void ContinueRun()
	{
		if (!HasRun)
			return;
		pendingRun = true;
		pendingWave = (int)config.GetValue("run", "wave", 0);
		RunStats.Time = (float)config.GetValue("run", "time", 0f);
		RunStats.EnemiesDefeated = (int)config.GetValue("run", "kills", 0);
		Perks.Load((string)config.GetValue("run", "perks", ""));
		Difficulty.Load((int)config.GetValue("run", "difficulty", (int)Difficulty.Mode.Normal));
		RunStats.Seed = ulong.TryParse((string)config.GetValue("run", "seed", "0"), out var seed) ? seed : 0;
		SceneManager.Instance.ChangeScene((string)config.GetValue("run", "scene"));
	}

	public bool TryTakePendingRun(out Vector2 position, out int health, out ElementType element)
	{
		position = Vector2.Zero;
		health = 0;
		element = ElementType.NONE;
		if (!pendingRun || !HasRun)
			return false;
		pendingRun = false;
		position = new Vector2((float)config.GetValue("run", "x"), (float)config.GetValue("run", "y"));
		health = (int)config.GetValue("run", "health");
		element = (ElementType)(int)config.GetValue("run", "element");
		return true;
	}

	/*the wave saved with the continued run, only handed out once*/
	public int TakePendingWave()
	{
		int wave = pendingWave;
		pendingWave = -1;
		return wave;
	}

	public void SetCarryOver(int health, ElementType element)
	{
		hasCarryOver = true;
		carryHealth = health;
		carryElement = element;
	}

	public bool TryTakeCarryOver(out int health, out ElementType element)
	{
		health = carryHealth;
		element = carryElement;
		if (!hasCarryOver)
			return false;
		hasCarryOver = false;
		return true;
	}

	public void ClearCarryOver() => hasCarryOver = false;

	// ---- progress ----

	public bool TutorialDone
	{
		get => (bool)config.GetValue("progress", "tutorial_done", false);
		set
		{
			config.SetValue("progress", "tutorial_done", value);
			Save();
		}
	}

	/*options menu "reset save": forgets the playthrough and the tutorial, keeps settings and controls*/
	public void ResetProgress()
	{
		DeleteRun();
		if (config.HasSection("progress"))
			config.EraseSection("progress");
		Save();
	}
}
