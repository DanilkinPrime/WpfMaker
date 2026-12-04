using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using WpfDesigner.Core;

namespace WpfDesigner;

/// <summary>A row in the property grid.</summary>
public sealed class PropRow
{
    private readonly Func<string> _read;
    public PropRow(string label, Func<string> read, Action<string> commit)
    {
        Label = label; _read = read; Commit = commit;
    }
    public string Label { get; }
    public string Value => _read();
    public Action<string> Commit { get; }
}

public sealed class OutlineItem
{
    public OutlineItem(FrameworkElement el) { El = el; }
    public FrameworkElement El { get; }
    public override string ToString() =>
        (string.IsNullOrEmpty(El.Name) ? "(unnamed)" : El.Name) + "  –  " + El.GetType().Name;
}

/// <summary>Document state: undo/redo, XAML + code tabs, properties, files, export.</summary>
public partial class MainWindow
{
    private const string CodeTemplate = """
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace __NS__;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }
}
""";

    private readonly Stack<(string Xaml, int Sel)> _undo = new();
    private readonly Stack<(string Xaml, int Sel)> _redo = new();
    private bool _loadingOutline, _setXamlText, _xamlDirty, _tabGuard;
    private int _prevTab;

    private string Ns => ProjectExporter.Sanitize(ProjectNameBox.Text);

    // Window.Resources, kept as raw XAML text (so it round-trips untouched) plus the xmlns:prefix lines it needs.
    private string _resXaml = "";
    private string _extraNs = "";

    private string WindowXaml() => XamlGenerator.WindowXaml(FormCanvas, _title, Ns, _resXaml, _extraNs);

    // ------------------------------------------------------------------ undo / redo

    private (string, int) Snapshot() =>
        (XamlGenerator.DesignXaml(FormCanvas, _title, _resXaml, _extraNs), _sel == null ? -1 : FormCanvas.Children.IndexOf(_sel));

    private void PushUndo()
    {
        _undo.Push(Snapshot());
        _redo.Clear();
    }

    private void Restore((string Xaml, int Sel) s)
    {
        ApplyImported(XamlImporter.Parse(s.Xaml));
        Select(s.Sel >= 0 && s.Sel < FormCanvas.Children.Count ? FormCanvas.Children[s.Sel] as FrameworkElement : null);
        AfterEdit();
    }

    private void Undo()
    {
        if (_undo.Count == 0) return;
        _redo.Push(Snapshot());
        Restore(_undo.Pop());
    }

    private void Redo()
    {
        if (_redo.Count == 0) return;
        _undo.Push(Snapshot());
        Restore(_redo.Pop());
    }

    private void Undo_Click(object s, RoutedEventArgs e) => Undo();
    private void Redo_Click(object s, RoutedEventArgs e) => Redo();

    private void ApplyImported(Imported imp)
    {
        FormCanvas.Children.Clear();
        FormCanvas.Width = imp.Width;
        FormCanvas.Height = imp.Height;
        FormCanvas.Background = imp.Background;
        FormCanvas.Resources = imp.Resources;
        _resXaml = imp.ResourcesXaml;
        _extraNs = imp.ExtraNamespaces;
        _title = imp.Title;
        foreach (var el in imp.Elements) FormCanvas.Children.Add(el);
        FormCanvas.UpdateLayout();
    }

    // ------------------------------------------------------------------ refresh

    private void AfterEdit(bool rebuildProps = true)
    {
        UpdateOverlay();
        RefreshXaml();
        RefreshOutline();
        if (rebuildProps) BuildProps();
    }

    private void RefreshXaml()
    {
        _setXamlText = true;
        XamlBox.Text = WindowXaml();
        _setXamlText = false;
        _xamlDirty = false;
    }

    private void RefreshOutline()
    {
        _loadingOutline = true;
        OutlineList.ItemsSource = FormCanvas.Children.OfType<FrameworkElement>().Select(e => new OutlineItem(e)).ToList();
        SyncOutlineSelection();
        _loadingOutline = false;
    }

    private void SyncOutlineSelection()
    {
        var was = _loadingOutline;
        _loadingOutline = true;
        OutlineList.SelectedItem = (OutlineList.ItemsSource as List<OutlineItem>)?.FirstOrDefault(i => i.El == _sel);
        _loadingOutline = was;
    }

    private void OutlineList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingOutline) return;
        if (OutlineList.SelectedItem is OutlineItem item && item.El != _sel) Select(item.El);
    }

    // ------------------------------------------------------------------ property grid

    private void BuildProps()
    {
        var rows = new List<PropRow>();
        if (_sel == null)
        {
            PropsHeader.Text = "Properties – Form";
            rows.Add(new("Title", () => _title, v => _title = v));
            rows.Add(new("Width", () => ElementProps.Fmt(FormCanvas.Width),
                v => FormCanvas.Width = Math.Max(50, ElementProps.ParseDouble(v))));
            rows.Add(new("Height", () => ElementProps.Fmt(FormCanvas.Height),
                v => FormCanvas.Height = Math.Max(50, ElementProps.ParseDouble(v))));
            rows.Add(new("Background", () => ElementProps.BrushText(FormCanvas.Background),
                v => FormCanvas.Background = ElementProps.ParseBrush(v)));
        }
        else
        {
            var el = _sel;
            PropsHeader.Text = $"Properties – {(string.IsNullOrEmpty(el.Name) ? "(unnamed)" : el.Name)} ({el.GetType().Name})";
            foreach (var n in ElementProps.RowNames(el))
            {
                var name = n;
                rows.Add(new(name, () => ElementProps.Get(el, name) ?? "", v => ElementProps.Set(el, name, v)));
            }
            foreach (var ev in Events.For(el))
            {
                var evName = ev;
                rows.Add(new("on " + evName, () => Events.Get(el).GetValueOrDefault(evName, ""), v => SetEvent(el, evName, v)));
            }
        }
        PropsList.ItemsSource = rows;
    }

    private void Prop_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) FormBorder.Focus(); // triggers LostFocus -> commit
    }

    private void Prop_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is not TextBox tb || tb.DataContext is not PropRow row) return;
        if (tb.Text == row.Value) return;

        var snap = Snapshot();
        try
        {
            row.Commit(tb.Text);
            _undo.Push(snap);
            _redo.Clear();
        }
        catch (Exception ex)
        {
            Status("Invalid value: " + ex.Message);
        }
        tb.Text = row.Value;
        FormCanvas.UpdateLayout();
        AfterEdit(rebuildProps: false);
    }

    // ------------------------------------------------------------------ event handlers -> code-behind stubs

    private void SetEvent(FrameworkElement el, string ev, string handler)
    {
        handler = handler.Trim();
        if (handler.Length > 0 && !ElementProps.IsIdentifier(handler))
            throw new FormatException("Handler name must be a valid C# identifier.");
        Events.Set(el, ev, handler);
        if (handler.Length > 0) EnsureStub(handler, ev);
    }

    private void EnsureStub(string handler, string ev)
    {
        var code = CodeBox.Text;
        if (Regex.IsMatch(code, $@"\bvoid\s+{Regex.Escape(handler)}\s*\(")) return;

        var stub = $"\n    private void {handler}(object sender, {Events.ArgsType(ev)} e)\n    {{\n        \n    }}\n";
        var idx = code.LastIndexOf('}');
        CodeBox.Text = idx >= 0 ? code.Insert(idx, stub) : code + stub;
        Status($"Added stub {handler}(...) to the code-behind tab");
    }

    // ------------------------------------------------------------------ XAML tab

    private void XamlBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_setXamlText) _xamlDirty = true;
    }

    private void ApplyXaml_Click(object sender, RoutedEventArgs e) => ApplyXaml();

    private bool ApplyXaml()
    {
        try
        {
            var imp = XamlImporter.Parse(XamlBox.Text);
            var snap = Snapshot();
            ApplyImported(imp);
            _undo.Push(snap);
            _redo.Clear();
            Select(null);
            AfterEdit();
            Status("XAML applied");
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "XAML error", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    private void MainTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.Source != MainTabs || _tabGuard) return;
        e.Handled = true;
        if (_prevTab == 1 && _xamlDirty && !ApplyXaml())
        {
            _tabGuard = true;
            MainTabs.SelectedIndex = 1;
            _tabGuard = false;
            return;
        }
        _prevTab = MainTabs.SelectedIndex;
        if (_prevTab == 1) RefreshXaml();
    }

    private void ProjectName_LostFocus(object sender, RoutedEventArgs e)
    {
        if (FormCanvas != null && !_xamlDirty) RefreshXaml();
    }

    private void CopyXaml_Click(object sender, RoutedEventArgs e)
    {
        Clipboard.SetText(WindowXaml());
        Status("XAML copied to clipboard");
    }

    // ------------------------------------------------------------------ new / open / save / export

    private void NewDocument()
    {
        FormCanvas.Children.Clear();
        FormCanvas.Width = 800;
        FormCanvas.Height = 450;
        FormCanvas.Background = System.Windows.Media.Brushes.White;
        FormCanvas.Resources = new ResourceDictionary();
        _resXaml = "";
        _extraNs = "";
        _title = "MainWindow";
        CodeBox.Text = CodeTemplate.Replace("__NS__", Ns);
        _undo.Clear();
        _redo.Clear();
        Select(null);
        AfterEdit();
    }

    private void New_Click(object sender, RoutedEventArgs e)
    {
        if (FormCanvas.Children.Count > 0 &&
            MessageBox.Show(this, "Discard the current design?", "New", MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        NewDocument();
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "XAML files (*.xaml)|*.xaml|All files|*.*" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var imp = XamlImporter.Parse(File.ReadAllText(dlg.FileName));
            PushUndo();
            ApplyImported(imp);
            var cs = dlg.FileName + ".cs";
            if (File.Exists(cs)) CodeBox.Text = File.ReadAllText(cs);
            Select(null);
            AfterEdit();
            Status("Opened " + dlg.FileName);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Could not open file", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Filter = "XAML files (*.xaml)|*.xaml", FileName = "MainWindow.xaml" };
        if (dlg.ShowDialog(this) != true) return;
        File.WriteAllText(dlg.FileName, WindowXaml());
        File.WriteAllText(dlg.FileName + ".cs", CodeBox.Text);
        Status("Saved " + dlg.FileName + " (+ .xaml.cs)");
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Choose a folder; the project is created inside it" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var dir = Path.Combine(dlg.FolderName, Ns);
            ProjectExporter.Export(dir, Ns, WindowXaml(), CodeBox.Text);
            Status("Exported to " + dir);
            if (MessageBox.Show(this,
                    $"Project exported to:\n{dir}\n\nIt builds with `dotnet build` (.NET 8 SDK) and includes a GitHub Actions workflow.\n\nOpen the folder?",
                    "Export complete", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
                Process.Start(new ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Export failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
