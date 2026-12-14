using System;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace InscryptionLanguageToggle;

public sealed partial class Plugin
{
    private static readonly KeyCode[] Modifiers =
    {
        KeyCode.LeftControl, KeyCode.RightControl, KeyCode.LeftShift,
        KeyCode.RightShift, KeyCode.LeftAlt, KeyCode.RightAlt
    };

    private static readonly KeyCode[] Keys = Enum.GetValues(typeof(KeyCode)).Cast<KeyCode>()
        .Where(k => k > KeyCode.None && k < KeyCode.Mouse0 && !Modifiers.Contains(k)).Distinct().ToArray();

    private ConfigEntry<KeyCode> rebindKey;
    private bool listening;
    private KeyCode waitForRelease;
    private bool chinese;
    private bool fromMenu;

    private string ShortcutLabel()
    {
        var shortcut = toggleKey.Value;
        var parts = shortcut.Modifiers.Select(k => k.ToString().Replace("Left", "L")
            .Replace("Right", "R").Replace("Control", "Ctrl"));
        return string.Join("+", parts.Concat(new[] { shortcut.MainKey.ToString() }));
    }

    private void BeginCapture(bool menu)
    {
        fromMenu = menu;
        listening = true;
        reservation.Update(toggleKey.Value.MainKey, true);
        chinese = Localization.CurrentLanguage == Language.ChineseSimplified;
        TextRefresh.SetNotificationFont(Localization.CurrentLanguage);
        if (menu)
        {
            notificationUntil = Time.unscaledTime + 10;
            notification = null;
            return;
        }
        ShowBinding(chinese ? $"切换语言 [{ShortcutLabel()}]   请按新快捷键（Esc 取消）" :
            $"Language [{ShortcutLabel()}]   Press new key   (Esc cancels)", 10);
    }

    private bool HandleRebind()
    {
        // Keep Rewired mappings suspended until the captured key is up.
        if (waitForRelease != KeyCode.None)
        {
            if (Application.isFocused && Input.GetKey(waitForRelease))
                return true;
            waitForRelease = KeyCode.None;
        }

        var trigger = rebindKey.Value;
        if (!listening)
        {
            if (!enabledSetting.Value || !Application.isFocused || trigger == KeyCode.None ||
                trigger == toggleKey.Value.MainKey || !Input.GetKeyDown(trigger) || IsTyping())
                return false;

            BeginCapture(false);
            return true;
        }

        if (!Application.isFocused || !enabledSetting.Value || Time.unscaledTime >= notificationUntil)
        {
            listening = false;
            notificationUntil = 0;
            return false;
        }
        if (!Input.anyKeyDown)
            return true;
        var key = Array.Find(Keys, Input.GetKeyDown);
        if (key == KeyCode.None)
            return true;

        listening = false;
        waitForRelease = key;
        if ((!fromMenu && key == trigger) || key == KeyCode.Escape || IsTyping())
        {
            ShowBinding(chinese ? $"已取消，仍为 {ShortcutLabel()}" : $"Unchanged: {ShortcutLabel()}", 2);
            return true;
        }

        var next = new KeyboardShortcut(key, Modifiers.Where(Input.GetKey).ToArray());
        try
        {
            toggleKey.Value = next;
            if (!Config.SaveOnConfigSet)
                Config.Save();
            ShowBinding(chinese ? $"语言切换键已设为 {ShortcutLabel()}" : $"Language key: {ShortcutLabel()}", 2);
        }
        catch (Exception error)
        {
            Logger.LogError($"Could not save shortcut. {error}");
            ShowBinding("Could not save shortcut", 3);
        }
        return true;
    }

    private void ShowBinding(string message, float seconds)
    {
        notification = message;
        notificationUntil = Time.unscaledTime + seconds;
        Logger.LogInfo(message);
    }
}
