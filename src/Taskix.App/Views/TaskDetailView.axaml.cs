using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Taskix.App.ViewModels;

namespace Taskix.App.Views;

public sealed partial class TaskDetailView : UserControl
{
	public TaskDetailView() => AvaloniaXamlLoader.Load(this);

	private TaskDetailViewModel? Detail => DataContext as TaskDetailViewModel;

	private void EditLostFocus(object? sender, RoutedEventArgs e) => Detail?.CommitEdits();

	private void StatusPicked(object? sender, TappedEventArgs e) => this.FindControl<Button>("StatusButton")?.Flyout?.Hide();

	private void TitleClicked(object? sender, PointerReleasedEventArgs e)
	{
		if (Detail is not { } detail || e.InitialPressMouseButton != MouseButton.Left)
			return;
		detail.IsEditingTitle = true;
		FocusEditor("TitleBox");
	}

	private void EditSectionClicked(object? sender, RoutedEventArgs e)
	{
		if (Detail is not { } detail || sender is not Button { Tag: string field })
			return;
		detail.StartEditing(field);
		FocusEditor($"{field}Box");
	}

	private void FocusEditor(string name)
	{
		if (this.FindControl<TextBox>(name) is not { } box)
			return;
		Dispatcher.UIThread.Post(() =>
		{
			box.Focus();
			box.CaretIndex = box.Text?.Length ?? 0;
		}, DispatcherPriority.Input);
	}
}
