using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Taskix.Core;

namespace Taskix.App;

public sealed class AppState
{
	private static readonly JsonSerializerOptions _json = new() { WriteIndented = true };

	public WindowPlacement? Window { get; set; }

	public string? Project { get; set; }

	public List<string> CollapsedColumns { get; set; } = [];

	public List<LaneKey> CollapsedLanes { get; set; } = [];
	
	public static string DefaultPath => Path.Combine(TaskixPaths.Home, "app.json");

	public static AppState Load(string path)
	{
		try
		{
			return JsonSerializer.Deserialize<AppState>(File.ReadAllText(path), _json) ?? new AppState();
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
		{
			return new AppState();
		}
	}

	public void Save(string path)
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
			File.WriteAllText(path, JsonSerializer.Serialize(this, _json));
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			Trace.WriteLine($"Could not save {path}: {exception.Message}");
		}
	}
}

public readonly record struct LaneKey(long ProjectId, long? RegionId);

[JsonConverter(typeof(JsonStringEnumConverter<WindowMode>))]
public enum WindowMode
{
	Normal,
	Maximized,
	FullScreen
}

public readonly record struct ScreenBounds(int X, int Y, int Width, int Height)
{
	public int Right => X + Width;

	public int Bottom => Y + Height;

	public long Area => (long)Width * Height;

	public ScreenBounds Overlap(ScreenBounds other)
	{
		var x = Math.Max(X, other.X);
		var y = Math.Max(Y, other.Y);
		return new ScreenBounds(x, y, Math.Max(0, Math.Min(Right, other.Right) - x), Math.Max(0, Math.Min(Bottom, other.Bottom) - y));
	}
}

public sealed class WindowPlacement
{
	private const int MinimumVisibleWidth = 120;
	private const int MinimumVisibleHeight = 30;

	public int X { get; init; }

	public int Y { get; init; }

	public int Width { get; init; }

	public int Height { get; init; }

	public WindowMode Mode { get; init; }

	public static WindowPlacement From(ScreenBounds bounds, WindowMode mode) =>
		new() { X = bounds.X, Y = bounds.Y, Width = bounds.Width, Height = bounds.Height, Mode = mode };

	public ScreenBounds? Fit(IReadOnlyList<ScreenBounds> screens)
	{
		if (Width <= 0 || Height <= 0)
			return null;
		var bounds = new ScreenBounds(X, Y, Width, Height);
		ScreenBounds? best = null;
		var visible = 0L;
		foreach (var screen in screens)
		{
			var overlap = screen.Overlap(bounds);
			if (overlap.Width < Math.Min(MinimumVisibleWidth, Width) || overlap.Height < Math.Min(MinimumVisibleHeight, Height) || overlap.Area <= visible)
				continue;
			best = screen;
			visible = overlap.Area;
		}

		if (best is not { } target)
			return null;
		var width = Math.Min(Width, target.Width);
		var height = Math.Min(Height, target.Height);
		return new ScreenBounds(Math.Clamp(X, target.X, target.Right - width), Math.Clamp(Y, target.Y, target.Bottom - height), width, height);
	}
}
