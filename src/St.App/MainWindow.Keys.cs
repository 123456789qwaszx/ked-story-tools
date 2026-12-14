using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using St.App.Views;

namespace St.App;

/// <summary>
/// 단축키 — 표 하나가 정본이다: 누른 키를 여기서 찾아 하고, F1의 창도 이 표를 그대로 보인다.
/// 글 칸에 적는 동안에는 글 칸의 것(지우기 · 복사 · 붙이기 · Esc)을 가로채지 않는다.
/// </summary>
public partial class MainWindow
{
    /// <summary>단축키 하나.</summary>
    /// <param name="InText">글 칸에 적는 동안에도 듣는가.</param>
    /// <param name="Early">버튼 · 목록보다 먼저 듣는가 — Space처럼 포커스를 쥔 버튼이 먹는 키(§2.17 L1).</param>
    internal sealed record Shortcut(Key Key, KeyModifiers Modifiers, string Keys, string Does, bool InText, Func<MainWindow, bool> Run, bool Early = false);

    /// <summary>단축키의 표 — F1의 창에 이 차례로 선다.</summary>
    internal static readonly IReadOnlyList<Shortcut> Shortcuts =
    [
        new(Key.F1, KeyModifiers.None, "F1", "이 표를 연다(설정 창의 단축키)", true, w => w.ShowSettings(SettingsTab.Shortcuts) is not null),
        new(Key.Z, KeyModifiers.Control, "Ctrl+Z", "되돌리기 — 마지막 고침을 되돌려 파일에 쓴다", false, w => w.Undo()),
        new(Key.Y, KeyModifiers.Control, "Ctrl+Y", "다시 하기", false, w => w.Redo()),
        new(Key.Z, KeyModifiers.Control | KeyModifiers.Shift, "Ctrl+Shift+Z", "다시 하기", false, w => w.Redo()),
        new(Key.F2, KeyModifiers.None, "F2", "카탈로그 칸(있는 커맨드와 카드)을 접고 편다 — 좁은 창이면 겹친 칸으로 연다", true, w => w.ToggleCatalog()),
        new(Key.B, KeyModifiers.Control, "Ctrl+B", "현재 줄의 북마크를 켜거나 끈다", false, w => w.SelectedLine is { } line && w.ToggleStar(line)),
        new(Key.F7, KeyModifiers.None, "F7", "무대 상태와 직전 하단 탭을 전환한다", true, w => w.ToggleStage()),
        new(Key.F5, KeyModifiers.None, "F5", "디스크의 대본을 다시 읽는다", true, w => w.RefreshFromDisk()),
        new(Key.F6, KeyModifiers.None, "F6", "재생 — 고른 줄(없으면 지금 에피소드의 첫 줄)을 플레이어에서 튼다. 꺼져 있으면 켠다(프로젝트 안에서)", true, w => w.Play() is not null),
        new(Key.F6, KeyModifiers.Shift, "Shift+F6", "현재 에피소드의 두 줄 앞부터 무대 재생", true, w => w.Play(PlaybackStart.LeadIn) is not null),
        new(Key.F6, KeyModifiers.Control, "Ctrl+F6", "줄 번호에서 지정한 시작점부터 무대 재생", true, w => w.Play(PlaybackStart.Marker) is not null),
        new(Key.F4, KeyModifiers.None, "F4", "속성 창(고른 커맨드 · 앵커의 칸)을 띄우고 숨긴다", true, w => w.ToggleConsole()),
        new(Key.F, KeyModifiers.Control, "Ctrl+F", "줄 찾기 — 위쪽의 찾기 칸으로. 쳐 넣으면 밑에 찾은 줄이 뜬다(범위: 에피소드 · 장면 · 챕터 · 전체)", true, w => w.FocusSearch()),
        new(Key.Space, KeyModifiers.None, "Space", "다음 줄로 — 이야기 차례로(에피소드 · 장면 · 챕터를 넘어간다). 거르기를 켰으면 걸린 줄만", false, w => w.StepLine(+1), Early: true),
        new(Key.R, KeyModifiers.None, "R", "앞 줄로 — Space의 거꾸로", false, w => w.StepLine(-1), Early: true),
        new(Key.Down, KeyModifiers.Alt, "Alt+↓", "다음 줄로(Space와 같다)", true, w => w.StepLine(+1)),
        new(Key.Up, KeyModifiers.Alt, "Alt+↑", "앞 줄로(R과 같다)", true, w => w.StepLine(-1)),
        new(Key.Up, KeyModifiers.Alt | KeyModifiers.Shift, "Alt+Shift+↑", "켜 둔 종류의 연출이 있는 앞 줄로(이야기 차례)", true, w => w.MoveToKindLine(-1)),
        new(Key.Down, KeyModifiers.Alt | KeyModifiers.Shift, "Alt+Shift+↓", "켜 둔 종류의 연출이 있는 다음 줄로(이야기 차례)", true, w => w.MoveToKindLine(+1)),
        new(Key.Delete, KeyModifiers.None, "Delete", "고른 커맨드를 뺀다(여럿이면 한꺼번에 · 비게 된 박자도 함께 — 되돌리기 한 칸). 고른 것이 빈 박자의 앵커면 그 박자를 걷는다", false, w => w.DeletePicked()),
        new(Key.C, KeyModifiers.Control, "Ctrl+C", "고른 커맨드를 복사한다", false, w => w.CopyPicked() > 0),
        new(Key.V, KeyModifiers.Control, "Ctrl+V", "선택 위치에 붙이기 — 낱말을 고르면 앵커도 함께 만든다", false, w => w.PastePicked() is not null),
        new(Key.V, KeyModifiers.Control | KeyModifiers.Shift, "Ctrl+Shift+V", "원래 앵커에 붙이기 — 없는 앵커는 선택 위치나 시작에", false, w => w.PastePicked(original: true) is not null),
        new(Key.D, KeyModifiers.Control, "Ctrl+D", "선택한 연출 복제", false, w => w.DuplicatePicked() is not null),
        new(Key.Left, KeyModifiers.None, "←", "선택한 막대를 한 프레임 앞으로", false, w => w.NudgeBar(-1)),
        new(Key.Right, KeyModifiers.None, "→", "선택한 막대를 한 프레임 뒤로", false, w => w.NudgeBar(1)),
        new(Key.Left, KeyModifiers.Alt, "Alt+←", "고른 커맨드를 앞 앵커로 옮긴다(그 앵커의 맨 뒤에 — 되돌리기 한 칸)", false, w => w.MovePickedBy(-1) is not null),
        new(Key.Right, KeyModifiers.Alt, "Alt+→", "고른 커맨드를 뒤 앵커로 옮긴다(그 앵커의 맨 뒤에 — 되돌리기 한 칸)", false, w => w.MovePickedBy(+1) is not null),
        new(Key.H, KeyModifiers.Control, "Ctrl+H", "고른 커맨드를 이 줄에서 접어 두거나 꺼낸다(카드를 골랐으면 카드째 — 되돌리기 한 칸)", false, w => w.FoldPicked() is not null),
        new(Key.Escape, KeyModifiers.None, "Esc", "겹친 칸을 닫는다 → 고정하지 않은 속성 창을 숨기고 채우던 더하기를 버린다(쓴 고침은 그대로) → 타임라인의 바늘을 걷는다 → 고른 것을 놓는다", false, w => w.CloseOrRelease()),
    ];

    // 표에는 없지만 손으로 하는 것 — F1의 창에 함께 보인다.
    internal static readonly (string Keys, string Does)[] Gestures =
    [
        ("누르기", "커맨드나 앵커를 고른다"),
        ("Ctrl+누르기", "고른 것에 하나를 더하거나 뺀다"),
        ("Shift+누르기", "마지막에 고른 것부터 여기까지 고른다"),
        ("칸의 이름을 끌기", "수로 읽히는 칸의 값을 바꾼다 — Shift를 누르면 잘게"),
        ("타임라인의 막대 끌기", "지연(그 막대만) — Shift를 누르면 뒤의 커맨드도 함께"),
        ("Alt+막대 끌기", "복제해서 옮긴다"),
        ("Ctrl+막대 끌기", "앵커와 막대 끝점에 맞추기를 잠시 끈다"),
        ("막대의 오른쪽 끝 끌기", "길이"),
        ("Ctrl+굴리기", "타임라인을 넓히고 좁힌다 — 마우스 자리를 기준으로(눈금 왼쪽의 − ＋ 맞춤도 같다)"),
        ("Shift+굴리기", "넓힌 타임라인을 가로로"),
        ("타임라인의 눈금 끌기", "바늘이 따르고 대사가 그 때까지만 밝다(미리 보기 — 파일은 그대로). 타임라인 머리의 ▶는 바늘을 줄의 끝까지 흘린다"),
        ("대사의 낱말 누르기", "연출이 걸린 낱말은 그 앵커 · 첫 낱말은 대사 시작 · 그 밖은 그 낱말을 고른다(「…에 연출 추가」로 넣는다 — 넣지 않고 닫으면 되돌린다)"),
    ];

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        HandleKey(e);
    }

    // 표의 키를 한다 — 본창과 속성 창이 같은 길을 쓴다(§2.28 C6). 글 칸에 적는 동안은 글 칸에서 듣는 키만.
    private void HandleKey(KeyEventArgs e)
    {
        if (!e.Handled && Find(e.Key, e.KeyModifiers) is { Early: false } && PressKey(e.Key, e.KeyModifiers, inText: e.Source is TextBox))
        {
            e.Handled = true;
        }
    }

    // 먼저 듣는 키(Space · R) — 창에서 내려가는 길(터널)에서 받아, 포커스를 쥔 버튼 · 목록에 닿기 전에 한다.
    // 놓을 때(KeyUp)도 막는다 — 버튼은 Space를 놓을 때 눌린다.
    private void OnEarlyKey(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.Source is TextBox || Find(e.Key, e.KeyModifiers) is not { Early: true })
        {
            return;
        }

        if (e.RoutedEvent == KeyDownEvent)
        {
            PressKey(e.Key, e.KeyModifiers);
        }

        e.Handled = true;
    }

    private static Shortcut? Find(Key key, KeyModifiers modifiers)
    {
        // 맥의 Cmd도 Ctrl로 듣는다.
        if (modifiers.HasFlag(KeyModifiers.Meta))
        {
            modifiers = (modifiers & ~KeyModifiers.Meta) | KeyModifiers.Control;
        }

        return Shortcuts.FirstOrDefault(s => s.Key == key && s.Modifiers == modifiers);
    }

    /// <summary>키를 누른 것과 같다 — 표에서 찾아 한다. 한 일이 있으면 true.</summary>
    internal bool PressKey(Key key, KeyModifiers modifiers = KeyModifiers.None, bool inText = false)
    {
        Shortcut? shortcut = Find(key, modifiers);
        return shortcut is not null && (shortcut.InText || !inText) && shortcut.Run(this);
    }

    private bool ReleasePicks()
    {
        if (_picked.Count == 0 && PickedAnchor is null && _pickedWord is null)
        {
            return false;
        }

        ClearPicks();
        return true;
    }
}
