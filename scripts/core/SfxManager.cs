//Name:			SfxManager.cs
//Description:	Autoload that plays the sound effects on the SFX bus
//				(volume is set in the options menu, see SaveManager.cs)
//				SfxManager.Play("hit") plays assets/audio/sfx/hit.wav with a
//				small random pitch change so repeated sounds dont get tiring.
//				every Button in the game plays "ui_click" when pressed.
//				the sounds are made by tools/make_sfx.py (placeholders, replace
//				the .wav files with real ones and keep the same names)

using System.Collections.Generic;
using Godot;

public partial class SfxManager : Node
{
	public static SfxManager Instance { get; private set; }

	private const string Folder = "res://assets/audio/sfx/";
	private const int Voices = 12;

	/*the same sound can't play more than this many times at once (hit spam)*/
	private const int MaxSameSound = 3;

	private static readonly Dictionary<string, float> Volumes = new()
	{
		{ "hit", -4f }, { "hit_strong", -2f }, { "swing", -9f }, { "dash", -8f }, { "jump", -10f },
		{ "enemy_death", -6f }, { "ui_click", -8f }, { "hazard_warn", -10f }, { "skill", -6f },
		{ "heal", -5f }, { "absorb", -4f }
	};

	private readonly List<AudioStreamPlayer> players = new();
	private readonly Dictionary<string, AudioStream> sounds = new();
	private int next;

	public override void _Ready()
	{
		Instance = this;
		ProcessMode = ProcessModeEnum.Always;
		for (int i = 0; i < Voices; i++)
		{
			var player = new AudioStreamPlayer { Bus = "SFX" };
			AddChild(player);
			players.Add(player);
		}
		GetTree().NodeAdded += OnNodeAdded;
	}

	public static void Play(string name, float pitchVariation = 0.08f)
	{
		if (Instance == null || !IsInstanceValid(Instance))
			return;
		Instance.PlaySound(name, pitchVariation);
	}

	private void PlaySound(string name, float pitchVariation)
	{
		var stream = Load(name);
		if (stream == null)
			return;

		int playing = 0;
		foreach (var p in players)
		{
			if (p.Playing && p.Stream == stream)
				playing++;
		}
		if (playing >= MaxSameSound)
			return;

		/*use a free voice, or the oldest one if they're all busy*/
		AudioStreamPlayer player = null;
		for (int i = 0; i < players.Count && player == null; i++)
		{
			var candidate = players[(next + i) % players.Count];
			if (!candidate.Playing)
				player = candidate;
		}
		player ??= players[next];
		next = (next + 1) % players.Count;

		player.Stream = stream;
		player.VolumeDb = Volumes.TryGetValue(name, out float volume) ? volume : -3f;
		player.PitchScale = 1f + (float)GD.RandRange(-pitchVariation, pitchVariation);
		player.Play();
	}

	private AudioStream Load(string name)
	{
		if (sounds.TryGetValue(name, out var cached))
			return cached;
		string path = Folder + name + ".wav";
		var stream = ResourceLoader.Exists(path) ? GD.Load<AudioStream>(path) : null;
		sounds[name] = stream;
		return stream;
	}

	private void OnNodeAdded(Node node)
	{
		if (node is BaseButton button)
			button.Pressed += () => Play("ui_click", 0.03f);
	}
}
