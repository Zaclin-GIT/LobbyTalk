using BepInEx;
using HarmonyLib;
using System;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Audio;

namespace LobbyTalkMod // Updated namespace to match folder structure
{
    [BepInPlugin("com.yourname.unmuteonmenu", "Unmute On Main Menu", "1.1.0")]
    public class UnmuteOnMenu : BaseUnityPlugin
    {
        private Harmony _harmony;

        private void Awake()
        {
            _harmony = new Harmony("com.yourname.unmuteonmenu");
            TryPatchMainMenuAwake();
            TryPatchLobbyEntered();
        }

        private void OnDestroy()
        {
            _harmony?.UnpatchSelf();
        }

        private void TryPatchMainMenuAwake()
        {
            var mainMenuType = AccessTools.TypeByName("MainMenuManager");
            if (mainMenuType == null)
            {
                Logger.LogWarning("MainMenuManager type not found; cannot patch Awake yet.");
                return;
            }

            var awakeMi = AccessTools.Method(mainMenuType, "Awake", Type.EmptyTypes);
            if (awakeMi == null)
            {
                Logger.LogWarning("MainMenuManager.Awake() not found.");
                return;
            }

            var postfixMi = AccessTools.Method(typeof(UnmuteOnMenu), nameof(LobbyTalkEnable));
            _harmony.Patch(awakeMi, postfix: new HarmonyMethod(postfixMi));

            Logger.LogInfo("Patched MainMenuManager.Awake() postfix.");
        }

        private void TryPatchLobbyEntered()
        {
            var netType = AccessTools.TypeByName("MainMenuManager");
            if (netType == null)
            {
                Logger.LogWarning("MainMenuManager type not found; cannot patch LobbyEntered yet.");
                return;
            }

            // public static void SyncPlayerNames(string[] PlayerNames, string[] PlayerRanks)
            var syncMi = AccessTools.Method(netType, "LobbyEntered", new[] { typeof(string), typeof(bool), typeof(ulong) });
            if (syncMi == null)
            {
                Logger.LogWarning("MainMenuManager.LobbyEntered(string[], string[]) not found.");
                return;
            }

            var postfix = AccessTools.Method(typeof(UnmuteOnMenu), nameof(LobbyTalkEnable));
            _harmony.Patch(syncMi, postfix: new HarmonyMethod(postfix));

            Logger.LogInfo("Patched MainMenuManager.LobbyEntered() postfix.");
        }

        // AFTER MainMenuManager.Awake()
        private static void LobbyTalkEnable()
        {
            TryForceUnmute("Dissonance.DissonanceComms", "DissonanceSetup", "DissonanceComms");
            TryForceUnmute("Dissonance.VoiceBroadcastTrigger", "DissonanceSetup", "VoiceBroadcastTrigger");
            SetGlobalVoice();
        }

        // Remove fallback logic: always require RaycastAudioDamper.globalloud, never fallback to a mixer group named "globalloud"
        private static void SetGlobalVoice()
        {
            const string WantedTag = "playbackprefab";
            const string WantedName = "pbpf";
            const float DesiredMaxDistance = 5000f;

            var all = Resources.FindObjectsOfTypeAll<GameObject>();

            var targets = all.Where(go =>
                            go != null &&
                            (SafeCompareTag(go, WantedTag) || go.name == WantedName))
                            .ToArray();

            if (targets.Length == 0)
            {
                Debug.LogWarning("[UnmuteOnMenu] No hidden/inactive playback prefab found by tag 'playbackprefab' or name 'pbpf'.");
                return;
            }

            foreach (var go in targets)
            {
                var src = go.GetComponentInChildren<AudioSource>(true);
                if (src == null)
                {
                    Debug.LogWarning($"[UnmuteOnMenu] '{go.name}' found but has no AudioSource (self or children).");
                    continue;
                }
                src.maxDistance = DesiredMaxDistance;

                var damper =
                    go.GetComponentInParent<RaycastAudioDamper>(true) ??
                    go.GetComponentInChildren<RaycastAudioDamper>(true);

                if (damper != null && damper.globalloud != null)
                {
                    if (damper.ps != null)
                    {
                        damper.ps.outputAudioMixerGroup = damper.globalloud;
                        Debug.Log($"[UnmuteOnMenu] Mixer group set.");

                    }
                    else
                    {
                        src.outputAudioMixerGroup = damper.globalloud;
                        Debug.LogWarning($"[UnmuteOnMenu] RaycastAudioDamper.ps was null on '{go.name}', applied globalloud to found AudioSource instead.");
                    }
                }
                else
                {
                    Debug.LogWarning($"[UnmuteOnMenu] Could not find RaycastAudioDamper/globalloud near '{go.name}'. No fallback applied.");
                }
            }

            Debug.Log($"[UnmuteOnMenu] Set AudioSource.maxDistance to {DesiredMaxDistance}. Mixer group set.");
        }

        private static bool SafeCompareTag(GameObject go, string tag)
        {
            try { return go.CompareTag(tag); }
            catch { return go.tag == tag; } // fallback if CompareTag throws due to undefined tag
        }

        private static void TryForceUnmute(string componentTypeName, string goName, string label)
        {
            var go = GameObject.Find(goName);
            if (!go) return;

            var comp = go.GetComponent(componentTypeName);
            if (comp == null) return;

            var pi = comp.GetType().GetProperty("IsMuted", BindingFlags.Instance | BindingFlags.Public);
            if (pi == null || !pi.CanRead || !pi.CanWrite) return;

            var valObj = pi.GetValue(comp, null);
            var isMuted = valObj is bool b && b;

            if (isMuted)
            {
                pi.SetValue(comp, false, null);
                Debug.Log($"[UnmuteOnMenu] {label}.IsMuted forced to false.");
            }
        }
    }
}
