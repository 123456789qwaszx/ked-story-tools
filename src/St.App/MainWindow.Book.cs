using Ked.Presentation.Core;
using St.App.Views;
using St.Authoring.Reading;

namespace St.App;

/// <summary>
/// 도감(docs/PLAN.md §2.15 — N1) — 이름 칸의 후보에 그 이름이 가리키는 그림 · 소리를 함께 보인다. 연출을 잡으며 탐색기를 열지 않게.
/// 도감은 읽기만 한다 — 고른 값을 넣는 것은 지금의 딱지 누르기와 같은 길(칸의 고침 → <c>LineEditor</c>)이다.
/// 프로젝트 밖의 대본이면 도감이 없다 — 칸은 지금처럼 이름 딱지만이다.
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// 그 커맨드의 그 칸의 도감. 도감이 모르는 칸이거나 프로젝트 밖이면 null.
    /// </summary>
    /// <param name="command">커맨드의 이름 — 표정 · 포즈의 인물을 어디서 알지 정한다.</param>
    /// <param name="valueOf">같은 커맨드의 다른 칸에 적힌 글(적지 않았으면 null) — 넣기 전에 채우는 칸이면 채우는 중의 글. 부를 때마다 읽는다.</param>
    /// <param name="line">원문의 줄(1부터) — 그 앞에서 슬롯에 누가 서 있는지 센다(<c>face</c> · <c>face_swap</c> · <c>pose</c>).</param>
    private BookChoices? BookFor(string command, CommandArgSpec spec, Func<string, string?> valueOf, int line)
    {
        if (spec.Kind != ArgKind.Name || Gathered()?.Book is not { InProject: true } book)
        {
            return null;
        }

        // 표정 · 옷은 인물마다 다르다 — 그 칸의 인물 · 옷을 안다. cast · portrait는 같은 줄의 칸, 그 밖은 그 슬롯에 앞서 세운 사람.
        (string? Character, string? Outfit) Who()
        {
            if (command is "cast" or "portrait")
            {
                return (valueOf("character"), valueOf("pose"));
            }

            return valueOf("slot") is { Length: > 0 } slot && CastBefore(line).TryGetValue(slot.Trim(), out CastInfo? cast) && !cast.Background
                ? (cast.Character, cast.Pose)
                : (null, null);
        }

        BookChoices? choices = spec.Catalog switch
        {
            "face" => new BookChoices(BookShape.Face, current =>
            {
                (string? character, string? outfit) = Who();
                return book.Faces(character, outfit, current);
            }),
            "pose" => new BookChoices(BookShape.Portrait, current => book.Outfits(Who().Character, current)),
            _ when book.ShapeOf(spec.Catalog) is { } shape => new BookChoices(shape, _ => book.Items(spec.Catalog, Candidates(spec))),
            _ => null,
        };
        if (choices != null) choices.OpenAsset = file => _status.Text = AssetLink.Open(book.Project!, file);
        return choices;
    }

    /// <summary>고른 커맨드의 그 이름의 칸이 도감으로 섰으면 그 꼴(테스트 손잡이). 이름 딱지 · 도감 밖이면 null.</summary>
    internal BookShape? FieldBookShape(string label) => InspectorCell(label) is { } cell ? ArgField.BookShapeOf(cell) : null;

    /// <summary>고른 커맨드의 그 이름의 칸에 보이는 도감의 칸 — 칸의 글과 파일이 없는가(테스트 손잡이).</summary>
    internal IReadOnlyList<(string Key, bool Missing)> FieldBook(string label) => InspectorCell(label) is { } cell ? ArgField.BookItems(cell) : [];

    /// <summary>고른 커맨드의 그 이름의 칸에서 도감의 칸을 누른다(테스트 손잡이). 보이지 않으면 false.</summary>
    internal bool PickFieldBook(string label, string key) => InspectorCell(label) is { } cell && ArgField.PickBook(cell, key);

    /// <summary>그 칸에 마우스를 올리면 크게 보기 아래에 뜨는 글(테스트 손잡이).</summary>
    internal string? FieldBookCaption(string label, string key) => InspectorCell(label) is { } cell ? ArgField.BookCaption(cell, key) : null;

    /// <summary>그 칸에 마우스를 올리면 뜨는 것(테스트 손잡이).</summary>
    internal object? FieldBookTip(string label, string key) => InspectorCell(label) is { } cell ? ArgField.BookTip(cell, key) : null;

    /// <summary>넣기 전에 채우는 칸(더하기의 command번째 커맨드)의 그 이름의 칸에 보이는 도감의 칸(테스트 손잡이).</summary>
    internal IReadOnlyList<(string Key, bool Missing)> PendingBook(int command, string label)
        => command < _pendingFields.Count && _pendingFields[command].Cell(label) is { } cell ? ArgField.BookItems(cell) : [];

    internal Avalonia.Controls.ContextMenu? FieldBookMenu(string label, string key)
        => InspectorCell(label) is { } cell ? ArgField.BookMenu(cell, key) : null;

    private Avalonia.Controls.Control? InspectorCell(string label)
        => _inspector.Children.OfType<FormGrid>().Select(g => g.Cell(label)).FirstOrDefault(c => c is not null);
}
