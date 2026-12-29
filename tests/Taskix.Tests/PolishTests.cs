using Avalonia;
using Avalonia.Controls;
using Taskix.App;
using Taskix.App.ViewModels;
using Taskix.App.Views;
using Taskix.Core;

namespace Taskix.Tests;

public sealed class PolishTests : IDisposable
{
	private const string Agent = "agent#p1";

	private readonly TestHome _home = new();

	private TaskixService Taskix => _home.Service;

	public void Dispose() => _home.Dispose();

	[Fact]
	public void PlacementFitsTheScreenItMostlyCovers()
	{
		ScreenBounds[] screens = [new(0, 0, 1920, 1040), new(1920, 0, 2560, 1400)];

		Assert.Null(new WindowPlacement { X = 9000, Y = 100, Width = 800, Height = 600 }.Fit(screens));
		Assert.Null(new WindowPlacement { X = 100, Y = 100, Width = 0, Height = 600 }.Fit(screens));
		Assert.Equal(new ScreenBounds(100, 50, 800, 600), new WindowPlacement { X = 100, Y = 50, Width = 800, Height = 600 }.Fit(screens));
		Assert.Equal(new ScreenBounds(1920, 0, 2000, 900), new WindowPlacement { X = 1800, Y = -40, Width = 2000, Height = 900 }.Fit(screens));
		Assert.Equal(new ScreenBounds(1920, 0, 2560, 1400), new WindowPlacement { X = 1900, Y = 0, Width = 3000, Height = 2000 }.Fit(screens));
	}

	[Fact]
	public Task WindowAndProjectAreSavedAndRestored() => HeadlessApp.Run(() =>
	{
		Taskix.CreateProject(Agent, "AAA", "First");
		Taskix.CreateProject(Agent, "BBB", "Second");
		var path = Path.Combine(_home.Folder, "app.json");
		Assert.Null(AppState.Load(path).Project);

		var main = new MainViewModel(Taskix);
		var window = new MainWindow { DataContext = main };
		window.UsePlacement(AppState.Load(path), path);
		window.Show();
		main.SelectedProject = main.Projects.Single(project => project.Key == "BBB");
		main.Board.States.Single(state => state.Status == Status.Dropped).IsCollapsed = true;
		window.Close();

		var saved = AppState.Load(path);
		Assert.Equal(("BBB", "dropped"), (saved.Project, string.Join(",", saved.CollapsedColumns)));
		Assert.Equal("BBB", new MainViewModel(Taskix, saved.Project).SelectedProject?.Key);
		Assert.Equal("AAA", new MainViewModel(Taskix, "GONE").SelectedProject?.Key);
		File.WriteAllText(path, "{ not json");
		Assert.Null(AppState.Load(path).Project);
	});

	[Fact]
	public Task MaximizingWithoutMovingKeepsTheNormalBounds() => HeadlessApp.Run(() =>
	{
		var path = Path.Combine(_home.Folder, "app.json");
		var window = new MainWindow { DataContext = new MainViewModel(Taskix), Position = new PixelPoint(200, 150) };
		window.UsePlacement(new AppState(), path);
		window.Show();
		window.WindowState = WindowState.Maximized;
		window.Position = new PixelPoint(-8, -8);
		window.Close();

		var saved = AppState.Load(path).Window!;
		Assert.Equal((WindowMode.Maximized, 200, 150), (saved.Mode, saved.X, saved.Y));
	});

	[Fact]
	public void ClosedColumnsShowTheNewestTwentyUntilExpanded()
	{
		var clock = new ManualClock();
		var taskix = new TaskixService(new Database(_home.DatabasePath), clock);
		taskix.CreateProject(Agent, "TSK", "Taskix");
		for (var i = 1; i <= 25; i++)
		{
			clock.Advance();
			taskix.CreateTask(Agent, "TSK", $"Finished {i}", status: Status.Done);
		}

		clock.Advance();
		taskix.UpdateTask(Agent, "TSK-3", new TaskChanges { Title = "Finished 3, revisited" });
		var main = new MainViewModel(taskix);
		var done = main.Board.Cells.Single(column => column.Status == Status.Done);

		Assert.Equal((25, 20, "Show all (25)"), (done.Count, done.Cards.Count, done.ToggleText));
		Assert.Equal(["TSK-3", "TSK-25", "TSK-24"], done.Cards.Take(3).Select(card => card.Task.Ref));

		done.ToggleAllCommand.Execute(null);
		Assert.Equal((25, "Show fewer"), (done.Cards.Count, done.ToggleText));

		done.ToggleAllCommand.Execute(null);
		main.Board.Filter = "Finished 1";
		Assert.Equal((12, null), (done.Cards.Count, done.ToggleText));
		Assert.Null(main.Board.Cells.Single(column => column.Status == Status.Backlog).ToggleText);
	}

	[Fact]
	public void ProjectsAreCreatedFromTheForm()
	{
		Taskix.CreateProject(Agent, "TSK", "Taskix");
		var main = new MainViewModel(Taskix);
		var form = main.ProjectForm;
		form.Key = "eff";
		form.Name = "Effigia";
		form.Description = "Novel writing app.";
		form.Folder = Path.Combine(_home.Folder, "effigia");

		Assert.True(main.CreateProject());
		Assert.Equal("EFF", main.SelectedProject?.Key);
		Assert.Equal(("", "", null), (form.Key, form.Name, form.Error));
		var created = Taskix.GetProject("EFF");
		Assert.Equal(("Effigia", "Novel writing app."), (created.Name, created.Description));
		Assert.Equal([Refs.NormalizePath(Path.Combine(_home.Folder, "effigia"))], created.Paths);
		Assert.Equal(MainViewModel.Actor, Taskix.History("EFF").First().Actor);

		form.Key = "TSK";
		form.Name = "Duplicate";
		Assert.False(main.CreateProject());
		Assert.Equal("Project TSK already exists.", form.Error);
		Assert.Null(main.Error);
		Assert.Equal("Duplicate", form.Name);
	}

	private sealed class ManualClock : TimeProvider
	{
		private DateTimeOffset now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

		public void Advance() => now = now.AddMinutes(1);

		public override DateTimeOffset GetUtcNow() => now;
	}
}
