using Avalonia.Data.Converters;
using Taskix.Core;

namespace Taskix.App;

public static class Glyphs
{
	public static FuncValueConverter<Status, string> StatusKind { get; } = new(status => Status(status).Kind);

	public static FuncValueConverter<Status, string> StatusTone { get; } = new(status => Status(status).Tone);

	public static FuncValueConverter<EntryKind, string> EntryKindGlyph { get; } = new(kind => Entry(kind).Kind);

	public static FuncValueConverter<EntryKind, string> EntryKindTone { get; } = new(kind => Entry(kind).Tone);

	public static FuncValueConverter<Priority, string?> PriorityKind { get; } = new(priority => Priority(priority).Kind);

	public static FuncValueConverter<Priority, string?> PriorityTone { get; } = new(priority => Priority(priority).Tone);

	public static FuncValueConverter<Priority, bool> HasPriorityIcon { get; } = new(priority => Priority(priority).Kind is not null);
	
	public static FuncValueConverter<IReadOnlyList<string>?, string> JoinedLabels { get; } = new(labels => string.Join(", ", labels ?? []));
	
	public static FuncValueConverter<string?, string> ActorKind { get; } = new(actor => actor == ViewModels.MainViewModel.Actor ? "person" : "copilot");

	public static FuncValueConverter<int, bool> Positive { get; } = new(count => count > 0);

	public static FuncValueConverter<bool, string> Disclosure { get; } = new(collapsed => collapsed ? "chevron-right" : "chevron-down");

	public static FuncValueConverter<bool, string> ExpandTip { get; } = new(collapsed => collapsed ? "Expand" : "Collapse");

	public static FuncValueConverter<bool, string> FoldKind { get; } = new(collapsed => collapsed ? "unfold" : "fold");
	
	public static FuncValueConverter<bool, string> FoldTip { get; } = new(collapsed => collapsed ? "Expand all regions" : "Collapse all regions");
	
	public static FuncValueConverter<string?, Uri?> Link { get; } = new(text => Uri.TryCreate(text, UriKind.Absolute, out var uri) ? uri : null);

	public static FuncValueConverter<Enum, string> Label { get; } = new(value => value is null ? "" : DisplayNames.Of(value));

	public static FuncValueConverter<DateTimeOffset, string> ClockTime { get; } = new(time => time.ToLocalTime().ToString("HH:mm"));

	public static FuncValueConverter<DateTimeOffset, string> LocalTime { get; } = new(time =>
	{
		var local = time.ToLocalTime();
		return local.Year == DateTimeOffset.Now.Year ? local.ToString("MMM d, HH:mm") : local.ToString("MMM d yyyy, HH:mm");
	});

	private static (string Kind, string Tone) Status(Status status) => status switch
	{
		Core.Status.Backlog => ("issue-draft", "Neutral"),
		Core.Status.Ready => ("issue-opened", "Green"),
		Core.Status.InProgress => ("play", "Blue"),
		Core.Status.Blocked => ("blocked", "Red"),
		Core.Status.Review => ("eye", "Amber"),
		Core.Status.Done => ("issue-closed", "Violet"),
		_ => ("skip", "Neutral")
	};

	private static (string Kind, string Tone) Entry(EntryKind kind) => kind switch
	{
		EntryKind.Finding => ("light-bulb", "Amber"),
		EntryKind.Decision => ("law", "Violet"),
		EntryKind.Question => ("question", "Blue"),
		_ => ("note", "Neutral")
	};

	private static (string? Kind, string? Tone) Priority(Priority priority) => priority switch
	{
		Core.Priority.Urgent => ("flame", "Red"),
		Core.Priority.High => ("arrow-up", "Amber"),
		Core.Priority.Low => ("arrow-down", "Neutral"),
		_ => (null, null)
	};
}

public static class DisplayNames
{
	public static string Of(Enum value)
	{
		var name = value.ToString();
		var builder = new System.Text.StringBuilder(name.Length + 4);
		foreach (var c in name)
		{
			if (char.IsUpper(c) && builder.Length > 0)
				builder.Append(' ').Append(char.ToLowerInvariant(c));
			else
				builder.Append(c);
		}

		return builder.ToString();
	}
}
