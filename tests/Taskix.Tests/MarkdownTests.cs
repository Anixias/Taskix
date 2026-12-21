using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.LogicalTree;
using Taskix.App.Markdown;
using Taskix.App.ViewModels;
using Taskix.Core;

namespace Taskix.Tests;

public sealed class MarkdownTests : IDisposable
{
	private const string Sample = """
		## Plan

		Fix **the board** with `CollectionSync`, see TSK-3 and [docs](https://example.com). UTF-8 and SHA-256 stay text.

		- first
		- [x] done

		```
		var x = 1;
		```

		| Key | Value |
		| --- | ----- |
		| a   | b     |

		> quoted
		""";

	private readonly TestHome _home = new();

	public void Dispose() => _home.Dispose();

	[Fact]
	public Task BlocksAndInlinesBecomeTheirControls() => HeadlessApp.Run(() =>
	{
		var links = new FakeLinks();
		var root = MarkdownRenderer.Render(Sample, links);
		var host = new Window { Content = root };
		host.Show();

		var texts = root.GetLogicalDescendants().OfType<SelectableTextBlock>().ToList();
		Assert.Contains(texts, text => text.Classes.Contains("h2") && text.Inlines!.OfType<Run>().Any(run => run.Text == "Plan"));
		var paragraph = texts.Single(text => text.Inlines!.OfType<Span>().Any(span => span.Classes.Contains("strong")));
		Assert.Contains(paragraph.Inlines!.OfType<Run>(), run => run.Classes.Contains("code") && run.Text == "CollectionSync");
		var buttons = paragraph.Inlines!.OfType<InlineUIContainer>().Select(container => (HyperlinkButton)container.Child).ToList();
		Assert.Equal(["TSK-3", "docs"], buttons.Select(button => button.Content as string));
		Assert.Equal(new Uri("https://example.com"), buttons[1].NavigateUri);
		Assert.Contains(paragraph.Inlines!.OfType<Run>(), run => run.Text!.Contains("UTF-8 and SHA-256 stay text."));

		buttons[0].Command!.Execute(null);
		Assert.Equal(["TSK-3"], links.Opened);

		Assert.Equal(2, root.GetLogicalDescendants().OfType<TextBlock>().Count(text => text.Classes.Contains("listMarker")));
		Assert.Contains(texts, text => text.Inlines!.OfType<Run>().Any(run => run.Text == "☑ "));
		Assert.Contains(texts, text => text.Classes.Contains("code") && text.Text == "var x = 1;");
		Assert.Equal(4, root.GetLogicalDescendants().OfType<Border>().Count(border => border.Classes.Contains("tableCell")));
		Assert.Single(root.GetLogicalDescendants().OfType<Border>(), border => border.Classes.Contains("quote"));
		host.Close();
	});

	[Fact]
	public Task TitlesRenderInlineMarkdownOnly() => HeadlessApp.Run(() =>
	{
		var code = new MarkdownText { Markdown = "`taskix serve`: Streamable HTTP" };
		var listLike = new MarkdownText { Markdown = "1. Do the first thing" };

		Assert.Equal(("taskix serve", true), (code.Inlines![0] is Run run ? run.Text : null, code.Inlines[0].Classes.Contains("code")));
		Assert.Equal("1. Do the first thing", Assert.Single(listLike.Inlines!.OfType<Run>()).Text);
	});

	[Fact]
	public Task EditingFieldsAreNotOverwrittenByRefresh() => HeadlessApp.Run(() =>
	{
		var taskix = _home.Service;
		taskix.CreateProject("agent#a", "TSK", "Taskix");
		taskix.CreateTask("agent#a", "TSK", "Original", "Old **text**");
		var main = new MainViewModel(taskix);
		main.Open("TSK-1");
		var detail = main.Detail!;

		detail.IsEditingDescription = true;
		detail.Description = "Draft in progress";
		taskix.UpdateTask("agent#a", "TSK-1", new TaskChanges { Title = "Renamed by agent", Description = "Agent text" });
		main.Poll();

		Assert.Equal(("Renamed by agent", "Draft in progress"), (detail.Title, detail.Description));

		detail.CancelEditsCommand.Execute(null);

		Assert.Equal(("Agent text", false), (detail.Description, detail.IsEditingDescription));
		Assert.True(main.IsProjectKey("TSK"));
		Assert.False(main.IsProjectKey("UTF"));
		main.OpenTask("TSK-99");
		Assert.Equal("No task TSK-99.", main.Error);
	});

	private sealed class FakeLinks : ITaskLinks
	{
		public List<string> Opened { get; } = [];

		public bool IsProjectKey(string key) => key == "TSK";

		public void OpenTask(string taskRef) => Opened.Add(taskRef);
	}
}
