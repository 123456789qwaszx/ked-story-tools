using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using St.App.Views;

namespace St.App;

public partial class MainWindow
{
    private readonly Grid _lineAndFields = new() { RowDefinitions = new RowDefinitions("*,0") };
    private readonly DockPanel _inline = new() { IsVisible = false, Background = Palette.Panel };
    private readonly TextBlock _inlineHeading = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _anchorHint = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxLines = 2 };
    private bool? _preferInline;
    internal bool InlineOpen => _inline.IsVisible;
    internal string? AnchorHint => _anchorHint.Text;

    private Grid BuildLineAndFields()
    {
        Button detach = new() { Content = "창으로", Classes = { "small" } };
        detach.Click += (_, _) => DockFields(false);
        Button hide = new() { Content = "숨기기 F4", Classes = { "small" } };
        hide.Click += (_, _) => SetConsoleOpen(false);
        DockPanel.SetDock(hide, Dock.Right);
        DockPanel.SetDock(detach, Dock.Right);
        Border bar = new()
        {
            Padding = new Thickness(8, 4), Background = Palette.TopBar,
            Child = new DockPanel { Children = { hide, detach, _inlineHeading } }
        };
        DockPanel.SetDock(bar, Dock.Top);
        _inline.Children.Add(bar);
        Grid.SetRow(_inline, 1);
        _lineAndFields.Children.Add(LineScroll);
        _lineAndFields.Children.Add(_inline);
        return _lineAndFields;
    }

    // 같은 입력 컨트롤을 옮긴다. 미확정 값과 실행 취소 이력을 재생성하지 않는다.
    internal void DockFields(bool dock)
    {
        SetConsoleOpen(false);
        _preferInline = dock;
        SetConsoleOpen(true);
    }

    private void ShowInline(bool show)
    {
        if (show == InlineOpen) return;
        _inline.IsVisible = show;
        _inspector.Margin = show ? new Thickness(10, 3) : new Thickness(14);
        _inspector.Spacing = show ? 3 : 8;
        _lineAndFields.RowDefinitions[0].MinHeight = show ? ScriptMin : 0;
        _lineAndFields.RowDefinitions[1].Height = show ? new GridLength(ContinuousView ? 1.25 : 4.5, GridUnitType.Star) : new GridLength(0);
        if (show)
        {
            if (_consoleScroll.Parent is Panel parent) parent.Children.Remove(_consoleScroll);
            _consoleScroll.Content = _inspector;
            _inline.Children.Add(_consoleScroll);
        }
        else
        {
            _inline.Children.Remove(_consoleScroll);
            if (_console?.Content is DockPanel panel) panel.Children.Add(_consoleScroll);
        }
        _revealLine = true;
        ApplyTimelineRow();
    }

    private void RefreshAnchorHint()
    {
        int? index = _pickedWord;
        if (index == null && CurrentAnchor is { } anchor &&
            ShownBeats?.Beats.FirstOrDefault(b => b.Movable && b.Name == anchor) is { } beat)
            index = St.Authoring.Composing.BeatWords.WordAt(ShownWords, beat.Position)?.Index;
        string where = AddLinkTarget() ?? "";
        if (index is int i && i >= 0 && i < ShownWords.Count)
        {
            var word = ShownWords[i];
            var matches = ShownWords.Where(w => w.Label == word.Label).ToList();
            string order = matches.Count > 1 ? $"{matches.IndexOf(word) + 1}/{matches.Count} · " : "";
            string before = i > 0 ? ShownWords[i - 1].Label + " " : "";
            string after = i + 1 < ShownWords.Count ? " " + ShownWords[i + 1].Label : "";
            where = $"{order}{before}「{word.Label}」{after}";
            if (matches.Count > 1) ConsoleTitle = order + ConsoleTitle;
        }
        _anchorHint.Text = where;
        _anchorHint.IsVisible = where.Length > 0;
        _inlineHeading.Text = ConsoleTitle;
        ToolTip.SetTip(_inlineHeading, where);
    }
}
