using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Taskix.Core;

internal sealed class Sql(SqliteConnection connection, SqliteTransaction? transaction = null)
{
	public int Execute(string text, params (string Name, object? Value)[] args)
	{
		using var command = Command(text, args);
		return command.ExecuteNonQuery();
	}

	public long Scalar(string text, params (string Name, object? Value)[] args) =>
		ScalarOrNull(text, args) ?? throw new InvalidOperationException($"No value from: {text}");

	public long? ScalarOrNull(string text, params (string Name, object? Value)[] args)
	{
		using var command = Command(text, args);
		return command.ExecuteScalar() is { } value and not DBNull ? Convert.ToInt64(value, CultureInfo.InvariantCulture) : null;
	}

	public List<T> Query<T>(string text, Func<SqliteDataReader, T> map, params (string Name, object? Value)[] args)
	{
		using var command = Command(text, args);
		using var reader = command.ExecuteReader();
		var results = new List<T>();
		while (reader.Read())
			results.Add(map(reader));
		return results;
	}

	private SqliteCommand Command(string text, (string Name, object? Value)[] args)
	{
		var command = connection.CreateCommand();
		command.CommandText = text;
		command.Transaction = transaction;
		foreach (var (name, value) in args)
			command.Parameters.AddWithValue(name, ToDb(value));
		return command;
	}

	private static object ToDb(object? value) => value switch
	{
		null => DBNull.Value,
		DateTimeOffset time => Timestamps.Format(time),
		Enum member => member.ToString(),
		_ => value
	};
}

internal static class ReaderExtensions
{
	public static string? NullableString(this SqliteDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

	public static long? NullableInt64(this SqliteDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetInt64(ordinal);

	public static DateTimeOffset Time(this SqliteDataReader reader, int ordinal) => Timestamps.Parse(reader.GetString(ordinal));

	public static DateTimeOffset? NullableTime(this SqliteDataReader reader, int ordinal) =>
		reader.IsDBNull(ordinal) ? null : Timestamps.Parse(reader.GetString(ordinal));

	public static T Enum<T>(this SqliteDataReader reader, int ordinal) where T : struct, Enum => System.Enum.Parse<T>(reader.GetString(ordinal));

	public static IReadOnlyList<string> List(this SqliteDataReader reader, int ordinal) =>
		reader.IsDBNull(ordinal) ? [] : [.. reader.GetString(ordinal).Split('\u001f').Order(StringComparer.OrdinalIgnoreCase)];
}

public static class Timestamps
{
	public static string Format(DateTimeOffset time) => time.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);

	public static DateTimeOffset Parse(string text) =>
		DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

	public static string Display(DateTimeOffset time) => time.UtcDateTime.ToString("yyyy-MM-dd HH:mm'Z'", CultureInfo.InvariantCulture);
}
