using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Taskix.App.Controls;
using Taskix.App.ViewModels;
using Taskix.App.Views;

namespace Taskix.Tests;

public sealed class ScrollTests : IDisposable
{
	private const string Agent = "agent#s1";
	
	private static readonly Point _pointer = new(100, 100);
	private static readonly Vector _down = new(0, -1);
	
	private readonly TestHome _home = new();
	
	public void Dispose() => _home.Dispose();
	
	[Fact]
	public Task WheelNotchesGlideToTheirTarget() => HeadlessApp.Run(() =>
	{
		var viewer = CreateViewer(2000);
		var window = Show(viewer);
		window.MouseWheel(_pointer, _down);
		RenderFrame();
		Assert.InRange(viewer.Offset.Y, 1, 99);
		
		window.MouseWheel(_pointer, _down);
		window.MouseWheel(_pointer, _down);
		var offsets = Glide(viewer);
		Assert.Equal(offsets.Order(), offsets);
		Assert.Equal(300, offsets[^1]);
		
		window.MouseWheel(_pointer, new Vector(0, 50));
		Assert.Equal(0, Glide(viewer)[^1]);
		window.Close();
	});
	
	[Fact]
	public Task TouchpadsScrollAtOnce() => HeadlessApp.Run(() =>
	{
		var viewer = CreateViewer(2000);
		var window = Show(viewer);
		window.MouseWheel(_pointer, _down * 0.25);
		Assert.Equal(25, viewer.Offset.Y);
		window.Close();
	});
	
	[Fact]
	public Task OtherScrollingStopsTheGlide() => HeadlessApp.Run(() =>
	{
		var viewer = CreateViewer(2000);
		var window = Show(viewer);
		window.MouseWheel(_pointer, _down);
		RenderFrame();
		viewer.Offset = new Vector(0, 700);
		Assert.Equal(700, Glide(viewer)[^1]);
		
		window.MouseWheel(_pointer, _down);
		Assert.Equal(800, Glide(viewer)[^1]);
		window.Close();
	});
	
	[Fact]
	public Task InnerAreasPassTheWheelOnAtTheirEnd() => HeadlessApp.Run(() =>
	{
		var inner = CreateViewer(350);
		inner.Height = 300;
		inner.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
		var outer = new ScrollViewer { Content = new Border { Height = 2000, Child = inner } };
		var window = Show(outer);
		window.MouseWheel(_pointer, _down);
		Assert.Equal(50, Glide(inner)[^1]);
		Assert.Equal(0, outer.Offset.Y);
		
		window.MouseWheel(_pointer, _down);
		Assert.Equal(100, Glide(outer)[^1]);
		Assert.Equal(50, inner.Offset.Y);
		window.Close();
	});
	
	[Fact]
	public Task BoardHeadersStayPutDuringAGlide() => HeadlessApp.Run(() =>
	{
		_home.Service.CreateProject(Agent, "TSK", "Taskix");
		for (var i = 1; i <= 20; i++)
			_home.Service.CreateTask(Agent, "TSK", $"Task {i}");
		
		var main = new MainViewModel(_home.Service);
		var window = new MainWindow { DataContext = main, Width = 1480, Height = 700 };
		window.Show();
		main.Open("TSK-1");
		HeadlessApp.Settle(window);
		
		var presenters = window.GetVisualDescendants().OfType<ScrollContentPresenter>().ToList();
		Assert.All(presenters, static presenter => Assert.IsType<SmoothScrollPresenter>(presenter));
		
		var board = window.GetVisualDescendants().OfType<BoardView>().Single();
		var viewer = board.GetVisualDescendants().OfType<ScrollViewer>().First();
		var header = viewer.GetVisualDescendants().OfType<Button>().First(static button => button.Classes.Contains("header"));
		var start = window.PointOf(header, 0, 0);
		window.MouseWheel(window.PointOf(viewer, 100, 200), _down * 3);
		var positions = new List<Point>();
		Glide(viewer, () => positions.Add(window.PointOf(header, 0, 0)));
		Assert.Equal(300, viewer.Offset.Y);
		Assert.All(positions, position => Assert.Equal(start, position));
		window.Close();
	});
	
	private static ScrollViewer CreateViewer(double height) => new() { Content = new Border { Height = height } };
	
	private static Window Show(Control content)
	{
		var window = new Window { Width = 400, Height = 400, Content = content };
		window.Show();
		HeadlessApp.Settle(window);
		return window;
	}
	
	private static List<double> Glide(ScrollViewer viewer, Action? onFrame = null)
	{
		var offsets = new List<double>();
		var clock = Stopwatch.StartNew();
		while (clock.ElapsedMilliseconds < 600)
		{
			RenderFrame();
			viewer.UpdateLayout();
			offsets.Add(viewer.Offset.Y);
			onFrame?.Invoke();
		}
		
		return offsets;
	}
	
	private static void RenderFrame()
	{
		var frame = new DispatcherFrame();
		DispatcherTimer.RunOnce(() => frame.Continue = false, TimeSpan.FromMilliseconds(5));
		Dispatcher.UIThread.PushFrame(frame);
		AvaloniaHeadlessPlatform.ForceRenderTimerTick();
	}
}
