using UnityEngine;

namespace VhrGames.Sdk
{
    /// <summary>Добавьте на активный объект одиночной игры. Для сетевой игры решайте паузу на сервере.</summary>
    [DisallowMultipleComponent]
    public sealed class VhrFocusPause : MonoBehaviour
    {
        private bool _background, _blurred;
        private VhrPauseScope _scope;
#if UNITY_WEBGL && !UNITY_EDITOR
        // Платформа может послать синтетический focus для сетевых игр в фоне.
        // Для добровольной паузы одиночной игры учитываем реальный фокус вкладки.
        [System.Runtime.InteropServices.DllImport("__Internal")] private static extern int VhrInputHasFocus();
        private void Update()
        {
            bool blurred = VhrInputHasFocus() == 0;
            if (blurred != _blurred) { _blurred = blurred; Sync(); }
        }
#endif

        private void OnEnable() { _blurred = !Application.isFocused; _background = false; Sync(); }
        private void OnApplicationFocus(bool focused)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            focused = focused && VhrInputHasFocus() != 0;
#endif
            _blurred = !focused;
            Sync();
        }
        private void OnApplicationPause(bool paused) { _background = paused; Sync(); }
        private void OnDisable() => Release();

        private void Sync()
        {
            if (!isActiveAndEnabled) return;
            if (_background || _blurred) _scope ??= new VhrPauseScope();
            else Release();
        }

        private void Release() { _scope?.Dispose(); _scope = null; }
    }
}
