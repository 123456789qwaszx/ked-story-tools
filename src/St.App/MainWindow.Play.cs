using Avalonia.Controls;
using St.Authoring.Composing;
using St.Authoring.Playing;
using St.Authoring.Reading;

namespace St.App;

/// <summary>
/// <b>「재생」</b>(docs/PLAN.md §2.12 P-3) — 도구 모음의 「▶ 재생」과 F6. 고른 줄을 플레이어에서 튼다: 플레이어가 켜져 있으면 그 줄로 보내고,
/// 꺼져 있으면 그 줄에서 켠다. 차례는 <see cref="PlayerLink"/>가 안다 — 명령줄 <c>st play</c>와 같은 것이다.
///
///   틀 줄: 고른 줄 → 없으면 줄 목록의 맨 위 줄(장면 · 에피소드를 골라 두었으면 그 첫 줄) → 줄이 하나도 없으면 이야기의 처음.
///   누르면 먼저 디스크를 다시 본다(F5와 같다) — 작가가 방금 저장한 대사가 있으면 합쳐 <c>game/</c>에 넣고 튼다.
///   프로젝트(<c>ked-project.json</c>이 있는 폴더) 밖의 대본에서는 단추가 꺼져 있고, 풍선 글이 까닭을 말한다.
///   한 일과 못 한 까닭은 아래의 상태 줄에 선다. 플레이어가 그 줄에 섰는지는 이 툴이 알지 못한다 — 플레이어의 화면이 말한다.
/// </summary>
public partial class MainWindow
{
    private const string PlayTipInProject = "F6 — 고른 줄을 플레이어에서 튼다(고른 줄이 없으면 목록의 맨 위 줄). 플레이어가 꺼져 있으면 켠다";
    private const string PlayTipOutside = "프로젝트(ked-project.json이 있는 폴더) 안의 대본을 열면 켜진다 — 플레이어는 프로젝트의 game/을 읽는다";

    private readonly Button _playButton = new() { Content = "▶ 재생" };

    private PlayerLink _player = new(new PlayerOutside());

    /// <summary>「재생」 단추가 켜져 있는가 — 프로젝트 안의 대본을 열었을 때만.</summary>
    internal bool PlayEnabled => _playButton.IsEnabled;

    /// <summary>「재생」 단추의 풍선 글 — 꺼져 있을 때는 그 까닭.</summary>
    internal string PlayTip => ToolTip.GetTip(_playButton) as string ?? string.Empty;

    /// <summary>플레이어의 바깥(잠금 · 자리 · 프로세스)을 갈아 끼운다 — 테스트가 가짜를 준다.</summary>
    internal void UsePlayer(IPlayerOutside outside) => _player = new PlayerLink(outside);

    private Button BuildPlayButton()
    {
        _playButton.Click += (_, _) => Play();
        ToolTip.SetShowOnDisabled(_playButton, true);
        RefreshPlayButton();
        return _playButton;
    }

    // 연 대본이 프로젝트 안인가에 맞춘다 — 대본을 열 때마다.
    private void RefreshPlayButton()
    {
        bool inProject = _session is not null && ProjectFolder.Find(_session.Root) is not null;
        _playButton.IsEnabled = inProject;
        ToolTip.SetTip(_playButton, inProject ? PlayTipInProject : PlayTipOutside);
    }

    /// <summary>「재생」 — 고른 줄(없으면 목록의 맨 위 줄)을 플레이어에서 튼다. 한 일을 돌려주고 상태 줄에 적는다. 연 대본이 없으면 null.</summary>
    internal PlayResult? Play()
    {
        if (_session is null)
        {
            return null;
        }

        if (ProjectFolder.Find(_session.Root) is null)
        {
            _status.Text = PlayerLink.NotInProjectMessage;
            return new PlayResult(PlayOutcome.NotInProject, PlayerLink.NotInProjectMessage);
        }

        // 고친 것은 이미 game/에 있다 — 바깥에서 바뀐 것(작가가 방금 저장한 대사)만 들인다.
        RefreshFromDisk();

        PlayResult result = PlayTarget() switch
        {
            { Read.LineId: { } lineId } => _player.PlayLine(_session.Root, lineId),
            { } => new PlayResult(PlayOutcome.NoTarget, "이 줄에는 줄 ID(#line:)가 없어 플레이어가 찾지 못한다"),
            null when ProjectFolder.StoryOf(_session.Root) is { } story => _player.PlayStory(_session.Root, story.Story),
            null => new PlayResult(PlayOutcome.NoTarget, "틀 줄이 없다"),
        };

        // 합치지 못한 것이 있으면 game/은 옛 것이다 — 보내되 알린다.
        _status.Text = result.Ok && _session.ComposeProblem is not null
            ? $"{result.Message} · 합치지 못한 것이 있다 — 플레이어는 옛 것을 튼다"
            : result.Message;
        return result;
    }

    // 틀 줄 — 고른 줄, 없으면 목록의 맨 위 줄.
    private LibraryLine? PlayTarget() => _lines.SelectedItem as LibraryLine ?? VisibleLines.FirstOrDefault();
}
