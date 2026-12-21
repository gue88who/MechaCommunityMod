using GameRiver.Client;

namespace MechaCommunityMod.Plugins.BattleStatistics;

// Coordinates in the player panel, mirrored from its portrait-side corner.
internal readonly record struct TowerBadgeLayout(bool Right)
{
    internal const int Width = 84, Height = 24, IconSize = 18;
    private const int BevelInset = 16;
    internal float Edge => Right ? 1 : 0;
    internal float IconX => (Right ? -1 : 1) * (3 + IconSize / 2);
    private static int LabelInset(bool hasIcon) => hasIcon ? IconSize + 4 : 2;
    internal int LeftInset(bool hasIcon) => Right ? BevelInset : LabelInset(hasIcon);
    internal int RightInset(bool hasIcon) => Right ? LabelInset(hasIcon) : BevelInset;
    // The badge stays parented to the sliding player panel. Cancel only the
    // travel past the top margin, fading the plate before it reaches the edge.
    internal static (float LocalY, float FrameAlpha) Slide(float lift, bool portraitVisible)
    {
        const float attached = 48, margin = 5, fadeDistance = 14;
        var clearance = attached - margin - lift;
        return (-Math.Max(attached, lift + margin),
            portraitVisible ? Math.Clamp(clearance / fadeDistance, 0f, 1f) : 0f);
    }
    internal float X(int slot, float portraitEnd, float teammateEnd)
    {
        // The metal frame extends four units past the portrait mask.
        var inset = Math.Max(portraitEnd, teammateEnd) + 4;
        return (Right ? -1 : 1) * (inset + slot * (Width + 2));
    }
}

internal sealed class TowerCountdowns
{
    private readonly List<TowerBadge> _active = new();
    internal bool Active => _active.Count != 0;

    // The HUD subtracts 0.1f each tick. Round away accumulated floating-point
    // error and keep the final positive tick visible until the native clear.
    internal static int Tenths(float seconds) => seconds > 0
        ? Math.Max(1, (int)MathF.Round(seconds * 10, MidpointRounding.AwayFromZero)) : 0;

    internal static string Format(int tenths) =>
        (tenths / 10m).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

    internal void Show(MainUiTopPanel panel, bool isEnemy, int roomIndex)
    {
        if (!panel.towerDestroyTipList.TryGetValue(roomIndex, out var tip)
            || tip == null || !(tip.showTime > 0)) return;
        var team = isEnemy ? panel.RightTeamInfoPanel : panel.LeftTeamInfoPanel;
        if (team == null) return;
        var bar = team.lifeBar;
        if (bar == null || bar.lifeSlider == null) return;
        var existing = _active.Find(b => b.Tip == tip);
        if (existing != null && (!existing.Available || existing.Bar != bar))
        {
            existing.Destroy();
            _active.Remove(existing);
            existing = null;
        }
        // The game extends this same tip when another tower falls.
        if (existing == null) _active.Add(new TowerBadge(tip, team, isEnemy, panel.playerInfoNode));
        Refresh();
        tip.gameObject.SetActive(false);
    }

    internal void Refresh()
    {
        for (var i = _active.Count - 1; i >= 0; i--)
        {
            var badge = _active[i];
            var time = badge.Tip == null ? 0 : badge.Tip.showTime;
            if (time > 0 && badge.Available) continue;
            if (time > 0) badge.Tip!.gameObject.SetActive(true);
            badge.Destroy();
            _active.RemoveAt(i);
        }
        // A second timer must not move the first away from the HP readout.
        for (var i = 0; i < _active.Count; i++)
        {
            var badge = _active[i];
            // Hide with the HUD, but keep counting when only the portraits retract.
            var visible = badge.Bar.lifeSlider.gameObject.activeInHierarchy;
            if (badge.Visible != visible) badge.Visible = visible;
            if (!visible) continue;
            var slot = 0;
            for (var j = 0; j < i; j++)
                if (_active[j].Bar == badge.Bar) slot++;
            var (y, alpha) = TowerBadgeLayout.Slide(badge.Lift, badge.PortraitVisible);
            badge.Render(Tenths(badge.Tip.showTime), slot, y, alpha);
        }
    }

    internal void Clear(bool restore)
    {
        foreach (var badge in _active)
        {
            if (restore && badge.Tip != null && badge.Tip.showTime > 0)
                badge.Tip.gameObject.SetActive(true);
            badge.Destroy();
        }
        _active.Clear();
    }
}
