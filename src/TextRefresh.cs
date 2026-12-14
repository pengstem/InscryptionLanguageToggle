using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace InscryptionLanguageToggle;

internal static class TextRefresh
{
    private sealed class LocalizedSource
    {
        internal string Original;
        internal string Last;
        internal float CharacterSize;
    }

    private sealed class FontSource
    {
        internal Font Ui;
        internal TMP_FontAsset Tmp;
        internal int UiSize;
    }

    private static readonly ComponentCache<Component, LocalizedSource> StaticText = new();
    private static readonly ComponentCache<Component, LocalizedSource> DisplayedText = new();
    private static readonly ComponentCache<Component, FontSource> Fonts = new();
    private static readonly HashSet<Component> Refreshed = new();
    private static readonly Dictionary<Language, TranslationIndex> Indices = new();
    private static Action<LocalizeUI> localizeUi;
    private static Action<LocalizeRegularTextMesh> localizeMesh;

    internal static Font NotificationFont { get; private set; }

    internal static void Install(Harmony harmony)
    {
        localizeUi = Patches.Bind<LocalizeUI>("LocalizeText");
        localizeMesh = Patches.Bind<LocalizeRegularTextMesh>("LocalizeTextMesh");
        Patches.Method(harmony, typeof(LocalizeUI), "Awake", typeof(TextRefresh), nameof(CaptureStatic), nameof(RememberStatic));
        Patches.Method(harmony, typeof(LocalizeRegularTextMesh), "Awake", typeof(TextRefresh), nameof(CaptureStatic), nameof(RememberStatic));
        Patches.Method(harmony, typeof(LocalizeFont), "Awake", typeof(TextRefresh), nameof(CaptureFont));
    }

    internal static IEnumerable<T> InScene<T>() where T : Component
    {
        foreach (var component in Resources.FindObjectsOfTypeAll<T>())
        {
            if (component != null && component.gameObject.scene.IsValid() && component.gameObject.scene.isLoaded)
                yield return component;
        }
    }

    internal static void SetNotificationFont(Language target)
    {
        FontReplacementData.Initialize();
        NotificationFont = FontReplacementData.instance.languageFontReplacements
            .Find(group => group.languages.Contains(target))?.fontReplacements.Find(entry => entry.Font != null)?.Font;
    }

    internal static void Refresh(Language previous, Language target)
    {
        Refreshed.Clear();
        Indices.Clear();
        SetNotificationFont(target);

        foreach (var localizer in InScene<LocalizeUI>())
            RefreshStatic(localizer, localizer.GetComponent<Text>(), () => localizeUi(localizer));
        foreach (var localizer in InScene<LocalizeRegularTextMesh>())
            RefreshStatic(localizer, localizer.GetComponent<TextMesh>(), () => localizeMesh(localizer));
        foreach (var localizer in InScene<LocalizeTMPro>())
        {
            var label = localizer.GetComponent<TMP_Text>();
            if (label == null || (!localizer.gameObject.activeInHierarchy && !Fonts.TryGetValue(label, out _)))
                continue;
            ApplyFont(label, target);
            localizer.Localize();
            Refreshed.Add(label);
        }
        foreach (var localizer in InScene<LocalizeFont>())
        {
            var label = FindLabel(localizer);
            if (label != null && Fonts.TryGetValue(label, out var source))
                ApplyFont(label, source, target);
        }

        DialogueRefresh.Refresh(previous, target, Refreshed);
        foreach (var label in InScene<Text>())
            RefreshMatchingLabel(label, previous, target);
        foreach (var label in InScene<TMP_Text>())
            RefreshMatchingLabel(label, previous, target);
        foreach (var label in InScene<TextMesh>())
            RefreshMatchingLabel(label, previous, target);
        Refreshed.Clear();
    }

    internal static void Trim()
    {
        StaticText.Trim();
        DisplayedText.Trim();
        Fonts.Trim();
        Refreshed.Clear();
        Indices.Clear();
    }

    private static void CaptureStatic(Component __instance)
    {
        var label = FindLabel(__instance);
        if (label == null)
            return;

        var source = StaticText.GetOrCreateValue(label);
        source.Original = GetText(label);
        source.CharacterSize = label is TextMesh mesh ? mesh.characterSize : 0;
    }

    private static void RememberStatic(Component __instance)
    {
        var label = FindLabel(__instance);
        if (label != null && StaticText.TryGetValue(label, out var source))
            source.Last = GetText(label);
    }

    private static void RefreshStatic(Component localizer, Component label, Action localize)
    {
        if (label == null || !StaticText.TryGetValue(label, out var source) || GetText(label) != source.Last)
            return;

        SetText(label, source.Original);
        if (label is TextMesh mesh)
            mesh.characterSize = source.CharacterSize;
        localize();
        source.Last = GetText(label);
        Refreshed.Add(label);
    }

    private static void CaptureFont(LocalizeFont __instance)
    {
        var label = FindLabel(__instance);
        if (label != null)
            Fonts.GetValue(label, ReadFont);
    }

    private static FontSource ReadFont(Component label) => label is Text ui
        ? new FontSource { Ui = ui.font, UiSize = ui.fontSize }
        : new FontSource { Tmp = (label as TMP_Text)?.font };

    internal static void RememberFont(Text label, Font englishFont, int englishSize)
    {
        var source = Fonts.GetValue(label, ReadFont);
        source.Ui = englishFont;
        source.UiSize = englishSize;
    }

    internal static void ApplyFont(Component label, Language language)
    {
        if (label is Text || label is TMP_Text)
            ApplyFont(label, Fonts.GetValue(label, ReadFont), language);
    }

    private static void ApplyFont(Component label, FontSource source, Language language)
    {
        if (label is Text ui && source.Ui != null)
        {
            var replacement = FontReplacementData.GetReplacementData(source.Ui, language);
            var font = replacement?.Font ?? source.Ui;
            ui.font = font;
            ui.fontSize = !font.dynamic ? font.fontSize : replacement == null ? source.UiSize :
                Mathf.Max(1, Mathf.RoundToInt(source.UiSize * replacement.FontSizeModifier));
        }
        else if (label is TMP_Text tmp && source.Tmp != null)
        {
            var target = FontReplacementData.GetReplacement(source.Tmp, language) ?? source.Tmp;
            if (tmp.font != target)
            {
                var material = tmp.fontSharedMaterial;
                bool usesCustomShader = material != null && tmp.font != null &&
                    material.shader != tmp.font.material.shader;
                tmp.font = target;
                if (usesCustomShader)
                {
                    // Keep the mesh's shader/color while taking the target font's texture atlas.
                    var updated = tmp.fontMaterial;
                    updated.shader = material.shader;
                    if (updated.HasProperty("_FaceColor") && material.HasProperty("_FaceColor"))
                        updated.SetColor("_FaceColor", material.GetColor("_FaceColor"));
                }
            }
        }
    }

    internal static string FindEnglish(string shown, Language language)
    {
        if (string.IsNullOrEmpty(shown))
            return shown;
        if (!Indices.TryGetValue(language, out var index) || index.Count != Localization.Translations.Count)
            Indices[language] = index = new TranslationIndex(language);

        return index.Find(shown);
    }

    private static void RefreshMatchingLabel(Component label, Language previous, Language target)
    {
        if (!label.gameObject.activeInHierarchy || Refreshed.Contains(label) ||
            label.GetComponentInParent<InputField>() != null || label.GetComponentInParent<TMP_InputField>() != null ||
            label.GetComponentInParent<KeyboardInputHandler>() != null)
            return;

        var current = GetText(label);
        if (string.IsNullOrWhiteSpace(current))
            return;

        var state = DisplayedText.GetOrCreateValue(label);
        if (state.Last != current)
        {
            state.Original = FindEnglish(current, previous);
            if (state.Original == null)
                return;
        }

        // Preserve capitalization where it can be read from the rendered source.
        var localized = Localization.Translate(state.Original);
        if (current != current.ToLowerInvariant() && current == current.ToUpperInvariant())
            localized = Localization.ToUpper(localized);
        if (current != localized)
        {
            ApplyFont(label, target);
            SetText(label, localized);
        }
        state.Last = localized;
    }

    private static Component FindLabel(Component owner) =>
        (Component)owner.GetComponent<Text>() ?? (Component)owner.GetComponent<TMP_Text>() ?? owner.GetComponent<TextMesh>();

    internal static string GetText(Component label) => label is Text ui ? ui.text :
        label is TMP_Text tmp ? tmp.text : ((TextMesh)label).text;

    private static void SetText(Component label, string value)
    {
        if (label is Text ui)
            ui.text = value;
        else if (label is TMP_Text tmp)
            tmp.text = value;
        else
            ((TextMesh)label).text = value;
    }

    private sealed class TranslationIndex
    {
        private readonly Dictionary<string, string> byValue = new(StringComparer.OrdinalIgnoreCase);
        internal int Count { get; }

        internal TranslationIndex(Language language)
        {
            Count = Localization.Translations.Count;
            foreach (var row in Localization.Translations)
            {
                Add(row.englishString, row.englishString);
                if (language != Language.English && row.values.TryGetValue(language, out var value))
                    Add(value, row.englishString);
                if (language != Language.English && row.femaleGenderValues.TryGetValue(language, out value))
                    Add(value, row.englishString);
            }
        }

        private void Add(string value, string english)
        {
            if (string.IsNullOrWhiteSpace(value) || string.IsNullOrEmpty(english))
                return;
            var key = Key(value);
            if (byValue.TryGetValue(key, out var prior) && !string.Equals(prior, english, StringComparison.OrdinalIgnoreCase))
                byValue[key] = null;
            else
                byValue[key] = english;
        }

        internal string Find(string value) => byValue.TryGetValue(Key(value), out var english) ? english : null;

        private static string Key(string value) => value.Replace("<br>", "").Replace("\r", "").Replace("\n", "").Trim();
    }
}
