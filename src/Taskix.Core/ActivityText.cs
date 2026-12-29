namespace Taskix.Core;

public static class ActivityText
{
	private static readonly HashSet<string> _enumFields = ["status", "priority"];
	private static readonly HashSet<string> _textFields = ["description", "design", "summary", "session"];

	public static string Describe(ActivityItem item, bool withinTask = false, bool readable = false)
	{
		var subject = withinTask ? "it" : item.TaskRef ?? "project";
		var entry = item.EntryId is { } id ? Refs.Entry(id) : "";
		var link = readable ? Readable(item.Field) : item.Field;
		return item.Kind switch
		{
			ActivityKind.ProjectCreated => $"created project {item.ProjectKey}: {item.NewValue}",
			ActivityKind.ProjectChanged => $"{item.ProjectKey} {Change(item, readable)}",
			ActivityKind.TaskCreated => withinTask ? "created the task" : $"created {subject}: {item.NewValue}",
			ActivityKind.TaskChanged => withinTask ? Change(item, readable) : $"{subject} {Change(item, readable)}",
			ActivityKind.Claimed => item.OldValue is null ? $"claimed {subject}" : $"claimed {subject} from {item.OldValue}",
			ActivityKind.Released => item.OldValue == item.Actor ? $"released {subject}" : $"released {subject} (held by {item.OldValue})",
			ActivityKind.EntryAdded => $"added {item.NewValue} {entry} on {subject}",
			ActivityKind.EntryRetracted => $"retracted {entry}: {item.NewValue}",
			ActivityKind.Linked => withinTask ? $"linked: {link} {item.NewValue}" : $"linked {subject} {link} {item.NewValue}",
			ActivityKind.Unlinked => withinTask ? $"unlinked: {link} {item.OldValue}" : $"unlinked {subject} {link} {item.OldValue}",
			_ => item.Kind.ToString()
		};
	}

	private static string Change(ActivityItem item, bool readable)
	{
		if (item.Field == "path")
			return item.OldValue is null ? $"added folder {item.NewValue}" : $"removed folder {item.OldValue}";
		if (item is { Kind: ActivityKind.ProjectChanged, Field: "region" })
			return RegionChange(item.OldValue, item.NewValue);
		if (item.Field == "region description")
			return $"changed the description of region {item.NewValue}";
		if (item.Field == "region order")
			return $"moved region {item.NewValue}";
		if (item.Field is not null && _textFields.Contains(item.Field))
			return $"changed {item.Field}";
		var humanize = readable && item.Field is not null && _enumFields.Contains(item.Field);
		var oldValue = humanize ? Readable(item.OldValue) : item.OldValue;
		var newValue = humanize ? Readable(item.NewValue) : item.NewValue;
		if (string.IsNullOrEmpty(oldValue))
			return $"set {item.Field} to {newValue}";
		if (string.IsNullOrEmpty(newValue))
			return $"cleared {item.Field} (was {oldValue})";
		return $"changed {item.Field}: {oldValue} → {newValue}";
	}

	private static string RegionChange(string? oldName, string? newName)
	{
		if (oldName is null)
			return $"added region {newName}";
		if (newName is null)
			return $"removed region {oldName}";
		return $"renamed region {oldName} → {newName}";
	}

	private static string? Readable(string? value) => value?.Replace('_', ' ');
}
