using System.Runtime.InteropServices;

namespace Taskix.Launcher;

public static class Installer
{
	public const string Argument = "--install";
	public const string LauncherName = "taskix.exe";
	public const string LogName = "install.log";

	private static readonly string[] _legacyFolders = ["bin", "app"];

	public static string StagedVersion(string root) => Path.Combine(root, "staging", "version");

	public static int Run(string root, string launcherSource, string shortcutFolder)
	{
		using var log = new StringWriter();
		try
		{
			Install(root, launcherSource, shortcutFolder, DateTime.Now, log);
			return 0;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or COMException)
		{
			log.WriteLine(exception.Message);
			return 1;
		}
		finally
		{
			File.WriteAllText(Path.Combine(root, LogName), log.ToString());
		}
	}

	public static string Install(string root, string launcherSource, string shortcutFolder, DateTime now, TextWriter log)
	{
		var staged = StagedVersion(root);
		if (!File.Exists(Path.Combine(staged, Versions.AppExe)) || !File.Exists(Path.Combine(staged, Versions.ServerExe)))
			throw new IOException($"{staged} does not hold a complete build.");

		var name = Versions.NewName(root, now);
		var version = Path.Combine(root, Versions.Folder, name);
		Directory.CreateDirectory(Path.Combine(root, Versions.Folder));
		Directory.Move(staged, version);
		log.WriteLine($"Activated {version}");

		var launcher = Path.Combine(root, LauncherName);
		UpdateLauncher(launcherSource, launcher, name, log);

		var retired = Path.Combine(root, "retired");
		ClearRetired(root, retired);
		foreach (var old in Versions.All(root).Where(path => path != version).Concat(_legacyFolders.Select(folder => Path.Combine(root, folder))).Where(Directory.Exists))
			Remove(old, retired, log);

		if (OperatingSystem.IsWindows())
			StartMenu.Install(shortcutFolder, launcher);
		return version;
	}

	private static void UpdateLauncher(string source, string launcher, string name, TextWriter log)
	{
		if (File.Exists(launcher) && File.ReadAllBytes(launcher).AsSpan().SequenceEqual(File.ReadAllBytes(source)))
			return;
		try
		{
			File.Copy(source, launcher, true);
		}
		catch (IOException)
		{
			File.Move(launcher, $"{launcher}.{name}.old");
			File.Copy(source, launcher);
			log.WriteLine("The previous launcher is in use; it is removed on the next install.");
		}

		log.WriteLine($"Updated {launcher}");
	}

	private static void ClearRetired(string root, string retired)
	{
		foreach (var file in Directory.GetFiles(root, $"{LauncherName}.*.old"))
			TryDelete(() => File.Delete(file));
		if (Directory.Exists(retired))
		{
			foreach (var folder in Directory.GetDirectories(retired))
				TryDelete(() => Directory.Delete(folder, true));
		}
	}

	private static void Remove(string folder, string retired, TextWriter log)
	{
		var target = Path.Combine(retired, $"{Path.GetFileName(folder)}-{Guid.NewGuid():N}");
		try
		{
			Directory.CreateDirectory(retired);
			Directory.Move(folder, target);
		}
		catch (IOException)
		{
			log.WriteLine($"Kept {folder}: still in use.");
			return;
		}

		TryDelete(() => Directory.Delete(target, true));
		log.WriteLine($"Removed {folder}");
	}

	private static void TryDelete(Action delete)
	{
		try
		{
			delete();
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			Console.Error.WriteLine(exception.Message);
		}
	}
}
