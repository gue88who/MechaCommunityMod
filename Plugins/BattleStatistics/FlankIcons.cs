using BepInEx.Configuration;
using GameRiver.Client;
using HarmonyLib;
using MechaCommunityMod.Configuration;

namespace MechaCommunityMod.Plugins.BattleStatistics;

// The native view calls this check both to create the marker and to refresh
// existing markers. Leave its team, deployment and travel rules in control.
[HarmonyPatch(typeof(CardBaseView), nameof(CardBaseView.IsInAssaultMarkArea))]
internal static class FlankIcons
{
    private static ConfigEntry<string> _mode = null!;
    private static readonly FlankIconHistory History = new();

    internal static void Bind(ConfigFile config)
    {
        var setting = SettingsCatalog.FlankIcons;
        _mode = config.Bind(setting.Section, setting.Key, DefaultSettings.Choice(setting),
            new ConfigDescription("Show enemy flank icons normally, hide them, or show only the first two rounds per squad on each flank.",
                new AcceptableValueList<string>(setting.Choices!)));
    }

    private static void Postfix(CardBaseView __instance, ref bool __result)
    {
        var mode = _mode.Value;
        if (mode == SettingsCatalog.HideFlankIcons) { __result = false; return; }
        if (mode != SettingsCatalog.BriefFlankIcons) return;
        try
        {
            var match = MatchClient.Current;
            var squad = __instance.GetUnit();
            if (match is null || squad is null) return;
            var region = IntPtr.Zero;
            if (__result)
            {
                var territory = __instance.owner?.GetTerritoryManager()?.GetTerritory();
                var element = squad.GetMapElement();
                if (territory is null || element is null) return;
                var flank = territory.GetRegionForPosition(element.GetPosition());
                if (flank is null) return;
                region = flank.Pointer;
            }
            __result = History.Visible(match.Pointer, match.StartTimeStamp, match.RoundCount, squad.Pointer, region);
        }
        catch (Exception error)
        {
            BattleStatisticsPlugin.Logger.LogWarning("Using the native flank icon: " + error.Message);
        }
    }
}
