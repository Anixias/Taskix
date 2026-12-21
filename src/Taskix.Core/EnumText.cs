using System.Text;

namespace Taskix.Core;

public static class EnumText
{
	public static string Name<T>(T value) where T : struct, Enum => Snake(value.ToString());

	public static string Names<T>() where T : struct, Enum => string.Join(", ", Enum.GetValues<T>().Select(Name));

	public static T Parse<T>(string text) where T : struct, Enum
	{
		var wanted = Simplify(text);
		foreach (var value in Enum.GetValues<T>())
		{
			if (Simplify(value.ToString()) == wanted)
				return value;
		}

		throw new TaskixException($"Unknown {Snake(typeof(T).Name).Replace('_', ' ')} '{text}'. Use one of: {Names<T>()}.");
	}

	private static string Simplify(string text) => new([.. text.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant)]);

	private static string Snake(string pascal)
	{
		var builder = new StringBuilder(pascal.Length + 4);
		foreach (var c in pascal)
		{
			if (char.IsUpper(c) && builder.Length > 0)
				builder.Append('_');
			builder.Append(char.ToLowerInvariant(c));
		}

		return builder.ToString();
	}
}
