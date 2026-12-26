using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;

namespace VhrGames.Sdk
{
    /// <summary>Local frame, scene and Unity allocation counters. The host decides whether to record aggregates.</summary>
    public static class VhrPerformance
    {
        public static int FramesPerSecond { get; internal set; }
        public static int? AllocatedMb { get; internal set; }
        public static int? LastSceneMs { get; private set; }
        public static bool ShareWithHost { get; set; } = true;
        private static VhrPerformanceProbe _probe;
        private static double _start = -1;
        private static int _scene;
        internal static int SceneSerial => _scene;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            _probe = null;
            ShareWithHost = true;
            _start = -1;
            _scene = FramesPerSecond = 0;
            AllocatedMb = LastSceneMs = null;
            VhrErrorGroups.Reset();
        }

#if (UNITY_WEBGL || UNITY_EDITOR || DEVELOPMENT_BUILD) && !UNITY_SERVER
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void AutoStart() => EnsureRunning();
#endif

        internal static void EnsureRunning()
        {
            if (_probe != null || !Application.isPlaying || Application.isBatchMode) return;
            var root = new GameObject("VHR · Performance") { hideFlags = HideFlags.HideAndDontSave };
            UnityEngine.Object.DontDestroyOnLoad(root);
            _probe = root.AddComponent<VhrPerformanceProbe>();
        }

        /// <summary>Call immediately before an externally managed scene change. The next sceneLoaded event ends the timer.</summary>
        public static void BeginSceneLoad()
        {
            EnsureRunning();
            _start = Time.realtimeSinceStartupAsDouble;
        }
        public static void CancelSceneLoad() => _start = -1;

        /// <summary>Convenience wrapper for a single scene load. The caller retains the Unity AsyncOperation.</summary>
        public static AsyncOperation LoadSceneAsync(string sceneName, LoadSceneMode mode = LoadSceneMode.Single)
        {
            EnsureRunning();
            double start = Time.realtimeSinceStartupAsDouble;
            var operation = SceneManager.LoadSceneAsync(sceneName, mode);
            if (operation != null) operation.completed += _ => Finish(start);
            return operation;
        }

        private static void Finish(double start)
        {
            double elapsed = (Time.realtimeSinceStartupAsDouble - start) * 1000;
            if (elapsed < 0 || elapsed > 600000) return;
            LastSceneMs = Math.Max(1, (int)Math.Round(elapsed));
            _scene++;
        }

        internal static void Loaded(Scene _, LoadSceneMode __)
        {
            if (_start < 0) return;
            double start = _start;
            CancelSceneLoad();
            Finish(start);
        }

        internal static void SendError(int category,string code)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            VhrQuality_Error(category,code);
#endif
        }
        internal static void SendSample(int fps, int sceneMs)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            VhrQuality_Sample(fps,AllocatedMb ?? 0,sceneMs);
#endif
        }
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void VhrQuality_Error(int kind, string code);
        [DllImport("__Internal")] private static extern void VhrQuality_Sample(int fps,int memoryMb,int sceneLoadMs);
#endif
    }

    [AddComponentMenu("")]
    internal sealed class VhrPerformanceProbe : MonoBehaviour
    {
        private bool _paused;
        private int _frames, _samples, _lastScene, _packetFrames;
        private double _elapsed, _packetTime, _last;
        private void OnEnable()
        {
            _last = Time.realtimeSinceStartupAsDouble;
            SceneManager.sceneLoaded += VhrPerformance.Loaded;
#if UNITY_WEBGL && !UNITY_EDITOR
            Application.logMessageReceived += VhrErrorGroups.Receive;
#endif
        }
        private void OnDisable()
        {
            SceneManager.sceneLoaded -= VhrPerformance.Loaded;
            Application.logMessageReceived -= VhrErrorGroups.Receive;
        }
        private void OnApplicationPause(bool paused)
        {
            _paused=paused;
            _last=Time.realtimeSinceStartupAsDouble;
        }
        private void Update()
        {
            double now=Time.realtimeSinceStartupAsDouble;
            double dt=now-_last;
            _last=now;
            if (_paused || !Application.isFocused || Time.timeScale==0 || dt<=0 || dt>5) return;
            _frames++;
            _elapsed+=dt;
            bool report = VhrPerformance.ShareWithHost && VhrSdk.IsInitialized && _samples<20;
            if (report) { _packetFrames++; _packetTime+=dt; }
            else { _packetTime=0; _packetFrames=0; _lastScene=VhrPerformance.SceneSerial; }
            if (_elapsed>=3)
            {
                var fps = _frames/_elapsed;
                VhrPerformance.FramesPerSecond = Mathf.Clamp((int)Math.Round(fps),1,500);
                long bytes = Profiler.GetTotalAllocatedMemoryLong();
                VhrPerformance.AllocatedMb = bytes>0 ? (int?)Math.Max(1,Math.Min(65536, bytes/1048576)) : null;
                VhrAdaptiveQuality.Observe(fps);
                _elapsed=0;
                _frames=0;
            }
            if (report && _packetTime>=(_samples==0 ? 10 : 30))
            {
                int fps=Mathf.Clamp((int)Math.Round(_packetFrames/_packetTime),1,500);
                int scene=VhrPerformance.SceneSerial!=_lastScene ? VhrPerformance.LastSceneMs ?? 0 : 0;
                _lastScene=VhrPerformance.SceneSerial;
                _samples++;
                _packetTime=0;
                _packetFrames=0;
                VhrPerformance.SendSample(fps,scene);
            }
        }
    }
}
