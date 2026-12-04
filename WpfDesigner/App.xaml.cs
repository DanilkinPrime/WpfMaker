using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace WpfDesigner;

public partial class App : Application
{
    public App()
    {
        // An exception in an event handler (a right click, say) must never take the whole designer down:
        // show what happened and keep running.
        DispatcherUnhandledException += (_, e) =>
        {
            e.Handled = true;
            MessageBox.Show(e.Exception.ToString(), "Unexpected error (the designer keeps running)",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        };

        // Every editable TextBox of the designer gets a small, explicit right-click menu instead of the
        // built-in one (which does not cope with the bare template used by the code editor).
        EventManager.RegisterClassHandler(typeof(TextBox), FrameworkElement.LoadedEvent,
            new RoutedEventHandler((s, _) =>
            {
                if (s is TextBox { IsHitTestVisible: true, ContextMenu: null } tb)
                    tb.ContextMenu = TextMenu.Create(tb);
            }));
    }
}

/// <summary>Cut / Copy / Paste / Select all, wired straight to the text box.</summary>
internal static class TextMenu
{
    public static ContextMenu Create(TextBox target)
    {
        var menu = new ContextMenu();
        void Add(ICommand cmd) =>
            menu.Items.Add(new MenuItem { Command = cmd, CommandTarget = target });

        Add(ApplicationCommands.Cut);
        Add(ApplicationCommands.Copy);
        Add(ApplicationCommands.Paste);
        menu.Items.Add(new Separator());
        Add(ApplicationCommands.SelectAll);
        return menu;
    }
}
