using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Microsoft.Data.Sqlite;
using Taskix.App.Controls;
using Taskix.App.Markdown;
using Taskix.App.ViewModels;
using Taskix.App.Views;
using Taskix.Core;

namespace Taskix.Tests;

public sealed class AppTests : IDisposable
{
	private const string Agent = "agent#a1";

	private readonly TestHome _home = new();

	private TaskixService Taskix => _home.Service;

	public void Dispose() => _home.Dispose();

	[Fact]
	public Task CardsOpenOnClickAndMoveOnDrop() => HeadlessApp.Run(() =>
	{
		Seed();
		var (window, main) = Show(Taskix);
		var card = Card(window, "TSK-2");
		var center = window.PointOf(card, card.Bounds.Width / 2, card.Bounds.Height / 2);
		window.MouseDown(center, MouseButton.Left);
		window.MouseUp(center, MouseButton.Left);
		HeadlessApp.Settle(window);

		Assert.Equal("TSK-2", main.Detail?.Ref);
		Assert.True(((CardViewModel)card.DataContext!).IsSelected);

		var review = Column(window, Status.Review);
		review.BringIntoView();
		HeadlessApp.Settle(window);
		var target = window.PointOf(review, 60, 120);
		Assert.Same(review, (window.InputHitTest(target) as Visual)?.GetSelfAndVisualAncestors().OfType<Border>().FirstOrDefault(border => border.Classes.Contains("column")));
		var data = new DataTransfer();
		data.Add(DataTransferItem.Create(BoardView.TaskFormat, "TSK-2"));
		window.DragDrop(target, RawDragEventType.DragEnter, data, DragDropEffects.Move);
		window.DragDrop(target, RawDragEventType.DragOver, data, DragDropEffects.Move);
		Assert.Contains("dropTarget", review.Classes);
		window.DragDrop(target, RawDragEventType.Drop, data, DragDropEffects.Move);
		HeadlessApp.Settle(window);

		var moved = Taskix.GetTask("TSK-2");
		Assert.Equal(Status.Review, moved.Task.Status);
		Assert.Equal((MainViewModel.Actor, "status"), (moved.History[^1].Actor, moved.History[^1].Field));
		Assert.DoesNotContain("dropTarget", review.Classes);
		Assert.Contains(Cards(main, Status.Review), card => card.Task.Ref == "TSK-2");
		Assert.Equal(Status.Review, main.Detail!.Status);
		window.Close();
	});

	[Fact]
	public Task AgentChangesAppearWithoutRebuildingCards() => HeadlessApp.Run(() =>
	{
		Seed();
		var (window, main) = Show(Taskix);
		var staying = Cards(main, Status.Ready).Single(card => card.Task.Ref == "TSK-2");

		var agent = _home.OpenService();
		agent.CreateTask(Agent, "TSK", "Fresh from an agent", status: Status.Ready);
		agent.Claim(Agent, "TSK-1");
		main.Poll();
		HeadlessApp.Settle(window);

		Assert.Same(staying, Cards(main, Status.Ready).Single(card => card.Task.Ref == "TSK-2"));
		Assert.Contains(Cards(main, Status.Ready), card => card.Task.Ref == "TSK-5");
		Assert.Equal(Agent, Cards(main, Status.InProgress).Single(card => card.Task.Ref == "TSK-1").Task.ClaimedBy);
		Assert.NotNull(Card(window, "TSK-5"));
		window.Close();
	});

	[Fact]
	public Task DetailEditsAndRepliesAreWrittenAsTheUser() => HeadlessApp.Run(() =>
	{
		Seed();
		var (window, main) = Show(Taskix);
		main.Open("TSK-2");
		var detail = main.Detail!;
		var question = detail.Timeline.Single(item => item.Entry?.Kind == EntryKind.Question).Entry!;

		detail.Title = "Renamed card";
		detail.Labels = "UI, board";
		detail.CommitEdits();
		detail.Priority = Priority.Urgent;
		detail.ReplyCommand.Execute(question);
		detail.NewEntryBody = "Use the board.";
		detail.AddEntryCommand.Execute(null);
		HeadlessApp.Settle(window);

		var task = Taskix.GetTask("TSK-2");
		Assert.Equal(("Renamed card", Priority.Urgent), (task.Task.Title, task.Task.Priority));
		Assert.Equal(["board", "ui"], task.Task.Labels);
		Assert.All(task.History.Where(item => item.Kind == ActivityKind.TaskChanged), item => Assert.Equal(MainViewModel.Actor, item.Actor));
		Assert.Empty(Taskix.Brief("TSK").OpenQuestions);
		Assert.Contains(detail.Timeline, item => item.Entry?.ReplyTo == question.Id && item.Entry.Kind == EntryKind.Decision);
		Assert.Equal(("", null), (detail.NewEntryBody, detail.ReplyTo));
		Assert.Equal("Renamed card", Cards(main, Status.Ready).Single(card => card.Task.Ref == "TSK-2").Task.Title);

		detail.Title = " ";
		detail.CommitEdits();

		Assert.Contains("Title cannot be empty", main.Error);
		Assert.Equal("Renamed card", main.Detail!.Title);
		window.Close();
	});

	[Fact]
	public Task TitleAndDescriptionEditInPlace() => HeadlessApp.Run(() =>
	{
		Seed();
		var (window, main) = Show(Taskix);
		main.Open("TSK-2");
		HeadlessApp.Settle(window);
		var view = window.GetVisualDescendants().OfType<TaskDetailView>().Single();
		var title = view.GetVisualDescendants().OfType<MarkdownText>().First(text => text.Markdown == "Card to move");
		var center = window.PointOf(title, 20, title.Bounds.Height / 2);
		window.MouseDown(center, MouseButton.Left);
		window.MouseUp(center, MouseButton.Left);
		HeadlessApp.Settle(window);

		var titleBox = view.FindControl<TextBox>("TitleBox")!;
		Assert.True(main.Detail!.IsEditingTitle);
		Assert.True(titleBox.IsFocused);
		window.KeyTextInput(" now");
		window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
		window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
		HeadlessApp.Settle(window);

		Assert.Equal("Card to move now", Taskix.GetTask("TSK-2").Task.Title);
		Assert.False(main.Detail.IsEditingTitle);

		var pencil = view.GetVisualDescendants().OfType<Button>().Single(button => button.Content is Octicon { Kind: "pencil" });
		var pencilCenter = window.PointOf(pencil, pencil.Bounds.Width / 2, pencil.Bounds.Height / 2);
		window.MouseDown(pencilCenter, MouseButton.Left);
		window.MouseUp(pencilCenter, MouseButton.Left);
		HeadlessApp.Settle(window);
		var descriptionBox = view.FindControl<TextBox>("DescriptionBox")!;
		Assert.True(descriptionBox.IsFocused);
		window.KeyTextInput("Drafted **text**");
		window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
		window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
		HeadlessApp.Settle(window);

		Assert.Equal(("", false), (Taskix.GetTask("TSK-2").Task.Description, main.Detail.IsEditingDescription));
		window.Close();
	});

	[Fact]
	public async Task CaptureTheRealBoard()
	{
		Assert.SkipUnless(Environment.GetEnvironmentVariable("TASKIX_CAPTURE") == "1", "Set TASKIX_CAPTURE=1 to capture the real board.");
		Assert.True(File.Exists(TaskixPaths.DatabasePath), $"No board at {TaskixPaths.DatabasePath}.");
		var copy = CopyRealBoard();

		var output = Path.Combine(Path.GetTempPath(), "taskix-captures");
		Directory.CreateDirectory(output);
		await HeadlessApp.Run(() =>
		{
			var taskix = new TaskixService(new Database(copy));
			var (window, main) = Show(taskix);
			var busiest = main.Board.Columns.SelectMany(column => column.Cards).MaxBy(card => taskix.GetTask(card.Task.Ref).Entries.Count)!;
			taskix.AddEntry("capture#0", EntryKind.Finding, MarkdownSample, busiest.Task.Ref);
			main.Poll();
			main.Open(busiest.Task.Ref);
			foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
			{
				Application.Current!.RequestedThemeVariant = variant;
				HeadlessApp.Settle(window);
				window.CaptureRenderedFrame()!.Save(Path.Combine(output, $"board-{variant.Key.ToString()!.ToLowerInvariant()}.png"), PngBitmapEncoderOptions.Default);
				window.GetVisualDescendants().OfType<TaskDetailView>().Single().GetVisualDescendants().OfType<ScrollViewer>().MaxBy(viewer => viewer.Extent.Height)!.ScrollToEnd();
				HeadlessApp.Settle(window);
				window.CaptureRenderedFrame()!.Save(Path.Combine(output, $"detail-{variant.Key.ToString()!.ToLowerInvariant()}.png"), PngBitmapEncoderOptions.Default);
				window.GetVisualDescendants().OfType<TaskDetailView>().Single().GetVisualDescendants().OfType<ScrollViewer>().MaxBy(viewer => viewer.Extent.Height)!.ScrollToHome();
			}

			Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
			window.Close();
		});
	}

	private const string MarkdownSample = """
		## Rendering check

		The board uses **`CollectionSync`** so cards keep their identity; see TSK-2 and [Avalonia docs](https://docs.avaloniaui.net). *Italic*, ~~struck~~, UTF-8 stays text.

		1. Parse with Markdig
		2. Build controls
		   - nested bullet

		```csharp
		var view = MarkdownRenderer.Render(text, links);
		```

		| Part | Lines |
		| ---- | ----- |
		| Renderer | 230 |

		> Quoted note from an agent.
		""";

	private string CopyRealBoard()
	{
		var copy = Path.Combine(_home.Folder, "real.db");
		using var source = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = TaskixPaths.DatabasePath, Mode = SqliteOpenMode.ReadOnly }.ToString());
		using var target = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = copy }.ToString());
		source.Open();
		target.Open();
		source.BackupDatabase(target);
		return copy;
	}

	private void Seed()
	{
		Taskix.CreateProject(Agent, "TSK", "Taskix", "Task board for agents.");
		Taskix.CreateTask(Agent, "TSK", "Ready task", status: Status.Ready);
		Taskix.CreateTask(Agent, "TSK", "Card to move", status: Status.Ready, priority: Priority.High, labels: ["ui"]);
		Taskix.CreateTask(Agent, "TSK", "Agent work", "Being worked on.");
		Taskix.CreateTask(Agent, "TSK", "Finished", status: Status.Done);
		Taskix.Claim(Agent, "TSK-3");
		Taskix.AddEntry(Agent, EntryKind.Question, "Should cards show labels?", "TSK-2");
	}

	private static (MainWindow Window, MainViewModel Main) Show(TaskixService taskix)
	{
		var main = new MainViewModel(taskix);
		var window = new MainWindow { DataContext = main, Width = 1480, Height = 900 };
		window.Show();
		HeadlessApp.Settle(window);
		return (window, main);
	}

	private static IEnumerable<CardViewModel> Cards(MainViewModel main, Status status) =>
		main.Board.Columns.Single(column => column.Status == status).Cards;

	private static Border Card(Window window, string taskRef) =>
		window.GetVisualDescendants().OfType<Border>()
			.Single(border => border.Classes.Contains("card") && border.DataContext is CardViewModel card && card.Task.Ref == taskRef);

	private static Border Column(Window window, Status status) =>
		window.GetVisualDescendants().OfType<Border>()
			.Single(border => border.Classes.Contains("column") && border.DataContext is ColumnViewModel column && column.Status == status);
}

internal static class WindowPoints
{
	public static Point PointOf(this Window window, Visual visual, double x, double y) =>
		visual.TranslatePoint(new Point(x, y), window) ?? throw new InvalidOperationException("The control is not in the window.");
}
