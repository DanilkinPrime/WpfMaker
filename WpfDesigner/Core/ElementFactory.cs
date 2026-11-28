using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Ellipse = System.Windows.Shapes.Ellipse;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace WpfDesigner.Core;

public sealed record ToolInfo(string Name, string Category, Func<FrameworkElement> Create);

public static class ElementFactory
{
    public static readonly IReadOnlyList<ToolInfo> Tools = new List<ToolInfo>
    {
        new("Button", "Common", () => new Button { Content = "Button", Width = 100, Height = 30 }),
        new("Label", "Common", () => new Label { Content = "Label" }),
        new("TextBlock", "Common", () => new TextBlock { Text = "TextBlock" }),
        new("TextBox", "Common", () => new TextBox { Text = "TextBox", Width = 120, Height = 26 }),
        new("CheckBox", "Common", () => new CheckBox { Content = "CheckBox" }),
        new("RadioButton", "Common", () => new RadioButton { Content = "RadioButton" }),
        new("ComboBox", "Lists", () => Items(new ComboBox { Width = 120, Height = 26 })),
        new("ListBox", "Lists", () => Items(new ListBox { Width = 120, Height = 90 })),
        new("Slider", "Range", () => new Slider { Minimum = 0, Maximum = 100, Value = 30, Width = 150, Height = 24 }),
        new("ProgressBar", "Range", () => new ProgressBar { Minimum = 0, Maximum = 100, Value = 40, Width = 150, Height = 18 }),
        new("PasswordBox", "Input", () => new PasswordBox { Width = 120, Height = 26 }),
        new("DatePicker", "Input", () => new DatePicker { Width = 120, Height = 26 }),
        new("GroupBox", "Containers", () => new GroupBox { Header = "GroupBox", Width = 180, Height = 110 }),
        new("Border", "Containers", () => new Border
        {
            Width = 120, Height = 60, Background = Brushes.WhiteSmoke,
            BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1)
        }),
        new("Rectangle", "Shapes", () => new Rectangle
        {
            Width = 100, Height = 60, Fill = Brushes.LightSkyBlue, Stroke = Brushes.SteelBlue, StrokeThickness = 1
        }),
        new("Ellipse", "Shapes", () => new Ellipse
        {
            Width = 80, Height = 80, Fill = Brushes.LightSkyBlue, Stroke = Brushes.SteelBlue, StrokeThickness = 1
        }),
    };

    private static T Items<T>(T c) where T : ItemsControl
    {
        c.Items.Add("Item 1");
        c.Items.Add("Item 2");
        c.Items.Add("Item 3");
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
