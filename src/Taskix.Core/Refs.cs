using System.Text.RegularExpressions;

namespace Taskix.Core;

public static partial class Refs
{
	public static string Task(string projectKey, long number) => $"{projectKey}-{number}";

	public static string Entry(long id) => $"E{id}";

	public static (string ProjectKey, long Number) ParseTask(string text)
	{
		var match = TaskPattern().Match(text);
		if (!match.Success)
			throw new TaskixException($"'{text}' is not a task reference like TSK-12.");
		return (match.Groups[1].Value.ToUpperInvariant(), long.Parse(match.Groups[2].Value));
	}

	public static long ParseEntry(string text)
	{
		var match = EntryPattern().Match(text);
		if (!match.Success)
			throw new TaskixException($"'{text}' is not an entry reference like E12.");
		return long.Parse(match.Groups[1].Value);
	}

	public static string ProjectKey(string key)
	{
		var trimmed = key.Trim();
		if (!ProjectKeyPattern().IsMatch(trimmed))
			throw new TaskixException($"'{key}' is not a valid project key: use 2 to 10 letters or digits, starting with a letter.");
		return trimmed.ToUpperInvariant();
	}

	public static bool LooksLikePath(string text) => text.Contains('/') || text.Contains('\\') || text.Contains(':');

	public static string NormalizePath(string path) => Path.GetFullPath(path.Trim()).Replace('\\', '/').TrimEnd('/');

	public static bool IsWithin(string path, string root) =>
		path.Equals(root, StringComparison.OrdinalIgnoreCase) || path.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase);

	[GeneratedRegex(@"^\s*([A-Za-z][A-Za-z0-9]*)-(\d+)\s*$")]
	private static partial Regex TaskPattern();

	[GeneratedRegex(@"^\s*[Ee]?(\d+)\s*$")]
	private static partial Regex EntryPattern();

	[GeneratedRegex("^[A-Za-z][A-Za-z0-9]{1,9}$")]
	private static partial Regex ProjectKeyPattern();
}
