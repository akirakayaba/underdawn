//Name:			ElementReactions.cs
//Description:	When something that already has a status effect gets hit by an
//				element that reacts with it, both statuses are used up and a
//				reaction happens instead (StatusEffectHandler.Apply calls this).
//				reactions on an enemy also reach the enemies close to it.
//				works the same on the player, so mixing enemy elements is dangerous

using System.Linq;
using Godot;

public static class ElementReactions
{
	public record Reaction(ElementType First, ElementType Second, string Name, string Description, Color Color);

	public static readonly Reaction[] All =
	{
		new(ElementType.WATER, ElementType.LIGHTNING, "Electrocute", "Big shock that jumps to nearby enemies", new Color(0.6f, 0.85f, 1f)),
		new(ElementType.FIRE, ElementType.ICE, "Steam Blast", "Explosion that hurts everything close", new Color(0.95f, 0.95f, 0.95f)),
		new(ElementType.FIRE, ElementType.WIND, "Wildfire", "Burning spreads to nearby enemies", new Color(1f, 0.6f, 0.2f)),
		new(ElementType.POISON, ElementType.WIND, "Toxic Spread", "Poison spreads to nearby enemies", new Color(0.7f, 0.45f, 1f)),
		new(ElementType.EARTH, ElementType.WATER, "Quagmire", "Stuck in mud, can't move for 2s", new Color(0.55f, 0.4f, 0.25f)),
		new(ElementType.FIRE, ElementType.POISON, "Toxic Blaze", "The poison catches fire for big damage", new Color(0.9f, 0.4f, 0.6f)),
	};

	private const float SpreadRange = 70f;

	public static Reaction Find(ElementType a, ElementType b) =>
		All.FirstOrDefault(reaction => (reaction.First == a && reaction.Second == b) || (reaction.First == b && reaction.Second == a));

	/*returns true if the incoming element reacted with a status already on the target*/
	public static bool TryReact(StatusEffectHandler status, ElementType incoming)
	{
		foreach (var existing in status.Active.ToList())
		{
			var reaction = Find(existing, incoming);
			if (reaction == null)
				continue;
			status.Remove(existing);
			Trigger(reaction, status);
			return true;
		}
		return false;
	}

	private static void Trigger(Reaction reaction, StatusEffectHandler status)
	{
		var target = status.Target;
		var body = (Node2D)target;
		var position = target.GlobalPosition;
		FloatingText.Show(body, reaction.Name + "!", reaction.Color, 26f);
		Skills.Burst(body.GetParent(), position, reaction.Color, 26, 150f, 0.45f);
		HitEffects.Shake(body.GetViewport().GetCamera2D(), 3f, 0.15f);

		switch (reaction.Name)
		{
			case "Electrocute":
				target.TakeDamage(Damage(target, 20), true);
				foreach (var other in Neighbours(target, SpreadRange))
				{
					other.TakeDamage(Damage(other, 10), true);
					other.ApplyStatus(ElementType.LIGHTNING);
				}
				break;
			case "Steam Blast":
				target.TakeDamage(Damage(target, 15), true);
				foreach (var other in Neighbours(target, 50f))
					other.TakeDamage(Damage(other, 15), true);
				break;
			case "Wildfire":
				target.TakeDamage(Damage(target, 6), true);
				status.Apply(ElementType.FIRE);
				foreach (var other in Neighbours(target, SpreadRange))
					other.ApplyStatus(ElementType.FIRE);
				break;
			case "Toxic Spread":
				target.TakeDamage(Damage(target, 4), true);
				status.Apply(ElementType.POISON);
				foreach (var other in Neighbours(target, SpreadRange))
					other.ApplyStatus(ElementType.POISON);
				break;
			case "Quagmire":
				target.TakeDamage(Damage(target, 5), true);
				status.Stun(2f);
				break;
			case "Toxic Blaze":
				target.TakeDamage(Damage(target, 25), true);
				break;
		}
	}

	/*Catalyst perk makes reactions on enemies stronger (Perks.cs)*/
	private static int Damage(ICombatant who, int damage) => who is Enemy ? Mathf.RoundToInt(damage * Perks.Reaction) : damage;

	/*enemies close to an enemy target (a reaction on the player only hits the player)*/
	private static System.Collections.Generic.IEnumerable<Enemy> Neighbours(ICombatant target, float range)
	{
		if (target is not Enemy enemy)
			return Enumerable.Empty<Enemy>();
		return Skills.EnemiesNear(enemy, enemy.GlobalPosition, range).Where(other => other != enemy && !other.IsDead);
	}
}
