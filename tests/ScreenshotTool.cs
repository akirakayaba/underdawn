//Name:			ScreenshotTool.cs
//Description:	Dev tool: opens a level, puts the player somewhere, optionally sets
//				up a situation, then saves a screenshot and quits. needs a window
//				(not --headless). example:
//				godot --path . res://tests/screenshot.tscn -- --scene=res://undead.tscn --pos=272,1078 --wait=3 --out=shot.png --setup=wave
//				setups: none, wave (start the wave now), boss (start the final boss wave),
//				hazards (drop one of each hazard), victory, portal (stand at the portal)

using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class ScreenshotTool : Node
{
	private static SceneTree tree;

	public override void _Ready()
	{
		tree = GetTree();
		Run();
	}

	private static async void Run()
	{
		var args = OS.GetCmdlineUserArgs().Select(arg => arg.TrimStart('-').Split('=', 2)).ToDictionary(pair => pair[0], pair => pair.Length > 1 ? pair[1] : "");
		string scene = args.GetValueOrDefault("scene", "res://grassland.tscn");
		string output = args.GetValueOrDefault("out", "user://screenshot.png");
		double wait = double.Parse(args.GetValueOrDefault("wait", "2"), System.Globalization.CultureInfo.InvariantCulture);
		string setup = args.GetValueOrDefault("setup", "none");

		if (args.ContainsKey("notutorial"))
			SaveManager.Instance.TutorialDone = true;
		await Wait(0.1);
		tree.ChangeSceneToFile(scene);
		await Wait(0.4);
		var player = tree.GetFirstNodeInGroup(Player.GroupName) as Player;
		if (player != null && args.TryGetValue("pos", out var pos))
		{
			var parts = pos.Split(',').Select(float.Parse).ToArray();
			player.GlobalPosition = new Vector2(parts[0], parts[1]);
			player.GetNode<Camera2D>("PlayerCamera").ResetSmoothing();
		}

		var waves = WaveManager.Instance;
		switch (setup)
		{
			case "wave":
				waves?.StartWave();
				break;
			case "boss":
				if (waves != null)
				{
					waves.Set("waveIndex", waves.Waves - 1);
					waves.StartWave();
				}
				break;
			case "hazards":
				if (waves != null)
					waves.ProcessMode = ProcessModeEnum.Disabled;
				var elements = new[] { ElementType.FIRE, ElementType.POISON, ElementType.ICE, ElementType.LIGHTNING, ElementType.EARTH };
				for (int i = 0; i < elements.Length; i++)
				{
					var hazard = new Hazard { Element = elements[i], Radius = 34, WarningTime = elements[i] is ElementType.LIGHTNING or ElementType.EARTH ? wait - 0.05 > 0 ? (float)wait - 0.05f : 0.5f : 0.3f };
					(Level.Current?.GroundEffects ?? player.GetParent()).AddChild(hazard);
					hazard.GlobalPosition = player.GlobalPosition + new Vector2(-180 + i * 90, 50);
				}
				break;
			case "victory":
				player?.GetNode<Hud>("Hud").ShowVictory();
				break;
			case "orbs":
				player?.TakeDamage(60);
				HealthOrb.Drop(player.GetParent(), player.GlobalPosition + new Vector2(60, 0));
				ElementOrb.Drop(player.GetParent(), player.GlobalPosition + new Vector2(-60, 0), ElementType.POISON);
				break;
		}

		await Wait(wait);
		var image = tree.Root.GetTexture().GetImage();
		image.SavePng(output);
		GD.Print("saved " + ProjectSettings.GlobalizePath(output));
		tree.Quit();
	}

	private static async Task Wait(double seconds) =>
		await tree.ToSignal(tree.CreateTimer(seconds, true, false, true), SceneTreeTimer.SignalName.Timeout);
}
