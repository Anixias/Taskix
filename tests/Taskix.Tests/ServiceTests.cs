using Taskix.Core;

namespace Taskix.Tests;

public sealed class ServiceTests : IDisposable
{
	private const string Alice = "agent#alice";
	private const string Bob = "agent#bob";

	private readonly TestHome _home = new();

	private TaskixService Taskix => _home.Service;

	public void Dispose() => _home.Dispose();

	[Fact]
	public void TaskNumbersArePerProject()
	{
		Taskix.CreateProject(Alice, "aa", "Alpha");
		Taskix.CreateProject(Alice, "BB", "Beta");

		var refs = new[]
		{
			Taskix.CreateTask(Alice, "AA", "One").Ref,
			Taskix.CreateTask(Alice, "aa", "Two").Ref,
			Taskix.CreateTask(Alice, "BB", "Three").Ref
		};

		Assert.Equal(["AA-1", "AA-2", "BB-1"], refs);
		Assert.Throws<TaskixException>(() => Taskix.CreateProject(Alice, "AA", "Again"));
	}

	[Fact]
	public void UpdatesRecordEveryChangedFieldAndNothingElse()
	{
		Taskix.CreateProject(Alice, "TSK", "Taskix");
		Taskix.CreateTask(Alice, "TSK", "Parent");
		Taskix.CreateTask(Alice, "TSK", "Build board", "First draft", labels: ["ui"]);

		var task = Taskix.UpdateTask(Bob, "tsk-2", new TaskChanges
		{
			Title = "Build board",
			Status = Status.Ready,
			Priority = Priority.High,
			Parent = "TSK-1",
			Labels = ["UI", "avalonia"]
		});

		Assert.Equal((Status.Ready, Priority.High, "TSK-1"), (task.Status, task.Priority, task.ParentRef));
		Assert.Equal(["avalonia", "ui"], task.Labels);
		var changes = Taskix.GetTask("TSK-2").History
			.Where(item => item.Kind == ActivityKind.TaskChanged)
			.Select(item => (item.Actor, item.Field, item.OldValue, item.NewValue));
		Assert.Equal(
			[
				(Bob, "status", "backlog", "ready"),
				(Bob, "priority", "normal", "high"),
				(Bob, "parent", null, "TSK-1"),
				(Bob, "labels", "ui", "avalonia, ui")
			],
			changes);
	}

	[Fact]
	public void ClaimsConflictUnlessForced()
	{
		Taskix.CreateProject(Alice, "TSK", "Taskix");
		Taskix.CreateTask(Alice, "TSK", "Shared work", status: Status.Ready);

		var claimed = Taskix.Claim(Alice, "TSK-1");
		var conflict = Assert.Throws<TaskixException>(() => Taskix.Claim(Bob, "TSK-1"));
		var taken = Taskix.Claim(Bob, "TSK-1", force: true);

		Assert.Equal((Alice, Status.InProgress), (claimed.ClaimedBy, claimed.Status));
		Assert.Contains($"claimed by {Alice}", conflict.Message);
		Assert.Equal(Bob, taken.ClaimedBy);
		var claims = Taskix.GetTask("TSK-1").History.Where(item => item.Kind == ActivityKind.Claimed).Select(item => (item.OldValue, item.NewValue));
		Assert.Equal([(null, Alice), (Alice, Bob)], claims);
	}

	[Fact]
	public void FinishingATaskReleasesItsClaim()
	{
		Taskix.CreateProject(Alice, "TSK", "Taskix");
		Taskix.CreateTask(Alice, "TSK", "Work");
		Taskix.Claim(Alice, "TSK-1");

		var done = Taskix.UpdateTask(Alice, "TSK-1", new TaskChanges { Status = Status.Done });

		Assert.Null(done.ClaimedBy);
		Assert.Contains(Taskix.GetTask("TSK-1").History, item => item.Kind == ActivityKind.Released && item.OldValue == Alice);
		Assert.Throws<TaskixException>(() => Taskix.Claim(Bob, "TSK-1"));
	}

	[Fact]
	public void QuestionsStayOpenUntilAnswered()
	{
		Taskix.CreateProject(Alice, "TSK", "Taskix");
		Taskix.CreateTask(Alice, "TSK", "Pick storage");
		var question = Taskix.AddEntry(Alice, EntryKind.Question, "SQLite or LiteDB?", taskRef: "TSK-1");

		Assert.Equal([question.Id], Taskix.Brief("TSK").OpenQuestions.Select(entry => entry.Id));

		var answer = Taskix.AddEntry("user", EntryKind.Decision, "SQLite.", replyTo: question.Id);

		Assert.Equal(("TSK-1", question.Id), (answer.TaskRef, answer.ReplyTo));
		Assert.Empty(Taskix.Brief("TSK").OpenQuestions);
		Assert.Throws<TaskixException>(() => Taskix.AddEntry(Alice, EntryKind.Note, "Orphan"));
	}

	[Fact]
	public void RetractedFindingsDropOutOfBriefsAndLists()
	{
		Taskix.CreateProject(Alice, "TSK", "Taskix");
		var finding = Taskix.AddEntry(Alice, EntryKind.Finding, "The board flickers on refresh.", projectRef: "TSK");

		Assert.Equal([finding.Id], Taskix.Brief("TSK").RecentKnowledge.Select(entry => entry.Id));

		var retracted = Taskix.RetractEntry(Bob, finding.Id, "It was the debugger overlay.");

		Assert.Equal("It was the debugger overlay.", retracted.RetractedReason);
		Assert.Empty(Taskix.Brief("TSK").RecentKnowledge);
		Assert.Empty(Taskix.ListEntries("TSK", new EntryQuery()));
		Assert.Single(Taskix.ListEntries("TSK", new EntryQuery { IncludeRetracted = true }));
		Assert.Throws<TaskixException>(() => Taskix.RetractEntry(Bob, finding.Id, "Again"));
	}

	[Fact]
	public void SearchFindsTasksAndEntriesWhateverThePunctuation()
	{
		Taskix.CreateProject(Alice, "TSK", "Taskix");
		Taskix.CreateProject(Alice, "OTH", "Other");
		Taskix.CreateTask(Alice, "TSK", "Drag and drop between columns");
		Taskix.AddEntry(Alice, EntryKind.Finding, "SQLite in WAL mode still needs a busy timeout.", projectRef: "TSK");
		Taskix.CreateTask(Alice, "OTH", "Drag racing");
		Taskix.UpdateTask(Alice, "TSK-1", new TaskChanges { Title = "Reorder cards by dragging" });

		var dragging = Taskix.Search("drag/drop?", "TSK");
		var wal = Taskix.Search("TSK-1 \"WAL\"");

		Assert.Equal(["TSK-1"], dragging.Select(hit => hit.Task?.Ref));
		Assert.Contains(wal, hit => hit.Entry is { Kind: EntryKind.Finding });
		Assert.Equal(2, Taskix.Search("drag").Count);
		Assert.Empty(Taskix.Search("columns", "TSK"));
		Assert.Throws<TaskixException>(() => Taskix.Search("!!!"));
	}

	[Fact]
	public void ProjectsResolveFromFoldersInsideThem()
	{
		var root = Path.Combine(_home.Folder, "repo");
		var nested = Path.Combine(root, "vendor", "lib");
		Taskix.CreateProject(Alice, "REPO", "Repo", paths: [root]);
		Taskix.CreateProject(Alice, "LIB", "Lib", paths: [nested + Path.DirectorySeparatorChar]);

		Assert.Equal("REPO", Taskix.GetProject(Path.Combine(root, "src", "App")).Key);
		Assert.Equal("LIB", Taskix.GetProject(Path.Combine(nested, "x")).Key);
		Assert.Equal("REPO", Taskix.GetProject(root.ToUpperInvariant()).Key);
		var unknown = Assert.Throws<TaskixException>(() => Taskix.GetProject(Path.Combine(_home.Folder, "elsewhere")));
		Assert.Contains("REPO (Repo) at", unknown.Message);
		Assert.Throws<TaskixException>(() => Taskix.UpdateProject(Alice, "LIB", addPaths: [root]));
	}

	[Fact]
	public void ParentsCannotFormCyclesOrCrossProjects()
	{
		Taskix.CreateProject(Alice, "TSK", "Taskix");
		Taskix.CreateProject(Alice, "OTH", "Other");
		Taskix.CreateTask(Alice, "TSK", "Epic");
		Taskix.CreateTask(Alice, "TSK", "Story", parent: "TSK-1");
		Taskix.CreateTask(Alice, "TSK", "Subtask", parent: "TSK-2");
		Taskix.CreateTask(Alice, "OTH", "Elsewhere");

		Assert.Throws<TaskixException>(() => Taskix.UpdateTask(Alice, "TSK-1", new TaskChanges { Parent = "TSK-3" }));
		Assert.Throws<TaskixException>(() => Taskix.UpdateTask(Alice, "TSK-1", new TaskChanges { Parent = "TSK-1" }));
		Assert.Throws<TaskixException>(() => Taskix.UpdateTask(Alice, "OTH-1", new TaskChanges { Parent = "TSK-1" }));
		Assert.Null(Taskix.UpdateTask(Alice, "TSK-3", new TaskChanges { Parent = "" }).ParentRef);
		Assert.Equal(["TSK-2"], Taskix.GetTask("TSK-1").Subtasks.Select(task => task.Ref));
	}

	[Fact]
	public void LinksShowFromBothEnds()
	{
		Taskix.CreateProject(Alice, "TSK", "Taskix");
		Taskix.CreateTask(Alice, "TSK", "Schema");
		Taskix.CreateTask(Alice, "TSK", "Board");
		Taskix.Link(Alice, "TSK-1", "TSK-2", LinkKind.Blocks);
		Taskix.Link(Alice, "TSK-1", "TSK-2", LinkKind.Blocks);

		Assert.Equal([new TaskLink("TSK-1", "TSK-2", LinkKind.Blocks)], Taskix.GetTask("TSK-2").Links);
		Assert.Single(Taskix.GetTask("TSK-1").History, item => item.Kind == ActivityKind.Linked);

		Taskix.Unlink(Alice, "TSK-1", "TSK-2", LinkKind.Blocks);

		Assert.Empty(Taskix.GetTask("TSK-1").Links);
		Assert.Throws<TaskixException>(() => Taskix.Unlink(Alice, "TSK-1", "TSK-2", LinkKind.Blocks));
		Assert.Throws<TaskixException>(() => Taskix.Link(Alice, "TSK-1", "TSK-1", LinkKind.RelatesTo));
	}

	[Fact]
	public void HistoryContinuesAfterASequenceNumber()
	{
		Taskix.CreateProject(Alice, "TSK", "Taskix");
		Taskix.CreateTask(Alice, "TSK", "One");
		var mark = Taskix.LatestSeq();
		Taskix.CreateTask(Bob, "TSK", "Two");
		Taskix.Claim(Bob, "TSK-2");

		var since = Taskix.History("TSK", mark);
		var latest = Taskix.History("TSK", limit: 2);

		Assert.Equal([ActivityKind.TaskCreated, ActivityKind.Claimed, ActivityKind.TaskChanged], since.Select(item => item.Kind));
		Assert.All(since, item => Assert.Equal(Bob, item.Actor));
		Assert.Equal(since.TakeLast(2), latest);
	}

	[Fact]
	public async Task ConcurrentWritersGetDistinctTaskNumbers()
	{
		Taskix.CreateProject(Alice, "TSK", "Taskix");
		var writers = Enumerable.Range(0, 4).Select(_ => _home.OpenService()).ToList();

		await Task.WhenAll(writers.Select((writer, w) => Task.Run(() =>
		{
			for (var i = 0; i < 25; i++)
				writer.CreateTask($"agent#{w}", "TSK", $"Task {w}.{i}");
		}, TestContext.Current.CancellationToken)));

		var numbers = Taskix.ListTasks("TSK", new TaskQuery { Limit = 1000 }).Select(task => task.Number).Order();
		Assert.Equal(Enumerable.Range(1, 100).Select(n => (long)n), numbers);
		Assert.Equal(100, Taskix.History("TSK", limit: 1000).Count(item => item.Kind == ActivityKind.TaskCreated));
	}
}
