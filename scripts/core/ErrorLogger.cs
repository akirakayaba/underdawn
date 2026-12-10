//Name:			ErrorLogger.cs
//Description:	Autoload that writes every engine/script error, warning and C#
//				crash to user://logs/error_log.txt so bugs can be reported with
//				the log (on windows: %APPDATA%/Godot/app_userdata/UnderDawn/logs)
//				the old log is kept as error_log.txt.old once it gets over 1 MB.
//				crashes also get their own crash report (crash_<time>.txt) with what
//				the game was doing and the last lines of the log. a game that was
//				killed without a C# exception (engine crash, power off) is found on
//				the next start because the session file was not removed

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class ErrorLogger : Node
{
	public static string LogPath { get; private set; }

	/*set when the last time the game ran it did not close normally (TitleMenu.cs shows it)*/
	private static string previousCrashReport;

	/*returns the report once, so the title screen only mentions it once*/
	public static string TakePreviousCrashReport()
	{
		var path = previousCrashReport;
		previousCrashReport = null;
		return path;
	}

	private const long MaxLogSize = 1024 * 1024;
	private const int KeptCrashReports = 5;
	private const int LogLinesInReport = 40;
	private static string sessionPath;
	private static readonly object fileLock = new();
	private ErrorFileLogger logger;

	/*_EnterTree instead of _Ready so it starts logging before the other autoloads*/
	public override void _EnterTree()
	{
		LogPath = ProjectSettings.GlobalizePath("user://logs/error_log.txt");
		Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
		if (File.Exists(LogPath) && new FileInfo(LogPath).Length > MaxLogSize)
			File.Move(LogPath, LogPath + ".old", true);

		/*the session file is only removed on a normal exit*/
		sessionPath = Path.Combine(Path.GetDirectoryName(LogPath), "session.lock");
		previousCrashReport = StartSession();

		Write("INFO", $"session started ({OS.GetName()}, Godot {Engine.GetVersionInfo()["string"]})");
		logger = new ErrorFileLogger();
		OS.AddLogger(logger);
		AppDomain.CurrentDomain.UnhandledException += (_, e) =>
		{
			Write("CRASH", e.ExceptionObject.ToString());
			WriteCrashReport("Unhandled exception:\n" + e.ExceptionObject);
		};
		TaskScheduler.UnobservedTaskException += (_, e) => Write("ERROR", "unobserved task exception: " + e.Exception);
	}

	public override void _ExitTree()
	{
		OS.RemoveLogger(logger);
		Write("INFO", "session ended");
		try
		{
			File.Delete(sessionPath);
		}
		catch (IOException)
		{
		}
	}

	/*if the session file of the last run is still there, that run crashed:
	  writes a crash report for it and returns its path*/
	public static string StartSession()
	{
		string report = File.Exists(sessionPath)
			? WriteCrashReport("The game did not close normally last time (engine crash, freeze or forced close).\nThat session started " + SafeRead(sessionPath), false)
			: null;
		try
		{
			File.WriteAllText(sessionPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
		}
		catch (IOException)
		{
		}
		return report;
	}

	/*crash_<time>.txt next to the log: what happened, what the game was doing and
	  the end of the log. only the newest few are kept. returns the file path*/
	/*gameState false = the crash was in an earlier run, so the current scene means nothing*/
	public static string WriteCrashReport(string reason, bool gameState = true)
	{
		if (LogPath == null)
			return null;
		string folder = Path.GetDirectoryName(LogPath);
		string path = Path.Combine(folder, $"crash_{DateTime.Now:yyyyMMdd_HHmmss_fff}.txt");
		string report = string.Join(System.Environment.NewLine,
			"UnderDawn crash report",
			$"Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
			$"System: {OS.GetName()} {OS.GetVersion()}, Godot {Engine.GetVersionInfo()["string"]}",
			gameState ? GameState() : "Scene: see the end of the log below",
			"",
			reason,
			"",
			$"---- last {LogLinesInReport} lines of error_log.txt ----",
			LastLogLines());
		lock (fileLock)
		{
			try
			{
				File.WriteAllText(path, report);
				foreach (var old in Directory.GetFiles(folder, "crash_*.txt").OrderByDescending(file => file).Skip(KeptCrashReports))
					File.Delete(old);
			}
			catch (IOException)
			{
				return null;
			}
		}
		Write("CRASH", "crash report saved: " + path);
		return path;
	}

	/*may run on another thread or while the game is broken, so every part is optional*/
	private static string GameState()
	{
		try
		{
			var tree = Engine.GetMainLoop() as SceneTree;
			string scene = tree?.CurrentScene?.SceneFilePath ?? "none";
			string wave = WaveManager.Instance != null && IsInstanceValid(WaveManager.Instance) ? WaveManager.Instance.SaveableWave.ToString() : "-";
			return $"Scene: {scene}, wave {wave}, difficulty {Difficulty.Settings.Name}, seed {RunStats.Seed}, play time {RunStats.TimeText}";
		}
		catch (Exception)
		{
			return "Scene: unknown";
		}
	}

	private static string LastLogLines()
	{
		lock (fileLock)
		{
			try
			{
				return string.Join(System.Environment.NewLine, File.ReadAllLines(LogPath).TakeLast(LogLinesInReport));
			}
			catch (IOException)
			{
				return "(log could not be read)";
			}
		}
	}

	private static string SafeRead(string path)
	{
		try
		{
			return File.ReadAllText(path);
		}
		catch (IOException)
		{
			return "unknown";
		}
	}

	/*can be called from any thread, logging must never crash the game itself*/
	public static void Write(string level, string message)
	{
		if (LogPath == null)
			return;
		lock (fileLock)
		{
			try
			{
				File.AppendAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {level}: {message}{System.Environment.NewLine}");
			}
			catch (IOException)
			{
			}
		}
	}
}

/*gets every error / warning godot prints (including C# exceptions in game code)*/
public partial class ErrorFileLogger : Logger
{
	public override void _LogError(string function, string file, int line, string code, string rationale,
		bool editorNotify, int errorType, Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
	{
		string type = errorType switch
		{
			1 => "WARNING",
			2 => "SCRIPT ERROR",
			3 => "SHADER ERROR",
			_ => "ERROR"
		};
		string message = string.IsNullOrEmpty(rationale) ? code : rationale;
		ErrorLogger.Write(type, $"{message} ({file}:{line} {function})");
	}

	public override void _LogMessage(string message, bool error)
	{
		if (error)
			ErrorLogger.Write("ERROR", message.TrimEnd());
	}
}
