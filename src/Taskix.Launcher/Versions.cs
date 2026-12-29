using System.Globalization;
using System.Text.RegularExpressions;

namespace Taskix.Launcher;

public static partial class Versions
{
	public const string Folder = "versions";
	public const string AppExe = @"app\Taskix.exe";
	public const string ServerExe = @"server\taskix.exe";

	public static IReadOnlyList<string> All(string root)
	{
		var folder = Path.Combine(root, Folder);
		return Directory.Exists(folder)
			? [.. Directory.GetDirectories(folder).Where(path => Stamp().IsMatch(Path.GetFileName(path))).Order(StringComparer.Ordinal)]
			: [];
	}

	public static string? Find(string root, string executable) =>
		All(root).Reverse().Select(version => Path.Combine(version, executable)).FirstOrDefault(File.Exists);

	public static string NewName(string root, DateTime now)
	{
		var name = now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
		var candidate = name;
		for (var suffix = 2; Directory.Exists(Path.Combine(root, Folder, candidate)); suffix++)
			candidate = $"{name}-{suffix}";
		return candidate;
	}

	[GeneratedRegex(@"^\d{8}-\d{6}(-\d+)?$")]
	private static partial Regex Stamp();
}
