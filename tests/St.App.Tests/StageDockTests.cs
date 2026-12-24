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

    [Fact]
    public void 현재_표정은_수정하고_이전_값은_추가하며_초안을_보존한다()
    {
        Run((w, path) =>
        {
            w.SetStageOpen(true);
            var face = w.ShownStage.Single(r => r.Slot == "s1").Find("표정")!;
            Assert.True(w.AddStageProperty(face));
            Assert.Equal(face.Address, w.PickedCommand);
            Assert.Empty(w.Pending);
            Assert.Equal(Script, File.ReadAllText(path));
            w.SelectLine("c");
            var inherited = w.ShownStage.Single(r => r.Slot == "s1").Find("표정")!;
            Assert.True(w.AddStageProperty(inherited));
            w.FillPending(0, 1, "08");
            Assert.True(w.AddStageProperty(inherited));
            Assert.Equal("08", w.Pending[0].Values[1]);
            Assert.True(w.AddFromCatalog("face"));
            Assert.Equal("08", w.Pending[0].Values[1]);
            var changed = Script.Replace("face s1 04", "face s1 07", StringComparison.Ordinal);
            File.WriteAllText(path, changed);
            Assert.Null(w.InsertPending());
            Assert.Equal(changed, File.ReadAllText(path));
            Assert.True(w.RefreshFromDisk());
            Assert.Empty(w.Pending);
        });
    }

    [Theory]
    [InlineData(420, 560)]
    [InlineData(420, 750)]
    [InlineData(960, 600)]
    [InlineData(1440, 900)]
    public void 객체_표에서_슬롯과_속성을_볼_수_있다(int width, int height)
    {
        Run((w, _) =>
        {
            w.Width = width;
            w.Height = height;
            w.SetTimelineHeight(235);
            w.SetStageOpen(true);
            NarrowTests.Settle(w);
            var scroll = w.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "ObjectProperties");
            Assert.True(scroll.Bounds.Width > 100);
            Assert.True(scroll.Extent.Width > scroll.Viewport.Width);
            RenderShots.Save(w, $"objects-{width}-{height}");
            scroll.Offset = new Vector(scroll.Extent.Width, 0);
            NarrowTests.Settle(w);
            Assert.True(scroll.Offset.X > 0);
        });
    }

    [Fact]
    public void 바늘_시점에_빈_자리의_배역을_지정한다()
    {
        Run((w, path) =>
        {
            File.WriteAllText(path, Script.Replace("<<at in slot s1>>", "<<at in slot empty>>\n<<at in slot s1>>", StringComparison.Ordinal));
            w.RefreshFromDisk();
            w.ShowPlayhead(0.1f);
            w.SetStageOpen(true);
            var empty = w.ShownStage.Single(r => r.Slot == "empty");
            Assert.True(w.AddStageProperty(empty.Find("배역")!));
            var pending = Assert.Single(w.Pending);
            Assert.Equal("cast", pending.Spec.Name);
            Assert.Equal("empty", pending.Values[0]);
            w.FillPending(0, 1, "dain");
            Assert.True(w.InsertPending()!.Changed);
            Assert.Contains("pause 0.1s", File.ReadAllText(path));
            Assert.True(w.Undo());
        });
    }

    [Fact]
    public void 빈_자리_다섯_개와_같은_시각의_표정을_구분한다()
    {
        Run((w, path) =>
        {
            var script = Script.Replace("<<at in slot s1>>",
                string.Join("\n", Enumerable.Range(1, 6).Select(i => $"<<at in slot s{i}>>")), StringComparison.Ordinal)
                .Replace("<<at start face s1 04>>", "<<at start face s1 04>>\n<<at start face s1 05>>", StringComparison.Ordinal);
            File.WriteAllText(path, script);
            w.RefreshFromDisk();
            w.SelectLine("b");
            w.SetStageOpen(true);
            NarrowTests.Settle(w);
            Assert.Equal(5, w.ShownStage.Count(r => r.Target == "빈 슬롯"));
            RenderShots.Save(w, "objects-five");
            var face = w.ShownStage.Single(r => r.Slot == "s1").Find("표정")!;
            Assert.False(w.AddStageProperty(face));
            Assert.Empty(w.Pending);
            w.PickCommand(face.Address!.Value);
            Assert.True(w.AddStageProperty(face));
            Assert.Equal(face.Address, w.PickedCommand);
            Assert.Equal(script, File.ReadAllText(path));
        });
    }

    [Fact]
    public void 객체_선택은_편집과_줄_이동을_따라가고_다른_종류에는_입력하지_않는다()
    {
        Run((w, path) =>
        {
            w.SetStageOpen(true);
            w.SelectObject(w.ShownStage.Single(r => r.Slot == "s1"));
            NarrowTests.Settle(w);
            RenderShots.Save(w, "selected");
            w.SetStageOpen(false);
            Assert.Equal("s1", w.SelectedSlot);
            var full = w.ShownTimeline!;
            Assert.Equal("face", full.Bars.Single(b => full.ObjectBars!.Contains(b.Address)).Name);
            NarrowTests.Settle(w);
            RenderShots.Save(w, "highlight");
            w.SetObjectMode(MainWindow.ObjectView.Only);
            Assert.Equal("face", Assert.Single(w.ShownTimeline!.Bars).Name);
            Assert.Equal(full.End, w.ShownTimeline.End);
            w.SetObjectMode(MainWindow.ObjectView.All);
            Assert.Equal(full.Bars.Count, w.ShownTimeline!.Bars.Count);
            Assert.Equal(Script, File.ReadAllText(path));
            w.SelectLine("c");
            foreach (var name in new[] { "slot", "bg_spawn", "bg_sprite", "actor", "portrait", "shot_focus", "stage_dim" })
            {
                Assert.True(w.QuickAdd(name), name);
                Assert.DoesNotContain("s1", Assert.Single(w.Pending).Values);
            }
            Assert.True(w.QuickAdd("face"));
            Assert.Equal("s1", Assert.Single(w.Pending).Values[0]);
            w.FillPending(0, 1, "08");
            Assert.True(w.InsertPending()!.Changed);
            Assert.Contains("face s1 08", File.ReadAllText(path));
            Assert.True(w.QuickAdd("motion"));
            Assert.Equal("s1", Assert.Single(w.Pending).Values[0]);
            w.SelectObject(null);
            Assert.True(w.QuickAdd("pose"));
            Assert.Empty(Assert.Single(w.Pending).Values[0]);
        });
    }

    [Fact]
    public void 같은_배우의_다른_자리와_재선언을_구별한다()
    {
        Run((w, path) =>
        {
            var script = Script.Replace("<<at in slot s1>>",
                "<<at in slot s2>>\n<<at in cast s2 dain>>\n<<at in actor hero s2>>\n<<at in slot s1>>", StringComparison.Ordinal)
                .Replace("<<at start shot_dolly 2>>", "<<at start face hero 06>>\n<<at start shot_dolly 2>>", StringComparison.Ordinal)
                .Replace("다인: 세 번째", "<<at start slot s2>>\n다인: 세 번째", StringComparison.Ordinal);
            File.WriteAllText(path, script);
            w.RefreshFromDisk();
            w.SelectLine("b");
            w.SetStageOpen(true);
            var second = w.ShownStage.Single(r => r.Slot == "s2");
            w.SelectObject(second);
            w.SetObjectMode(MainWindow.ObjectView.Only);
            Assert.Equal(second.Find("표정")!.Address, Assert.Single(w.ShownTimeline!.Bars).Address);
            Assert.True(w.QuickAdd("emoji"));
            Assert.Equal("s2", Assert.Single(w.Pending).Values[0]);
            w.SelectLine("c");
            Assert.Null(w.SelectedSlot);
            Assert.True(w.QuickAdd("cast"));
            Assert.Empty(Assert.Single(w.Pending).Values[0]);
            Assert.Equal(script, File.ReadAllText(path));
        });
    }

    [Fact]
    public void 미래의_슬롯을_앞선_앵커에_주입하지_않는다()
    {
        Run((w, path) =>
        {
            File.WriteAllText(path, Script.Replace("<<at start face", "<<at end slot later>>\n<<at start face", StringComparison.Ordinal));
            w.RefreshFromDisk();
            w.SelectLine("b");
            w.SetStageOpen(true);
            w.SelectObject(w.ShownStage.Single(r => r.Slot == "later"));
            Assert.True(w.QuickAdd("cast"));
            Assert.Empty(Assert.Single(w.Pending).Values[0]);
        });
    }

    [Fact]
    public void 선택한_객체의_새_명령에_바늘_위치를_전달한다()
    {
        Run((w, path) =>
        {
            w.SetStageOpen(true);
            w.SelectObject(w.ShownStage.Single(r => r.Slot == "s1"));
            w.SetStageOpen(false);
            w.ShowPlayhead(0.1f);
            Assert.True(w.QuickAdd("pose"));
            var pending = Assert.Single(w.Pending);
            Assert.Equal("s1", pending.Values[0]);
            Assert.Equal(0.1f, pending.AtNeedle!.Value.Delay, 3);
            w.FillPending(0, 1, "b");
            Assert.True(w.InsertPending()!.Changed);
            Assert.Contains("pause 0.1s", File.ReadAllText(path));
            Assert.True(w.Undo());
            Assert.Equal(Script, File.ReadAllText(path));
        });
    }

    [Fact]
    public void 대상_전환은_자동_슬롯만_바꾸며_카메라_인자를_슬롯으로_해석하지_않는다()
    {
        Run((w, path) =>
        {
            var script = Script.Replace("<<at in slot s1>>",
                "<<at in slot 2>>\n<<at in slot s1>>", StringComparison.Ordinal);
            File.WriteAllText(path, script);
            w.RefreshFromDisk();
            w.SelectLine("b");
            w.SetStageOpen(true);
            w.SelectObject(w.ShownStage.Single(r => r.Slot == "2"));
            Assert.Empty(w.ShownTimeline!.ObjectBars!);
            Assert.True(w.QuickAdd("motion"));
            w.FillPending(0, 1, "nod");
            w.SelectObject(w.ShownStage.Single(r => r.Slot == "s1"));
            Assert.Equal(["s1", "nod"], w.Pending[0].Values.Take(2));
            w.SelectObject(null);
            Assert.Equal(["", "nod"], w.Pending[0].Values.Take(2));
            Assert.Equal(script, File.ReadAllText(path));
        });
    }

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
    public void 하단_탭은_클릭으로_전환하고_F7은_처리하지_않는다()
    {
        Run((w, _) =>
        {
            var bounds = w.LineScroll.Bounds;
            w.SetStepListOpen(true);
            Assert.True(w.ShownStepRows > 0);
            Assert.False(w.PressKey(Key.F7, KeyModifiers.None));
            Assert.True(w.StepListOpen);
            w.ChooseBottomTab(MainWindow.BottomTab.Stage);
            NarrowTests.Settle(w);
            Assert.Equal(bounds, w.LineScroll.Bounds);
            Assert.Equal(MainWindow.StageView.All, w.StageMode);
            w.SetStageMode(MainWindow.StageView.Changes);
            Assert.Equal(MainWindow.StageView.Changes, w.StageMode);
            Assert.Equal(new[] { "dain", "카메라" }, w.ShownStage.Select(r => r.Target));
            w.ChooseBottomTab(MainWindow.BottomTab.Commands);
            Assert.True(w.StepListOpen);
            w.SetTimelineCollapsed(true);
            w.ChooseBottomTab(MainWindow.BottomTab.Stage);
            Assert.False(w.TimelineCollapsed);
            w.SelectLine("c");
            Assert.Empty(w.ShownStage);
            w.SetStageMode(MainWindow.StageView.Visible);
            Assert.Equal("s1", Assert.Single(w.ShownStage).Slot);
            w.SetStageMode(MainWindow.StageView.All);
            Assert.Equal(3, w.ShownStage.Count);
            NarrowTests.Settle(w);
            Assert.Equal(3, w.GetVisualDescendants().OfType<Image>().Count(i => i.FindAncestorOfType<Button>() != null));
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
