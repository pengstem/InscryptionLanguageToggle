using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Text.RegularExpressions;
using DiskCardGame;
using GBC;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace InscryptionLanguageToggle;

internal static class DialogueRefresh
{
    private sealed class DialogueLine
    {
        internal string Source;
        internal string[] Variables;
        internal string NativeDisplay;
        internal string LastDisplay;
    }

    private sealed class RevealingLine
    {
        internal string Source;
        internal string Original;
        internal string NativeDisplay;
        internal string LastDisplay;
        internal string Alternate;
        internal int OriginalLength;
        internal int LastHiddenCount;
        internal string LastProjection;
    }

    private sealed class PixelLine
    {
        internal string Source;
        internal string Last;
    }

    private const string HiddenColor = "<color=#00000000>";
    private static readonly ComponentCache<TextDisplayer, DialogueLine> Dialogue = new();
    private static readonly ComponentCache<SequentialText, RevealingLine> Revealing = new();
    private static readonly ComponentCache<PixelText, PixelLine> PixelLabels = new();
    private static readonly Dictionary<string, Localization.Translation> EmbeddedSpeech = new(StringComparer.Ordinal);
    private static readonly Regex EmbeddedSpeechCode = new(@"\[leshy:([^\]]+)\]");

    private static readonly AccessTools.FieldRef<TextDisplayer, Text> DialogueLabel =
        AccessTools.FieldRefAccess<TextDisplayer, Text>("textMesh");
    private static readonly AccessTools.FieldRef<PixelText, Text> PixelLabel =
        AccessTools.FieldRefAccess<PixelText, Text>("mainText");
    private static readonly AccessTools.FieldRef<PixelText, Color> PixelColor =
        AccessTools.FieldRefAccess<PixelText, Color>("defaultColor");
    private static readonly AccessTools.FieldRef<SequentialText, Color> SequentialColor =
        AccessTools.FieldRefAccess<SequentialText, Color>("defaultColor");
    private static readonly AccessTools.FieldRef<PixelSequentialText, PixelText> SequentialPixel =
        AccessTools.FieldRefAccess<PixelSequentialText, PixelText>("pixelText");
    private static FieldInfo speakerFont;
    private static FieldInfo speakerSize;

    [ThreadStatic]
    private static string waitingSource;

    internal static void Install(Harmony harmony)
    {
        var owner = typeof(DialogueRefresh);
        Patches.Method(harmony, typeof(TextDisplayer), nameof(TextDisplayer.ShowUntilInput), owner, postfix: nameof(KeepInputSource));
        Patches.Method(harmony, typeof(TextDisplayer), nameof(TextDisplayer.ShowMessage), owner,
            nameof(UseInputSource), nameof(TrackDialogue));
        var style = AccessTools.Inner(typeof(TextDisplayer), "SpeakerTextStyle");
        speakerFont = AccessTools.DeclaredField(style, "font");
        speakerSize = AccessTools.DeclaredField(style, "fontSizeChange");
        Patches.Method(harmony, typeof(TextDisplayer), "SetTextStyle", owner, postfix: nameof(TrackStyle));
        var autoLine = AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(TextDisplayer), nameof(TextDisplayer.ShowThenClear)));
        harmony.Patch(autoLine, transpiler: new HarmonyMethod(owner, nameof(PreserveAutoClear)));

        Patches.Method(harmony, typeof(SequentialText), nameof(SequentialText.PlayMessage), owner, nameof(TrackReveal));
        Patches.Method(harmony, typeof(SequentialText), nameof(SequentialText.Clear), owner, nameof(ForgetReveal));
        foreach (var type in new[] { typeof(SequentialText), typeof(PixelSequentialText) })
        {
            Patches.Method(harmony, type, "GetText", owner, nameof(ReadNativeReveal));
            Patches.Method(harmony, type, nameof(SequentialText.SetText), owner, nameof(ProjectReveal));
        }
        Patches.Method(harmony, typeof(PixelText), nameof(PixelText.SetText), owner, postfix: nameof(TrackPixelLabel));
    }

    private static void KeepInputSource(string message, ref IEnumerator __result) =>
        __result = WithInputSource(message, __result);

    private static void UseInputSource(ref string message, out string __state)
    {
        __state = waitingSource ?? message;
        message = TryTranslateEmbeddedLine(__state) ?? __state;
    }

    private static void TrackStyle(TextDisplayer __instance, object __0)
    {
        var font = (Font)speakerFont.GetValue(__0);
        var size = (int)speakerSize.GetValue(__0);
        TextRefresh.RememberFont(DialogueLabel(__instance), font, 4 + size);
    }

    private static IEnumerator WithInputSource(string message, IEnumerator original)
    {
        try
        {
            while (true)
            {
                var prior = waitingSource;
                waitingSource = message;
                bool advance;
                try { advance = original.MoveNext(); }
                finally { waitingSource = prior; }
                if (!advance)
                    yield break;
                yield return original.Current;
            }
        }
        finally
        {
            (original as IDisposable)?.Dispose();
        }
    }

    private static void TrackDialogue(TextDisplayer __instance, string __state, string[] variableStrings, string __result)
    {
        var line = Dialogue.GetOrCreateValue(__instance);
        line.Source = TextRefresh.FindEnglish(__state, Localization.CurrentLanguage) ?? __state;
        line.Variables = variableStrings;
        line.NativeDisplay = line.LastDisplay = __result;
    }

    private static IEnumerable<CodeInstruction> PreserveAutoClear(IEnumerable<CodeInstruction> instructions)
    {
        var textGetter = AccessTools.PropertyGetter(typeof(Text), nameof(Text.text));
        var replacement = AccessTools.Method(typeof(DialogueRefresh), nameof(NativeDialogueText));
        var found = false;
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(textGetter))
            {
                found = true;
                instruction.opcode = OpCodes.Call;
                instruction.operand = replacement;
            }
            yield return instruction;
        }
        if (!found)
            throw new InvalidOperationException("Could not bind the dialogue auto-clear check.");
    }

    private static string NativeDialogueText(Text label)
    {
        var display = TextDisplayer.Instance;
        if (display != null && DialogueLabel(display) == label &&
            Dialogue.TryGetValue(display, out var line) && line.LastDisplay == label.text)
            return line.NativeDisplay;
        return label.text;
    }

    private static void TrackReveal(SequentialText __instance, string message)
    {
        var line = Revealing.GetOrCreateValue(__instance);
        line.Source = TextRefresh.FindEnglish(message, Localization.CurrentLanguage) ?? message;
        line.Original = message;
        line.OriginalLength = DialogueParser.GetUnformattedMessage(message).Length;
        line.NativeDisplay = line.LastDisplay = "";
        line.Alternate = null;
    }

    private static void ForgetReveal(SequentialText __instance) => Revealing.Remove(__instance);

    private static bool ReadNativeReveal(SequentialText __instance, ref string __result)
    {
        if (!Revealing.TryGetValue(__instance, out var line) || line.Alternate == null)
            return true;
        __result = line.NativeDisplay;
        return false;
    }

    private static void ProjectReveal(SequentialText __instance, ref string text)
    {
        if (!Revealing.TryGetValue(__instance, out var line))
            return;
        if (!__instance.PlayingMessage)
        {
            Revealing.Remove(__instance);
            return;
        }

        line.NativeDisplay = text;
        if (line.Alternate != null)
            text = ProjectedText(__instance, line);
        line.LastDisplay = text;
    }

    private static void TrackPixelLabel(PixelText __instance, string text, bool parseDialogueCodes)
    {
        // An ordinary write supersedes the former coded line.
        if (!parseDialogueCodes)
        {
            PixelLabels.Remove(__instance);
            return;
        }

        var line = PixelLabels.GetOrCreateValue(__instance);
        line.Source = TextRefresh.FindEnglish(text, Localization.CurrentLanguage) ?? text;
        line.Last = __instance.Text;
    }

    internal static void Refresh(Language previous, Language target, HashSet<Component> refreshed)
    {
        IndexEmbeddedSpeech(previous, target);
        var display = TextDisplayer.Instance;
        if (display != null && Dialogue.TryGetValue(display, out var dialogue))
        {
            var label = DialogueLabel(display);
            refreshed.Add(label);
            if (display.Displaying && label.text == dialogue.LastDisplay)
            {
                var variables = dialogue.Variables?.Select(value =>
                {
                    var source = TextRefresh.FindEnglish(value, previous);
                    return source == null ? value : Localization.Translate(source);
                }).ToArray();
                var source = TryTranslateEmbeddedLine(dialogue.Source) ?? Localization.Translate(dialogue.Source);
                var translated = Localization.ToUpper(DialogueParser.ParseDialogueCodes(source, variables));
                TextRefresh.ApplyFont(label, target);
                label.text = dialogue.LastDisplay = translated;
            }
        }

        foreach (var sequence in TextRefresh.InScene<SequentialText>())
        {
            if (!sequence.gameObject.activeInHierarchy || !Revealing.TryGetValue(sequence, out var line))
                continue;

            Component label = sequence is PixelSequentialText pixel ? PixelLabel(SequentialPixel(pixel)) :
                (Component)sequence.GetComponent<TextMeshPro>();
            if (label == null || TextRefresh.GetText(label) != line.LastDisplay)
                continue;

            refreshed.Add(label);
            var translated = Localization.Translate(line.Source);
            line.Alternate = translated == line.Original ? null : translated;
            line.LastProjection = null;
            TextRefresh.ApplyFont(label, target);
            var visible = line.Alternate == null ? line.NativeDisplay : ProjectedText(sequence, line);
            if (label is Text ui)
                ui.text = visible;
            else
                ((TMP_Text)label).text = visible;
            line.LastDisplay = visible;
        }

        foreach (var pixel in TextRefresh.InScene<PixelText>())
        {
            if (!pixel.gameObject.activeInHierarchy || !PixelLabels.TryGetValue(pixel, out var line))
                continue;
            var label = PixelLabel(pixel);
            if (refreshed.Contains(label) || label.text != line.Last)
                continue;
            TextRefresh.ApplyFont(label, target);
            label.text = line.Last = FormatPixelText(Localization.Translate(line.Source), PixelColor(pixel), 1f);
            refreshed.Add(label);
        }
    }

    internal static void Trim()
    {
        Dialogue.Trim();
        Revealing.Trim();
        PixelLabels.Trim();
    }

    private static void IndexEmbeddedSpeech(Language previous, Language target)
    {
        // Talking cards can pass the translated [leshy:...] argument to the 3D
        // displayer as a standalone line. The CSV key belongs to the parent line.
        EmbeddedSpeech.Clear();
        foreach (var entry in Localization.Translations)
        {
            if (entry.englishString == null || !entry.englishString.Contains("[leshy:"))
                continue;
            AddEmbedded(entry.englishString, entry);
            if (entry.values.TryGetValue(previous, out var old))
                AddEmbedded(old, entry);
            if (entry.values.TryGetValue(target, out var current))
                AddEmbedded(current, entry);
        }
    }

    private static void AddEmbedded(string message, Localization.Translation entry)
    {
        if (message == null)
            return;
        var tokens = EmbeddedSpeechCode.Matches(message);
        if (tokens.Count != 1)
            return;
        var source = tokens[0].Groups[1].Value;
        if (EmbeddedSpeech.TryGetValue(source, out var prior) && prior != entry)
            EmbeddedSpeech[source] = null;
        else
            EmbeddedSpeech[source] = entry;
    }

    private static string TryTranslateEmbeddedLine(string source)
    {
        if (source == null || !EmbeddedSpeech.TryGetValue(source, out var entry) || entry == null)
            return null;
        var translated = EmbeddedSpeechCode.Match(Localization.Translate(entry.englishString));
        return translated.Success ? translated.Groups[1].Value : null;
    }

    private static string ProjectedText(SequentialText sequence, RevealingLine line)
    {
        if (string.IsNullOrEmpty(line.NativeDisplay))
            return line.NativeDisplay;
        int hidden = 0;
        for (int offset = 0; ; offset += HiddenColor.Length)
        {
            offset = line.NativeDisplay.IndexOf(HiddenColor, offset, StringComparison.Ordinal);
            if (offset < 0)
                break;
            hidden++;
        }

        float progress = line.OriginalLength == 0 ? 1f : 1f - (float)hidden / line.OriginalLength;
        if (line.LastProjection == null || hidden != line.LastHiddenCount)
        {
            line.LastHiddenCount = hidden;
            line.LastProjection = FormatPixelText(line.Alternate, SequentialColor(sequence), Mathf.Clamp01(progress));
        }
        return line.LastProjection;
    }

    private static string FormatPixelText(string message, Color initial, float progress)
    {
        var result = new StringBuilder(message.Length * 8);
        var color = initial;
        var shown = Mathf.RoundToInt(DialogueParser.GetUnformattedMessage(message).Length * progress);
        for (int i = 0, visible = 0; i < message.Length;)
        {
            var code = DialogueParser.GetDialogueCode(message, i);
            if (!string.IsNullOrEmpty(code))
            {
                if (code.StartsWith("[c:", StringComparison.Ordinal))
                    color = DialogueParser.GetColorFromCode(code, initial);
                i += code.Length;
                continue;
            }
            result.Append(GameColors.ColorCharacter(message[i++], visible++ < shown ? color : Color.clear));
        }
        return result.ToString();
    }
}
