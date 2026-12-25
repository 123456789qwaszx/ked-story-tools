using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Ked.Presentation.Core;
using St.Authoring.Settings;

namespace St.App.Tests;

public class ReviewTests
{
    private const string Script = """
        title: Intro
        ---
        <<at in slot s1>>
        <<at in cast s1 dain a 03>>
        <<at in fade_in s1>>
        <<at start shot_dolly 2>>
        다인: [beat=in/]수레는 곧 옵니다. #line:a
        <<at start face s1 04>>
        다인: 손님이 물으면 곧 온다고만 하세요. #line:b
        ===
        title: Next
        ---
        마루: 가만히 기다리기만 하라고요? #line:c
        ===
        """;

    private static void Click(MainWindow window, Control control)
    {
        var at = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        NarrowTests.Settle(window);
    }

    [Fact]
    public void 번호와_단축키로_표시하고_작업_상태와_함께_거른다()
    {
        HeadlessUi.Run(() =>
        {
            string dir = Directory.CreateTempSubdirectory("st-mark-").FullName;
            string path = Path.Combine(dir, "a.yarn");
            string settings = Path.Combine(dir, "settings.json");
            File.WriteAllText(path, Script);
            MainWindow window = new(settings) { Width = 420, Height = 820 };
            try
            {
                window.Show();
                window.OpenPath(dir);
                NarrowTests.Settle(window);
                window.SetContinuousView(true);
                NarrowTests.Settle(window);
                var number = window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "002");
                Click(window, number);
                Assert.Equal("a", window.SelectedLine!.Id);
                Assert.True(window.SelectLine("b"));
                var b = window.SelectedLine!;
                Assert.True(window.MarkFor(b).Starred);
                window.SetWork(b, WorkState.Review);
                Assert.True(window.SelectLine("c"));
                Assert.True(window.PressKey(Key.B, KeyModifiers.Control));
                window.SetWork(window.SelectedLine!, WorkState.Done);
                Assert.True(window.SelectLine("a"));
                window.SetMarkFilter(true, WorkState.Review);
                Assert.Equal("거르기 2 ▾", window.FilterText);
                Assert.Equal(new[] { "a", "b" }, window.StepLines.Select(l => l.Id));
                window.SearchFor("다인");
                Assert.Equal("b", Assert.Single(window.SearchResults).Line.Id);
                window.Close();
                Assert.Equal(Script, File.ReadAllText(path));
                File.WriteAllText(path, Script.Replace("---\n", "---\n\n"));
                window = new MainWindow(settings);
                window.Show();
                window.OpenPath(dir);
                NarrowTests.Settle(window);
                Assert.True(window.SelectLine("b"));
                Assert.Equal(new LineMark(true, WorkState.Review), window.MarkFor(window.SelectedLine!));
                window.ToggleStar(window.SelectedLine!);
                window.SetWork(window.SelectedLine!, WorkState.None);
                Assert.Single(ToolSettings.Load(settings).LineMarks);
            }
            finally
            {
                window.Close();
                Directory.Delete(dir, true);
            }
        });
    }

    [Fact]
    public void 마지막_변경은_다른_에피소드의_숨긴_트랙까지_선택하고_다시_읽으면_갱신된다()
    {
        HeadlessUi.Run(() =>
        {
            string dir = Directory.CreateTempSubdirectory("st-stage-").FullName;
            string path = Path.Combine(dir, "a.yarn");
            File.WriteAllText(path, Script);
            MainWindow window = new(Path.Combine(dir, "settings.json")) { Width = 420, Height = 880 };
            try
            {
                window.Show();
                window.OpenPath(dir);
                NarrowTests.Settle(window);
                window.SetKinds(CommandKind.Camera);
                window.SelectLine("c");
                window.SetStageOpen(true);
                window.SetStageMode(MainWindow.StageView.All);
                window.SetTimelineHeight(540);
                NarrowTests.Settle(window);
                Assert.Contains(window.ShownStage, r => r.Find("표정")?.Value == "04");
                var link = window.GetVisualDescendants().OfType<Button>()
                    .SelectMany(b => b.ContextMenu?.Items.OfType<MenuItem>() ?? [])
                    .Single(m => m.Header is string label && label.Contains("002줄 · face"));
                link.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
                NarrowTests.Settle(window);
                Assert.Equal("b", window.SelectedLine?.Id);
                Assert.Equal("b/start/expression/0", window.PickedCommand?.ToString());
                Assert.Equal(Script, File.ReadAllText(path));
                File.WriteAllText(path, Script.Replace("face s1 04", "face s1 07"));
                window.RefreshFromDisk();
                Assert.Contains(window.ShownStage, r => r.Find("표정")?.Value == "07");
                window.SetStageOpen(false);
                Assert.Empty(window.ShownStage);
            }
            finally
            {
                window.Close();
                Directory.Delete(dir, true);
            }
        });
    }
}
