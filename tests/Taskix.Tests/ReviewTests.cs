using Microsoft.Data.Sqlite;
using Taskix.App.ViewModels;
using Taskix.Core;

namespace Taskix.Tests;

public sealed class ReviewTests : IDisposable
{
	private const string Agent = "agent#r1";

	private readonly TestHome _home = new();

	private TaskixService Taskix => _home.Service;

	public void Dispose() => _home.Dispose();

	[Fact]
	public void SubmittingForReviewRecordsTheSummaryAndReleasesTheClaim()
	{
		Taskix.CreateProject(Agent, "TSK", "Taskix");
		Taskix.CreateTask(Agent, "TSK", "Board", design: "Columns per **status**.");
		Taskix.Claim(Agent, "TSK-1");

		Assert.Throws<TaskixException>(() => Taskix.SubmitForReview(Agent, "TSK-1", " "));
		var submitted = Taskix.SubmitForReview(Agent, "TSK-1", "Built the columns.");

		Assert.Equal((Status.Review, null, "Built the columns.", "Columns per **status**."), (submitted.Status, submitted.ClaimedBy, submitted.Summary, submitted.Design));
		var history = Taskix.GetTask("TSK-1").History;
		Assert.Contains(history, item => item is { Field: "summary", NewValue: "Built the columns." });
		Assert.Contains(history, item => item.Kind == ActivityKind.Released && item.OldValue == Agent);
		Assert.Equal("changed summary", ActivityText.Describe(history.Single(item => item.Field == "summary"), withinTask: true));
		Assert.Equal(["TSK-1"], Taskix.Search("columns status").Select(hit => hit.Task?.Ref));

		Taskix.UpdateTask(MainViewModel.Actor, "TSK-1", new TaskChanges { Status = Status.Done });
		Assert.Throws<TaskixException>(() => Taskix.SubmitForReview(Agent, "TSK-1", "Again."));
	}

	[Fact]
	public void SendingBackRecordsTheCommentAndReopensTheTask()
	{
		Taskix.CreateProject(Agent, "TSK", "Taskix");
		Taskix.CreateTask(Agent, "TSK", "Board");
		Taskix.SubmitForReview(Agent, "TSK-1", "Done.");

		Assert.Throws<TaskixException>(() => Taskix.SendBack(MainViewModel.Actor, "TSK-1", ""));
		Assert.Equal(Status.Review, Taskix.GetTaskItem("TSK-1").Status);

		var task = Taskix.SendBack(MainViewModel.Actor, "TSK-1", "The empty column needs a placeholder.");
		var detail = Taskix.GetTask("TSK-1");

		Assert.Equal(Status.Ready, task.Status);
		Assert.Equal(("The empty column needs a placeholder.", MainViewModel.Actor), (detail.Entries[^1].Body, detail.Entries[^1].Author));
		Assert.Equal(detail.History[^1].At, detail.StatusSince);
	}

	[Fact]
	public void BriefListsSentBackTasksWithTheComment()
	{
		Taskix.CreateProject(Agent, "TSK", "Taskix");
		for (var i = 1; i <= 4; i++)
			Taskix.CreateTask(Agent, "TSK", $"Task {i}", status: Status.Ready);
		Taskix.SubmitForReview(Agent, "TSK-1", "First.");
		Taskix.SubmitForReview(Agent, "TSK-2", "Second.");
		Taskix.SubmitForReview(Agent, "TSK-4", "Fourth.");
		Taskix.AddEntry(MainViewModel.Actor, EntryKind.Note, "An older remark.", "TSK-1");
		Taskix.SendBack(MainViewModel.Actor, "TSK-1", "Handle the empty state.");
		Taskix.UpdateTask(MainViewModel.Actor, "TSK-2", new TaskChanges { Status = Status.Ready });
		Taskix.SendBack(MainViewModel.Actor, "TSK-4", "Rename it.");
		Taskix.Claim(Agent, "TSK-4");

		var brief = Taskix.Brief("TSK");

		Assert.Equal(["TSK-1", "TSK-2"], brief.Returned.Select(item => item.Task.Ref));
		Assert.Equal(("Handle the empty state.", MainViewModel.Actor), (brief.Returned[0].Comment?.Body, brief.Returned[0].By));
		Assert.Null(brief.Returned[1].Comment);
		Assert.Equal(["TSK-3"], brief.Ready.Select(task => task.Ref));
	}

	[Fact]
	public void ExistingBoardsGainDesignAndSummary()
	{
		var path = Path.Combine(_home.Folder, "old.db");
		using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
		{
			connection.Open();
			using var command = connection.CreateCommand();
			command.CommandText = Database.Migrations[0] + """
				PRAGMA user_version = 1;
				INSERT INTO projects (key, name, description, created_at) VALUES ('OLD', 'Old', '', '2026-12-01T00:00:00.000Z');
				INSERT INTO tasks (project_id, number, title, description, status, priority, created_at, updated_at)
				VALUES (1, 1, 'Legacy reporting', 'From before the upgrade', 'Review', 1, '2026-12-01T00:00:00.000Z', '2026-12-01T00:00:00.000Z');
				""";
			command.ExecuteNonQuery();
		}

		var taskix = new TaskixService(new Database(path));
		var legacy = taskix.GetTaskItem("OLD-1");

		Assert.Equal(("Legacy reporting", "", ""), (legacy.Title, legacy.Design, legacy.Summary));
		Assert.Equal(["OLD-1"], taskix.Search("reporting").Select(hit => hit.Task?.Ref));
		taskix.UpdateTask(Agent, "OLD-1", new TaskChanges { Design = "Nightly export." });
		Assert.Equal(["OLD-1"], taskix.Search("nightly").Select(hit => hit.Task?.Ref));
	}

	[Fact]
	public void TheReviewTabShowsWorkWaitingAndActsOnIt()
	{
		Taskix.CreateProject(Agent, "TSK", "Taskix");
		Taskix.CreateTask(Agent, "TSK", "Board", design: "Columns.");
		Taskix.CreateTask(Agent, "TSK", "Detail", design: "Sections.");
		Taskix.CreateTask(Agent, "TSK", "Search");
		Taskix.SubmitForReview(Agent, "TSK-1", "Columns built.");
		Taskix.SubmitForReview(Agent, "TSK-2", "Sections built.");
		var main = new MainViewModel(Taskix);

		Assert.Equal(["TSK-1", "TSK-2"], main.Review.Cards.Select(card => card.Task.Ref));
		var board = main.Review.Cards[0];
		Assert.Equal(("Columns built.", "Columns.", Agent), (board.Task.Summary, board.Task.Design, board.SubmittedBy));

		board.ApproveCommand.Execute(null);
		Assert.Equal(Status.Done, Taskix.GetTaskItem("TSK-1").Status);
		var detail = Assert.Single(main.Review.Cards);

		Assert.False(detail.SendBack());
		detail.Comment = "Collapse the history.";
		Assert.True(detail.SendBack());
		Assert.Empty(main.Review.Cards);
		Assert.Equal(Status.Ready, Taskix.GetTaskItem("TSK-2").Status);

		_home.OpenService().SubmitForReview(Agent, "TSK-3", "Search built.");
		main.Poll();
		Assert.Equal(["TSK-3"], main.Review.Cards.Select(card => card.Task.Ref));
	}

	[Fact]
	public void TheDetailEditsSummaryAndDesignInPlace()
	{
		Taskix.CreateProject(Agent, "TSK", "Taskix");
		Taskix.CreateTask(Agent, "TSK", "Board", design: "Columns.");
		Taskix.Claim(Agent, "TSK-1");
		var main = new MainViewModel(Taskix);
		main.Open("TSK-1");
		var detail = main.Detail!;

		Assert.Equal(("Columns.", Status.InProgress), (detail.Design, detail.Status));
		Assert.Contains(detail.History, item => item.Change == "changed status: backlog → in progress");
		Assert.Empty(detail.Discussion);

		detail.StartEditing(nameof(detail.Design));
		Assert.Equal((true, false), (detail.IsEditingDesign, detail.IsEditingSummary));
		detail.Design = "Columns per status.";
		detail.CommitEdits();
		detail.StartEditing(nameof(detail.Summary));
		detail.Summary = "Draft";
		detail.CancelEditsCommand.Execute(null);

		var task = Taskix.GetTaskItem("TSK-1");
		Assert.Equal(("Columns per status.", ""), (task.Design, task.Summary));
		Assert.Equal(("", false), (detail.Summary, detail.IsEditingSummary));
	}
}
