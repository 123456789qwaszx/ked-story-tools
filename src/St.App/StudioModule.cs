#if K05_MODULE
using Avalonia;
using Avalonia.Controls;
using Ked.Presentation.Core;
using Ked.Studio.Contract;
using St.App.Views;
using St.Authoring.Editing;
using St.Authoring.Composing;
using St.Authoring.Reading;
using St.Authoring.Settings;

namespace St.App;

public sealed class StudioModule : IModule<Control>, IStagingComposer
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

    public Composition Compose(Project draft)
    {
        string staging = Path.Combine(draft.StoryFolder, "staging");
        var settings = ComposeSettings.Load(staging);
        string game = Path.Combine(draft.Root, "game", "story", draft.Story!);
        if (settings == null || settings.GameFolder(staging) != game ||
            settings.DialogueFolder(staging) != Path.Combine(draft.StoryFolder, "exported", "yarn"))
            throw new InvalidDataException("작품 안의 표준 합성 경로를 확인하세요.");

        var plan = ComposeFolder.Run(staging, settings, dryRun: true, specs: StageCommandSpecTable.Default);
        if (!plan.Result.Ok) throw new InvalidDataException(plan.Result.Errors.First());
        if (plan.Result.Notes.FirstOrDefault(n => n.BeatsMoved) is { } lost)
            throw new InvalidDataException($"{lost.LineId} · 말 도중 박자의 위치를 연출 도구에서 검토하세요.");

        var held = plan.Files.Where(f => f.Change == FileChange.Held).Select(f => f.Name).ToArray();
        if (held.Length > 0)
        {
            var differences = held.Select(name => Compare(name, File.ReadAllText(Path.Combine(game, name)),
                plan.Result.Game[name] ?? ""));
            return new(held, string.Join("\n", differences), []);
        }

        var run = ComposeFolder.Run(staging, settings, specs: StageCommandSpecTable.Default);
        if (!run.Result.Ok || run.Held) throw new InvalidDataException("합성 결과가 바뀌었습니다. 다시 확인하세요.");
        return new([], null, run.Result.Notes.Where(n => n.Kind == LineNoteKind.Review)
            .Select(n => n.LineId).ToArray());
    }

    private static string Compare(string name, string old, string next)
    {
        string[] left = old.ReplaceLineEndings("\n").Split('\n');
        string[] right = next.ReplaceLineEndings("\n").Split('\n');
        var changes = new List<string>();
        for (int i = 0; i < Math.Max(left.Length, right.Length); i++)
        {
            var current = left.ElementAtOrDefault(i);
            var composed = right.ElementAtOrDefault(i);
            if (current == composed) continue;
            if (changes.Count == 12)
            {
                changes.Add("이후에도 차이가 있습니다. 전체 파일을 독립판에서 확인하세요.");
                break;
            }
            changes.Add($"{i + 1}행 · 현재  {current ?? "(없음)"}\n합성  {composed ?? "(없음)"}");
        }
        return name + " · " + (changes.Count == 0 ? "줄바꿈 또는 인코딩 차이" : string.Join("\n", changes));
    }

    private sealed class Timeline : IView<Control>, ILinePosition
    {
        private readonly TimelineView _timeline = new() { IsHitTestVisible = false };
        private readonly ComboBox _lines;
        private readonly LibraryLine[] _source;
        public Control Body { get; }
        public bool ReadOnly => true;
        public string? CurrentLine => _lines.SelectedIndex >= 0 ? _source[_lines.SelectedIndex].Id : null;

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
                state.Text = info.Problem ?? $"{info.Label} · 목록은 연출 기준 문구입니다. 미리보기는 합성본을 사용하며 이어하기는 바뀌지 않습니다.";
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
