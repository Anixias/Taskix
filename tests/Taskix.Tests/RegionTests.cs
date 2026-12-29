using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Taskix.App.ViewModels;
using Taskix.App.Views;
using Taskix.Core;

namespace Taskix.Tests;

public sealed class RegionTests : IDisposable
{
	private const string Agent = "agent#r1";

	private readonly TestHome _home = new();

	private TaskixService Taskix => _home.Service;

	public void Dispose() => _home.Dispose();

	[Fact]
	public void TasksMoveBetweenRegionsAndRegionsAreManaged()
	{
		Taskix.CreateProject(Agent, "CEL", "Celvi");
		Taskix.CreateRegion(Agent, "CEL", "Metaprogramming", "Macros.");
		Taskix.CreateRegion(Agent, "CEL", "Parser");
		Assert.Throws<TaskixException>(() => Taskix.CreateRegion(Agent, "CEL", "parser"));

		Taskix.CreateTask(Agent, "CEL", "Quotes", region: "metaprogramming");
		Taskix.CreateTask(Agent, "CEL", "Splices", parent: "CEL-1");
		Taskix.CreateTask(Agent, "CEL", "Loose");
		Assert.Equal(("Metaprogramming", "Metaprogramming", null), (Taskix.GetTaskItem("CEL-1").Region, Taskix.GetTaskItem("CEL-2").Region, Taskix.GetTaskItem("CEL-3").Region));
		Assert.Throws<TaskixException>(() => Taskix.CreateTask(Agent, "CEL", "Nowhere", region: "Codegen"));

		Taskix.UpdateTask(Agent, "CEL-3", new TaskChanges { Region = "Parser" });
		Taskix.UpdateTask(Agent, "CEL-2", new TaskChanges { Region = "" });
		Assert.Equal(["CEL-3"], Taskix.ListTasks("CEL", new TaskQuery { Region = "parser" }).Select(task => task.Ref));
		Assert.Equal(["CEL-2"], Taskix.ListTasks("CEL", new TaskQuery { Region = "" }).Select(task => task.Ref));
		Assert.Equal([("region", null, "Parser")], Taskix.GetTask("CEL-3").History.Where(item => item.Field == "region").Select(item => (item.Field, item.OldValue, item.NewValue)));

		Taskix.UpdateRegion(Agent, "CEL", "Parser", name: "Syntax", description: "Lexer and parser.", position: 1);
		Assert.Equal([("Syntax", "Lexer and parser."), ("Metaprogramming", "Macros.")], Taskix.ListRegions("CEL").Select(region => (region.Name, region.Description)));
		Assert.Equal("Syntax", Taskix.GetTaskItem("CEL-3").Region);
		Assert.Throws<TaskixException>(() => Taskix.UpdateRegion(Agent, "CEL", "Syntax", name: "METAPROGRAMMING"));

		Taskix.DeleteRegion(Agent, "CEL", "Metaprogramming");
		Assert.Null(Taskix.GetTaskItem("CEL-1").Region);
		Assert.Contains(Taskix.GetTask("CEL-1").History, item => item is { Field: "region", OldValue: "Metaprogramming", NewValue: null });
		var described = Taskix.History("CEL").Where(item => item.Kind == ActivityKind.ProjectChanged).Select(item => ActivityText.Describe(item)).ToList();
		Assert.Equal(
			["CEL added region Metaprogramming", "CEL added region Parser", "CEL renamed region Parser → Syntax", "CEL changed the description of region Syntax", "CEL moved region Syntax", "CEL removed region Metaprogramming"],
			described);
		Assert.Equal(["Syntax"], Taskix.Brief("CEL").Regions.Select(region => region.Name));
	}

	[Fact]
	public Task TheBoardShowsRegionsAsLanes() => HeadlessApp.Run(() =>
	{
		Taskix.CreateProject(Agent, "CEL", "Celvi");
		Taskix.CreateTask(Agent, "CEL", "Loose");
		var main = new MainViewModel(Taskix);
		var window = new MainWindow { DataContext = main, Width = 1480, Height = 900 };
		window.Show();
		HeadlessApp.Settle(window);
		Assert.False(Assert.Single(main.Board.Lanes).ShowsHeader);

		main.Board.NewRegionName = "Metaprogramming";
		Assert.True(main.Board.CreateRegion());
		main.Board.NewRegionName = "metaprogramming";
		Assert.False(main.Board.CreateRegion());
		Assert.NotNull(main.Board.NewRegionError);
		Taskix.CreateRegion(Agent, "CEL", "Parser");
		Taskix.CreateTask(Agent, "CEL", "Quotes", status: Status.Review, region: "Metaprogramming");
		main.Poll();
		HeadlessApp.Settle(window);

		Assert.Equal([("Unassigned", true), ("Metaprogramming", true), ("Parser", true)], main.Board.Lanes.Select(lane => (lane.Name, lane.ShowsHeader)));
		var review = Cells(window).Where(cell => cell.DataContext is ColumnViewModel { Status: Status.Review }).ToList();
		Assert.Equal(3, review.Count);
		Assert.All(review, cell => Assert.Equal(review[0].Bounds.Width, cell.Bounds.Width, 1));
		Assert.True(review[0].Bounds.Width > 100);

		var lane = main.Board.Lanes.Single(item => item.Name == "Parser");
		var target = Cells(window).Single(cell => cell.DataContext is ColumnViewModel { Status: Status.Ready } column && column.Lane == lane);
		target.BringIntoView();
		HeadlessApp.Settle(window);
		var point = window.PointOf(target, target.Bounds.Width / 2, target.Bounds.Height / 2);
		var data = new DataTransfer();
		data.Add(DataTransferItem.Create(BoardView.TaskFormat, "CEL-1"));
		window.DragDrop(point, RawDragEventType.DragEnter, data, DragDropEffects.Move);
		window.DragDrop(point, RawDragEventType.DragOver, data, DragDropEffects.Move);
		window.DragDrop(point, RawDragEventType.Drop, data, DragDropEffects.Move);
		HeadlessApp.Settle(window);
		Assert.Equal(("Parser", Status.Ready), (Taskix.GetTaskItem("CEL-1").Region, Taskix.GetTaskItem("CEL-1").Status));
		Assert.Equal(["Metaprogramming", "Parser"], main.Board.Lanes.Select(item => item.Name));

		lane = main.Board.Lanes.Single(item => item.Name == "Parser");
		lane.NewTaskTitle = "Precedence";
		lane.CreateTaskCommand.Execute(null);
		Assert.Equal(("Parser", "CEL-3"), (Taskix.GetTaskItem("CEL-3").Region, main.Detail!.Ref));

		main.Detail.Region = main.Detail.Regions.Single(choice => choice.Name == "Metaprogramming");
		Assert.Equal("Metaprogramming", Taskix.GetTaskItem("CEL-3").Region);
		lane = main.Board.Lanes.Single(item => item.Name == "Metaprogramming");
		lane.StartEditing();
		lane.EditName = "Macros";
		lane.SaveCommand.Execute(null);
		lane.MoveDownCommand.Execute(null);
		HeadlessApp.Settle(window);
		Assert.Equal(["Parser", "Macros"], main.Board.Lanes.Select(item => item.Name));
		Assert.Equal("Macros", main.Detail!.Region!.Name);

		main.Board.Lanes.Single(item => item.Name == "Macros").DeleteCommand.Execute(null);
		HeadlessApp.Settle(window);
		Assert.Equal(["Unassigned", "Parser"], main.Board.Lanes.Select(item => item.Name));
		Assert.Equal(RegionChoice.None, main.Detail!.Region);
		window.Close();
	});

	private static List<Border> Cells(Window window) =>
		[.. window.GetVisualDescendants().OfType<Border>().Where(border => border.Classes.Contains("column") && border.IsEffectivelyVisible)];
}
