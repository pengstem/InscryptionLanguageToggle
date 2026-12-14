using System;
using System.Collections.Generic;
using DiskCardGame;
using HarmonyLib;
using Rewired;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace InscryptionLanguageToggle;

internal sealed class HotkeyReservation : IDisposable
{
    private readonly List<ActionElementMap> reserved = new();
    private KeyCode lastKey;
    private static bool capturing;
    private bool dirty = true;
    private static KeyCode titlePress;

    internal HotkeyReservation(Harmony harmony)
    {
        // The title's "any key" prompt reads Unity input directly, outside Rewired.
        var closures = AccessTools.Inner(typeof(StartScreenController), "<>c");
        var anyKey = closures == null ? null : AccessTools.DeclaredMethod(closures, "<StartSequence>b__9_1");
        if (anyKey != null)
            harmony.Patch(anyKey, postfix: new HarmonyMethod(typeof(HotkeyReservation), nameof(ExcludeTitlePress)));
        ReInput.InitializedEvent += Invalidate;
        SceneManager.sceneLoaded += SceneLoaded;
    }

    internal void Update(KeyCode key, bool capture = false)
    {
        if (key != lastKey || capture != capturing || dirty)
        {
            Restore();
            lastKey = key;
            capturing = capture;
            dirty = false;
            if ((capture || key != KeyCode.None) && ReInput.isReady)
            {
                foreach (var map in ReInput.players.GetPlayer(0).controllers.maps.GetAllMaps<KeyboardMap>())
                {
                    foreach (var binding in map.GetElementMaps())
                    {
                        if (!binding.enabled || (!capture && binding.keyCode != key))
                            continue;
                        binding.enabled = false;
                        reserved.Add(binding);
                        if (!capture)
                            Plugin.Log.LogDebug($"Reserved {key} from Rewired action {binding.actionDescriptiveName}.");
                    }
                }
            }
        }

        if (titlePress != KeyCode.None && !Input.GetKey(titlePress))
            titlePress = KeyCode.None;
    }

    internal void ConsumeTitlePress(KeyCode key) => titlePress = key;

    private static void ExcludeTitlePress(ref bool __result)
    {
        if (capturing || (titlePress != KeyCode.None && Input.GetKey(titlePress)))
            __result = false;
    }

    private void SceneLoaded(Scene scene, LoadSceneMode mode) => Invalidate();
    private void Invalidate() => dirty = true;

    private void Restore()
    {
        foreach (var binding in reserved)
            binding.enabled = true;
        reserved.Clear();
    }

    public void Dispose()
    {
        ReInput.InitializedEvent -= Invalidate;
        SceneManager.sceneLoaded -= SceneLoaded;
        capturing = false;
        titlePress = KeyCode.None;
        Restore();
    }
}
