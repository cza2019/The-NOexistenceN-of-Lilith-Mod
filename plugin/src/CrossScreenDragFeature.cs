using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Reflection;
using Newtonsoft.Json.Linq;
using HarmonyLib;
using UnityEngine;

namespace LilithMod;

internal static class CrossScreenDragFeature
{
    private const float PreferencePollSeconds = 1f;
    private const float MonitorRefreshSeconds = 2f;
    private const float ReleaseSettleSeconds = 0.75f;

    private static readonly string PreferencesPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "LilithAI",
        "ui.json");
    private static readonly MonitorEnumProc MonitorCallback = OnMonitor;
    private static readonly List<DesktopMonitorArea> Monitors = new();

    private static DateTime _preferencesWriteTimeUtc = DateTime.MinValue;
    private static float _nextPreferencePoll;
    private static float _nextMonitorRefresh;
    private static bool _desiredEnabled;
    private static bool _effective;
    private static bool _dragSignal;
    private static bool _wasDragging;
    private static bool _groundTopOverrideActive;
    private static bool _stateLogged;
    private static int _activeMonitorIndex = -1;
    private static int _lastDragMonitorIndex = -1;
    private static float _groundTopWorldY;
    private static string _monitorSignature = string.Empty;
    private static bool _segmentedGroundLogged;
    private static bool _invalidGroundLayoutLogged;
    private static float _releaseLockUntil;
    private static int _releaseMonitorIndex = -1;
    private static int _lastCursorX;
    private static int _lastCursorY;
    private static bool _hasLastCursorPoint;
    private static BoxCollider2D? _leasedGroundCollider;
    private static bool _faulted;

    internal static bool DesiredEnabled => _desiredEnabled;

    internal static bool TryGetGroundTopWorldY(out float groundTopWorldY)
    {
        groundTopWorldY = _groundTopWorldY;
        return _effective && _groundTopOverrideActive;
    }

    internal static void Tick()
    {
        if (_faulted || Environment.OSVersion.Platform != PlatformID.Win32NT) return;
        try
        {
            TickCore();
        }
        catch (Exception error)
        {
            // Keep the guard outside the JIT boundary of game-specific calls.
            _faulted = true;
            Shutdown();
            LilithModPlugin.PluginLog.LogWarning($"Cross-screen enhancement disabled for this run: {error}");
        }
    }

    private static void TickCore()
    {
        float now = Time.unscaledTime;
        RefreshPreference(now);
        if (!_desiredEnabled)
        {
            Deactivate();
            return;
        }

        if (now >= _nextMonitorRefresh)
        {
            _nextMonitorRefresh = now + MonitorRefreshSeconds;
            RefreshMonitors();
        }

        bool originalCrossScreenEnabled = LilithWindow.CrossScreenEnabled;
        if (!originalCrossScreenEnabled || Monitors.Count < 2)
        {
            Deactivate();
            if (!_stateLogged)
            {
                _stateLogged = true;
                LilithModPlugin.PluginLog.LogWarning(
                    originalCrossScreenEnabled
                        ? "Enhanced cross-screen drag is waiting for at least two monitors"
                        : "Enhanced cross-screen drag is enabled in Mod settings, but the game's Cross-Screen Drag setting is off");
            }
            return;
        }

        _stateLogged = false;
        ActiveWindowCollider? active = ActiveWindowCollider.instance;
        if (active is null)
        {
            return;
        }

        if (!TryGetSegmentedGroundColliders(active, out _, out _))
        {
            Deactivate();
            if (!_invalidGroundLayoutLogged)
            {
                _invalidGroundLayoutLogged = true;
                LilithModPlugin.PluginLog.LogWarning(
                    "Enhanced cross-screen drag found an invalid native ground collider layout; waiting for the game to rebuild it");
            }
            return;
        }
        _invalidGroundLayoutLogged = false;
        _effective = true;
        if (!_segmentedGroundLogged)
        {
            _segmentedGroundLogged = true;
            int groundCount = active._groundColliderCount;
            int totalCount = active._screenEdgeColliders?.Count ?? 0;
            LilithModPlugin.PluginLog.LogInfo(
                $"Enhanced cross-screen drag using segmented native ground: groundColliders={groundCount}, totalColliders={totalCount}");
        }

        bool dragging = _dragSignal || IsCharacterDragging();
        if (dragging)
        {
            _wasDragging = true;
            UpdateDragTarget();
            DisableGround(active);
            return;
        }

        if (_wasDragging)
        {
            _wasDragging = false;
            _dragSignal = false;
            if (_lastDragMonitorIndex >= 0)
            {
                _activeMonitorIndex = _lastDragMonitorIndex;
            }
            BeginReleaseLock(_activeMonitorIndex);
        }
        else if (IsReleaseLocked(now))
        {
            _activeMonitorIndex = _releaseMonitorIndex;
            if (IsCharacterOnMonitor(_releaseMonitorIndex))
            {
                ClearReleaseLock("character entered target monitor");
            }
        }
        else
        {
            UpdateRestingMonitor();
        }

        ApplyGround(active, _activeMonitorIndex);
    }

    internal static void OnDragStarted()
    {
        if (!_effective)
        {
            return;
        }
        _dragSignal = true;
        _wasDragging = true;
        ClearReleaseLock("new drag started");
        UpdateDragTarget();
        ActiveWindowCollider? active = ActiveWindowCollider.instance;
        if (active is not null)
        {
            DisableGround(active);
        }
    }

    internal static void OnDragEndingPrefix()
    {
        if (!_effective)
        {
            return;
        }

        UpdateDragTarget();
        ActiveWindowCollider? active = ActiveWindowCollider.instance;
        if (active is not null)
        {
            DisableGround(active);
        }
    }

    internal static void OnDragEnded()
    {
        if (!_effective)
        {
            return;
        }

        UpdateDragTarget();
        _dragSignal = false;
        _wasDragging = false;
        if (_lastDragMonitorIndex >= 0)
        {
            _activeMonitorIndex = _lastDragMonitorIndex;
        }
        BeginReleaseLock(_activeMonitorIndex);
        RememberNativeMonitorForRelease();
        ActiveWindowCollider? active = ActiveWindowCollider.instance;
        if (active is not null)
        {
            ApplyGround(active, _activeMonitorIndex);
        }
    }

    internal static void ReapplyAfterOriginalGroundUpdate(ActiveWindowCollider active)
    {
        if (!_effective)
        {
            return;
        }

        if (_dragSignal || IsCharacterDragging())
        {
            DisableGround(active);
            return;
        }
        if (IsReleaseLocked(Time.unscaledTime))
        {
            ApplyGround(active, _releaseMonitorIndex);
            return;
        }
        ApplyGround(active, _activeMonitorIndex);
    }

    internal static void Shutdown()
    {
        _desiredEnabled = false;
        Deactivate();
        Monitors.Clear();
    }

    private static void RefreshPreference(float now)
    {
        if (now < _nextPreferencePoll)
        {
            return;
        }
        _nextPreferencePoll = now + PreferencePollSeconds;

        try
        {
            DateTime writeTime = File.Exists(PreferencesPath)
                ? File.GetLastWriteTimeUtc(PreferencesPath)
                : DateTime.MinValue;
            if (writeTime == _preferencesWriteTimeUtc)
            {
                return;
            }

            _preferencesWriteTimeUtc = writeTime;
            bool enabled = false;
            if (writeTime != DateTime.MinValue)
            {
                var document = JObject.Parse(File.ReadAllText(PreferencesPath));
                enabled = document["EnhancedCrossScreenDrag"] is JValue { Value: true };
            }

            if (_desiredEnabled != enabled)
            {
                _desiredEnabled = enabled;
                _nextMonitorRefresh = 0f;
                _stateLogged = false;
                LilithModPlugin.PluginLog.LogInfo(
                    $"Enhanced cross-screen drag preference changed: enabled={enabled}");
            }
        }
        catch (Exception error)
        {
            LilithModPlugin.PluginLog.LogDebug(
                $"Enhanced cross-screen drag preference read failed: {error.GetType().Name}: {error.Message}");
        }
    }

    private static void RefreshMonitors()
    {
        Monitors.Clear();
        try
        {
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, MonitorCallback, IntPtr.Zero);
            if (_activeMonitorIndex >= Monitors.Count)
            {
                _activeMonitorIndex = -1;
            }
            if (_lastDragMonitorIndex >= Monitors.Count)
            {
                _lastDragMonitorIndex = -1;
            }

            if (_desiredEnabled)
            {
                string[] descriptions = new string[Monitors.Count];
                for (int index = 0; index < Monitors.Count; index++)
                {
                    DesktopMonitorArea monitor = Monitors[index];
                    descriptions[index] =
                        $"#{index} bounds={Describe(monitor.Bounds)} work={Describe(monitor.WorkArea)} floorY={monitor.FloorDesktopY}";
                }
                string signature = string.Join("; ", descriptions);
                if (!string.Equals(signature, _monitorSignature, StringComparison.Ordinal))
                {
                    _monitorSignature = signature;
                    LilithModPlugin.PluginLog.LogInfo(
                        $"Cross-screen monitors changed: {signature}");
                }
            }
        }
        catch (Exception error)
        {
            Monitors.Clear();
            _monitorSignature = string.Empty;
            LilithModPlugin.PluginLog.LogWarning(
                $"Cross-screen monitor enumeration failed: {error.GetType().Name}: {error.Message}");
        }
    }

    private static bool OnMonitor(IntPtr monitorHandle, IntPtr monitorDc, ref NativeRect monitorRect, IntPtr data)
    {
        var info = new NativeMonitorInfo
        {
            Size = Marshal.SizeOf<NativeMonitorInfo>()
        };
        if (!GetMonitorInfo(monitorHandle, ref info))
        {
            return true;
        }

        DesktopBounds bounds = ToBounds(info.Monitor);
        DesktopBounds work = ToBounds(info.Work);
        Monitors.Add(new DesktopMonitorArea(bounds, work, (info.Flags & 1u) != 0));
        return true;
    }

    private static void UpdateDragTarget()
    {
        if (Monitors.Count == 0 || !GetCursorPos(out NativePoint point))
        {
            return;
        }
        _lastCursorX = point.X;
        _lastCursorY = point.Y;
        _hasLastCursorPoint = true;
        _lastDragMonitorIndex = CrossScreenGroundGeometry.SelectReleaseMonitor(Monitors, point.X, point.Y);
    }

    private static void BeginReleaseLock(int monitorIndex)
    {
        if (monitorIndex < 0 || monitorIndex >= Monitors.Count)
        {
            return;
        }

        _releaseMonitorIndex = monitorIndex;
        _releaseLockUntil = Time.unscaledTime + ReleaseSettleSeconds;
        LilithModPlugin.PluginLog.LogInfo(
            $"Enhanced cross-screen drag release lock: monitor={monitorIndex}, duration={ReleaseSettleSeconds:0.00}s");
    }

    private static bool IsReleaseLocked(float now)
    {
        if (CrossScreenGroundGeometry.IsReleaseLockActive(
            _releaseMonitorIndex,
            now,
            _releaseLockUntil))
        {
            return true;
        }

        if (_releaseMonitorIndex >= 0)
        {
            ClearReleaseLock("timeout");
        }
        return false;
    }

    private static void ClearReleaseLock(string reason)
    {
        if (_releaseMonitorIndex >= 0)
        {
            LilithModPlugin.PluginLog.LogInfo(
                $"Enhanced cross-screen drag release lock cleared: reason={reason}");
        }
        _releaseMonitorIndex = -1;
        _releaseLockUntil = 0f;
    }

    private static bool IsCharacterOnMonitor(int monitorIndex)
    {
        if (monitorIndex < 0 || monitorIndex >= Monitors.Count)
        {
            return false;
        }

        try
        {
            if (!CharacterController.TryGetCharacterDesktopPoint(out int desktopX, out int desktopY))
            {
                return false;
            }
            return CrossScreenGroundGeometry.FindMonitor(Monitors, desktopX, desktopY) == monitorIndex;
        }
        catch
        {
            return false;
        }
    }

    private static void RememberNativeMonitorForRelease()
    {
        if (!_hasLastCursorPoint)
        {
            return;
        }

        try
        {
            WindowsPlatformService.RememberMonitorForDesktopPoint(_lastCursorX, _lastCursorY);
        }
        catch (Exception error)
        {
            LilithModPlugin.PluginLog.LogDebug(
                $"Native monitor remember call failed: {error.GetType().Name}: {error.Message}");
        }
    }

    private static void UpdateRestingMonitor()
    {
        if (Monitors.Count == 0)
        {
            _activeMonitorIndex = -1;
            return;
        }

        try
        {
            if (CharacterController.TryGetCharacterDesktopPoint(out int desktopX, out int desktopY))
            {
                _activeMonitorIndex = CrossScreenGroundGeometry.FindMonitor(
                    Monitors,
                    desktopX,
                    desktopY);
                return;
            }
        }
        catch
        {
            // Fall back to the cursor or the previous active monitor.
        }

        if (_activeMonitorIndex < 0 && GetCursorPos(out NativePoint point))
        {
            _activeMonitorIndex = CrossScreenGroundGeometry.FindMonitor(Monitors, point.X, point.Y);
        }
    }

    private static bool IsCharacterDragging()
    {
        try
        {
            CharacterController? controller = CharacterController.instance;
            return controller is not null && controller.IsDrag;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryGetSegmentedGroundColliders(
        ActiveWindowCollider active,
        out List<BoxCollider2D> colliders,
        out int groundCount)
    {
        colliders = active._screenEdgeColliders;
        groundCount = active._groundColliderCount;
        return colliders is not null
            && CrossScreenGroundGeometry.IsSegmentedGroundLayoutValid(groundCount, colliders.Count);
    }

    private static void ApplyGround(ActiveWindowCollider active, int monitorIndex)
    {
        if (!_effective || monitorIndex < 0 || monitorIndex >= Monitors.Count)
        {
            _groundTopOverrideActive = false;
            return;
        }

        BoxCollider2D? bottom = FindLeasedGroundCollider(active);
        Camera? camera = active._cam ?? Camera.main;
        if (bottom is null || camera is null)
        {
            _groundTopOverrideActive = false;
            return;
        }

        DesktopMonitorArea monitor = Monitors[monitorIndex];
        int floorY = monitor.FloorDesktopY;
        if (!TryDesktopToUnityScreen(monitor.Bounds.Left - 2, floorY, out UnityScreenPoint left)
            || !TryDesktopToUnityScreen(monitor.Bounds.Right + 2, floorY, out UnityScreenPoint right))
        {
            _groundTopOverrideActive = false;
            return;
        }

        float characterZ = 0f;
        try
        {
            CharacterController? controller = CharacterController.instance;
            if (controller is not null)
            {
                characterZ = controller.transform.position.z;
            }
        }
        catch
        {
            // The character can be unavailable for a few frames during startup.
        }
        float depth = Mathf.Abs(characterZ - camera.transform.position.z);
        Vector3 leftWorld = camera.ScreenToWorldPoint(new Vector3(left.X, left.Y, depth));
        Vector3 rightWorld = camera.ScreenToWorldPoint(new Vector3(right.X, right.Y, depth));
        float targetWidthWorld = Mathf.Abs(rightWorld.x - leftWorld.x);
        if (targetWidthWorld <= 0.001f)
        {
            _groundTopOverrideActive = false;
            return;
        }

        bottom.enabled = true;
        float scaleX = Mathf.Abs(bottom.transform.lossyScale.x);
        if (scaleX <= 0.0001f)
        {
            scaleX = 1f;
        }
        Vector2 size = bottom.size;
        size.x = targetWidthWorld / scaleX;
        bottom.size = size;

        Physics2D.SyncTransforms();
        Bounds currentBounds = bottom.bounds;
        float targetCenterX = (leftWorld.x + rightWorld.x) * 0.5f;
        float targetCenterY = leftWorld.y - currentBounds.extents.y;
        Vector3 position = bottom.transform.position;
        position.x += targetCenterX - currentBounds.center.x;
        position.y += targetCenterY - currentBounds.center.y;
        bottom.transform.position = position;
        Physics2D.SyncTransforms();

        DisableOtherSegmentedGrounds(active);

        _activeMonitorIndex = monitorIndex;
        _groundTopWorldY = leftWorld.y;
        _groundTopOverrideActive = true;
    }

    private static void DisableGround(ActiveWindowCollider active)
    {
        DisableAllSegmentedGrounds(active);
        _groundTopOverrideActive = TrySetGroundTopForMonitor(
            active,
            _lastDragMonitorIndex >= 0 ? _lastDragMonitorIndex : _activeMonitorIndex);
    }

    private static bool TrySetGroundTopForMonitor(ActiveWindowCollider active, int monitorIndex)
    {
        if (monitorIndex < 0 || monitorIndex >= Monitors.Count)
        {
            return false;
        }

        Camera? camera = active._cam ?? Camera.main;
        if (camera is null)
        {
            return false;
        }

        DesktopMonitorArea monitor = Monitors[monitorIndex];
        if (!TryDesktopToUnityScreen(monitor.Bounds.Left, monitor.FloorDesktopY, out UnityScreenPoint left))
        {
            return false;
        }

        float characterZ = 0f;
        try
        {
            CharacterController? controller = CharacterController.instance;
            if (controller is not null)
            {
                characterZ = controller.transform.position.z;
            }
        }
        catch
        {
            // Use the camera plane while the character is being recreated.
        }

        float depth = Mathf.Abs(characterZ - camera.transform.position.z);
        _groundTopWorldY = camera.ScreenToWorldPoint(new Vector3(left.X, left.Y, depth)).y;
        return true;
    }

    private static BoxCollider2D? FindLeasedGroundCollider(ActiveWindowCollider active)
    {
        if (!TryGetSegmentedGroundColliders(active, out var colliders, out _))
        {
            return null;
        }

        BoxCollider2D? leased = colliders[0];
        if (leased is null)
        {
            return null;
        }

        if (_leasedGroundCollider is null || _leasedGroundCollider != leased)
        {
            _leasedGroundCollider = leased;
            LilithModPlugin.PluginLog.LogInfo("Enhanced cross-screen drag leased native ground collider index 0");
        }
        return leased;
    }

    private static void DisableAllSegmentedGrounds(ActiveWindowCollider active)
    {
        if (!TryGetSegmentedGroundColliders(active, out var colliders, out int groundCount))
        {
            return;
        }

        for (int index = 0; index < groundCount; index++)
        {
            BoxCollider2D? collider = colliders[index];
            if (collider is not null
                && !CrossScreenGroundGeometry.ShouldEnableSegmentedGroundCollider(
                    index,
                    groundCount,
                    dragging: true))
            {
                collider.enabled = false;
            }
        }
    }

    private static void DisableOtherSegmentedGrounds(ActiveWindowCollider active)
    {
        if (!TryGetSegmentedGroundColliders(active, out var colliders, out int groundCount))
        {
            return;
        }

        for (int index = 0; index < groundCount; index++)
        {
            BoxCollider2D? collider = colliders[index];
            if (collider is not null
                && !CrossScreenGroundGeometry.ShouldEnableSegmentedGroundCollider(
                    index,
                    groundCount,
                    dragging: false))
            {
                collider.enabled = false;
            }
        }
    }

    private static void Deactivate()
    {
        if (!_effective)
        {
            return;
        }

        _effective = false;
        _groundTopOverrideActive = false;
        _dragSignal = false;
        _wasDragging = false;
        _activeMonitorIndex = -1;
        _lastDragMonitorIndex = -1;
        _releaseMonitorIndex = -1;
        _releaseLockUntil = 0f;
        _hasLastCursorPoint = false;
        try
        {
            ActiveWindowCollider? active = ActiveWindowCollider.instance;
            active?.UpdateScreenEdgeColliders();
        }
        catch (Exception error)
        {
            LilithModPlugin.PluginLog.LogDebug(
                $"Original screen ground restore failed: {error.GetType().Name}: {error.Message}");
        }
        _leasedGroundCollider = null;
        _segmentedGroundLogged = false;
    }

    private static bool TryDesktopToUnityScreen(int desktopX, int desktopY, out UnityScreenPoint result)
    {
        Vector2 point = LilithWindow.DesktopToUnityScreen(desktopX, desktopY);
        result = new UnityScreenPoint(point.x, point.y);
        return !float.IsNaN(point.x) && !float.IsNaN(point.y);
    }

    private static string Describe(DesktopBounds bounds) =>
        $"({bounds.Left},{bounds.Top})-({bounds.Right},{bounds.Bottom})";

    private static DesktopBounds ToBounds(NativeRect rect) =>
        new(rect.Left, rect.Top, rect.Right, rect.Bottom);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMonitorInfo
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }

    private delegate bool MonitorEnumProc(
        IntPtr monitorHandle,
        IntPtr monitorDc,
        ref NativeRect monitorRect,
        IntPtr data);


    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayMonitors(
        IntPtr hdc,
        IntPtr clipRect,
        MonitorEnumProc callback,
        IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitorHandle, ref NativeMonitorInfo monitorInfo);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativePoint point);

}

internal static class CrossScreenDragPatches
{
    internal static void Apply(Harmony harmony)
    {
        MethodInfo? beginDrag = AccessTools.Method(
            typeof(CharacterInteractionHandler),
            nameof(CharacterInteractionHandler.BeginDrag),
            Type.EmptyTypes);
        MethodInfo? endDrag = AccessTools.Method(
            typeof(CharacterInteractionHandler),
            nameof(CharacterInteractionHandler.EndDrag),
            Type.EmptyTypes);
        MethodInfo? updateGround = AccessTools.Method(
            typeof(ActiveWindowCollider),
            nameof(ActiveWindowCollider.UpdateScreenEdgeColliders),
            Type.EmptyTypes);
        MethodInfo? groundTop = AccessTools.Method(
            typeof(ActiveWindowCollider),
            nameof(ActiveWindowCollider.GetGroundTopWorldY),
            Type.EmptyTypes);
        MethodInfo? groundTopAtX = AccessTools.Method(
            typeof(ActiveWindowCollider),
            nameof(ActiveWindowCollider.GetGroundTopWorldY),
            new[] { typeof(float), typeof(float) });

        if (beginDrag is not null)
        {
            harmony.Patch(
                beginDrag,
                prefix: new HarmonyMethod(typeof(CrossScreenDragPatches), nameof(BeginDragPrefix)));
        }
        if (endDrag is not null)
        {
            harmony.Patch(
                endDrag,
                prefix: new HarmonyMethod(typeof(CrossScreenDragPatches), nameof(EndDragPrefix)),
                postfix: new HarmonyMethod(typeof(CrossScreenDragPatches), nameof(EndDragPostfix)));
        }
        if (updateGround is not null)
        {
            harmony.Patch(
                updateGround,
                postfix: new HarmonyMethod(typeof(CrossScreenDragPatches), nameof(UpdateGroundPostfix)));
        }
        if (groundTop is not null)
        {
            harmony.Patch(
                groundTop,
                postfix: new HarmonyMethod(typeof(CrossScreenDragPatches), nameof(GroundTopPostfix)));
        }
        if (groundTopAtX is not null)
        {
            harmony.Patch(
                groundTopAtX,
                postfix: new HarmonyMethod(typeof(CrossScreenDragPatches), nameof(GroundTopPostfix)));
        }
    }

    private static void BeginDragPrefix() => CrossScreenDragFeature.OnDragStarted();

    private static void EndDragPrefix() => CrossScreenDragFeature.OnDragEndingPrefix();

    private static void EndDragPostfix() => CrossScreenDragFeature.OnDragEnded();

    private static void UpdateGroundPostfix(ActiveWindowCollider __instance) =>
        CrossScreenDragFeature.ReapplyAfterOriginalGroundUpdate(__instance);

    private static void GroundTopPostfix(ref float __result)
    {
        if (CrossScreenDragFeature.TryGetGroundTopWorldY(out float groundTop))
        {
            __result = groundTop;
        }
    }
}
