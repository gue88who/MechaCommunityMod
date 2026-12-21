using BepInEx.Configuration;
using FixedMath;
using GameRiver;
using GameRiver.Client;
using GameRiver.Fight;
using HarmonyLib;
using UnityEngine;

namespace MechaCommunityMod.Plugins.BattleStatistics;

// Visual Helpers module. Own the preview outlines; never edit
// beacon commands, selection lists, materials or combat state.
internal static class BeaconSelectionPreview
{
    internal static ConfigEntry<bool> Enabled = null!;
    private static ReleaseCommanderSkillController? _controller;
    private static readonly List<Mech> Candidates = new();
    private static readonly BeaconHighlights Highlights = new();
    private static float _nextUpdate;
    private static float _diagnosticAt;

    internal static void Bind(ConfigFile config) => Enabled = config.Bind("Features", "BeaconSelectionPreview", false,
        "RED - High competitive impact: targeting assistance. Disabled by default; keep off in competitive play. Outline affected units in white before and after beacon placement.");

    internal static void InstallPlacedHighlights()
    {
        if (!Enabled.Value) return;
        var harmony = new Harmony(BattleStatisticsPlugin.Id + ".beacons");
        void Patch(string method, string prefix) => harmony.Patch(AccessTools.Method(typeof(MechManager), method),
            prefix: new HarmonyMethod(typeof(BeaconSelectionPreview), prefix));
        try
        {
            // Fight start and manager teardown both inline the native clear.
            // Only take over additions once all cleanup hooks are available.
            Patch(nameof(MechManager.OnFightStart), nameof(Clear));
            Patch(nameof(MechManager.Clear), nameof(Clear));
            Patch(nameof(MechManager.ClearMoveAttackOutline), nameof(Clear));
            Patch(nameof(MechManager.RemoveMoveAttackOutline), nameof(RemovePlaced));
            Patch(nameof(MechManager.AddMoveAttackOutline), nameof(AddPlaced));
            BattleStatisticsPlugin.Logger.LogInfo("Placed beacon highlights enabled.");
        }
        catch (Exception error)
        {
            harmony.UnpatchSelf();
            BattleStatisticsPlugin.Logger.LogWarning("Using native beacon highlights: " + error.Message);
        }
    }

    // The game has already resolved overlapping beacon regions and movement.
    // Skip only its visual addition, and only if we can draw this model.
    private static bool AddPlaced(Mech __0)
    {
        try
        {
            return !Highlights.TryPlace(__0, Enabled.Value);
        }
        catch (Exception error)
        {
            BattleStatisticsPlugin.Logger.LogWarning("Using native beacon highlight: " + error.Message);
            return true;
        }
    }

    private static void RemovePlaced(Mech __0)
    {
        if (__0 is not null) Highlights.Remove(__0.Pointer);
    }

    internal static void Clear()
    {
        Candidates.Clear(); _controller = null;
        Highlights.Clear();
    }

    private static void EndPreview()
    {
        Candidates.Clear(); _controller = null;
        Highlights.EndPreview();
    }

    private static void Begin(ReleaseCommanderSkillController controller)
    {
        EndPreview();
        if (!Enabled.Value || !MatchSupport.Allowed || controller.GetSkill()?.TryCast<CS_WayPoint>() is null) return;
        var scene = MatchClient.Current?.GetBattleScene();
        var player = scene?.GetInputController()?.GetPlayerController();
        var units = player?.GetUnitManager()?.units;
        var view = scene?.GetBattleView();
        if (units is null || view is null) return;
        for (var index = 0; index < units.Count; index++)
        {
            var mechs = view.GetMeches(units[index]);
            if (mechs is null) continue;
            for (var m = 0; m < mechs.Count; m++)
                if (mechs[m] != null)
                { Candidates.Add(mechs[m]); }
        }
        _controller = controller; _nextUpdate = 0; _diagnosticAt = 0;
        BattleStatisticsPlugin.Logger.LogInfo($"Beacon preview started: {Candidates.Count} friendly models cached.");
    }

    private static void Refresh(CommanderSkillReleaseView release)
    {
        if (_controller is null) return;
        if (!Enabled.Value || _controller.releaseAction?.TryCast<ReleaseCommanderSkillController.MultiReleaseAction>() is not { } action
            || action.currentCount != 0 || release.Pointer != _controller.commanderSkillReleaseView?.Pointer)
        { EndPreview(); return; }
        if (Time.unscaledTime < _nextUpdate) return;
        _nextUpdate = Time.unscaledTime + .1f;
        using var timing = new SlowOperation("beacon selection preview");
        var input = MatchClient.Current?.GetBattleScene()?.GetInputController();
        if (input == null) { EndPreview(); return; }
        // GetReleasePosition can represent a stored waypoint. First-circle
        // preview must follow the native cursor's current map position.
        var selection = new CircleRange((FVector2)input.GetMousePositionOnMap(), _controller.GetSkill().GetSubEffectRange());
        var selected = 0;
        for (var index = 0; index < Candidates.Count; index++)
        {
            var mech = Candidates[index];
            if (mech == null) continue;
            var actor = mech.GetSkillOwner();
            var inside = actor != null && actor.IsAlive() && selection.Overlaps(actor.GetBoundsCircle());
            if (inside) selected++;
            Highlights.Preview(mech, inside);
        }
        if (Time.unscaledTime >= _diagnosticAt)
        {
            _diagnosticAt = Time.unscaledTime + 5;
            BattleStatisticsPlugin.Logger.LogInfo($"Beacon selection diagnostic: selected={selected}/{Candidates.Count}, center={FPoint.ToFloat(selection.center.x):0.##},{FPoint.ToFloat(selection.center.y):0.##}, radius={FPoint.ToFloat(selection.radius):0.##}.");
        }
    }

    [HarmonyPatch(typeof(ReleaseCommanderSkillController), nameof(ReleaseCommanderSkillController.Enter))]
    private static class Enter
    {
        private static void Postfix(ReleaseCommanderSkillController __instance)
        { try { Begin(__instance); } catch (Exception error) { EndPreview(); BattleStatisticsPlugin.Logger.LogWarning("Beacon preview unavailable: " + error.Message); } }
    }
    [HarmonyPatch(typeof(CommanderSkillReleaseView), nameof(CommanderSkillReleaseView.UpdatePosition))]
    private static class UpdatePosition
    {
        private static void Postfix(CommanderSkillReleaseView __instance)
        { try { Refresh(__instance); } catch (Exception error) { EndPreview(); BattleStatisticsPlugin.Logger.LogWarning("Beacon preview failed: " + error.Message); } }
    }
    [HarmonyPatch(typeof(ReleaseCommanderSkillController), nameof(ReleaseCommanderSkillController.Exit))]
    private static class Exit { private static void Prefix() => EndPreview(); }
    [HarmonyPatch(typeof(CommanderSkillReleaseView), nameof(CommanderSkillReleaseView.Hide))]
    private static class Hide { private static void Prefix() => EndPreview(); }
}
