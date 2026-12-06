//Name:			RunStats.cs
//Description:	Numbers for the current playthrough, shown on the win and
//				game over screens (time played, enemies defeated, waves cleared)
//				reset when a new run starts (Reset), saved with the run (SaveManager.cs)

using Godot;

public static class RunStats
{
	public static float Time;
	public static int EnemiesDefeated;
	public static int WavesCleared;

	/*picks the weather and layout of each map in this run (LevelVariation.cs)*/
	public static ulong Seed;

	public static void NewSeed() => Seed = ((ulong)GD.Randi() << 32) | GD.Randi();

	public static void Reset()
	{
		Time = 0f;
		EnemiesDefeated = 0;
		WavesCleared = 0;
		Perks.Reset();
		NewSeed();
	}

	public static string TimeText
	{
		get
		{
			int seconds = (int)Time;
			return $"{seconds / 60}:{seconds % 60:00}";
		}
	}
}
