using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Taskix.App.ViewModels;
using Taskix.App.Views;
using Taskix.Core;

namespace Taskix.Tests;

public sealed class PageTests : IDisposable
{
	private const string Agent = "agent#q1";

	private readonly TestHome _home = new();

	private TaskixService Taskix => _home.Service;

	public void Dispose() => _home.Dispose();

	[Fact]
	public void HistoryPagesBackwardAndOpenQuestionsAreCounted()
	{
		Taskix.CreateProject(Agent, "TSK", "Taskix");
		Taskix.CreateProject(Agent, "OTH", "Other");
		for (var i = 0; i < 5; i++)
			Taskix.CreateTask(Agent, "TSK", $"Task {i}");
		var latest = Taskix.History("TSK", limit: 2);
		var older = Taskix.History("TSK", limit: 2, beforeSeq: latest[0].Seq);

		Assert.Equal(latest[0].Seq - 2, older[0].Seq);
		Assert.True(older[^1].Seq < latest[0].Seq);

		var question = Taskix.AddEntry(Agent, EntryKind.Question, "Which?", "TSK-1");
		Taskix.AddEntry(Agent, EntryKind.Question, "Elsewhere?", projectRef: "OTH");
		Taskix.AddEntry(Agent, EntryKind.Question, "Retracted?", projectRef: "OTH");
		Taskix.RetractEntry(Agent, Taskix.ListOpenQuestions("OTH")[^1].Id, "Moot.");

		Assert.Equal([question.Id], Taskix.ListOpenQuestions("TSK").Select(entry => entry.Id));
		Assert.Equal(new Dictionary<string, int> { ["TSK"] = 1, ["OTH"] = 1 }, Taskix.OpenQuestionCounts());
	}

	[Fact]
	public void HistoryGroupsByDayFollowsLiveChangesAndLoadsOlder()
	{
		Taskix.CreateProject(Agent, "TSK", "Taskix");
		for (var i = 0; i < HistoryViewModel.PageSize + 10; i++)
			Taskix.CreateTask(Agent, "TSK", $"Task {i}");
		var main = new MainViewModel(Taskix);
		var history = main.History;

		Assert.Equal(["Today"], history.Days.Select(day => day.Title));
		Assert.Equal(HistoryViewModel.PageSize, history.Days[0].Rows.Count);
		Assert.True(history.CanLoadOlder);

		history.LoadOlderCommand.Execute(null);
		Assert.Equal(HistoryViewModel.PageSize + 11, history.Days[0].Rows.Count);
		Assert.False(history.CanLoadOlder);
		Assert.Equal("created project TSK: Taskix", history.Days[0].Rows[^1].Text);

		_home.OpenService().Claim("agent#other", "TSK-3");
		main.Poll();
		Assert.Equal(["agent#other", "agent#other"], history.Days[0].Rows.Take(2).Select(row => row.Actor));
		Assert.Equal("claimed TSK-3", history.Days[0].Rows[1].Text);

		history.Filter = "other TSK-3";
		Assert.Equal(2, history.Days.Single().Rows.Count);
	}

	[Fact]
	public void AnsweringAQuestionClosesItEverywhere()
	{
		Taskix.CreateProject(Agent, "TSK", "Taskix");
		Taskix.CreateTask(Agent, "TSK", "Pick storage");
		var question = Taskix.AddEntry(Agent, EntryKind.Question, "SQLite or files?", "TSK-1");
		var main = new MainViewModel(Taskix);
		var card = Assert.Single(main.Questions.Cards);

		Assert.Equal((question.Id, 1), (card.Entry.Id, main.SelectedProject!.OpenQuestions));

		card.Answer = " ";
		card.SendCommand.Execute(null);
		Assert.Single(main.Questions.Cards);

		card.Answer = "SQLite.";
		card.SendCommand.Execute(null);

		Assert.Empty(main.Questions.Cards);
		Assert.Equal(0, main.SelectedProject.OpenQuestions);
		var answer = Taskix.GetTask("TSK-1").Entries.Single(entry => entry.ReplyTo == question.Id);
		Assert.Equal((EntryKind.Decision, MainViewModel.Actor, "SQLite."), (answer.Kind, answer.Author, answer.Body));

		_home.OpenService().AddEntry(Agent, EntryKind.Question, "Another one?", projectRef: "TSK");
		main.Poll();
		Assert.Equal((1, 1), (main.Questions.Cards.Count, main.SelectedProject.OpenQuestions));
	}

	[Fact]
	public void KnowledgeFiltersByKindAndTextAndRetracts()
	{
		Taskix.CreateProject(Agent, "TSK", "Taskix");
		Taskix.CreateTask(Agent, "TSK", "Board");
		var finding = Taskix.AddEntry(Agent, EntryKind.Finding, "WAL mode needs a busy timeout.", projectRef: "TSK");
		Taskix.AddEntry(Agent, EntryKind.Decision, "Use SQLite.", "TSK-1");
		Taskix.AddEntry(Agent, EntryKind.Note, "Started.", "TSK-1");
		var main = new MainViewModel(Taskix);
		var knowledge = main.Knowledge;

		Assert.Equal([EntryKind.Decision, EntryKind.Finding], knowledge.Cards.Select(card => card.Entry.Kind));

		knowledge.ShowNotes = true;
		Assert.Equal(3, knowledge.Cards.Count);
		knowledge.Filter = "tsk-1";
		Assert.Equal(2, knowledge.Cards.Count);
		knowledge.Filter = "busy";
		var card = Assert.Single(knowledge.Cards);

		Assert.False(card.Retract());
		card.Reason = "Measured: not needed.";
		Assert.True(card.Retract());
		Assert.Empty(knowledge.Cards);
		Assert.Equal("Measured: not needed.", Taskix.ListEntries("TSK", new EntryQuery { IncludeRetracted = true }).Single(entry => entry.Id == finding.Id).RetractedReason);

		knowledge.ShowRetracted = true;
		Assert.True(Assert.Single(knowledge.Cards).Entry.IsRetracted);
	}

	[Fact]
	public Task PagesSwitchFromTheTabStrip() => HeadlessApp.Run(() =>
	{
		Taskix.CreateProject(Agent, "TSK", "Taskix");
		Taskix.AddEntry(Agent, EntryKind.Question, "Ready?", projectRef: "TSK");
		var main = new MainViewModel(Taskix);
		var window = new MainWindow { DataContext = main, Width = 1480, Height = 900 };
		window.Show();
		HeadlessApp.Settle(window);
		var tabs = window.GetVisualDescendants().OfType<TabStrip>().Single(strip => strip.Name == "Pages");
		var questionsTab = tabs.GetVisualDescendants().OfType<TabStripItem>().ElementAt(2);
		var point = questionsTab.TranslatePoint(new Point(10, questionsTab.Bounds.Height / 2), window)!.Value;
		window.MouseDown(point, MouseButton.Left);
		window.MouseUp(point, MouseButton.Left);
		HeadlessApp.Settle(window);

		Assert.True(main.IsQuestionsPage);
		Assert.True(window.GetVisualDescendants().OfType<QuestionsView>().Single().IsEffectivelyVisible);
		Assert.False(window.GetVisualDescendants().OfType<BoardView>().Single().IsEffectivelyVisible);
		Assert.Contains(window.GetVisualDescendants().OfType<Border>(), border => border.Classes.Contains("badge") && border.IsEffectivelyVisible);
		window.Close();
	});
}
