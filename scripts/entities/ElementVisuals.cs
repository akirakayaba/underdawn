//Name:			ElementVisuals.cs
//Description:	Colors and status effect names for each element
//				(status effect details are in elementtypematchups.txt)

using Godot;

public static class ElementVisuals
{
	/*short name written on enemies and orbs in colorblind mode*/
	public static string ShortName(ElementType element) => element switch
	{
		ElementType.FIRE => "FIR",
		ElementType.ICE => "ICE",
		ElementType.LIGHTNING => "LTN",
		ElementType.WIND => "WND",
		ElementType.EARTH => "ERT",
		ElementType.WATER => "WTR",
		ElementType.POISON => "PSN",
		_ => ""
	};

	/*small outlined label for the element names*/
	public static Label MakeTag(Vector2 position)
	{
		var tag = new Label { Visible = false, ZIndex = 20, Position = position, Size = new Vector2(30, 12), HorizontalAlignment = HorizontalAlignment.Center };
		tag.AddThemeFontSizeOverride("font_size", 8);
		tag.AddThemeConstantOverride("outline_size", 3);
		tag.AddThemeColorOverride("font_outline_color", Colors.Black);
		return tag;
	}

	public static Color GetColor(ElementType element) => element switch
	{
		ElementType.FIRE => new Color(1f, 0.5f, 0.35f),
		ElementType.EARTH => new Color(0.8f, 0.65f, 0.4f),
		ElementType.WATER => new Color(0.4f, 0.55f, 1f),
		ElementType.LIGHTNING => new Color(1f, 1f, 0.4f),
		ElementType.WIND => new Color(0.6f, 1f, 0.7f),
		ElementType.ICE => new Color(0.7f, 1f, 1f),
		ElementType.POISON => new Color(0.75f, 0.45f, 1f),
		_ => Colors.White
	};

	public static string GetStatusName(ElementType element) => element switch
	{
		ElementType.FIRE => "Burning!",
		ElementType.EARTH => "Tremor!",
		ElementType.WATER => "Drenched!",
		ElementType.LIGHTNING => "Paralyzed!",
		ElementType.WIND => "Blown Away!",
		ElementType.ICE => "Frozen!",
		ElementType.POISON => "Poisoned!",
		_ => ""
	};
}
