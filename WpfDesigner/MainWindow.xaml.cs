using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using WpfDesigner.Core;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace WpfDesigner;

/// <summary>Design surface: selection, moving, resizing, toolbox drag &amp; drop, keyboard.</summary>
public partial class MainWindow : Window
{
    private FrameworkElement? _sel;
    private string _title = "MainWindow";

    // move
    private bool _dragging, _dragPushed;
    private Point _dragStartMouse;
    private double _dragL, _dragT;

    // resize
    private bool _resizing;
    private int _hx, _hy;
    private Rect _startRect;
    private Point _resizeStart;

    // overlay
    private Rectangle? _selRect;
    private readonly List<(Rectangle Handle, int Hx, int Hy)> _handles = new();

    // toolbox drag
    private Point _toolDragStart;
    private ToolInfo? _toolDragItem;

    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => UseDarkTitleBar();
        var view = new ListCollectionView(ElementFactory.Tools.ToList());
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ToolInfo.Category)));
        ToolList.ItemsSource = view;
        NewDocument();
    }

    // ------------------------------------------------------------------ helpers

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>Dark title bar on Windows 10 (20H1+) and 11. Silently does nothing elsewhere.</summary>
    private void UseDarkTitleBar()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var on = 1;
            if (DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int)) != 0)
                DwmSetWindowAttribute(hwnd, 19, ref on, sizeof(int));
        }
        catch { /* purely cosmetic */ }
    }

    private void Status(string msg) => StatusText.Text = msg;

    private double Snap(double v) =>
        SnapCheck.IsChecked == true ? Math.Round(v / 8) * 8 : Math.Round(v);

    private static Rect BoundsOf(FrameworkElement el)
    {
        var l = Canvas.GetLeft(el); if (double.IsNaN(l)) l = 0;
        var t = Canvas.GetTop(el); if (double.IsNaN(t)) t = 0;
        var w = double.IsNaN(el.Width) ? el.ActualWidth : el.Width;
        var h = double.IsNaN(el.Height) ? el.ActualHeight : el.Height;
        return new Rect(l, t, Math.Max(w, 1), Math.Max(h, 1));
    }

    private FrameworkElement? HitTest(Point p)
    {
        for (var i = FormCanvas.Children.Count - 1; i >= 0; i--)
            if (FormCanvas.Children[i] is FrameworkElement el && BoundsOf(el).Contains(p))
                return el;
        return null;
    }

    // ------------------------------------------------------------------ selection / overlay

    private void Select(FrameworkElement? el)
    {
        _sel = el;
        UpdateOverlay();
        BuildProps();
        SyncOutlineSelection();
    }

    private void UpdateOverlay()
    {
        Overlay.Children.Clear();
        _handles.Clear();
        _selRect = null;
        if (_sel == null) return;

        _selRect = new Rectangle
        {
            Stroke = Brushes.DodgerBlue, StrokeThickness = 1,
            StrokeDashArray = new DoubleCollection { 4, 3 }, IsHitTestVisible = false
        };
        Overlay.Children.Add(_selRect);

        for (var hy = 0; hy <= 2; hy++)
            for (var hx = 0; hx <= 2; hx++)
            {
                if (hx == 1 && hy == 1) continue;
                var h = new Rectangle
                {
                    Width = 9, Height = 9, Fill = Brushes.White, Stroke = Brushes.DodgerBlue,
                    StrokeThickness = 1, Cursor = CursorFor(hx, hy), Tag = (hx, hy)
                };
                h.MouseLeftButtonDown += Handle_Down;
                h.MouseMove += Handle_Move;
                h.MouseLeftButtonUp += Handle_Up;
                Overlay.Children.Add(h);
                _handles.Add((h, hx, hy));
            }
        LayoutOverlay();
    }

    private void LayoutOverlay()
    {
        if (_sel == null || _selRect == null) return;
        var r = BoundsOf(_sel);
        _selRect.Width = r.Width + 2;
        _selRect.Height = r.Height + 2;
        Canvas.SetLeft(_selRect, r.Left - 1);
        Canvas.SetTop(_selRect, r.Top - 1);
        foreach (var (h, hx, hy) in _handles)
        {
            Canvas.SetLeft(h, r.Left + r.Width * hx / 2 - 4.5);
            Canvas.SetTop(h, r.Top + r.Height * hy / 2 - 4.5);
        }
    }

    private static Cursor CursorFor(int hx, int hy)
    {
        if (hx == 1) return Cursors.SizeNS;
        if (hy == 1) return Cursors.SizeWE;
        return hx == hy ? Cursors.SizeNWSE : Cursors.SizeNESW;
    }

    // ------------------------------------------------------------------ resize handles

    private void Handle_Down(object sender, MouseButtonEventArgs e)
    {
        if (_sel == null) return;
        var h = (Rectangle)sender;
        (_hx, _hy) = ((int, int))h.Tag;
        _startRect = BoundsOf(_sel);
        _resizeStart = e.GetPosition(FormCanvas);
        _resizing = true;
        _dragPushed = false;
        h.CaptureMouse();
        e.Handled = true;
    }

    private void Handle_Move(object sender, MouseEventArgs e)
    {
        if (!_resizing || _sel == null || e.LeftButton != MouseButtonState.Pressed) return;
        var p = e.GetPosition(FormCanvas);
        double dx = p.X - _resizeStart.X, dy = p.Y - _resizeStart.Y;
        if (!_dragPushed)
        {
            if (Math.Abs(dx) < 2 && Math.Abs(dy) < 2) return;
            PushUndo();
            _dragPushed = true;
        }

        double l = _startRect.Left, t = _startRect.Top, w = _startRect.Width, h = _startRect.Height;
        if (_hx == 0) { w = Math.Max(8, _startRect.Width - dx); l = _startRect.Right - w; }
        else if (_hx == 2) { w = Math.Max(8, _startRect.Width + dx); }
        if (_hy == 0) { h = Math.Max(8, _startRect.Height - dy); t = _startRect.Bottom - h; }
        else if (_hy == 2) { h = Math.Max(8, _startRect.Height + dy); }

        if (SnapCheck.IsChecked == true)
        {
            var r = Snap(l + w); var b = Snap(t + h);
            if (_hx != 1) { if (_hx == 0) l = Snap(l); w = _hx == 0 ? r - l : Snap(w); }
            if (_hy != 1) { if (_hy == 0) t = Snap(t); h = _hy == 0 ? b - t : Snap(h); }
            w = Math.Max(8, w); h = Math.Max(8, h);
        }

        Canvas.SetLeft(_sel, l); Canvas.SetTop(_sel, t);
        _sel.Width = w; _sel.Height = h;
        LayoutOverlay();
    }

    private void Handle_Up(object sender, MouseButtonEventArgs e)
    {
        if (!_resizing) return;
        _resizing = false;
        ((Rectangle)sender).ReleaseMouseCapture();
        if (_dragPushed) AfterEdit();
        e.Handled = true;
    }

    // ------------------------------------------------------------------ move / click on the form

    private void Form_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        FormBorder.Focus();
        var p = e.GetPosition(FormCanvas);
        var hit = HitTest(p);
        if (hit != _sel) Select(hit);
        if (hit == null) return;

        _dragging = true;
        _dragPushed = false;
        _dragStartMouse = p;
        _dragL = Canvas.GetLeft(hit); if (double.IsNaN(_dragL)) _dragL = 0;
        _dragT = Canvas.GetTop(hit); if (double.IsNaN(_dragT)) _dragT = 0;
        FormBorder.CaptureMouse();
    }

    /// <summary>Right click selects the element under the cursor, then the context menu acts on it.</summary>
    private void Form_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_dragging || _resizing) return;
        FormBorder.Focus();
        var hit = HitTest(e.GetPosition(FormCanvas));
        if (hit != _sel) Select(hit);
    }

    private void Form_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (_sel == null) e.Handled = true; // nothing under the cursor: no menu
    }

    private void Form_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging || _sel == null || e.LeftButton != MouseButtonState.Pressed) return;
        var p = e.GetPosition(FormCanvas);
        double dx = p.X - _dragStartMouse.X, dy = p.Y - _dragStartMouse.Y;
        if (!_dragPushed)
        {
            if (Math.Abs(dx) < 3 && Math.Abs(dy) < 3) return;
            PushUndo();
            _dragPushed = true;
        }
        Canvas.SetLeft(_sel, Snap(_dragL + dx));
        Canvas.SetTop(_sel, Snap(_dragT + dy));
        LayoutOverlay();
    }

    private void Form_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        FormBorder.ReleaseMouseCapture();
        if (_dragPushed) AfterEdit();
    }

    // ------------------------------------------------------------------ toolbox

    private void ToolList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _toolDragStart = e.GetPosition(null);
        var item = ItemsControl.ContainerFromElement(ToolList, e.OriginalSource as DependencyObject) as ListBoxItem;
        _toolDragItem = item?.DataContext as ToolInfo;
    }

    private void ToolList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_toolDragItem == null || e.LeftButton != MouseButtonState.Pressed) return;
        var d = e.GetPosition(null) - _toolDragStart;
        if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        var name = _toolDragItem.Name;
        _toolDragItem = null;
        DragDrop.DoDragDrop(ToolList, new DataObject("tool", name), DragDropEffects.Copy);
    }

    private void ToolList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ToolList.SelectedItem is not ToolInfo tool) return;
        var n = FormCanvas.Children.Count % 10;
        AddElement(tool, new Point(24 + n * 16, 24 + n * 16));
    }

    private void Form_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent("tool") ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Form_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData("tool") is string name && ElementFactory.Find(name) is { } tool)
            AddElement(tool, e.GetPosition(FormCanvas));
        e.Handled = true;
    }

    private void AddElement(ToolInfo tool, Point at)
    {
        PushUndo();
        var el = tool.Create();
        el.Name = ElementFactory.NextName(FormCanvas, el.GetType().Name);
        el.IsHitTestVisible = false;
        Canvas.SetLeft(el, Math.Max(0, Snap(at.X)));
        Canvas.SetTop(el, Math.Max(0, Snap(at.Y)));
        FormCanvas.Children.Add(el);
        FormCanvas.UpdateLayout();
        Select(el);
        AfterEdit();
        Status($"Added {el.Name}");
    }

    // ------------------------------------------------------------------ keyboard

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBox || MainTabs.SelectedIndex != 0) return;
        var ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        var shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

        if (ctrl && e.Key == Key.Z && !shift) { Undo(); e.Handled = true; return; }
        if (ctrl && (e.Key == Key.Y || (e.Key == Key.Z && shift))) { Redo(); e.Handled = true; return; }
        if (_sel == null) return;

        switch (e.Key)
        {
            case Key.Delete: DeleteSelected(); e.Handled = true; break;
            case Key.D when ctrl: DuplicateSelected(); e.Handled = true; break;
            case Key.Left or Key.Right or Key.Up or Key.Down when ReferenceEquals(Keyboard.FocusedElement, FormBorder):
                var step = shift ? 10 : 1;
                PushUndo();
                var l = Canvas.GetLeft(_sel); if (double.IsNaN(l)) l = 0;
                var t = Canvas.GetTop(_sel); if (double.IsNaN(t)) t = 0;
                if (e.Key == Key.Left) l -= step;
                if (e.Key == Key.Right) l += step;
                if (e.Key == Key.Up) t -= step;
                if (e.Key == Key.Down) t += step;
                Canvas.SetLeft(_sel, l); Canvas.SetTop(_sel, t);
                AfterEdit();
                e.Handled = true;
                break;
        }
    }

    // ------------------------------------------------------------------ toolbar actions on selection

    private void DeleteSelected()
    {
        if (_sel == null) return;
        PushUndo();
        FormCanvas.Children.Remove(_sel);
        Select(null);
        AfterEdit();
    }

    private void DuplicateSelected()
    {
        if (_sel == null) return;
        PushUndo();
        var clone = XamlImporter.Parse(XamlGenerator.SingleXaml(_sel, _resXaml, _extraNs)).Elements[0];
        clone.Name = ElementFactory.NextName(FormCanvas, _sel.GetType().Name);
        Canvas.SetLeft(clone, Canvas.GetLeft(_sel) + 16);
        Canvas.SetTop(clone, Canvas.GetTop(_sel) + 16);
        FormCanvas.Children.Add(clone);
        FormCanvas.UpdateLayout();
        Select(clone);
        AfterEdit();
    }

    private void Delete_Click(object s, RoutedEventArgs e) => DeleteSelected();
    private void Duplicate_Click(object s, RoutedEventArgs e) => DuplicateSelected();

    private void Front_Click(object s, RoutedEventArgs e)
    {
        if (_sel == null) return;
        PushUndo();
        FormCanvas.Children.Remove(_sel);
        FormCanvas.Children.Add(_sel);
        AfterEdit();
    }

    private void Back_Click(object s, RoutedEventArgs e)
    {
        if (_sel == null) return;
        PushUndo();
        FormCanvas.Children.Remove(_sel);
        FormCanvas.Children.Insert(0, _sel);
        AfterEdit();
    }
}
