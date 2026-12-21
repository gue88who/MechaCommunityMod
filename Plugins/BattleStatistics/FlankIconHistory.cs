namespace MechaCommunityMod.Plugins.BattleStatistics;

// Use the squad's arrival on this flank, even when an older squad redeploys.
// Only numeric identities are retained, never the native objects.
internal sealed class FlankIconHistory
{
    private readonly Dictionary<IntPtr, (IntPtr Region, int Arrival)> _arrivals = new();
    private (IntPtr Match, int StartedAt) _session;
    private int _lastRound;

    internal bool Visible(IntPtr match, int startedAt, int round, IntPtr squad, IntPtr region)
    {
        if (_session != (match, startedAt) || round < _lastRound)
        {
            _arrivals.Clear();
            _session = (match, startedAt);
        }
        _lastRound = round;
        if (region == IntPtr.Zero)
        {
            _arrivals.Remove(squad);
            return false;
        }
        if (!_arrivals.TryGetValue(squad, out var entry) || entry.Region != region)
            _arrivals[squad] = entry = (region, round);
        return round - entry.Arrival < 2;
    }
}
