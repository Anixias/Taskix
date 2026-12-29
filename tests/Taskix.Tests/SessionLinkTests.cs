using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Taskix.App.ViewModels;
using Taskix.App.Views;
using Taskix.Core;

namespace Taskix.Tests;

public sealed class SessionLinkTests : IDisposable
{
	private const string Agent = "agent#s1";
	private const string First = "claude://claude.ai/epitaxy/local_first";
	private const string Second = "claude://claude.ai/epitaxy/local_second";

	private readonly TestHome _home = new();

	private TaskixService Taskix => _home.Service;

	public void Dispose() => _home.Dispose();

	[Fact]
	public void TasksKeepTheLinkToTheSessionThatOwnsThem()
	{
		Taskix.CreateProject(Agent, "TSK", "Taskix");
		Taskix.CreateTask(Agent, "TSK", "Board");

		Assert.Equal(First, Taskix.Claim(Agent, "TSK-1", session: First).Session);
		Assert.Equal(Second, Taskix.Claim(Agent, "TSK-1", session: Second).Session);
		Assert.Equal(Second, Taskix.Claim(Agent, "TSK-1").Session);

		var submitted = Taskix.SubmitForReview(Agent, "TSK-1", "Done.");
		Assert.Equal((Second, null), (submitted.Session, submitted.ClaimedBy));
		Assert.Equal(Second, Taskix.SendBack("user", "TSK-1", "Again.").Session);

		Assert.Throws<TaskixException>(() => Taskix.Claim(Agent, "TSK-1", session: "not a link"));
		Assert.Equal("", Taskix.UpdateTask(Agent, "TSK-1", new TaskChanges { Session = "" }).Session);
		var changes = Taskix.GetTask("TSK-1").History.Where(item => item.Field == "session").Select(item => (item.OldValue, item.NewValue));
		Assert.Equal([("", First), (First, Second), (Second, "")], changes);
	}

	[Fact]
	public Task OpenSessionLeadsToTheOwningSession() => HeadlessApp.Run(() =>
	{
		Taskix.CreateProject(Agent, "TSK", "Taskix");
		Taskix.CreateTask(Agent, "TSK", "Board");
		Taskix.CreateTask(Agent, "TSK", "Detail");
		Taskix.Claim(Agent, "TSK-1", session: First);
		Taskix.SubmitForReview(Agent, "TSK-1", "Done.");
		var main = new MainViewModel(Taskix);
		var window = new MainWindow { DataContext = main, Width = 1480, Height = 900 };
		window.Show();
		main.Open("TSK-1");
		HeadlessApp.Settle(window);

		var links = window.GetVisualDescendants().OfType<HyperlinkButton>().Where(link => link.IsEffectivelyVisible && link.NavigateUri is not null).ToList();
		Assert.Contains(links, link => link.NavigateUri == new Uri(First) && link.FindAncestorOfType<BoardView>() is not null);
		Assert.Contains(links, link => link.NavigateUri == new Uri(First) && link.FindAncestorOfType<TaskDetailView>() is not null);
		Assert.Equal(First, main.Review.Cards.Single().Task.Session);

		main.CloseDetailCommand.Execute(null);
		HeadlessApp.Settle(window);
		var cardLink = links.Single(link => link.FindAncestorOfType<BoardView>() is not null);
		Assert.True(cardLink.Bounds.Width >= 24 && cardLink.Bounds.Height >= 24);
		var clicks = 0;
		cardLink.Click += (_, _) => clicks++;
		var center = window.PointOf(cardLink, cardLink.Bounds.Width / 2, cardLink.Bounds.Height / 2);
		window.MouseDown(center, MouseButton.Left);
		window.MouseUp(center, MouseButton.Left);
		HeadlessApp.Settle(window);
		Assert.Equal((1, null), (clicks, main.Detail));
		Assert.DoesNotContain(window.GetVisualDescendants().OfType<HyperlinkButton>(), link =>
			link.IsEffectivelyVisible && link.DataContext is CardViewModel { Task.Ref: "TSK-2" });
		window.Close();
	});
}
