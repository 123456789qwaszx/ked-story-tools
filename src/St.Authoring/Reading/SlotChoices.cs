namespace St.Authoring.Reading;

/// <summary>슬롯 칸의 후보 하나 — 누르면 칸에 <see cref="Key"/>가 적힌다.</summary>
/// <param name="Key">칸에 적을 글 — 슬롯 키이거나 대본이 쓰던 별칭.</param>
/// <param name="Who">누구인가 — 캐릭터의 이름이나 "배경 이름". 아무도 세우지 않은 슬롯이면 null.</param>
/// <param name="Visible">보이는가 — 숨은 채 선 슬롯이면 false(<c>fade_in</c> 전이거나 <c>fade_out</c>했다).</param>
public sealed record SlotChoice(string Key, string? Who, bool Visible);

/// <summary>자리 하나의 후보 — 본 무대이거나 덮는 화면 하나.</summary>
/// <param name="Title">화면에 보일 자리의 이름 — "본 무대"이거나 덮는 화면의 이름.</param>
public sealed record SlotChoiceGroup(string Title, bool Main, IReadOnlyList<SlotChoice> Slots);

/// <summary>
/// 슬롯 칸의 후보를 자리별로 묶은 것(docs/PLAN.md §2.7 L3 · L4) — 그 자리에서 살아 있는 슬롯은 선 자리 아래에,
/// 대본에 쓰였지만 거기서는 살아 있지 않은 것(아직 세우지 않았거나 닫혀 사라진 것)은 따로 둔다.
/// </summary>
/// <param name="Groups">살아 있는 슬롯 — 본 무대가 맨 앞, 덮는 화면은 이름 순.</param>
/// <param name="Elsewhere">그 자리에 없는 슬롯 — 대본에 많이 쓰인 차례.</param>
public sealed record SlotChoices(IReadOnlyList<SlotChoiceGroup> Groups, IReadOnlyList<string> Elsewhere)
{
    public const string MainTitle = "본 무대";

    /// <param name="stage">그 자리에서 살아 있는 슬롯들.</param>
    /// <param name="candidates">그 대본의 슬롯 칸에 쓰인 글 — 많이 쓰인 차례(<see cref="ValueCandidates"/>).</param>
    public static SlotChoices For(StageSlots stage, IReadOnlyList<string> candidates)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(candidates);

        List<SlotChoiceGroup> groups = [];

        foreach (SlotPlace place in stage.Places)
        {
            List<SlotChoice> choices = [];

            foreach (PlacedSlot slot in place.Slots)
            {
                choices.Add(new SlotChoice(slot.Key, slot.Who, slot.Visible));

                // 대본이 이 슬롯을 별칭으로 부르고 있었다면 그 이름도 고를 수 있게 곁에 둔다. 캐릭터 키는 "누구"가 이미 말한다.
                foreach (string alias in candidates)
                {
                    if (alias != slot.Key && alias != slot.Character && stage.Find(alias) == slot)
                    {
                        choices.Add(new SlotChoice(alias, slot.Who, slot.Visible));
                    }
                }
            }

            groups.Add(new SlotChoiceGroup(place.Main ? MainTitle : place.Name, place.Main, choices));
        }

        return new SlotChoices(groups, [.. candidates.Where(c => stage.Find(c) is null)]);
    }
}
