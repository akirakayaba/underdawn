//Name:			PerkChoice.cs
//Description:	"Choose an upgrade" screen after a wave is cleared: three random
//				perks (Perks.cs), the game is paused until one is picked.
//				opened by the hud when the wave manager says a wave is cleared

using Godot;

public partial class PerkChoice : CanvasLayer
{
	public static bool IsOpen { get; private set; }

	/*the automated tests turn this off so waves don't stop for a choice*/
	public static bool Enabled = true;

	private Player player;

	public static void Open(Player player)
	{
		if (!Enabled || IsOpen || player == null || player.IsDead)
			return;
		player.GetTree().Root.AddChild(new PerkChoice { player = player, Layer = 9, ProcessMode = ProcessModeEnum.Always });
	}

	public override void _Ready()
	{
		IsOpen = true;
		GetTree().Paused = true;

		AddChild(new ColorRect { Color = new Color(0, 0, 0, 0.6f), AnchorRight = 1, AnchorBottom = 1 });
		var center = new CenterContainer { AnchorRight = 1, AnchorBottom = 1 };
		AddChild(center);
		var box = new VBoxContainer();
		box.AddThemeConstantOverride("separation", 14);
		center.AddChild(box);

		var title = new Label { Text = "Wave cleared! Choose an upgrade", HorizontalAlignment = HorizontalAlignment.Center };
		title.AddThemeFontSizeOverride("font_size", 26);
		box.AddChild(title);

		var cards = new HBoxContainer();
		cards.AddThemeConstantOverride("separation", 14);
		box.AddChild(cards);
		Button first = null;
		foreach (var perk in Perks.RandomChoices(3))
		{
			int owned = Perks.Count(perk.Id);
			var card = new Button
			{
				Text = perk.Name + (owned > 0 ? $"  (x{owned + 1})" : "") + "\n\n" + perk.Description,
				CustomMinimumSize = new Vector2(190, 110),
				AutowrapMode = TextServer.AutowrapMode.WordSmart
			};
			card.Pressed += () => Pick(perk);
			cards.AddChild(card);
			first ??= card;
		}
		first?.GrabFocus();
	}

	public override void _ExitTree()
	{
		IsOpen = false;
	}

	private void Pick(Perks.Perk perk)
	{
		Perks.Take(perk.Id);
		if (perk.Id == "vital" && IsInstanceValid(player))
			player.AddMaxHealth(20);
		if (IsInstanceValid(player))
			FloatingText.Show(player, perk.Name + "!", new Color(1f, 0.85f, 0.4f), 28f);
		GetTree().Paused = false;
		QueueFree();
	}
}
