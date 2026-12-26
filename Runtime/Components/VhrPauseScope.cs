using System;
using UnityEngine;

namespace VhrGames.Sdk
{
    /// <summary>Пауза с вложением. Игра продолжится, когда закроется последняя причина паузы.</summary>
    public sealed class VhrPauseScope : IDisposable
    {
        private static int _count, _generation;
        private static float _scale;
        private static bool _audioPaused, _cursorVisible;
        private static CursorLockMode _cursorLock;
        private readonly int _mine;
        private bool _disposed;
        public static bool IsPaused => _count != 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() { _count = 0; _generation++; }

        public VhrPauseScope()
        {
            _mine = _generation;
            if (++_count != 1) return;
            _scale = Time.timeScale;
            _audioPaused = AudioListener.pause;
            _cursorVisible = Cursor.visible;
            _cursorLock = Cursor.lockState;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            VhrInput.Clear();
        }

        public void Dispose()
        {
            if (_disposed || _generation != _mine) return;
            _disposed = true;
            if (--_count != 0) return;
            if (Time.timeScale == 0f) Time.timeScale = _scale;
            if (AudioListener.pause) AudioListener.pause = _audioPaused;
            if (Cursor.lockState == CursorLockMode.None) Cursor.lockState = _cursorLock;
            if (Cursor.visible) Cursor.visible = _cursorVisible;
            VhrInput.Clear();
        }
    }
}
