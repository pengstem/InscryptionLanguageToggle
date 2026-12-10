using System;
using HarmonyLib;

namespace InscryptionLanguageToggle;

internal static class LanguageSession
{
    private static Action<Language> load;
    private static Language? temporaryLanguage;

    internal static void Install(Harmony harmony)
    {
        var setter = AccessTools.PropertySetter(typeof(Localization), nameof(Localization.CurrentLanguage));
        harmony.Patch(AccessTools.PropertyGetter(typeof(Localization), nameof(Localization.CurrentLanguage)),
            prefix: new HarmonyMethod(typeof(LanguageSession), nameof(ReadOverride)));
        harmony.Patch(setter, postfix: new HarmonyMethod(typeof(LanguageSession), nameof(NativeLanguageSet)));
        load = (Action<Language>)Delegate.CreateDelegate(typeof(Action<Language>),
            AccessTools.DeclaredMethod(typeof(Localization), "TryLoadLanguage", new[] { typeof(Language) }));
    }

    internal static bool IsBuiltIn(Language language) => language >= Language.English && language < Language.NUM_LANGUAGES;

    internal static void Change(Language target, bool persist)
    {
        var previousOverride = temporaryLanguage;
        temporaryLanguage = target;
        try
        {
            // Native CSV callbacks can read the new language while it is being loaded.
            load(target);
            if (target != Language.English &&
                (Localization.Translations.Count == 0 || !Localization.Translations[0].values.ContainsKey(target)))
                throw new InvalidOperationException($"The game's translation table for {target} could not be loaded.");
        }
        catch
        {
            temporaryLanguage = previousOverride;
            throw;
        }

        if (!persist)
            return;
        Localization.CurrentLanguage = target;
        GameOptions.SaveOptions();
        UnityEngine.PlayerPrefs.Save();
    }

    internal static void Clear() => temporaryLanguage = null;

    private static bool ReadOverride(ref Language __result)
    {
        if (!temporaryLanguage.HasValue)
            return true;
        __result = temporaryLanguage.Value;
        return false;
    }

    private static void NativeLanguageSet() => Clear();
}

internal static class Patches
{
    internal static void Method(Harmony harmony, Type type, string method, Type owner,
        string prefix = null, string postfix = null, Type[] arguments = null)
    {
        var target = AccessTools.DeclaredMethod(type, method, arguments)
            ?? throw new MissingMethodException(type.FullName, method);
        harmony.Patch(target, prefix == null ? null : new HarmonyMethod(owner, prefix),
            postfix == null ? null : new HarmonyMethod(owner, postfix));
    }

    internal static Action<T> Bind<T>(string method) =>
        (Action<T>)Delegate.CreateDelegate(typeof(Action<T>), AccessTools.DeclaredMethod(typeof(T), method));

    internal static Action<T, TArg> Bind<T, TArg>(string method) =>
        (Action<T, TArg>)Delegate.CreateDelegate(typeof(Action<T, TArg>),
            AccessTools.DeclaredMethod(typeof(T), method, new[] { typeof(TArg) }));
}
