using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace WpfDesigner;

public enum CodeLanguage { Xaml, CSharp }

/// <summary>Dark VS Code style colors.</summary>
internal static class SyntaxColors
{
    private static SolidColorBrush B(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    public static readonly Brush Background = B("#1E1E1E");
    public static readonly Brush Plain = B("#D4D4D4");
    public static readonly Brush Caret = B("#AEAFAD");
    public static readonly Brush Selection = B("#264F78");
    public static readonly Brush Keyword = B("#569CD6");     // class, public, void ...
    public static readonly Brush Control = B("#C586C0");     // if, for, return ...
    public static readonly Brush Type = B("#4EC9B0");
    public static readonly Brush Method = B("#DCDCAA");
    public static readonly Brush Variable = B("#9CDCFE");    // locals, fields, XAML attribute names
    public static readonly Brush String = B("#CE9178");
    public static readonly Brush Number = B("#B5CEA8");
    public static readonly Brush Comment = B("#6A9955");
    public static readonly Brush Punctuation = B("#808080");
}

/// <summary>
/// Code editor with syntax colors. A transparent TextBox (typing, caret, undo, selection) sits on top of
/// a TextBlock that draws the same text in colors. The colors are rebuilt every time the text changes,
/// including when the program first loads its text.
/// </summary>
public sealed class CodeEditor : Border
{
    private readonly TextBox _box;
    private readonly TextBlock _view;
    private readonly Grid _grid = new() { Background = Brushes.Transparent };
    private readonly ScrollViewer _scroll = new()
    {
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto
    };
    private CodeLanguage _language = CodeLanguage.CSharp;

    public event TextChangedEventHandler? TextChanged;

    public CodeEditor()
    {
        Background = SyntaxColors.Background;
        var font = new FontFamily("Consolas");
        var margin = new Thickness(8);

        _view = new TextBlock
        {
            FontFamily = font, FontSize = 13, Margin = margin,
            Foreground = SyntaxColors.Plain, TextWrapping = TextWrapping.NoWrap,
            IsHitTestVisible = false
        };

        // Bare template so the text sits exactly where the TextBlock draws it (no hidden inner padding).
        var template = (ControlTemplate)XamlReader.Parse(
            "<ControlTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
            "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" TargetType=\"TextBox\">" +
            "<ScrollViewer x:Name=\"PART_ContentHost\" Focusable=\"False\" Background=\"Transparent\" " +
            "HorizontalScrollBarVisibility=\"Hidden\" VerticalScrollBarVisibility=\"Hidden\" />" +
            "</ControlTemplate>");

        _box = new TextBox
        {
            FontFamily = font, FontSize = 13, Margin = margin, Padding = new Thickness(0),
            AcceptsReturn = true, AcceptsTab = false, TextWrapping = TextWrapping.NoWrap,
            Background = Brushes.Transparent, Foreground = Brushes.Transparent,
            CaretBrush = SyntaxColors.Caret, SelectionBrush = SyntaxColors.Selection, SelectionOpacity = 0.7,
            BorderThickness = new Thickness(0), Template = template
        };

        _box.ContextMenu = TextMenu.Create(_box);

        _grid.Children.Add(_view);
        _grid.Children.Add(_box);
        _scroll.Content = _grid;
        Child = _scroll;

        _scroll.ScrollChanged += (_, e) =>
        {
            if (e.ViewportWidthChange == 0 && e.ViewportHeightChange == 0) return;
            _grid.MinWidth = Math.Max(0, _scroll.ViewportWidth);
            _grid.MinHeight = Math.Max(0, _scroll.ViewportHeight);
        };
        _grid.MouseLeftButtonDown += (_, _) => _box.Focus();

        // Tab key -> 4 spaces (a real tab would be drawn with a different width by the TextBlock)
        _box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Tab || Keyboard.Modifiers != ModifierKeys.None) return;
            var start = _box.SelectionStart;
            _box.SelectedText = "    ";
            _box.Select(start + 4, 0);
            e.Handled = true;
        };
        DataObject.AddPastingHandler(_box, (_, e) =>
        {
            if (e.DataObject.GetData(DataFormats.UnicodeText) is string t && t.Contains('\t'))
            {
                var d = new DataObject();
                d.SetData(DataFormats.UnicodeText, t.Replace("\t", "    "));
                e.DataObject = d;
            }
        });

        _box.TextChanged += (_, e) =>
        {
            Highlight();
            TextChanged?.Invoke(this, e);
        };
        Highlight();
    }

    public string Text
    {
        get => _box.Text;
        set => _box.Text = (value ?? "").Replace("\t", "    ");
    }

    public CodeLanguage Language
    {
        get => _language;
        set { _language = value; Highlight(); }
    }

    // ------------------------------------------------------------------ coloring

    private readonly record struct TokenSpan(int Start, int Length, Brush Brush);

    private void Highlight()
    {
        if (_box == null || _view == null) return;
        var text = _box.Text;
        var spans = _language == CodeLanguage.Xaml ? TokenizeXaml(text) : TokenizeCSharp(text);

        _view.Inlines.Clear();
        var pos = 0;
        foreach (var s in spans)
        {
            if (s.Start < pos) continue;
            if (s.Start > pos) AddRun(text.Substring(pos, s.Start - pos), SyntaxColors.Plain);
            AddRun(text.Substring(s.Start, s.Length), s.Brush);
            pos = s.Start + s.Length;
        }
        if (pos < text.Length) AddRun(text.Substring(pos), SyntaxColors.Plain);
    }

    private void AddRun(string s, Brush b)
    {
        if (s.Length == 0) return;
        _view.Inlines.Add(new Run(s.Replace("\r\n", "\n")) { Foreground = b });
    }

    // ---- XAML

    private static readonly Regex XamlRx = new("""
        (?<c><!--[\s\S]*?(?:-->|\z))
        |(?<cd><!\[CDATA\[[\s\S]*?(?:\]\]>|\z))
        |(?<open><\??/?)(?<name>[\w:.\-]+)(?<attrs>(?:"[^"]*"|'[^']*'|[^>"'])*?)(?<end>\??/?>|\z)
        """, RegexOptions.Compiled | RegexOptions.IgnorePatternWhitespace);

    private static readonly Regex XamlAttrRx = new("""
        (?<an>[\w:.\-]+)|(?<eq>=)|(?<av>"[^"]*"?|'[^']*'?)
        """, RegexOptions.Compiled | RegexOptions.IgnorePatternWhitespace);

    private static List<TokenSpan> TokenizeXaml(string text)
    {
        var list = new List<TokenSpan>();
        void Add(Group g, Brush b) { if (g.Success && g.Length > 0) list.Add(new TokenSpan(g.Index, g.Length, b)); }

        foreach (Match m in XamlRx.Matches(text))
        {
            if (m.Groups["c"].Success || m.Groups["cd"].Success)
            {
                list.Add(new TokenSpan(m.Index, m.Length, SyntaxColors.Comment));
                continue;
            }
            Add(m.Groups["open"], SyntaxColors.Punctuation);
            Add(m.Groups["name"], SyntaxColors.Keyword);

            var attrs = m.Groups["attrs"];
            if (attrs.Length > 0)
                foreach (Match a in XamlAttrRx.Matches(attrs.Value))
                {
                    var brush = a.Groups["an"].Success ? SyntaxColors.Variable
                              : a.Groups["eq"].Success ? SyntaxColors.Plain
                              : SyntaxColors.String;
                    list.Add(new TokenSpan(attrs.Index + a.Index, a.Length, brush));
                }
            Add(m.Groups["end"], SyntaxColors.Punctuation);
        }
        return list;
    }

    // ---- C#

    private static readonly Regex CsRx = new(""""
        (?<c>//[^\r\n]*|/\*[\s\S]*?(?:\*/|\z))
        |(?<s>"""[\s\S]*?(?:"""|\z)|(?:\$@|@\$|@)"(?:""|[^"])*(?:"|\z)|\$?"(?:\\.|[^"\\\r\n])*(?:"|\z))
        |(?<ch>'(?:\\.|[^'\\\r\n])'?)
        |(?<n>0[xX][0-9a-fA-F_]+|\d[\d_]*(?:\.\d+)?(?:[eE][+-]?\d+)?[fFdDmMuUlL]{0,2})
        |(?<id>@?[A-Za-z_]\w*)
        """", RegexOptions.Compiled | RegexOptions.IgnorePatternWhitespace);

    private static readonly HashSet<string> ControlKeywords = new()
    {
        "if", "else", "for", "foreach", "while", "do", "switch", "case", "break", "continue", "return",
        "try", "catch", "finally", "throw", "await", "yield", "goto", "using", "lock"
    };

    private static readonly HashSet<string> Keywords = new()
    {
        "namespace", "public", "private", "protected", "internal", "static", "class", "struct", "record",
        "interface", "enum", "void", "int", "string", "bool", "double", "float", "long", "short", "byte",
        "char", "object", "decimal", "uint", "ulong", "ushort", "sbyte", "var", "new", "this", "base",
        "null", "true", "false", "is", "as", "in", "out", "ref", "params", "const", "readonly", "override",
        "virtual", "abstract", "sealed", "partial", "async", "get", "set", "init", "required", "unsafe",
        "typeof", "nameof", "default", "delegate", "event", "operator", "implicit", "explicit", "sizeof",
        "checked", "unchecked", "volatile", "extern", "fixed", "stackalloc", "when", "where", "dynamic",
        "global", "with"
    };

    private static List<TokenSpan> TokenizeCSharp(string text)
    {
        var list = new List<TokenSpan>();
        foreach (Match m in CsRx.Matches(text))
        {
            Brush? brush = null;
            if (m.Groups["c"].Success) brush = SyntaxColors.Comment;
            else if (m.Groups["s"].Success || m.Groups["ch"].Success) brush = SyntaxColors.String;
            else if (m.Groups["n"].Success) brush = SyntaxColors.Number;
            else if (m.Groups["id"].Success) brush = ClassifyIdentifier(text, m);
            if (brush != null) list.Add(new TokenSpan(m.Index, m.Length, brush));
        }
        return list;
    }

    private static Brush ClassifyIdentifier(string text, Match m)
    {
        var word = m.Value.TrimStart('@');
        if (m.Value[0] != '@')
        {
            if (ControlKeywords.Contains(word)) return SyntaxColors.Control;
            if (Keywords.Contains(word)) return SyntaxColors.Keyword;
        }

        var i = m.Index - 1;
        while (i >= 0 && (text[i] == ' ' || text[i] == '\t')) i--;
        var isMember = i >= 0 && text[i] == '.';
        var afterNew = i >= 2 && text[i] == 'w' && text[i - 1] == 'e' && text[i - 2] == 'n'
                       && (i - 3 < 0 || !char.IsLetterOrDigit(text[i - 3]));

        var j = m.Index + m.Length;
        while (j < text.Length && (text[j] == ' ' || text[j] == '\t')) j++;
        var isCall = j < text.Length && text[j] == '(';

        var upper = char.IsUpper(word[0]);
        if (afterNew) return SyntaxColors.Type;
        if (isCall) return SyntaxColors.Method;
        if (isMember) return SyntaxColors.Plain;
        return upper ? SyntaxColors.Type : SyntaxColors.Variable;
    }
}
