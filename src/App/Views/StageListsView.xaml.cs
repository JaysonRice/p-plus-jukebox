using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PPlusTracklistEditor.App.ViewModels;
using PPlusTracklistEditor.Core.Stages;

namespace PPlusTracklistEditor.App.Views;

/// <summary>The Stage Lists tab. DataContext is a <see cref="ViewModels.StageListsViewModel"/>.</summary>
public partial class StageListsView : UserControl
{
    private Point _pressedAt;
    private Button? _pressedButton;
    private StageTileViewModel? _pressedTile;
    private DragAdorner? _adorner;

    public StageListsView() => InitializeComponent();

    private StageListsViewModel? Model => DataContext as StageListsViewModel;

    // ---- drag a stage in the page 1 preview to move it: a copy of the icon follows the mouse, a bar shows where it lands ----

    private void PreviewList_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _pressedAt = e.GetPosition(PreviewList);
        _pressedButton = FindAncestor<Button>(e.OriginalSource as DependencyObject);
        _pressedTile = (_pressedButton?.DataContext as PreviewIcon)?.Tile;
    }

    private void PreviewList_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        var now = e.GetPosition(PreviewList);
        if (_adorner is null)
        {
            if (_pressedTile is null || _pressedButton is null) return;
            if (Math.Abs(now.X - _pressedAt.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(now.Y - _pressedAt.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            StartDrag();
            if (_adorner is null) return;
        }
        _adorner.Cursor = now;
        ShowDropSpot(now);
    }

    private void StartDrag()
    {
        var layer = AdornerLayer.GetAdornerLayer(PreviewList);
        if (layer is null || _pressedButton is null) return;
        // Set before capturing the mouse: capturing makes WPF send a mouse move right away, which must not start a second drag.
        _adorner = new DragAdorner(PreviewList, _pressedButton, _pressedAt - _pressedButton.TranslatePoint(new Point(), PreviewList));
        layer.Add(_adorner);
        _pressedButton.Opacity = 0.3;
        Mouse.OverrideCursor = Cursors.SizeAll;
        PreviewList.CaptureMouse();   // the button gives up the mouse, so letting go doesn't count as a click
    }

    private void PreviewList_MouseUp(object sender, MouseButtonEventArgs e)
    {
        _pressedTile = null;
        if (_adorner is null) return;
        e.Handled = true;
        var tile = DraggedTile;
        var at = e.GetPosition(PreviewList);
        EndDrag();
        if (Model is { } model && tile is not null && DropSpot(model, tile, at) is var (target, after, half))
            model.MoveStage(tile, target, after, half);
    }

    private void PreviewList_LostCapture(object sender, MouseEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, PreviewList)) EndDrag();   // not when the clicked button hands over the mouse
    }

    /// <summary>Escape gives up the drag.</summary>
    private void PreviewList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _adorner is not null) { EndDrag(); e.Handled = true; }
    }

    private StageTileViewModel? DraggedTile => (_adorner?.Source.DataContext as PreviewIcon)?.Tile;

    private void EndDrag()
    {
        if (_adorner is null) return;
        var adorner = _adorner;
        _adorner = null;
        adorner.Source.Opacity = 1;
        AdornerLayer.GetAdornerLayer(PreviewList)?.Remove(adorner);
        Mouse.OverrideCursor = null;
        if (PreviewList.IsMouseCaptured) PreviewList.ReleaseMouseCapture();
    }

    private void ShowDropSpot(Point at)
    {
        if (_adorner is null || Model is not { } model || DraggedTile is not { } tile) return;
        _adorner.Marker = null;
        _adorner.Zone = null;
        if (DropSpot(model, tile, at) is var (target, after, half))
        {
            if (target is null)
                _adorner.Zone = new Rect(0, half == StageRole.Counterpick ? 0 : model.PreviewHeight / 2, model.PreviewWidth, model.PreviewHeight / 2);
            else if (model.PreviewIcons.FirstOrDefault(i => i.Tile == target) is { } icon)
                _adorner.Marker = new Rect(after ? icon.Left + icon.Width + 3 : icon.Left - 7, icon.Top, 4, icon.Height);
        }
        _adorner.InvalidateVisual();
    }

    /// <summary>
    /// Where a drop at this point puts the stage: right next to the nearest other icon (before it if left of its middle),
    /// or, when a row has no other stage to drop next to, at the end of that row (top half of the frame = counterpicks).
    /// </summary>
    private static (StageTileViewModel? Target, bool After, StageRole Half)? DropSpot(StageListsViewModel model, StageTileViewModel tile, Point at)
    {
        var half = at.Y < model.PreviewHeight / 2 ? StageRole.Counterpick : StageRole.Starter;
        if (model.RowHasNoOthers(half, tile)) return (null, false, half);

        PreviewIcon? nearest = null;
        double best = double.MaxValue;
        foreach (var icon in model.PreviewIcons)
        {
            if (icon.Tile == tile) continue;
            double dx = at.X - (icon.Left + icon.Width / 2), dy = at.Y - (icon.Top + icon.Height / 2);
            double d = dx * dx + dy * dy;
            if (d < best) { best = d; nearest = icon; }
        }
        return nearest is null ? null : (nearest.Tile, at.X > nearest.Left + nearest.Width / 2, half);
    }

    private static T? FindAncestor<T>(DependencyObject? from) where T : DependencyObject
    {
        for (var d = from; d is not null; d = VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d))
            if (d is T t) return t;
        return null;
    }

    /// <summary>Drawn over the preview while dragging: a see-through copy of the icon at the mouse, and where it will land.</summary>
    private sealed class DragAdorner : Adorner
    {
        private readonly ImageSource _ghost;
        private readonly Size _size;
        private readonly Vector _grab;

        public Button Source { get; }
        public Point Cursor { get; set; }
        /// <summary>The bar between two icons where the stage would go.</summary>
        public Rect? Marker { get; set; }
        /// <summary>A whole row to drop into (when it has no icons to drop next to).</summary>
        public Rect? Zone { get; set; }

        public DragAdorner(UIElement list, Button source, Vector grab) : base(list)
        {
            Source = source;
            _grab = grab;
            _size = new Size(source.ActualWidth, source.ActualHeight);
            _ghost = Snapshot(source);   // a still picture, taken before the original is dimmed
            Cursor = new Point(grab.X, grab.Y);
            IsHitTestVisible = false;
        }

        private static ImageSource Snapshot(Button source)
        {
            var dpi = VisualTreeHelper.GetDpi(source);
            int w = Math.Max(1, (int)Math.Ceiling(source.ActualWidth * dpi.DpiScaleX)), h = Math.Max(1, (int)Math.Ceiling(source.ActualHeight * dpi.DpiScaleY));
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
                dc.DrawRectangle(new VisualBrush(source), null, new Rect(0, 0, source.ActualWidth, source.ActualHeight));
            var bitmap = new RenderTargetBitmap(w, h, 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }

        protected override void OnRender(DrawingContext dc)
        {
            var ink = (Brush)(Application.Current.TryFindResource("LagoonInkBrush") ?? Brushes.Black);
            if (Zone is { } zone)
            {
                dc.PushOpacity(0.18);
                dc.DrawRoundedRectangle(ink, null, zone, 4, 4);
                dc.Pop();
            }
            if (Marker is { } marker) dc.DrawRoundedRectangle(ink, null, marker, 2, 2);
            dc.PushOpacity(0.8);
            dc.DrawImage(_ghost, new Rect(Cursor - _grab, _size));
            dc.Pop();
        }
    }
}
