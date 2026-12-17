using System;
using System.IO;
using System.Threading;
using BepInEx;
using HarmonyLib;

namespace LilithMod;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class LilithModPlugin : BaseUnityPlugin
{
    public const string PluginGuid = "com.codex.lilith.mod";
    public const string PluginName = "Lilith Mod";
    public const string PluginVersion = "0.3.5";

    internal static BepInEx.Logging.ManualLogSource PluginLog { get; private set; } = null!;
    private static LilithModPlugin? _instance;

    private Harmony? _harmony;
    private CompanionProcess? _companion;

    private void Awake()
    {
        _instance = this;
        PluginLog = Logger;
        Logger.LogInfo($"{PluginName} {PluginVersion} loaded");
        Logger.LogInfo($"Process: {Paths.ExecutablePath}");
        Logger.LogInfo($"Runtime: {Environment.Version}");

        bool noPatches = File.Exists(Path.Combine(Paths.PluginPath, "LilithMod.no-patches"));
        bool noRuntime = File.Exists(Path.Combine(Paths.PluginPath, "LilithMod.no-runtime"));
        bool patchesOnly = File.Exists(Path.Combine(Paths.PluginPath, "LilithMod.patches-only"));
        bool fullMode = File.Exists(Path.Combine(Paths.PluginPath, "LilithMod.full"));
        if (fullMode)
        {
            noPatches = false;
            noRuntime = false;
        }
        if (patchesOnly && !fullMode)
        {
            noPatches = false;
            noRuntime = true;
        }
        if (File.Exists(Path.Combine(Paths.PluginPath, "LilithMod.probe-only")) && !noPatches && !noRuntime && !fullMode)
        {
            Logger.LogWarning("Probe-only sentinel present; runtime component and patches are disabled");
            return;
        }

        if (!noPatches)
        {
            _harmony = new Harmony(PluginGuid);
            try
            {
                _harmony.PatchAll(typeof(LilithModPlugin).Assembly);
                CrossScreenDragPatches.Apply(_harmony);
                Logger.LogInfo("Game hooks registered");
            }
            catch (Exception error)
            {
                // F8, the tray and Companion can still work if an optional hook breaks.
                Logger.LogError($"Some game hooks failed. Try F8 for chat. {error}");
            }
        }
        if (!noRuntime)
        {
            _companion = CompanionProcess.TryStart();
            gameObject.AddComponent<LilithRuntimeBehaviour>();
        }
        if (noPatches || noRuntime)
        {
            Logger.LogWarning($"Diagnostic sentinel active: noPatches={noPatches}, noRuntime={noRuntime}");
        }
        Logger.LogInfo($"Runtime chat component registered: {!noRuntime}");
    }

    private void OnDestroy()
    {
        StopCompanion();
        if (ReferenceEquals(_instance, this))
        {
            _instance = null;
        }
        _harmony?.UnpatchSelf();
    }

    internal static void ShutdownCompanion()
    {
        _instance?.StopCompanion();
    }

    internal static void EnsureCompanionRunning()
    {
        _instance?.EnsureCompanion();
    }

    private void EnsureCompanion()
    {
        if (_companion is not null && !_companion.HasExited)
        {
            return;
        }
        if (CompanionProcess.IsRuntimeRunning())
        {
            return;
        }
        CompanionProcess? previous = Interlocked.Exchange(ref _companion, null);
        previous?.Dispose();
        Logger.LogWarning("Companion is unavailable; attempting restart");
        _companion = CompanionProcess.TryStart();
    }

    private void StopCompanion()
    {
        CompanionProcess? companion = Interlocked.Exchange(ref _companion, null);
        if (companion is null)
        {
            return;
        }
        Logger.LogInfo("Stopping Companion process");
        companion.Dispose();
    }
}
