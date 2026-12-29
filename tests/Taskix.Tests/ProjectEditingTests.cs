using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Taskix.App.ViewModels;
using Taskix.App.Views;
using Taskix.Core;

namespace Taskix.Tests;

public sealed class ProjectEditingTests : IDisposable
{
	private const string Agent = "agent#p1";

	private readonly TestHome _home = new();

	private TaskixService Taskix => _home.Service;

	public void Dispose() => _home.Dispose();

	[Fact]
	public void ChangingTheKeyKeepsTheOldKeyWorking()
	{
		Taskix.CreateProject(Agent, "TSK", "Taskix");
		Taskix.CreateProject(Agent, "OTH", "Other");
		Taskix.CreateTask(Agent, "TSK", "Board");

		var renamed = Taskix.UpdateProject(Agent, "TSK", key: "tix");
		Assert.Equal(("TIX", "TSK"), (renamed.Key, string.Join(",", renamed.Aliases)));
		Assert.Equal("TIX-1", Taskix.GetTask("TSK-1").Task.Ref);
		Assert.Equal("TIX", Taskix.GetProject("tsk").Key);
		Assert.Equal("TIX-2", Taskix.CreateTask(Agent, "TSK", "Detail").Ref);

		Assert.Throws<TaskixException>(() => Taskix.CreateProject(Agent, "TSK", "Again"));
		Assert.Throws<TaskixException>(() => Taskix.UpdateProject(Agent, "OTH", key: "TSK"));
		Assert.Throws<TaskixException>(() => Taskix.UpdateProject(Agent, "OTH", key: "TIX"));
		Assert.Throws<TaskixException>(() => Taskix.UpdateProject(Agent, "TIX", key: "no key"));

		var back = Taskix.UpdateProject(Agent, "TIX", key: "TSK");
		Assert.Equal(("TSK", "TIX"), (back.Key, string.Join(",", back.Aliases)));
		var changes = Taskix.History("TSK").Where(item => item.Field == "key").Select(item => (item.OldValue, item.NewValue));
		Assert.Equal([("TSK", "TIX"), ("TIX", "TSK")], changes);
	}

	[Fact]
	public Task TheEditorChangesKeyNameContextAndFolders() => HeadlessApp.Run(() =>
	{
		Taskix.CreateProject(Agent, "TSK", "Taskix");
		Taskix.CreateTask(Agent, "TSK", "Board");
		var main = new MainViewModel(Taskix);
		var window = new MainWindow { DataContext = main, Width = 1480, Height = 900 };
		window.Show();
		main.Open("TSK-1");
		HeadlessApp.Settle(window);

		window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "EditProjectButton").Command!.Execute(null);
		HeadlessApp.Settle(window);
		Assert.Null(main.Detail);
		Assert.True(window.GetVisualDescendants().OfType<ProjectEditorView>().Single().IsEffectivelyVisible);
		var editor = main.ProjectEditor!;

		editor.Key = "TIX";
		editor.Name = "Taskix board";
		editor.IsEditingContext = true;
		editor.Context = "Task board for **agents**.";
		editor.CommitEdits();
		var folder = Path.Combine(Path.GetTempPath(), "taskix-tests", "folder");
		editor.AddFolder(folder);
		HeadlessApp.Settle(window);

		var project = Taskix.GetProject("TIX");
		Assert.Equal(("Taskix board", "Task board for **agents**.", "TSK"), (project.Name, project.Description, string.Join(",", project.Aliases)));
		Assert.Equal(Refs.NormalizePath(folder), Assert.Single(project.Paths));
		Assert.Equal(("TIX", "Formerly TSK", false), (main.SelectedProject!.Key, editor.Formerly, editor.IsEditingContext));
		Assert.Equal("TIX-1", Assert.Single(main.Board.Cells.SelectMany(column => column.Cards)).Task.Ref);
		Assert.True(main.IsProjectKey("TSK"));

		editor.RemoveFolderCommand.Execute(editor.Folders.Single());
		editor.Key = "OTHER KEY";
		editor.CommitEdits();
		Assert.Empty(Taskix.GetProject("TIX").Paths);
		Assert.Equal("TIX", editor.Key);
		Assert.NotNull(editor.Error);

		main.Open("TSK-1");
		HeadlessApp.Settle(window);
		Assert.Equal(("TIX-1", null), (main.Detail!.Ref, main.ProjectEditor));
		Taskix.UpdateProject(Agent, "TIX", key: "NEW");
		main.Poll();
		Assert.Equal(("NEW-1", "NEW"), (main.Detail!.Ref, main.Board.Cells.SelectMany(column => column.Cards).Single().Task.ProjectKey));
		window.Close();
	});

	[Fact]
	public Task ColumnsKeepReadableWidthsAndCollapseOnlyWhenAsked() => HeadlessApp.Run(() =>
	{
		Taskix.CreateProject(Agent, "TSK", "Taskix");
		Taskix.CreateTask(Agent, "TSK", "Board");
		Taskix.CreateTask(Agent, "TSK", "Gone", status: Status.Dropped);
		var main = new MainViewModel(Taskix);
		var window = new MainWindow { DataContext = main, Width = 2000, Height = 1000 };
		window.Show();
		HeadlessApp.Settle(window);

		var board = window.GetVisualDescendants().OfType<BoardView>().Single();
		var viewer = board.GetVisualDescendants().OfType<ScrollViewer>().First();
		Border Column(Status status) =>
			board.GetVisualDescendants().OfType<Border>().Single(border => border.Classes.Contains("column") && border.DataContext is ColumnViewModel column && column.Status == status);
		Assert.Equal((340, 340, 140, 140), (Column(Status.Backlog).Bounds.Width, Column(Status.Dropped).Bounds.Width, Column(Status.Ready).Bounds.Width, Column(Status.Review).Bounds.Width));
		Assert.All(Enum.GetValues<Status>(), status => Assert.False(main.Board.States.Single(state => state.Status == status).IsCollapsed));
		Assert.True(Column(Status.Dropped).TranslatePoint(new(340, 0), viewer)!.Value.X < viewer.Viewport.Width);

		window.Width = 1480;
		main.Open("TSK-1");
		HeadlessApp.Settle(window);
		Assert.True(Column(Status.Backlog).Bounds.Width >= 220 && Column(Status.Ready).Bounds.Width >= 140);
		Assert.True(viewer.Extent.Width > viewer.Viewport.Width);

		((ColumnViewModel)Column(Status.Dropped).DataContext!).State.ToggleCollapsedCommand.Execute(null);
		HeadlessApp.Settle(window);
		Assert.Equal(56, Column(Status.Dropped).Bounds.Width, 1);
		Assert.Equal(["dropped"], main.CollapsedColumns);
		Assert.True(new MainViewModel(Taskix, collapsedColumns: main.CollapsedColumns).Board.States.Single(state => state.Status == Status.Dropped).IsCollapsed);

		Taskix.CreateTask(Agent, "TSK", "Review me", status: Status.Review);
		main.Poll();
		HeadlessApp.Settle(window);
		Assert.True(Column(Status.Review).Bounds.Width >= 220);
		window.Close();
	});

	[Fact]
	public Task TheStateBadgePicksTheStatus() => HeadlessApp.Run(() =>
	{
		Taskix.CreateProject(Agent, "TSK", "Taskix");
		Taskix.CreateTask(Agent, "TSK", "Board");
		var main = new MainViewModel(Taskix);
		var window = new MainWindow { DataContext = main, Width = 1480, Height = 900 };
		window.Show();
		main.Open("TSK-1");
		HeadlessApp.Settle(window);

		var detail = window.GetVisualDescendants().OfType<TaskDetailView>().Single();
		Assert.DoesNotContain(detail.GetVisualDescendants().OfType<ComboBox>(), box => ReferenceEquals(box.ItemsSource, main.Detail!.Statuses));
		var button = detail.GetVisualDescendants().OfType<Button>().Single(candidate => candidate.Name == "StatusButton");
		var flyout = (Flyout)button.Flyout!;
		flyout.ShowAt(button);
		HeadlessApp.Settle(window);
		((ListBox)flyout.Content!).SelectedItem = Status.Ready;
		HeadlessApp.Settle(window);

		Assert.Equal(Status.Ready, Taskix.GetTaskItem("TSK-1").Status);
		Assert.Equal(MainViewModel.Actor, Taskix.GetTask("TSK-1").History[^1].Actor);
		window.Close();
	});
}
