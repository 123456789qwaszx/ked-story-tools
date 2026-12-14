using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using St.TestSupport;

namespace St.App.Tests;

public class StageDockTests
{
    private const string Script = """
        title: T
        ---
        <<at in slot s1>>
        <<at in cast s1 dain a 03>>
        <<at in fade_in s1>>
        <<at in bg_spawn bg road>>
        다인: [beat=in/]첫 줄입니다. #line:a
        <<at start face s1 04>>
        <<at start shot_dolly 2>>
        다인: 두 번째 줄입니다. #line:b
        다인: 세 번째 줄입니다. #line:c
        ===
        """;

    private static void Run(Action<MainWindow, string> check)
    {
        HeadlessUi.Run(() =>
        {
            string root = FakeAssets.Project("st-stage-ui-");
            string path = FakeAssets.Text(root, "scripts/a.yarn", Script);
            FakeAssets.Png(root, "assets/portraits/dain/a/04.png", 166, 184, FakeAssets.Person(25, 200, 4));
            FakeAssets.Png(root, "assets/backgrounds/road.png", 192, 108, FakeAssets.Landscape(80));
            MainWindow window = new(Path.Combine(root, "settings.json")) { Width = 420, Height = 880 };
            try
            {
                window.Show();
                window.OpenPath(Path.GetDirectoryName(path)!);
                window.SetTimelineHeight(460);
                window.SelectLine("b");
                NarrowTests.Settle(window);
                check(window, path);
            }
            finally
            {
                window.Close();
                Directory.Delete(root, true);
            }
        });
    }

    [Fact]
    public void 하단_전환은_대사_영역을_유지하고_직전_탭으로_돌아간다()
    {
        Run((w, _) =>
        {
            var bounds = w.LineScroll.Bounds;
            w.SetStepListOpen(true);
            Assert.True(w.ShownStepRows > 0);
            Assert.True(w.PressKey(Key.F7, KeyModifiers.None));
            NarrowTests.Settle(w);
            Assert.Equal(bounds, w.LineScroll.Bounds);
            Assert.Equal(MainWindow.StageView.Changes, w.StageMode);
            Assert.Equal(new[] { "dain", "카메라" }, w.ShownStage.Select(r => r.Target));
            Assert.True(w.PressKey(Key.F7, KeyModifiers.None));
            Assert.True(w.StepListOpen);
            w.SetTimelineCollapsed(true);
            Assert.True(w.PressKey(Key.F7, KeyModifiers.None));
            Assert.False(w.TimelineCollapsed);
            w.SelectLine("c");
            Assert.Empty(w.ShownStage);
            w.SetStageMode(MainWindow.StageView.Visible);
            Assert.Equal("s1", Assert.Single(w.ShownStage).Slot);
            w.SetStageMode(MainWindow.StageView.All);
            Assert.Equal(3, w.ShownStage.Count);
            NarrowTests.Settle(w);
            Assert.Equal(3, w.GetVisualDescendants().OfType<Button>().Count(b => b.Content is Image));
        });
    }

    [Fact]
    public void 이어받은_표정_그림은_현재_줄에만_새로_넣고_취소할_수_있다()
    {
        Run((w, path) =>
        {
            w.SelectLine("c");
            w.SetStageOpen(true);
            w.SetStageMode(MainWindow.StageView.Visible);
            NarrowTests.Settle(w);
            var face = w.GetVisualDescendants().OfType<Button>().Single(b => b.Content is Image { Width: 48, Height: 48 });
            var center = face.TranslatePoint(new Point(face.Bounds.Width / 2, face.Bounds.Height / 2), w)!.Value;
            w.MouseDown(center, MouseButton.Left);
            w.MouseUp(center, MouseButton.Left);
            NarrowTests.Settle(w);
            var draft = Assert.Single(w.Pending);
            Assert.Equal("face", draft.Spec.Name);
            Assert.Equal("start", draft.Anchor);
            Assert.Equal(new[] { "s1", "04" }, draft.Values.Take(2));
            Assert.Equal(Script, File.ReadAllText(path));
            w.FillPending(0, 1, "05");
            Assert.True(w.InsertPending()!.Changed);
            string updated = File.ReadAllText(path);
            Assert.Contains("<<at start face s1 04>>", updated);
            Assert.True(updated.IndexOf("<<at start face s1 05>>", StringComparison.Ordinal) > updated.IndexOf("#line:b", StringComparison.Ordinal));
            Assert.True(w.Undo());
            Assert.Equal(Script, File.ReadAllText(path));
        });
    }

    [Fact]
    public void 낱말을_고르면_새_앵커와_슬롯을_함께_준비한다()
    {
        Run((w, path) =>
        {
            w.SetStageOpen(true);
            Assert.True(w.ClickWord(1));
            var size = w.ShownStage.Single(r => r.Slot == "s1").Find("크기")!;
            Assert.True(w.AddStageProperty(size));
            var draft = Assert.Single(w.Pending);
            Assert.Equal("focus_scale", draft.Spec.Name);
            Assert.Equal("s1", draft.Values[0]);
            Assert.NotNull(w.FreshBeat);
            Assert.Equal(w.FreshBeat, draft.Anchor);
            Assert.Equal(Script, File.ReadAllText(path));
        });
    }
}
