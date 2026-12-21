using GameRiver.Client;

namespace MechaCommunityMod.Plugins.BattleStatistics;

// A mech can be under the cursor and affected by an earlier beacon at once.
// Keep one silhouette until both reasons for showing it have ended.
internal sealed class BeaconHighlights
{
    private sealed class Entry
    {
        internal readonly BeaconOutline Outline;
        internal bool Hovered, Placed;
        internal Entry(Mech mech) => Outline = new BeaconOutline(mech);
    }

    private readonly Dictionary<IntPtr, Entry> _models = new();

    private Entry? Get(Mech mech, bool create)
    {
        var id = mech.Pointer;
        if (!_models.TryGetValue(id, out var entry) && create)
            _models.Add(id, entry = new Entry(mech));
        return entry;
    }

    internal void Preview(Mech mech, bool inside)
    {
        // Cache previously hovered meshes for the duration of this placement.
        var entry = Get(mech, create: inside);
        if (entry is null) return;
        entry.Hovered = inside;
        entry.Outline.Refresh(inside || entry.Placed);
    }

    internal void EndPreview()
    {
        foreach (var (id, entry) in _models)
        {
            entry.Hovered = false;
            if (!entry.Placed) Release(id, entry);
        }
    }

    internal bool TryPlace(Mech mech, bool enabled)
    {
        if (!enabled || !MatchSupport.Allowed || mech == null) return false;
        var entry = Get(mech, create: true)!;
        if (!entry.Outline.HasRenderers)
        {
            Release(mech.Pointer, entry);
            return false;
        }
        entry.Placed = true;
        entry.Outline.Refresh(true);
        return true;
    }

    internal void Remove(IntPtr id)
    {
        if (!_models.TryGetValue(id, out var entry)) return;
        entry.Placed = false;
        if (!entry.Hovered) Release(id, entry);
    }

    private void Release(IntPtr id, Entry entry)
    {
        _models.Remove(id);
        entry.Outline.Dispose();
    }

    internal void Clear()
    {
        foreach (var entry in _models.Values) entry.Outline.Dispose();
        _models.Clear();
    }
}
