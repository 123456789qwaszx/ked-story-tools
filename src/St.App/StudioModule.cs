#if K05_MODULE
using Avalonia;
using Avalonia.Controls;
using Ked.Presentation.Core;
using Ked.Studio.Contract;
using St.App.Views;
using St.Authoring.Editing;
using St.Authoring.Reading;
using St.Authoring.Settings;

namespace St.App;

public sealed class StudioModule : IModule<Control>
{
    public Tool Tool => Tool.Tools;
    public IView<Control> Open(Project project, Action<Change> notify, PlayerPort player)
    {
        var folder = Path.Combine(project.StoryFolder, "staging");
        if (!Directory.Exists(folder)) throw new InvalidDataException("독립판에서 연출 층을 먼저 확인하세요.");
        var library = ScriptLibrary.Open(folder);
        if (library.Problems.Count != 0) throw new InvalidDataException(library.Problems[0]);
        return new Timeline(library.StoryLines.Select(place => place.Line).ToArray(), player);
    }

    private sealed class Timeline : IView<Control>
    {
        private readonly TimelineView _timeline = new() { IsHitTestVisible = false };
        private readonly ComboBox _lines;
        private readonly LibraryLine[] _source;
        public Control Body { get; }
        public bool ReadOnly => true;

        public Timeline(LibraryLine[] lines, PlayerPort player)
        {
            if (lines.Length == 0) throw new InvalidDataException("표시할 연출 줄이 없습니다.");
            _source = lines;
            _lines = new ComboBox
            {
                ItemsSource = lines.Select(l => $"{l.Id}   {l.Read.Speaker}   {l.Read.Body}").ToList(),
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, Margin = new Thickness(8)
            };
            _lines.SelectionChanged += (_, _) => Show();
            _lines.SelectedIndex = 0;
            DockPanel.SetDock(_lines, Dock.Top);
            var preview = new Button { Content = "이 줄 미리보기" };
            var state = new TextBlock { VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                TextWrapping = Avalonia.Media.TextWrapping.Wrap, Margin = new Thickness(10, 0) };
            var bar = new DockPanel { Margin = new Thickness(8, 0, 8, 8), Children = { preview, state } };
            DockPanel.SetDock(bar, Dock.Top);
            preview.Loaded += (_, _) =>
            {
                var info = player.Inspect();
                preview.IsEnabled = info.Problem == null;
                state.Text = info.Problem ?? $"{info.Label} · 기존 재생이 끝납니다. 이어하기는 바뀌지 않습니다.";
            };
            preview.Click += (_, _) =>
            {
                int index = _lines.SelectedIndex;
                state.Text = index >= 0 && _source[index].Id is { Length: > 0 } id
                    ? player.Send(new PreviewLine(id)).Message
                    : "줄 ID를 확인한 뒤 미리보기를 실행하세요.";
            };
            Body = new DockPanel { Children = { _lines, bar, new ScrollViewer { Content = _timeline } } };
        }

        private void Show()
        {
            if (_lines.SelectedIndex < 0) return;
            var line = _source[_lines.SelectedIndex];
            var data = LineTimeline.Build(line.Read, MainWindow.DirectorKinds.ToHashSet(),
                new TypewriterPacing { UnitsPerSecond = ToolSettings.DefaultTypewriterSpeed },
                MotionLibrary.Load(line.File.Script.Path));
            _timeline.Show(data, MainWindow.DirectorKinds.Where(k => data.Bars.Any(b => b.Kind == k)).ToArray(),
                new HashSet<CommandAddress>());
        }

        public bool Activate(Target? target)
        {
            if (target == null) return true;
            if (target is not { Line: { } id, Resource: null }) return false;
            var index = Array.FindIndex(_source, l => l.Id == id);
            if (index < 0 || Array.FindLastIndex(_source, l => l.Id == id) != index) return false;
            _lines.SelectedIndex = index;
            return true;
        }
        public ViewState Deactivate() => new();
        public bool TryClose(CloseChoice choice, CancellationToken cancellation) =>
            choice != CloseChoice.Cancel && !cancellation.IsCancellationRequested;
        public void Dispose() { }
    }
}
#endif
