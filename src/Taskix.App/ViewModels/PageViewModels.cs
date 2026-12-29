using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Taskix.Core;

namespace Taskix.App.ViewModels;

public sealed partial class HistoryViewModel : ObservableObject
{
	public const int PageSize = 100;

	private readonly TaskixService _taskix;
	private readonly List<ActivityItem> _items = [];
	private string? projectKey;

	public HistoryViewModel(TaskixService taskix)
	{
		_taskix = taskix;
		Filter = "";
	}

	public ObservableCollection<HistoryDay> Days { get; } = [];

	[ObservableProperty]
	public partial string Filter { get; set; }

	[ObservableProperty]
	public partial bool CanLoadOlder { get; set; }

	public void Load(string? key)
	{
		projectKey = key;
		_items.Clear();
		Fetch(null);
	}

	public void Apply(IEnumerable<ActivityItem> changes)
	{
		var added = changes.Where(change => change.ProjectKey == projectKey).Reverse().ToList();
		if (added.Count == 0)
			return;
		_items.InsertRange(0, added);
		Rebuild(Filter);
	}

	[RelayCommand]
	private void LoadOlder() => Fetch(_items.LastOrDefault()?.Seq);

	partial void OnFilterChanged(string value) => Rebuild(value);

	private void Fetch(long? before)
	{
		var page = projectKey is null ? [] : _taskix.History(projectKey, limit: PageSize, beforeSeq: before);
		_items.AddRange(page.Reverse());
		CanLoadOlder = page.Count == PageSize;
		Rebuild(Filter);
	}

	private void Rebuild(string filter)
	{
		var terms = filter.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		var days = _items
			.Select(item => new HistoryRow(item.Seq, item.At, item.Actor, ActivityText.Describe(item, readable: true)))
			.Where(row => terms.All(term => row.Actor.Contains(term, StringComparison.OrdinalIgnoreCase) || row.Text.Contains(term, StringComparison.OrdinalIgnoreCase)))
			.GroupBy(row => row.At.ToLocalTime().Date)
			.Select(day => new HistoryDay(DayTitle(day.Key), [.. day]))
			.ToList();
		CollectionSync.Sync(Days, days, (day, source) => day.Title == source.Title, source => source, (day, source) => day.Rows.SequenceEqual(source.Rows) ? day : source);
	}

	private static string DayTitle(DateTime date)
	{
		var today = DateTime.Today;
		if (date == today)
			return "Today";
		if (date == today.AddDays(-1))
			return "Yesterday";
		return date.ToString(date.Year == today.Year ? "dddd, MMMM d" : "dddd, MMMM d, yyyy", CultureInfo.CurrentCulture);
	}
}

public sealed record HistoryDay(string Title, IReadOnlyList<HistoryRow> Rows);

public sealed record HistoryRow(long Seq, DateTimeOffset At, string Actor, string Text)
{
	public string Line => $"**{Markdown.MarkdownRenderer.Escape(Actor)}** {Text}";
}

public sealed class QuestionsViewModel(MainViewModel main, TaskixService taskix) : ObservableObject
{
	public ObservableCollection<QuestionCard> Cards { get; } = [];

	public void Load(string? key) =>
		CollectionSync.Sync(
			Cards,
			key is null ? [] : taskix.ListOpenQuestions(key),
			(card, entry) => card.Entry.Id == entry.Id,
			entry => new QuestionCard(main, entry),
			(card, entry) =>
			{
				card.Entry = entry;
				return card;
			});
}

public sealed partial class QuestionCard : ObservableObject
{
	private static readonly IReadOnlyList<EntryKind> _answerKinds = [EntryKind.Decision, EntryKind.Note, EntryKind.Finding];

	private readonly MainViewModel _main;

	public QuestionCard(MainViewModel main, Entry entry)
	{
		_main = main;
		Entry = entry;
		Answer = "";
		AnswerKind = EntryKind.Decision;
	}

	public IReadOnlyList<EntryKind> AnswerKinds => _answerKinds;

	[ObservableProperty]
	public partial Entry Entry { get; set; }

	[ObservableProperty]
	public partial string Answer { get; set; }

	[ObservableProperty]
	public partial EntryKind AnswerKind { get; set; }

	[RelayCommand]
	private void Send()
	{
		if (string.IsNullOrWhiteSpace(Answer))
			return;
		if (_main.Write(taskix => taskix.AddEntry(MainViewModel.Actor, AnswerKind, Answer, replyTo: Entry.Id)))
			Answer = "";
	}
}

public sealed partial class KnowledgeViewModel : ObservableObject
{
	private readonly MainViewModel _main;
	private readonly TaskixService _taskix;
	private IReadOnlyList<Entry> entries = [];

	public KnowledgeViewModel(MainViewModel main, TaskixService taskix)
	{
		_main = main;
		_taskix = taskix;
		Filter = "";
		ShowFindings = true;
		ShowDecisions = true;
	}

	public ObservableCollection<KnowledgeCard> Cards { get; } = [];

	[ObservableProperty]
	public partial string Filter { get; set; }

	[ObservableProperty]
	public partial bool ShowFindings { get; set; }

	[ObservableProperty]
	public partial bool ShowDecisions { get; set; }

	[ObservableProperty]
	public partial bool ShowNotes { get; set; }

	[ObservableProperty]
	public partial bool ShowQuestions { get; set; }

	[ObservableProperty]
	public partial bool ShowRetracted { get; set; }

	public void Load(string? key)
	{
		entries = key is null ? [] : _taskix.ListEntries(key, new EntryQuery { IncludeRetracted = true, Limit = int.MaxValue });
		Rebuild();
	}

	protected override void OnPropertyChanged(PropertyChangedEventArgs e)
	{
		base.OnPropertyChanged(e);
		if (e.PropertyName is nameof(Filter) or nameof(ShowFindings) or nameof(ShowDecisions) or nameof(ShowNotes) or nameof(ShowQuestions) or nameof(ShowRetracted))
			Rebuild();
	}

	private bool Shows(EntryKind kind) => kind switch
	{
		EntryKind.Finding => ShowFindings,
		EntryKind.Decision => ShowDecisions,
		EntryKind.Question => ShowQuestions,
		_ => ShowNotes
	};

	private void Rebuild()
	{
		var terms = Filter.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		var visible = entries
			.Where(entry => Shows(entry.Kind) && (ShowRetracted || !entry.IsRetracted))
			.Where(entry => terms.All(term =>
				entry.Body.Contains(term, StringComparison.OrdinalIgnoreCase) ||
				entry.Ref.Equals(term, StringComparison.OrdinalIgnoreCase) ||
				entry.TaskRef?.Equals(term, StringComparison.OrdinalIgnoreCase) == true ||
				entry.Author.Contains(term, StringComparison.OrdinalIgnoreCase)))
			.ToList();
		CollectionSync.Sync(
			Cards,
			visible,
			(card, entry) => card.Entry.Id == entry.Id,
			entry => new KnowledgeCard(_main, entry),
			(card, entry) =>
			{
				card.Entry = entry;
				return card;
			});
	}
}

public sealed partial class KnowledgeCard : ObservableObject
{
	private readonly MainViewModel _main;

	public KnowledgeCard(MainViewModel main, Entry entry)
	{
		_main = main;
		Entry = entry;
		Reason = "";
	}

	[ObservableProperty]
	public partial Entry Entry { get; set; }

	[ObservableProperty]
	public partial string Reason { get; set; }

	public bool Retract()
	{
		if (string.IsNullOrWhiteSpace(Reason))
			return false;
		var retracted = _main.Write(taskix => taskix.RetractEntry(MainViewModel.Actor, Entry.Id, Reason));
		if (retracted)
			Reason = "";
		return retracted;
	}
}
