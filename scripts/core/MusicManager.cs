//Name:			MusicManager.cs
//Description:	Autoload that loops the background music on the Music bus
//				(volume is set in the options menu, see SaveManager.cs)
//				each level picks its song (Level.cs calls PlayTrack), switching
//				songs crossfades. the songs are placeholders made by
//				tools/make_music.py (grassland) and tools/make_undead_music.py

using Godot;

public partial class MusicManager : Node
{
	public const string GrasslandSong = "res://assets/audio/music/grassland_theme.ogg";
	public const string UndeadSong = "res://assets/audio/music/undead_theme.ogg";

	private const double CrossfadeTime = 1.2;
	private const float SilentDb = -40f;

	public static MusicManager Instance { get; private set; }

	private AudioStreamPlayer player;
	private string currentTrack;

	public override void _Ready()
	{
		Instance = this;
		/*keeps playing while the game is paused*/
		ProcessMode = ProcessModeEnum.Always;
		PlayTrack(GrasslandSong, false);
	}

	public bool IsPlaying => player != null && player.Playing;
	public string CurrentTrack => currentTrack;

	public void PlayTrack(string path, bool crossfade = true)
	{
		if (path == currentTrack && IsPlaying)
			return;
		var song = ResourceLoader.Exists(path) ? GD.Load<AudioStreamOggVorbis>(path) : null;
		if (song == null)
			return;
		song.Loop = true;
		currentTrack = path;

		var old = player;
		player = new AudioStreamPlayer { Stream = song, Bus = "Music" };
		AddChild(player);
		player.Play();
		if (old == null || !crossfade)
		{
			old?.QueueFree();
			return;
		}

		player.VolumeDb = SilentDb;
		var tween = CreateTween().SetParallel();
		tween.SetIgnoreTimeScale();
		tween.TweenProperty(player, "volume_db", 0f, CrossfadeTime);
		tween.TweenProperty(old, "volume_db", SilentDb, CrossfadeTime);
		tween.Chain().TweenCallback(Callable.From(old.QueueFree));
	}
}
