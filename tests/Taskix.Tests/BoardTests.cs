using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Taskix.App;
using Taskix.App.ViewModels;
using Taskix.App.Views;
using Taskix.Core;

namespace Taskix.Tests;

public sealed class BoardTests : IDisposable
{
	private const string Agent = "agent#b1";
	
	private readonly TestHome _home = new();
	
	private TaskixService Taskix => _home.Service;
	
	public void Dispose() => _home.Dispose();
	
	[Fact]
	public void CellsKeepTheSelectedAndMovedCardsShown()
	{
		CreateBoard("Weapons", "Sound");
		var main = new MainViewModel(Taskix);
		var backlog = GetCell(main, "Weapons", Status.Backlog);
		Assert.Equal((8, 5, "3 more"), (backlog.Count, backlog.Cards.Count, backlog.ToggleText));
		
		main.Open("TSK-8");
		Assert.Equal((6, "2 more"), (backlog.Cards.Count, backlog.ToggleText));
		Assert.True(backlog.Cards[^1].IsSelected);
		
		main.CloseDetailCommand.Execute(null);
		Assert.Equal(5, backlog.Cards.Count);
		
		main.Move("TSK-9", Status.Backlog, "Weapons");
		Assert.Equal((6, "TSK-9", "3 more"), (backlog.Cards.Count, backlog.Cards[^1].Task.Ref, backlog.ToggleText));
		
		backlog.ToggleAllCommand.Execute(null);
		Assert.Equal((9, "Show fewer"), (backlog.Cards.Count, backlog.ToggleText));
	}
	
	[Fact]
	public void FilteringShowsEveryMatchAndOnlyRegionsWithMatches()
	{
		CreateBoard("Weapons", "Sound");
		var main = new MainViewModel(Taskix);
		main.Board.Filter = "Weapons";
		
		var backlog = GetCell(main, "Weapons", Status.Backlog);
		Assert.Equal((8, null), (backlog.Cards.Count, backlog.ToggleText));
		Assert.Equal([("Weapons", true), ("Sound", false)], main.Board.Lanes.Select(lane => (lane.Name, lane.IsVisible)));
		
		main.Board.Filter = string.Empty;
		Assert.Equal(5, backlog.Cards.Count);
		Assert.All(main.Board.Lanes, lane => Assert.True(lane.IsVisible));
	}
	
	[Fact]
	public Task CollapsedRegionsAreRemembered() => HeadlessApp.Run(() =>
	{
		CreateBoard("Weapons", "Sound");
		var path = Path.Combine(_home.Folder, "app.json");
		var main = new MainViewModel(Taskix);
		var window = new MainWindow { DataContext = main };
		window.UsePlacement(AppState.Load(path), path);
		window.Show();
		main.Board.Lanes.Single(lane => lane.Name == "Sound").ToggleCollapsedCommand.Execute(null);
		Assert.False(main.Board.IsAllCollapsed);
		window.Close();
		
		var saved = AppState.Load(path);
		var restored = new MainViewModel(Taskix, collapsedLanes: saved.CollapsedLanes);
		Assert.Equal([("Weapons", true), ("Sound", false)], restored.Board.Lanes.Select(lane => (lane.Name, lane.ShowsCells)));
		
		restored.Board.ToggleAllLanesCommand.Execute(null);
		Assert.True(restored.Board.IsAllCollapsed);
		Assert.Equal(2, restored.Board.CollapsedLanes.Count);
		
		Taskix.DeleteRegion(Agent, "TSK", "Weapons");
		restored.Poll();
		Assert.Single(restored.Board.CollapsedLanes);
		Assert.Equal([("Unassigned", true), ("Sound", false)], restored.Board.Lanes.Select(lane => (lane.Name, lane.ShowsCells)));
		
		restored.Board.ToggleAllLanesCommand.Execute(null);
		Assert.All(restored.Board.Lanes, lane => Assert.False(lane.ShowsCells));
		
		restored.Board.ToggleAllLanesCommand.Execute(null);
		Assert.All(restored.Board.Lanes, lane => Assert.True(lane.ShowsCells));
	});
	
	[Fact]
	public Task HeadersStayInViewWhileTheBoardScrolls() => HeadlessApp.Run(() =>
	{
		CreateBoard("Weapons", "Sound");
		foreach (var status in Enum.GetValues<Status>())
			Taskix.CreateTask(Agent, "TSK", $"In {status}", status: status, region: "Sound");
		
		var main = new MainViewModel(Taskix);
		var window = new MainWindow { DataContext = main, Width = 1100, Height = 600 };
		window.Show();
		HeadlessApp.Settle(window);
		
		var viewer = window.GetVisualDescendants().OfType<BoardView>().Single().GetVisualDescendants().OfType<ScrollViewer>().First();
		var header = GetHeader(viewer, Status.InProgress);
		var laneHeader = viewer.GetVisualDescendants().OfType<Grid>().First(static grid => grid.Classes.Contains("laneHeader"));
		var headerStart = GetPosition(header, viewer);
		var laneStart = GetPosition(laneHeader, viewer);
		
		viewer.Offset = new Vector(150, 60);
		HeadlessApp.Settle(window);
		Assert.Equal(new Vector(150, 60), viewer.Offset);
		Assert.Equal(headerStart - new Point(150, 0), GetPosition(header, viewer));
		Assert.Equal(laneStart - new Point(0, 60), GetPosition(laneHeader, viewer));
		
		var center = window.PointOf(header, header.Bounds.Width / 2, header.Bounds.Height / 2);
		window.MouseDown(center, MouseButton.Left);
		window.MouseUp(center, MouseButton.Left);
		Assert.Equal(["in_progress"], main.CollapsedColumns);
		window.Close();
	});
	
	[Fact]
	public Task ColumnsLineUpWithTheirHeaders() => HeadlessApp.Run(() =>
	{
		CreateBoard("Weapons", "Sound");
		var main = new MainViewModel(Taskix);
		main.Board.States.Single(state => state.Status == Status.Ready).IsCollapsed = true;
		var window = new MainWindow { DataContext = main, Width = 1480, Height = 900 };
		window.Show();
		HeadlessApp.Settle(window);
		
		var viewer = window.GetVisualDescendants().OfType<BoardView>().Single().GetVisualDescendants().OfType<ScrollViewer>().First();
		var columns = viewer.GetVisualDescendants().OfType<Border>().Where(static border => border.Classes.Contains("column")).ToList();
		Assert.Equal(14, columns.Count);
		Assert.All(columns, column =>
		{
			var header = GetHeader(viewer, ((ColumnViewModel)column.DataContext!).Status);
			Assert.Equal((GetPosition(header, viewer).X, header.Bounds.Width), (GetPosition(column, viewer).X, column.Bounds.Width));
		});
		
		Assert.True(viewer.Extent.Width <= viewer.Viewport.Width);
		window.Close();
	});
	
	private void CreateBoard(params string[] regions)
	{
		Taskix.CreateProject(Agent, "TSK", "Taskix");
		foreach (var region in regions)
			Taskix.CreateRegion(Agent, "TSK", region);
		
		for (var i = 1; i <= 8; i++)
			Taskix.CreateTask(Agent, "TSK", $"Task {i}", region: regions[0]);
		
		Taskix.CreateTask(Agent, "TSK", "Other", region: regions[1]);
	}
	
	private static ColumnViewModel GetCell(MainViewModel main, string region, Status status) =>
		main.Board.Cells.Single(cell => cell.Lane.Name == region && cell.Status == status);
	
	private static Button GetHeader(ScrollViewer viewer, Status status) =>
		viewer.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains("header") && button.DataContext is ColumnState state && state.Status == status);
	
	private static Point GetPosition(Visual visual, Visual viewer) =>
		visual.TranslatePoint(default, viewer) ?? throw new InvalidOperationException("The control is not on the board.");
}
