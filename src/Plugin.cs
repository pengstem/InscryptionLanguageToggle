using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace InscryptionLanguageToggle;

[BepInPlugin(Id, "Inscryption Language Toggle", "1.2.0")]
public sealed partial class Plugin : BaseUnityPlugin
{
    public const string Id = "dev.nastem.inscryptionlanguagetoggle";

    private Harmony harmony;
    private ConfigEntry<bool> enabledSetting;
    private ConfigEntry<KeyboardShortcut> toggleKey;
    private ConfigEntry<Language> primary;
    private ConfigEntry<Language> secondary;
    private ConfigEntry<bool> showNotification;
    private ConfigEntry<bool> persist;
    private KeyCode heldKey;
    private string notification;
    private float notificationUntil;
    private GUIStyle notificationStyle;
    private HotkeyReservation reservation;

    internal static ManualLogSource Log { get; private set; }

    private void Awake()
    {
        Log = Logger;
        enabledSetting = Config.Bind("General", "Enabled", true, "Enable the language shortcut.");
        toggleKey = Config.Bind("General", "ToggleKey", new KeyboardShortcut(KeyCode.Z),
            "One key or a BepInEx shortcut such as F8 or Z + LeftShift.");
        rebindKey = Config.Bind("General", "RebindKey", KeyCode.F7,
            "Press to change ToggleKey in game. Press again to cancel. None disables only this extra shortcut.");
        primary = Config.Bind("General", "PrimaryLanguage", Language.English, "First built-in game language.");
        secondary = Config.Bind("General", "SecondaryLanguage", Language.ChineseSimplified, "Second built-in game language.");
        showNotification = Config.Bind("General", "ShowNotification", true, "Show a short language indicator.");
        persist = Config.Bind("General", "PersistLanguage", false, "Store the selected language in the game's options.");

        harmony = new Harmony(Id);
        try
        {
            LanguageSession.Install(harmony);
            TextRefresh.Install(harmony);
            DialogueRefresh.Install(harmony);
            GameRefresh.Install(harmony);
            reservation = new HotkeyReservation(harmony);
            InstallOptions();
            SceneManager.sceneUnloaded += TrimScene;
            Logger.LogInfo($"Ready. Shortcut: {toggleKey.Value}.");
        }
        catch (Exception error)
        {
            harmony.UnpatchSelf();
            enabled = false;
            Logger.LogError($"Could not initialize. Check the game and BepInEx versions. {error}");
        }
    }

    private void Update()
    {
        var shortcut = toggleKey.Value;
        var first = primary.Value;
        var second = secondary.Value;
        var validPair = LanguageSession.IsBuiltIn(first) && LanguageSession.IsBuiltIn(second) && first != second;
        var activeKey = enabledSetting.Value && validPair ? shortcut.MainKey : KeyCode.None;
        if (HandleRebind())
            return;
        reservation.Update(activeKey);

        // The release latch also rejects operating-system key repeats.
        if (heldKey != KeyCode.None)
        {
            if (Input.GetKey(heldKey))
                return;
            heldKey = KeyCode.None;
        }

        if (!enabledSetting.Value || !Application.isFocused || shortcut.MainKey == KeyCode.None ||
            !Input.GetKeyDown(shortcut.MainKey))
            return;

        if (!shortcut.IsDown())
            return;
        heldKey = shortcut.MainKey;
        if (IsTyping())
            return;

        if (!validPair)
        {
            Logger.LogWarning("Choose two distinct built-in game languages.");
            return;
        }

        var previous = Localization.CurrentLanguage;
        var target = previous == first ? second : first;
        try
        {
            reservation.ConsumeTitlePress(heldKey);
            LanguageSession.Change(target, persist.Value);
            TextRefresh.Refresh(previous, target);
            GameRefresh.Refresh(previous, target);
            if (showNotification.Value)
            {
                notification = target == Language.ChineseSimplified ? "简体中文" :
                    target == Language.ChineseTraditional ? "繁體中文" : target.ToString();
                notificationUntil = Time.unscaledTime + 1.35f;
            }
            Logger.LogInfo($"{previous} -> {target} ({SceneManager.GetActiveScene().name})");
        }
        catch (Exception error)
        {
            Logger.LogError($"Could not switch from {previous} to {target}. {error}");
        }
    }

    private static bool IsTyping()
    {
        var selected = EventSystem.current?.currentSelectedGameObject;
        if (selected != null && (selected.GetComponentInParent<InputField>()?.isFocused == true ||
                                selected.GetComponentInParent<TMP_InputField>()?.isFocused == true))
            return true;

        if (GUIUtility.keyboardControl != 0 || TouchScreenKeyboard.visible)
            return true;

        // Inscryption uses this custom IMGUI handler for the terminal and card naming.
        foreach (var input in FindObjectsOfType<KeyboardInputHandler>())
        {
            if (input.isActiveAndEnabled)
                return true;
        }
        return false;
    }

    private void OnGUI()
    {
        if (notification == null || Time.unscaledTime >= notificationUntil || Event.current.type != EventType.Repaint)
            return;

        if (notificationStyle == null)
        {
            notificationStyle = new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 16,
                padding = new RectOffset(15, 15, 5, 5)
            };
        }
        notificationStyle.font = TextRefresh.NotificationFont;
        notificationStyle.fontSize = notificationStyle.font != null && !notificationStyle.font.dynamic ? 0 : 16;
        var width = Mathf.Min(Screen.width - 32, Mathf.Max(184, notificationStyle.CalcSize(new GUIContent(notification)).x + 12));
        GUI.Box(new Rect(Screen.width - width - 16, 16, width, 36), notification, notificationStyle);
    }

    private void OnDestroy()
    {
        SceneManager.sceneUnloaded -= TrimScene;
        owner = null;
        reservation?.Dispose();
        LanguageSession.Clear();
        harmony?.UnpatchSelf();
    }

    private static void TrimScene(Scene scene)
    {
        TextRefresh.Trim();
        DialogueRefresh.Trim();
        GameRefresh.Trim();
    }
}
