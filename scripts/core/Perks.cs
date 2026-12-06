//Name:			Perks.cs
//Description:	Upgrades the player picks after each wave (PerkChoice.cs). they
//				last for the whole run (through portals and saves) and stack
//				when the same one is picked again. cleared with RunStats.Reset

using System.Collections.Generic;
using System.Linq;
using Godot;

public static class Perks
{
	public record Perk(string Id, string Name, string Description);

	public static readonly Perk[] All =
	{
		new("sharp", "Sharp Blade", "+20% damage to enemies"),
		new("swift", "Swift Feet", "+12% move speed"),
		new("dash", "Quick Dash", "-25% dash cooldown"),
		new("focus", "Focus", "-25% skill cooldown"),
		new("vital", "Vitality", "+20 max health, heals 20"),
		new("tough", "Thick Skin", "-15% damage taken"),
		new("vampire", "Vampire", "Heal 3 health per enemy defeated"),
		new("absorber", "Absorber", "Absorbing an element heals 15"),
		new("blast", "Big Blast", "Element burst: +30% damage and size"),
		new("catalyst", "Catalyst", "Element reactions deal +50% damage"),
	};

	private static readonly Dictionary<string, int> taken = new();

	public static int Count(string id) => taken.GetValueOrDefault(id);
	public static void Take(string id) => taken[id] = Count(id) + 1;
	public static void Reset() => taken.Clear();

	public static List<Perk> RandomChoices(int count) => All.OrderBy(_ => GD.Randi()).Take(count).ToList();

	/*saved as "sharp,sharp,vital" in the run save (SaveManager.cs)*/
	public static string SaveText() => string.Join(",", taken.SelectMany(pair => Enumerable.Repeat(pair.Key, pair.Value)));

	public static void Load(string text)
	{
		Reset();
		foreach (var id in text.Split(',', System.StringSplitOptions.RemoveEmptyEntries))
			Take(id);
	}

	// what the perks do, used by Player.cs, Combat.cs, Enemy.cs and ElementReactions.cs
	public static float DamageDealt => 1f + 0.2f * Count("sharp");
	public static float MoveSpeed => 1f + 0.12f * Count("swift");
	public static float DashCooldown => Mathf.Pow(0.75f, Count("dash"));
	public static float SkillCooldown => Mathf.Pow(0.75f, Count("focus"));
	public static int MaxHealthBonus => 20 * Count("vital");
	public static float DamageTaken => Mathf.Pow(0.85f, Count("tough"));
	public static int KillHeal => 3 * Count("vampire");
	public static int AbsorbHeal => 15 * Count("absorber");
	public static float Burst => 1f + 0.3f * Count("blast");
	public static float Reaction => 1f + 0.5f * Count("catalyst");
}
