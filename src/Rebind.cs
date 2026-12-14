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

    private bool HandleRebind(KeyCode activeKey)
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

            listening = true;
            reservation.Update(activeKey, true);
            chinese = Localization.CurrentLanguage == Language.ChineseSimplified;
            TextRefresh.SetNotificationFont(Localization.CurrentLanguage);
            ShowBinding(chinese ? $"切换语言 [{toggleKey.Value}]   请按新快捷键（{trigger} 取消）" :
                $"Language [{toggleKey.Value}]   Press new key   ({trigger} cancels)", 10);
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
        if (key == trigger || key == KeyCode.Escape || IsTyping())
        {
            ShowBinding(chinese ? $"已取消，仍为 {toggleKey.Value}" : $"Unchanged: {toggleKey.Value}", 2);
            return true;
        }

        var next = new KeyboardShortcut(key, Modifiers.Where(Input.GetKey).ToArray());
        try
        {
            toggleKey.Value = next;
            if (!Config.SaveOnConfigSet)
                Config.Save();
            ShowBinding(chinese ? $"语言切换键已设为 {next}" : $"Language key: {next}", 2);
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
