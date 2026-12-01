using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PPlusTracklistEditor.App.ViewModels;
using PPlusTracklistEditor.Core.Stages;

namespace PPlusTracklistEditor.App.Views;

/// <summary>The Stage Lists tab. DataContext is a <see cref="ViewModels.StageListsViewModel"/>.</summary>
public partial class StageListsView : UserControl
{
    private const string DragFormat = "PPlusJukebox.StageTile";

    private Point _pressedAt;
    private StageTileViewModel? _pressedTile;

    public StageListsView() => InitializeComponent();

    private StageListsViewModel? Model => DataContext as StageListsViewModel;

    // ---- drag a stage in the page 1 preview to move it ----

    private void PreviewList_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _pressedAt = e.GetPosition(PreviewList);
        _pressedTile = (FindAncestor<Button>(e.OriginalSource as DependencyObject)?.DataContext as PreviewIcon)?.Tile;
    }

    private void PreviewList_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _pressedTile is not { } tile) return;
        var now = e.GetPosition(PreviewList);
        if (Math.Abs(now.X - _pressedAt.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(now.Y - _pressedAt.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _pressedTile = null;
        DragDrop.DoDragDrop(PreviewList, new DataObject(DragFormat, tile), DragDropEffects.Move);
    }

    private void PreviewList_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DragFormat) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void PreviewList_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (Model is not { } model || e.Data.GetData(DragFormat) is not StageTileViewModel tile) return;
        var at = e.GetPosition(PreviewList);

        // A row with nothing to drop next to: the top half of the frame is the counterpick row, the bottom half the starters.
        var half = at.Y < model.PreviewHeight / 2 ? StageRole.Counterpick : StageRole.Starter;
        if (model.RowHasNoOthers(half, tile))
        {
            model.MoveStage(tile, null, false, half);
            return;
        }

        // Otherwise: next to the nearest other icon, before it if dropped left of its middle.
        PreviewIcon? nearest = null;
        double best = double.MaxValue;
        foreach (var icon in model.PreviewIcons)
        {
            if (icon.Tile == tile) continue;
            double dx = at.X - (icon.Left + icon.Width / 2), dy = at.Y - (icon.Top + icon.Height / 2);
            double d = dx * dx + dy * dy;
            if (d < best) { best = d; nearest = icon; }
        }
        if (nearest is null) return;
        model.MoveStage(tile, nearest.Tile, at.X > nearest.Left + nearest.Width / 2, half);
    }

    private static T? FindAncestor<T>(DependencyObject? from) where T : DependencyObject
    {
        for (var d = from; d is not null; d = System.Windows.Media.VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d))
            if (d is T t) return t;
        return null;
    }
}
