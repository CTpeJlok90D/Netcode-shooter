using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using Unity.Netcode;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Core.Diagnostics
{
    // Per-process files are shared by all MPPM players via persistentDataPath, never overwritten.
    public static class NetworkDiagnostics
    {
        private static StreamWriter _writer;
        private static bool _unavailable;
        private static string _session;
        private static string _lastError;
        private static double _lastErrorTime;
        // Intentionally retained when Domain Reload is disabled, for comparing repeated runs.
        private static int _playSessionCount;
        private static readonly ConcurrentQueue<CapturedError> _pendingErrors = new();
        private sealed class CapturedError
        {
            public string Utc, Message, Stack;
            public int Thread;
        }
        public static string LogDirectory => Path.Combine(Application.persistentDataPath, "NetworkDiagnostics");

        [Serializable]
        private sealed class Entry
        {
            public string utc, session, role, kind, details;
            public int frame;
            public double realtime, serverTime;
            public ulong client, objectId, owner;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Close();
            AsyncDiagnostics.BeginRun();
            _unavailable = false;
            _session = null;
            _lastError = null;
            _lastErrorTime = 0;
            _playSessionCount++;
            while (_pendingErrors.TryDequeue(out _)) { }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Start()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var runner = new GameObject("Network diagnostics").AddComponent<NetworkDiagnosticsRunner>();
            UnityEngine.Object.DontDestroyOnLoad(runner.gameObject);
            Application.logMessageReceivedThreaded += OnUnityLogThreaded;
            AsyncDiagnostics.Register();
            Write(null, "session_start", $"unity={Application.unityVersion} editor={Application.isEditor} console={Application.consoleLogPath}");
#if UNITY_EDITOR
            var options = UnityEditor.EditorSettings.enterPlayModeOptionsEnabled
                ? UnityEditor.EditorSettings.enterPlayModeOptions : UnityEditor.EnterPlayModeOptions.None;
            Write(null, "play_mode_settings", $"run={_playSessionCount} reloadDomain={(options & UnityEditor.EnterPlayModeOptions.DisableDomainReload) == 0} reloadScene={(options & UnityEditor.EnterPlayModeOptions.DisableSceneReload) == 0} diagnostics=3");
#endif
#endif
        }

        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        public static void Write(NetworkBehaviour source, string kind, string details)
        {
            if (_unavailable) return;
            try
            {
                if (_writer == null)
                {
                    Directory.CreateDirectory(LogDirectory);
                    _session = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) +
                        "-pid" + Process.GetCurrentProcess().Id + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
                    string path = Path.Combine(LogDirectory, _session + ".jsonl");
                    _writer = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read),
                        new System.Text.UTF8Encoding(false));
                    Debug.Log("[NetDiag] Log: " + path + " (F8: mark a desync)");
                }
                var manager = source != null ? source.NetworkManager : NetworkManager.Singleton;
                var entry = new Entry
                {
                    utc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture), session = _session,
                    role = manager == null || !manager.IsListening ? "offline" : manager.IsHost ? "host" : manager.IsServer ? "server" : "client",
                    kind = kind, details = details, frame = Time.frameCount, realtime = Time.realtimeSinceStartupAsDouble,
                    serverTime = manager != null && manager.IsListening ? manager.ServerTime.Time : 0,
                    client = manager != null ? manager.LocalClientId : ulong.MaxValue,
                    objectId = source != null ? source.NetworkObjectId : ulong.MaxValue,
                    owner = source != null ? source.OwnerClientId : ulong.MaxValue
                };
                _writer.WriteLine(JsonUtility.ToJson(entry));
                // Preserve shot/damage evidence if the Editor crashes; periodic samples are buffered.
                if (kind != "pose_sample" && kind != "runtime" && kind != "health_sample") _writer.Flush();
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                _unavailable = true;
                Close();
                Debug.LogWarning("[NetDiag] Cannot write diagnostics: " + exception.Message);
            }
        }

        public static string Vector(Vector3 value) => string.Format(CultureInfo.InvariantCulture,
            "({0:F3},{1:F3},{2:F3})", value.x, value.y, value.z);

        public static void Flush()
        {
            try { _writer?.Flush(); }
            catch (IOException) { Close(); }
        }

        public static void Close()
        {
            DrainErrors();
            _unavailable = true;
            Application.logMessageReceivedThreaded -= OnUnityLogThreaded;
            AsyncDiagnostics.Unregister();
            try { _writer?.Dispose(); }
            catch (IOException) { }
            finally { _writer = null; }
        }

        // Unity may call this on worker threads. Never touch NetworkManager, Time, or the
        // file writer here; the runner drains captured errors on Unity's main thread.
        private static void OnUnityLogThreaded(string message, string stack, LogType type)
        {
            if (message.StartsWith("[NetDiag]", StringComparison.Ordinal)) return;
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert &&
                !(type == LogType.Warning && (message.Contains("[Netcode") || message.Contains("NetworkVariable")))) return;
            _pendingErrors.Enqueue(new CapturedError
            {
                Utc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                Message = message, Stack = stack, Thread = Environment.CurrentManagedThreadId
            });
        }

        public static void DrainErrors()
        {
            while (_pendingErrors.TryDequeue(out var error))
            {
                double now = Time.realtimeSinceStartupAsDouble;
                if (_lastError == error.Message && now - _lastErrorTime < 5) continue;
                _lastError = error.Message;
                _lastErrorTime = now;
                Write(null, error.Message.StartsWith("[AsyncDiag]", StringComparison.Ordinal) ? "async_fault" : "unity_error",
                    $"occurredUtc={error.Utc} thread={error.Thread}\n{error.Message}\n{error.Stack}");
            }
        }

#if UNITY_EDITOR
        [UnityEditor.MenuItem("Tools/Network Diagnostics/Open logs")]
        private static void OpenLogs()
        {
            Directory.CreateDirectory(LogDirectory);
            UnityEditor.EditorUtility.RevealInFinder(LogDirectory);
        }
#endif
    }

}
