using Avalonia.Controls;
using St.Authoring.Composing;
using St.Authoring.Playing;
using St.Authoring.Reading;

namespace St.App;

/// <summary>
/// <b>「재생」</b>(docs/PLAN.md §2.12 P-3) — 도구 모음의 「▶ 재생」과 F6. 고른 줄을 플레이어에서 튼다: 플레이어가 켜져 있으면 그 줄로 보내고,
/// 꺼져 있으면 그 줄에서 켠다. 차례는 <see cref="PlayerLink"/>가 안다 — 명령줄 <c>st play</c>와 같은 것이다.
///
///   틀 줄: 고른 줄 → 없으면 고른 에피소드의 첫 줄(거르기를 켰으면 걸린 줄) → 그런 줄이 없으면 이야기의 처음.
///   누르면 먼저 디스크를 다시 본다(F5와 같다) — 작가가 방금 저장한 대사가 있으면 합쳐 <c>game/</c>에 넣고 튼다.
///   프로젝트(<c>ked-project.json</c>이 있는 폴더) 밖의 대본에서는 단추가 꺼져 있고, 풍선 글이 까닭을 말한다.
///   한 일과 못 한 까닭은 아래의 상태 줄에 선다. 플레이어가 그 줄에 섰는지는 이 툴이 알지 못한다 — 플레이어의 화면이 말한다.
/// </summary>
public partial class MainWindow
{
    private const string PlayTipInProject = "F6 현재 줄 · Shift+F6 두 줄 앞 · Ctrl+F6 지정한 시작점 · 줄 번호 우클릭으로 지정";
    private const string PlayTipOutside = "프로젝트(ked-project.json이 있는 폴더) 안의 대본을 열면 켜진다 — 플레이어는 프로젝트의 game/을 읽는다";

    private readonly Button _playButton = new() { Classes = { "primary" }, Content = "▶ 게임 재생 F6" };

    private PlayerLink _player = new(new PlayerOutside());

    /// <summary>프로젝트 안의 대본에서만 재생할 수 있다.</summary>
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
        RefreshLiveButton();
        ToolTip.SetTip(_playButton, inProject ? PlayTipInProject : PlayTipOutside);
    }

    /// <summary>편집 줄은 유지하고 플레이어에 보낼 시작 위치만 바꾼다.</summary>
    internal enum PlaybackStart { Current, LeadIn, Marker }

    // 줄을 바꿔도 편집 위치와 별개로 유지한다. 다시 읽은 뒤에는 줄 ID로 찾는다.
    private (string Root, string Path, string Id)? _marker;

    private bool IsMarker(LibraryLine line) => _marker is { } marker && marker.Root == _session?.Root
        && marker.Path == line.File.Script.Path && marker.Id == line.Read.LineId;

    internal void SetMarker(LibraryLine? line)
    {
        _marker = line?.Read.LineId is { } id && _session is { } session
            ? (session.Root, line.File.Script.Path, id) : null;
        _rowEpisode = null;
        ShowSelectedLine();
        _status.Text = _marker is { } m ? $"재생 시작점 · {m.Id} · Ctrl+F6" : "재생 시작점 해제";
    }

    private void AttachMarkerMenu(Control control, LibraryLine line)
    {
        MenuItem mark = new() { Header = "재생 시작점 지정", IsEnabled = line.Read.LineId is not null };
        MenuItem clear = new() { Header = "재생 시작점 해제", IsEnabled = _marker is not null };
        mark.Click += (_, _) => SetMarker(line);
        clear.Click += (_, _) => SetMarker(null);
        ContextMenu menu = new();
        AddMarkActions(menu, line);
        menu.Items.Add(new Separator());
        menu.Items.Add(mark);
        menu.Items.Add(clear);
        control.ContextMenu = menu;
    }

    internal PlayResult? Play(PlaybackStart start = PlaybackStart.Current)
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

        DisconnectLivePreview();
        // 고친 것은 이미 game/에 있다 — 바깥에서 바뀐 것(작가가 방금 저장한 대사)만 들인다.
        RefreshFromDisk();

        LibraryLine? target = PlayTarget();
        if (start == PlaybackStart.LeadIn && CurrentPlace is { } place)
        {
            target = place.Episode.Lines[Math.Max(0, place.Index - 2)];
        }
        else if (start == PlaybackStart.Marker)
        {
            target = Library?.StoryLines.Select(p => p.Line).FirstOrDefault(IsMarker);
            if (target is null)
            {
                _status.Text = "줄 번호를 우클릭해 재생 시작점을 지정해 주세요";
                return new PlayResult(PlayOutcome.NoTarget, _status.Text);
            }
        }

        // 작업 공간에서는 요청 파일을 직접 덮어쓰면 Player의 응답이 런처와 끊긴다.
        if (_previewPort is { } port)
        {
            if (_workspaceLease != null || PreviewRequest is { IsCompleted: false })
                return new PlayResult(PlayOutcome.Starting, _status.Text = "처리 중입니다. 잠시 후 다시 시도하세요.");
            if (!port.Matches(WorkspaceStory()) || _session.ComposeProblem != null)
                return new PlayResult(PlayOutcome.Failed, _status.Text = "런처의 프로젝트와 연출 합성 결과를 확인하세요.");
            if (target?.Id is not { Length: > 0 } id)
                return new PlayResult(PlayOutcome.NoTarget, _status.Text = "재생할 대사를 선택하세요.");
            _status.Text = "런처에 미리보기 요청 중";
            PreviewRequest = SendPreview(port, id);
            return new PlayResult(PlayOutcome.Requested, "런처에 미리보기 요청 중");
        }

        PlayResult result = target switch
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

    // 틀 줄 — 고른 줄, 없으면 지금 에피소드의 첫 줄.
    private LibraryLine? PlayTarget() => SelectedLine ?? FirstLineHere();
}
