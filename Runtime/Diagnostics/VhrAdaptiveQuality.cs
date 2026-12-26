using System;
using UnityEngine;

namespace VhrGames.Sdk
{
    public enum VhrQualityMode { Auto, Low, Medium, High }

    /// <summary>Opt-in adaptive selection of the project's existing Unity quality levels.</summary>
    public static class VhrAdaptiveQuality
    {
        private static VhrQualityMode _mode = VhrQualityMode.Auto;
        private static readonly VhrQualityPolicy Policy = new VhrQualityPolicy();
        public static bool Enabled { get; private set; }
        public static int CurrentLevel => QualitySettings.GetQualityLevel();
        public static VhrQualityMode Mode
        {
            get => _mode;
            set
            {
                if ((uint)value > (uint)VhrQualityMode.High) throw new ArgumentOutOfRangeException(nameof(value));
                _mode = value;
                Enable();
            }
        }

        public static void Enable()
        {
            Enabled = true;
            Policy.Reset();
            VhrPerformance.EnsureRunning();
            if (_mode != VhrQualityMode.Auto) Set(VhrQualityPolicy.Index(_mode, QualitySettings.names.Length));
        }

        /// <summary>Stops adaptation. Does not revert the user's current settings.</summary>
        public static void Disable()
        {
            Enabled = false;
            Policy.Reset();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            _mode = VhrQualityMode.Auto;
            Disable();
        }

        private static void Set(int level)
        {
            if (level >= 0 && level < QualitySettings.names.Length && level != CurrentLevel)
                QualitySettings.SetQualityLevel(level, false);
        }

        internal static void Observe(double fps)
        {
            if (!Enabled || _mode != VhrQualityMode.Auto) return;
            int next = Policy.Step(fps, Application.targetFrameRate, CurrentLevel, QualitySettings.names.Length);
            if (next != CurrentLevel) Set(next);
        }
    }

    // One observation covers three active seconds. Two low windows to downgrade,
    // six stable windows to upgrade, ten seconds or more between changes.
    internal sealed class VhrQualityPolicy
    {
        private int _low, _high, _wait;
        public void Reset() => _low = _high = _wait = 0;
        internal static int Index(VhrQualityMode mode, int count) =>
            count <= 0 ? -1 : mode == VhrQualityMode.Low ? 0 : mode == VhrQualityMode.High ? count - 1 : (count - 1) / 2;

        public int Step(double fps, int target, int level, int levels)
        {
            if (levels < 2 || !(fps > 0) || level < 0 || level >= levels) return level;
            if (_wait > 0) { _wait--; return level; }
            int cap = target > 0 ? Math.Min(target,60) : 60;
            _low = fps < Math.Min(28, cap * .78) ? _low + 1 : 0;
            _high = fps >= cap * .94 ? _high + 1 : 0;
            int result = _low >= 2 && level > 0 ? level - 1 :
                _high >= 6 && level + 1 < levels ? level + 1 : level;
            if (result != level) { Reset(); _wait = 4; }
            return result;
        }
    }
}
