using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Ellipse = System.Windows.Shapes.Ellipse;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace WpfDesigner.Core;

public sealed record ToolInfo(string Name, string Category, Func<FrameworkElement> Create);

public static class ElementFactory
{
    // Keep entries of the same category contiguous: the toolbox groups in list order.
    public static readonly IReadOnlyList<ToolInfo> Tools = new List<ToolInfo>
    {
        new("Button", "Common", () => new Button { Content = "Button", Width = 100, Height = 30 }),
        new("ToggleButton", "Common", () => new ToggleButton { Content = "Toggle", Width = 100, Height = 30 }),
        new("Label", "Common", () => new Label { Content = "Label" }),
        new("TextBlock", "Common", () => new TextBlock { Text = "TextBlock" }),
        new("TextBox", "Common", () => new TextBox { Text = "TextBox", Width = 120, Height = 26 }),
        new("TextBox (multiline)", "Common", () => new TextBox
        {
            Text = "Multiline text", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Width = 180, Height = 80
        }),
        new("CheckBox", "Common", () => new CheckBox { Content = "CheckBox" }),
        new("RadioButton", "Common", () => new RadioButton { Content = "RadioButton" }),

        new("ComboBox", "Lists", () => Items(new ComboBox { Width = 120, Height = 26 }, "Item")),
        new("ListBox", "Lists", () => Items(new ListBox { Width = 120, Height = 90 }, "Item")),
        new("ListView", "Lists", () => Items(new ListView { Width = 140, Height = 100 }, "Item")),
        new("TreeView", "Lists", () => Items(new TreeView { Width = 140, Height = 120 }, "Node")),
        new("DataGrid", "Lists", () => new DataGrid { Width = 300, Height = 150 }),

        new("Slider", "Range", () => new Slider { Minimum = 0, Maximum = 100, Value = 30, Width = 150, Height = 24 }),
        new("ProgressBar", "Range", () => new ProgressBar { Minimum = 0, Maximum = 100, Value = 40, Width = 150, Height = 18 }),

        new("PasswordBox", "Input", () => new PasswordBox { Width = 120, Height = 26 }),
        new("DatePicker", "Input", () => new DatePicker { Width = 120, Height = 26 }),
        new("Calendar", "Input", () => new Calendar()),

        new("GroupBox", "Containers", () => new GroupBox { Header = "GroupBox", Width = 180, Height = 110 }),
        new("Expander", "Containers", () => new Expander { Header = "Expander", Width = 180, Height = 100 }),
        new("TabControl", "Containers", () => Items(new TabControl { Width = 220, Height = 140 }, "Tab", 2)),
        new("Border", "Containers", () => new Border
        {
            Width = 120, Height = 60, Background = Brushes.WhiteSmoke,
            BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1)
        }),

        new("Image", "Media", () => new Image { Width = 120, Height = 90 }),

        new("Rectangle", "Shapes", () => new Rectangle
        {
            Width = 100, Height = 60, Fill = Brushes.LightSkyBlue, Stroke = Brushes.SteelBlue, StrokeThickness = 1
        }),
        new("Ellipse", "Shapes", () => new Ellipse
        {
            Width = 80, Height = 80, Fill = Brushes.LightSkyBlue, Stroke = Brushes.SteelBlue, StrokeThickness = 1
        }),
        new("Separator", "Shapes", () => new Separator { Width = 150, Height = 4 }),
    };

    private static T Items<T>(T c, string prefix, int count = 3) where T : ItemsControl
    {
        for (var i = 1; i <= count; i++)
        {
            var text = $"{prefix} {i}";
            c.Items.Add(c switch
            {
                TabControl => new TabItem { Header = text },
                TreeView => new TreeViewItem { Header = text },
                _ => (object)text
            });
        }
        return c;
    }

    public static ToolInfo? Find(string name) => Tools.FirstOrDefault(t => t.Name == name);

    public static string NextName(Panel parent, string typeName)
    {
        var baseName = char.ToLowerInvariant(typeName[0]) + typeName[1..];
        var used = new HashSet<string>(parent.Children.OfType<FrameworkElement>().Select(e => e.Name));
        for (var i = 1; ; i++)
        {
            var n = baseName + i;
            if (!used.Contains(n)) return n;
        }
    }
}
