using BepInEx.Configuration;
using GameRiver.Client;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MechaCommunityMod.Configuration;
using TMPro;
using UnityEngine;
using UnityEngine.U2D;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace MechaCommunityMod.Plugins.BattleStatistics;

[HarmonyPatch(typeof(MainUiTopPanel), nameof(MainUiTopPanel.ShowTowerDestroyInfo))]
internal static class TowerDebuffNotices
{
    private static ConfigEntry<string> _mode = null!;
    private static readonly TowerCountdowns Timers = new();

    internal static void Bind(ConfigFile config)
    {
        var setting = SettingsCatalog.TowerDebuffs;
        _mode = config.Bind(setting.Section, setting.Key, DefaultSettings.Choice(setting),
            new ConfigDescription("Countdown only keeps the spiral and time in tenths visible when portraits retract.",
                new AcceptableValueList<string>(setting.Choices!)));
    }

    private static bool Prefix() => _mode.Value != SettingsCatalog.HideTowerDebuffs;

    // MainUiTopPanel updates showTime even when the individual banner is inactive.
    // Keep the native timer for stacking, pauses, battle speed and early clears.
    private static void Postfix(MainUiTopPanel __instance, bool __0, int __2)
    {
        if (_mode.Value != SettingsCatalog.TowerCountdown) return;
        try { Timers.Show(__instance, __0, __2); }
        catch (Exception error)
        {
            BattleStatisticsPlugin.Logger.LogWarning("Could not replace tower notice: " + error.Message);
        }
    }

    internal static void Refresh()
    {
        if (!Timers.Active) return;
        try
        {
            if (_mode.Value == SettingsCatalog.TowerCountdown) Timers.Refresh();
            else Timers.Clear(restore: _mode.Value != SettingsCatalog.HideTowerDebuffs);
        }
        catch (Exception error)
        {
            BattleStatisticsPlugin.Logger.LogWarning("Could not update tower countdown: " + error.Message);
            Clear();
        }
    }

    internal static void Clear()
    {
        Timers.Clear(restore: true);
        TowerBadge.ReleaseResources();
    }
}

internal sealed class TowerBadge
{
    internal readonly PlayerResearchInfo Tip;
    internal readonly PlayerLifeBarAdapter Bar;
    private readonly TowerBadgeLayout _layout;
    private readonly RectTransform _root;
    private readonly RectTransform? _portrait, _teammate, _playerInfoNode;
    private readonly RawImage _plate;
    private readonly TextMeshProUGUI _digits, _shadow;
    private static Texture2D? _frame;
    private static Sprite? _slowIcon;
    private int _tenths;
    private float _x = float.NaN, _y, _alpha = 1;

    internal bool Available => _root != null && Bar != null && Bar.lifeSlider != null;
    internal float Lift => _playerInfoNode != null ? _playerInfoNode.anchoredPosition.y : 0;
    internal bool PortraitVisible => _portrait != null && _portrait.gameObject.activeInHierarchy;
    internal bool Visible
    {
        get => _root.gameObject.activeSelf;
        set => _root.gameObject.SetActive(value);
    }

    internal TowerBadge(PlayerResearchInfo tip, PlayerInfoPanel team, bool right, RectTransform? playerInfoNode)
    {
        Tip = tip;
        Bar = team.lifeBar;
        _playerInfoNode = playerInfoNode;
        _portrait = team.mainPlayerPortrait?.GetComponent<RectTransform>();
        // The extra portrait placeholder can exist even in a two-player match.
        if (MatchClient.Current?.GetPlayerManager()?.GetPlayerCount() > 2)
            _teammate = team.extraPlayerPortrait?.GetComponent<RectTransform>();
        var tab = new GameObject("MechaCommunityMod_TowerCountdown");
        try
        {
            _layout = new TowerBadgeLayout(right);
            tab.layer = Bar.gameObject.layer;
            _root = tab.AddComponent<RectTransform>();
            // Inherit the game's slide animation without moving the tab to a second anchor.
            _root.SetParent(Bar.transform, false);
            _root.anchorMin = _root.anchorMax = _root.pivot = new Vector2(_layout.Edge, 1);
            _root.sizeDelta = new Vector2(TowerBadgeLayout.Width, TowerBadgeLayout.Height);
            _plate = tab.AddComponent<RawImage>();
            _plate.raycastTarget = false;
            _plate.texture = Frame();
            if (right) _plate.uvRect = new Rect(1, 0, -1, 1);

            // Keep the marker next to the portrait on both sides, always upright.
            var marker = SlowIcon();
            var shade = new Color32(10, 13, 22, 215);
            if (marker != null)
            {
                var icon = new GameObject("Slow").AddComponent<RectTransform>();
                icon.gameObject.layer = tab.layer;
                icon.SetParent(_root, false);
                icon.anchorMin = icon.anchorMax = new Vector2(_layout.Edge, .5f);
                icon.sizeDelta = new Vector2(TowerBadgeLayout.IconSize, TowerBadgeLayout.IconSize);
                icon.anchoredPosition = new Vector2(_layout.IconX, 1);
                var image = icon.gameObject.AddComponent<Image>();
                image.raycastTarget = false;
                image.preserveAspect = true;
                image.sprite = marker;
                var shadow = icon.gameObject.AddComponent<Shadow>();
                shadow.effectDistance = new Vector2(0, -1);
                shadow.effectColor = shade;
            }

            var source = Bar.lifeText?.textMeshProUGUI ?? tip.text?.textMeshProUGUI;
            // A one-unit shadow keeps white text readable over terrain without
            // modifying the shared material on the game's HP numbers.
            _shadow = MakeLabel("Shadow", shade, -1);
            _digits = MakeLabel("Seconds", new Color32(233, 237, 246, 255), 0);

            TextMeshProUGUI MakeLabel(string name, Color32 color, float offset)
            {
                var label = new GameObject(name).AddComponent<RectTransform>();
                label.gameObject.layer = tab.layer;
                label.SetParent(_root, false);
                label.anchorMin = Vector2.zero;
                label.anchorMax = Vector2.one;
                label.offsetMin = new Vector2(_layout.LeftInset(marker != null), 2 + offset);
                label.offsetMax = new Vector2(-_layout.RightInset(marker != null), offset);
                var text = label.gameObject.AddComponent<TextMeshProUGUI>();
                if (source != null && source.font != null)
                {
                    text.font = source.font;
                    text.fontSharedMaterial = source.fontSharedMaterial;
                }
                text.alignment = TextAlignmentOptions.Center;
                text.enableAutoSizing = true;
                text.fontSizeMin = 10;
                text.fontSizeMax = 15;
                text.enableWordWrapping = false;
                text.color = color;
                text.raycastTarget = false;
                return text;
            }
        }
        catch { Object.Destroy(tab); throw; }
    }

    private static Sprite? SlowIcon()
    {
        if (_slowIcon != null) return _slowIcon;
        // The spiral may have no active Image. Resolve it from the loaded
        // UI atlas once and share the sprite between both countdowns.
        try
        {
            foreach (var atlas in Resources.FindObjectsOfTypeAll<SpriteAtlas>())
            {
                if (atlas == null) continue;
                var spiral = atlas.GetSprite("Icon_Slow");
                if (spiral != null) return _slowIcon = spiral;
            }
        }
        catch (Exception error)
        {
            BattleStatisticsPlugin.Logger.LogWarning("Could not load Icon_Slow: " + error.Message);
        }
        return null;
    }

    // The flat edge joins the portrait. The opposite corner follows the
    // diagonal and double trim of the nameplate. Both sides share the texture.
    private static Texture2D Frame()
    {
        if (_frame != null) return _frame;
        const int scale = 3, width = TowerBadgeLayout.Width;
        const int w = width * scale, h = TowerBadgeLayout.Height * scale;
        var pixels = new Color32[w * h];
        for (var row = 0; row < h; row++)
        for (var col = 0; col < w; col++)
        {
            float y = (row + .5f) / scale, x = (col + .5f) / scale;
            var edge = Math.Min(y, Math.Min(width - x, (width - x + y - 18) * .7071f));
            // Match the native name strip's translucent face and blue lower lip.
            var shade = 1 - y / TowerBadgeLayout.Height;
            pixels[row * w + col] = edge switch
            {
                < 0 => default,
                < 1.9f => new Color32(140, 154, 189, 255),
                < 2.6f => new Color32(49, 56, 82, 226),
                < 3.7f => new Color32(82, 93, 123, 224),
                _ => new Color32((byte)(33 + 26 * shade), (byte)(36 + 30 * shade),
                    (byte)(41 + 48 * shade), 204)
            };
        }
        var texture = new Texture2D(w, h, TextureFormat.RGBA32, false);
        try
        {
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            texture.SetPixels32(new Il2CppStructArray<Color32>(pixels));
            texture.Apply(false, true);
            return _frame = texture;
        }
        catch { Object.Destroy(texture); throw; }
    }

    internal static void ReleaseResources()
    {
        // GetSprite creates a sprite that shares the game's atlas texture.
        if (_slowIcon != null) Object.Destroy(_slowIcon);
        _slowIcon = null;
        if (_frame != null) Object.Destroy(_frame);
        _frame = null;
    }

    internal void Render(int tenths, int slot, float y, float alpha)
    {
        if (_tenths != tenths)
        {
            _digits.text = _shadow.text = TowerCountdowns.Format(tenths);
            _tenths = tenths;
        }
        if (_alpha != alpha)
        {
            _plate.color = new Color(1, 1, 1, alpha);
            _alpha = alpha;
        }
        var portrait = _portrait != null ? PortraitEnd(_portrait) : 0;
        var teammate = _teammate != null && _teammate.gameObject.activeInHierarchy
            ? PortraitEnd(_teammate) : 0;
        var x = _layout.X(slot, portrait, teammate);
        if (_x == x && _y == y) return;
        _root.anchoredPosition = new Vector2(x, y);
        _x = x;
        _y = y;
    }

    private static float PortraitEnd(RectTransform portrait) =>
        Math.Abs(portrait.anchoredPosition.x) + portrait.rect.width;

    internal void Destroy()
    {
        if (_root != null) Object.Destroy(_root.gameObject);
    }
}
