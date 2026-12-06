//Name:			Difficulty.cs
//Description:	Difficulty picked on the title screen when starting a new game.
//				changes enemy health / speed (Enemy.cs) and the damage the player
//				takes (Player.cs). kept when you die and retry, saved with the run

using Godot;

public static class Difficulty
{
	public enum Mode { Easy, Normal, Hard }

	public record Setting(Mode Mode, string Name, string Description, float EnemyHealth, float DamageTaken, float EnemySpeed);

	public static readonly Setting[] All =
	{
		new(Mode.Easy, "Easy", "Enemies have less health and hit softer", 0.7f, 0.5f, 0.9f),
		new(Mode.Normal, "Normal", "The way the game is meant to be played", 1f, 1f, 1f),
		new(Mode.Hard, "Hard", "Tougher, faster enemies that hit harder", 1.5f, 1.5f, 1.15f),
	};

	public static Mode Current = Mode.Normal;

	public static Setting Settings => All[(int)Current];

	/*for the run save (SaveManager.cs), unknown values fall back to normal*/
	public static void Load(int value) => Current = value is >= 0 and <= (int)Mode.Hard ? (Mode)value : Mode.Normal;

	public static int Scale(int value, float multiplier) => Mathf.Max(1, Mathf.RoundToInt(value * multiplier));
}
