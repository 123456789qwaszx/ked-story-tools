using Ked.Presentation.Core;
using St.Authoring.Editing;

namespace St.Authoring.Reading;

public sealed record StageMoment(LineReadCommand Command, float Start, IReadOnlyList<StageRow> Rows,
    LineReadCommand? Declaration)
{
    public bool Matches(StageRow row, StageProperty property, CommandAddress? selected, LineRead line)
    {
        if (row.Declaration == null || Declaration != row.Declaration) return false;
        if (Command.Name == "cast" && property.Command is "face" or "pose")
            return selected != null && CommandAddress.Of(line, Command) == selected;
        return Command.Name == property.Command || (property.Command, Command.Name) is
            ("face", "face_swap") or ("fade", "fade_in" or "fade_out")
            || property.Command == "char_visual" && Command.Name.StartsWith("char_visual", StringComparison.Ordinal);
    }
}
