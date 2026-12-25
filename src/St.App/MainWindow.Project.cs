using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using St.Authoring.Composing;

namespace St.App;

public partial class MainWindow
{
    private void WhenShown(Action action)
    {
        if (IsVisible) action();
        else Opened += Once;
        void Once(object? sender, EventArgs e)
        {
            Opened -= Once;
            action();
        }
    }

}
