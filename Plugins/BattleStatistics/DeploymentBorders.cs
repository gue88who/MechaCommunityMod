using GameRiver.Client;
using HarmonyLib;

namespace MechaCommunityMod.Plugins.BattleStatistics;

// ShowRange activates the pulsing ground rectangle directly, bypassing
// SelectionEffectView.ShowBorder. Let the game handle movement tips first.
[HarmonyPatch(typeof(MapElementBaseView), nameof(MapElementBaseView.ShowRange))]
internal static class DeploymentBorders
{
    private static void Postfix(MapElementBaseView __instance)
    {
        if (!BattleStatisticsFeatures.HideGreenSquadBorders.Value) return;
        try
        {
            var card = __instance.TryCast<CardBaseView>();
            if (card == null || card.GetUnit()?.IsOldUnit() != true) return;
            var effect = card.selectionEffect;
            if (effect != null && effect.borderRoot != null) effect.HideBorder();
        }
        catch (Exception error)
        {
            BattleStatisticsPlugin.Logger.LogWarning("Could not hide the squad ground border: " + error.Message);
        }
    }
}
