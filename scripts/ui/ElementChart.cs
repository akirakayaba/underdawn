//Name:			ElementChart.cs
//Description:	Element chart opened from the pause menu: for every element its
//				status effect, what it is strong and weak against (read from
//				Combat.cs, so it stays right if the matchups change) and the
//				element reactions (ElementReactions.cs). Esc or Back closes it

using System.Linq;
using Godot;

public partial class ElementChart : CanvasLayer
{
	public static bool IsOpen { get; private set; }

	private static readonly ElementType[] Elements =
	{
		ElementType.FIRE, ElementType.ICE, ElementType.LIGHTNING, ElementType.WIND,
		ElementType.EARTH, ElementType.WATER, ElementType.POISON
	};

	private Control returnFocus;

	public static void Open(Control returnFocusTo)
	{
		var chart = new ElementChart { returnFocus = returnFocusTo, Layer = 10, ProcessMode = ProcessModeEnum.Always };
		returnFocusTo.GetTree().Root.AddChild(chart);
	}

	public static string StatusDescription(ElementType element) => element switch
	{
		ElementType.FIRE => "burning: damage over time, short",
		ElementType.ICE => "frozen: can't move",
		ElementType.LIGHTNING => "paralyzed: can't attack",
		ElementType.WIND => "blown away: knocked back farther",
		ElementType.EARTH => "tremor: attacks are slower",
		ElementType.WATER => "drenched: movement is slippery",
		ElementType.POISON => "poisoned: damage over time, long",
		_ => ""
	};

	public override void _Ready()
	{
		IsOpen = true;
		AddChild(new ColorRect { Color = new Color(0, 0, 0, 0.7f), AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Stop });
		var center = new CenterContainer { AnchorRight = 1, AnchorBottom = 1 };
		AddChild(center);
		var panel = new PanelContainer();
		var style = new StyleBoxFlat { BgColor = new Color(0.08f, 0.08f, 0.1f, 0.95f), BorderColor = new Color(0.75f, 0.68f, 0.5f), ContentMarginLeft = 18, ContentMarginRight = 18, ContentMarginTop = 12, ContentMarginBottom = 12 };
		style.SetBorderWidthAll(2);
		style.SetCornerRadiusAll(6);
		panel.AddThemeStyleboxOverride("panel", style);
		center.AddChild(panel);

		var box = new VBoxContainer();
		box.AddThemeConstantOverride("separation", 6);
		panel.AddChild(box);
		box.AddChild(Text("Element Chart", 24, Colors.White, HorizontalAlignment.Center));
		box.AddChild(Text("Hitting an element it is strong against does x1.5 damage (orange numbers)", 11, new Color(1, 1, 1, 0.7f), HorizontalAlignment.Center));

		var grid = new GridContainer { Columns = 4 };
		grid.AddThemeConstantOverride("h_separation", 16);
		grid.AddThemeConstantOverride("v_separation", 3);
		box.AddChild(grid);
		foreach (var header in new[] { "Element", "Status effect", "Strong against", "Weak against" })
			grid.AddChild(Text(header, 12, new Color(0.75f, 0.68f, 0.5f)));
		foreach (var element in Elements)
		{
			grid.AddChild(Text("■ " + ElementName(element), 13, ElementVisuals.GetColor(element)));
			grid.AddChild(Text(StatusDescription(element), 12, Colors.White));
			grid.AddChild(Text(List(Elements.Where(other => Combat.IsStrongAgainst(element, other))), 12, new Color(0.6f, 1f, 0.6f)));
			grid.AddChild(Text(List(Elements.Where(other => Combat.IsStrongAgainst(other, element))), 12, new Color(1f, 0.6f, 0.6f)));
		}

		box.AddChild(Text("Reactions (hit something that has one status with the other element)", 13, new Color(0.75f, 0.68f, 0.5f)));
		var reactions = new GridContainer { Columns = 3 };
		reactions.AddThemeConstantOverride("h_separation", 16);
		box.AddChild(reactions);
		foreach (var reaction in ElementReactions.All)
		{
			reactions.AddChild(Text($"{ElementName(reaction.First)} + {ElementName(reaction.Second)}", 12, Colors.White));
			reactions.AddChild(Text(reaction.Name, 12, reaction.Color));
			reactions.AddChild(Text(reaction.Description, 12, new Color(1, 1, 1, 0.8f)));
		}

		var back = new Button { Text = "Back", SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
		back.Pressed += Close;
		box.AddChild(back);
		back.GrabFocus();
	}

	public override void _ExitTree()
	{
		IsOpen = false;
	}

	/*Esc closes the chart, not the pause menu (this is added after the pause manager)*/
	public override void _Input(InputEvent @event)
	{
		if (!@event.IsActionPressed("ui_cancel"))
			return;
		Close();
		GetViewport().SetInputAsHandled();
	}

	private void Close()
	{
		QueueFree();
		if (IsInstanceValid(returnFocus))
			returnFocus.GrabFocus();
	}

	private static string ElementName(ElementType element) => element.ToString().Capitalize();

	private static string List(System.Collections.Generic.IEnumerable<ElementType> elements)
	{
		var names = elements.Select(ElementName).ToList();
		return names.Count == 0 ? "-" : string.Join(", ", names);
	}

	private static Label Text(string text, int size, Color color, HorizontalAlignment align = HorizontalAlignment.Left)
	{
		var label = new Label { Text = text, HorizontalAlignment = align, Modulate = color };
		label.AddThemeFontSizeOverride("font_size", size);
		return label;
	}
}
