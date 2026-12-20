using Avalonia.VisualTree;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Ked.Presentation.Core;

namespace St.App.Tests;

public class WorkspaceDirectionTests
{
    private static void Run(string script, Action<MainWindow, string> check)
    {
        HeadlessUi.Run(() =>
        {
            var dir = Directory.CreateTempSubdirectory("st-workspace-");
            string path = Path.Combine(dir.FullName, "a.yarn");
            File.WriteAllText(path, script);
            var window = new MainWindow(Path.Combine(dir.FullName, "settings.json")) { Width = 460, Height = 800 };
            try
            {
                window.Show();
                window.OpenPath(dir.FullName);
                Assert.True(window.SelectLine("t1"));
                NarrowTests.Settle(window);
                check(window, path);
            }
            finally
            {
                window.Close();
                dir.Delete(true);
            }
        });
    }

    [Fact]
    public void SecondOccurrenceSurvivesCatalogDetachAndSingleUndo()
    {
        const string script = """
            title: T
            ---
            <<at in cast s1 dain a 03>>
            다인: 수레는 곧 옵니다. #line:t0
            다인: 오늘은 다시 여기에서 다시 만나요. #line:t1
            ===
            """;
        Run(script, (w, path) =>
        {
            var word = w.ShownWords.Where(x => x.Label == "다시").ToList();
            Assert.Equal(2, word.Count);
            var c = w.WordAt(word[1].Index);
            var p = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), w)!.Value;
            w.MouseDown(p, MouseButton.Left);
            w.MouseUp(p, MouseButton.Left);
            Assert.True(w.PressKey(Key.F2));
            w.ChooseCatalogKind(CommandKind.Expression);
            NarrowTests.Settle(w);
            Assert.Contains("2/2 · 여기에서 「다시」 만나요", w.AnchorHint);
            RenderShots.Save(w, "W10-second");
            Assert.True(w.AddFromCatalog("face"));
            Assert.True(w.InlineOpen);
            Assert.Contains("2/2", w.ConsoleTitle);
            Assert.True(w.TypePending(0, "슬롯", "s1"));
            Assert.True(w.TypePending(0, "표정", "06"));
            w.DockFields(false);
            Assert.True(w.ConsoleWindow!.IsVisible);
            w.DockFields(true);
            Assert.False(w.ConsoleWindow.IsVisible);
            NarrowTests.Settle(w);
            Assert.True(w.InlineOpen);
            RenderShots.Save(w, "W10-inline");
            Assert.Equal(script, File.ReadAllText(path));
            Assert.True(w.InsertPending()!.Changed);
            string result = File.ReadAllText(path);
            Assert.Contains("오늘은 다시 여기에서 [beat=", result);
            Assert.Contains("/]다시 만나요.", result);
            Assert.Contains("face s1 06", result);
            Assert.True(w.Undo());
            Assert.Equal(script, File.ReadAllText(path));
        });
    }

    [Fact]
    public void SameActorKeepsOtherSlotWhenEditingLastCue()
    {
        const string script = """
            title: T
            ---
            <<at in slot s1>>
            <<at in cast s1 dain a 03>>
            <<at in fade_in s1>>
            <<at in slot s2>>
            <<at in cast s2 dain a 03>>
            <<at in fade_in s2>>
            다인: [beat=in/]수레는 곧 옵니다. #line:t0
            <<at start face_swap s1 04 6fr>>
            <<at start face_swap s2 05 6fr>>
            다인: 오늘은 여기에서 만나요. #line:t1
            ===
            """;
        Run(script, (w, path) =>
        {
            Assert.True(w.SelectCommand("t1/start/expression/1"));
            Assert.Contains("s2", w.ConsoleTitle);
            Assert.True(w.EditField("길이", "12fr"));
            Assert.True(w.EditField("지연", "3fr"));
            var result = File.ReadAllText(path);
            Assert.Contains("<<at start face_swap s1 04 6fr>>", result);
            Assert.Contains("<<at start pause 3fr>>", result);
            Assert.Contains("<<at start face_swap s2 05 12fr>>", result);
            Assert.Equal(2, w.ShownTimeline!.Bars.Count(b => b.Name == "face_swap"));
            w.SetStageOpen(true);
            NarrowTests.Settle(w);
            Assert.Contains(w.ShownStage, s => s.Slot == "s1");
            Assert.Contains(w.ShownStage, s => s.Slot == "s2");
            RenderShots.Save(w, "W10-slots");
            Assert.True(w.Undo());
            Assert.True(w.Undo());
            Assert.Equal(script, File.ReadAllText(path));
        });
    }
}
