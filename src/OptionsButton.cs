using System;
using GBC;
using UnityEngine;
using UnityEngine.UI;

namespace InscryptionLanguageToggle;

public sealed partial class Plugin
{
    private static Plugin owner;

    private void InstallOptions()
    {
        owner = this;
        try
        {
            Patches.Method(harmony, typeof(OptionsUI), "Start", typeof(Plugin), postfix: nameof(AddShortcut));
        }
        catch (Exception error)
        {
            Logger.LogWarning($"Settings button unavailable. Use ToggleKey in the configuration file. {error}");
        }
    }

    private static void AddShortcut(GenericUIButton ___setLanguageButton)
    {
        if (owner == null || ___setLanguageButton == null)
            return;
        var parent = ___setLanguageButton.transform.parent;
        if (parent.GetComponent<ShortcutRow>() != null)
            return;
        try
        {
            parent.gameObject.AddComponent<ShortcutRow>().Initialize(___setLanguageButton);
        }
        catch (Exception error)
        {
            Log.LogWarning($"Could not add the shortcut to Options. {error}");
        }
    }

    // Runs only while the gameplay tab is visible. The native language
    // confirmation always has priority over our button in the same slot.
    private sealed class ShortcutRow : MonoBehaviour
    {
        private GenericUIButton original;
        private GenericUIButton button;
        private PixelText label;
        private Vector3 nativeScale;
        private string caption;
        private bool wasListening;
        private Language language;

        internal void Initialize(GenericUIButton template)
        {
            original = template;
            button = Instantiate(template, template.transform.parent, false);
            button.name = "Button_LanguageShortcut";
            button.ClearDelegates();
            label = button.GetComponentInChildren<PixelText>(true);
            nativeScale = label.transform.localScale;
            label.GetComponentInChildren<Text>(true).horizontalOverflow = HorizontalWrapMode.Overflow;
            button.CursorSelectStarted += _ =>
            {
                if (owner == null || original.gameObject.activeSelf)
                    return;
                if (owner.listening)
                    Cancel();
                else
                    owner.BeginCapture(true);
                caption = null;
            };
            LateUpdate();
        }

        private void LateUpdate()
        {
            if (original == null || button == null || label == null)
                return;
            bool visible = owner != null && owner.enabledSetting.Value && !original.gameObject.activeSelf;
            if (button.gameObject.activeSelf != visible)
                button.gameObject.SetActive(visible);
            if (!visible)
            {
                Cancel();
                return;
            }

            if (caption != null && language == Localization.CurrentLanguage && wasListening == owner.listening)
                return;
            language = Localization.CurrentLanguage;
            wasListening = owner.listening;
            bool zh = language == Language.ChineseSimplified;
            caption = wasListening ? (zh ? "请按新键  ESC 取消" : "PRESS KEY (ESC BACK)") :
                (zh ? "语言切换键  " : "LANGUAGE KEY  ") + owner.ShortcutLabel();
            label.SetText(caption);
            label.transform.localScale = nativeScale * Mathf.Min(1f, 21f / caption.Length);
        }

        private void OnDisable()
        {
            caption = null;
            Cancel();
        }

        private static void Cancel()
        {
            if (owner == null || !owner.listening || !owner.fromMenu)
                return;
            owner.listening = false;
            owner.notificationUntil = 0;
        }
    }
}
