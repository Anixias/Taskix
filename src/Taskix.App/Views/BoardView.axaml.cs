using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;
using Taskix.App.ViewModels;

namespace Taskix.App.Views;

public sealed partial class BoardView : UserControl
{
	public static readonly DataFormat<string> TaskFormat = DataFormat.CreateInProcessFormat<string>("taskix-task");

	private const double DragThreshold = 4;
	private const string DropTargetClass = "dropTarget";

	private PointerPressedEventArgs? pressed;
	private Point pressedAt;
	private Border? highlighted;

	public BoardView()
	{
		AvaloniaXamlLoader.Load(this);
		AddHandler(DragDrop.DragOverEvent, DragOverColumn);
		AddHandler(DragDrop.DragLeaveEvent, DragLeaveColumn);
		AddHandler(DragDrop.DropEvent, DropOnColumn);
	}

	private MainViewModel? Main => DataContext as MainViewModel;

	private void EditRegionClicked(object? sender, RoutedEventArgs e) => ((sender as Control)?.DataContext as LaneViewModel)?.StartEditing();

	private void CardPressed(object? sender, PointerPressedEventArgs e)
	{
		if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
			return;
		pressed = e;
		pressedAt = e.GetPosition(this);
	}

	private async void CardMoved(object? sender, PointerEventArgs e)
	{
		if (pressed is not { } start || sender is not Control { DataContext: CardViewModel card })
			return;
		var delta = e.GetPosition(this) - pressedAt;
		if (Math.Abs(delta.X) < DragThreshold && Math.Abs(delta.Y) < DragThreshold)
			return;
		pressed = null;
		var data = new DataTransfer();
		data.Add(DataTransferItem.Create(TaskFormat, card.Task.Ref));
		await DragDrop.DoDragDropAsync(start, data, DragDropEffects.Move);
	}

	private void CardReleased(object? sender, PointerReleasedEventArgs e)
	{
		if (pressed is null || sender is not Control { DataContext: CardViewModel card })
			return;
		pressed = null;
		Main?.Open(card.Task.Ref);
	}

	private void DragOverColumn(object? sender, DragEventArgs e)
	{
		var column = e.DataTransfer.Contains(TaskFormat) ? ColumnAt(e) : null;
		e.DragEffects = column is null ? DragDropEffects.None : DragDropEffects.Move;
		Highlight(column);
	}

	private void DragLeaveColumn(object? sender, DragEventArgs e)
	{
		if (highlighted is not null && !new Rect(highlighted.Bounds.Size).Contains(e.GetPosition(highlighted)))
			Highlight(null);
	}

	private void DropOnColumn(object? sender, DragEventArgs e)
	{
		Highlight(null);
		if (ColumnAt(e) is { DataContext: ColumnViewModel column } && e.DataTransfer.TryGetValue(TaskFormat) is { } taskRef)
			Main?.Move(taskRef, column.Status, column.Lane.RegionName);
	}

	private void Highlight(Border? column)
	{
		if (ReferenceEquals(column, highlighted))
			return;
		highlighted?.Classes.Remove(DropTargetClass);
		highlighted = column;
		highlighted?.Classes.Add(DropTargetClass);
	}

	private static Border? ColumnAt(DragEventArgs e) =>
		(e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<Border>().FirstOrDefault(border => border.Classes.Contains("column"));
}
