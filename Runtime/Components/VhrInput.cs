using System;
using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace VhrGames.Sdk
{
    /// <summary>Игровые действия. Маска содержит только состояния действий, без текста и символов.</summary>
    public enum VhrAction { Left, Right, Up, Down, Jump, Action, Back, Pause }

    public static partial class VhrSdk
    {
        internal static string SettingsGameId => _options?.GameId;
        internal static string PlayerPrefsPrefix => "vhr.controls." + (SettingsGameId ?? Application.identifier) + ".";
    }

    /// <summary>Состояние ввода для клавиатуры, экранных кнопок и геймпадов. Вызывайте из главного потока.</summary>
    public static class VhrInput
    {
        internal const int Count = 8;
        private static readonly KeyCode[] Defaults = { KeyCode.LeftArrow, KeyCode.RightArrow, KeyCode.UpArrow,
            KeyCode.DownArrow, KeyCode.Space, KeyCode.E, KeyCode.Escape, KeyCode.P };
        private static readonly int[] PadDefaults = { 14, 15, 12, 13, 0, 2, 1, 9 };
        private static readonly KeyCode[] Keys = new KeyCode[Count];
        private static readonly int[] Pads = new int[Count];
        private static VhrPlayerControls _driver;
        private static string _prefix;
        private static string _gameId;
        private static int _touch, _touchTaps, _current, _previous, _frame = -1;
        private static bool _suspended;
        internal static Func<KeyCode, bool> Keyboard;
        internal static Func<int, bool> Gamepad;
        public static event Action BindingsChanged;
#if UNITY_EDITOR
        internal static Func<int> Playback;
        internal static event Action<int> Sampled;
#endif
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void VhrInputBind(string bindings);
        [DllImport("__Internal")] private static extern int VhrInputRead();
        [DllImport("__Internal")] private static extern void VhrInputClear();
        [DllImport("__Internal")] private static extern void VhrInputDispose();
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            _driver = null;
            _prefix = null;
            _suspended = false;
            _touchTaps = _touch = _current = _previous = 0;
            _frame = -1;
            BindingsChanged = null;
            Keyboard = null;
            Gamepad = null;
#if UNITY_EDITOR
            Playback = null;
            Sampled = null;
#endif
        }

        public static void Enable()
        {
            if (!_driver)
            {
                var go = new GameObject("VHR · Player controls");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _driver = go.AddComponent<VhrPlayerControls>();
                _prefix = null;
            }
            LoadBindings();
        }

        /// <summary>Отключите ввод, когда игрок печатает в чате или открыта форма.</summary>
        public static bool Suspended
        {
            get => _suspended;
            set
            {
                if (_suspended == value) return;
                _suspended = value;
                Clear();
                UpdateBrowserBindings();
            }
        }

        internal static void Release(VhrPlayerControls driver)
        {
            if (_driver != driver) return;
            _driver = null;
            _prefix = null;
#if UNITY_WEBGL && !UNITY_EDITOR
            VhrInputDispose();
#endif
        }

        public static void Clear()
        {
            _current = _previous = _touch = _touchTaps = 0;
#if UNITY_WEBGL && !UNITY_EDITOR
            if (_driver) VhrInputClear();
#endif
        }

        public static bool Get(VhrAction action) { Sample(); return (_current & Bit(action)) != 0; }
        public static bool GetDown(VhrAction action) { Sample(); return ((_current & ~_previous) & Bit(action)) != 0; }
        public static bool GetUp(VhrAction action) { Sample(); return ((_previous & ~_current) & Bit(action)) != 0; }
        public static Vector2 Move
        {
            get
            {
                Sample();
                return new Vector2(((_current >> 1) & 1) - (_current & 1),
                    ((_current >> 2) & 1) - ((_current >> 3) & 1)).normalized;
            }
        }

        private static int Bit(VhrAction action)
        {
            if ((uint)action >= Count) throw new ArgumentOutOfRangeException(nameof(action));
            return 1 << (int)action;
        }

        public static void SetTouch(VhrAction action, bool pressed)
        {
            if (!_driver && !pressed) return;
            if (!_driver) Enable();
            var bit = Bit(action);
            if (pressed && !Suspended && !VhrPauseScope.IsPaused) { _touch |= bit; _touchTaps |= bit; }
            else _touch &= ~bit;
        }

        public static KeyCode GetKey(VhrAction action) { LoadBindings(); return Keys[(int)action]; }
        public static int GetGamepadButton(VhrAction action) { LoadBindings(); return Pads[(int)action]; }
        public static bool CanBind(KeyCode key) => BrowserCode(key) != null;

        /// <summary>Переназначает кнопку. Если она занята, действия обменяются привязками.</summary>
        public static void Rebind(VhrAction action, KeyCode key)
        {
            if (!CanBind(key)) throw new ArgumentOutOfRangeException(nameof(key));
            LoadBindings();
            Swap(Keys, (int)action, key);
            Save();
        }

        /// <summary>Нумерация стандартной раскладки Web Gamepad 0–15.</summary>
        public static void RebindGamepad(VhrAction action, int button)
        {
            if ((uint)button >= 16) throw new ArgumentOutOfRangeException(nameof(button));
            LoadBindings();
            Swap(Pads, (int)action, button);
            Save();
        }

        internal static void Swap<T>(T[] targets, int index, T value)
        {
            var other = Array.IndexOf(targets, value);
            if (other >= 0) targets[other] = targets[index];
            targets[index] = value;
        }

        public static void RestoreDefaults()
        {
            LoadBindings();
            Array.Copy(Defaults, Keys, Count);
            Array.Copy(PadDefaults, Pads, Count);
            Save();
        }

        private static void LoadBindings()
        {
            var prefix = VhrSdk.PlayerPrefsPrefix;
            if (_prefix == prefix) return;
            _prefix = prefix;
            _gameId = VhrSdk.SettingsGameId;
            for (var i = 0; i < Count; ++i)
            {
                var key = (KeyCode)PlayerPrefs.GetInt(prefix + "key" + i, (int)Defaults[i]);
                Keys[i] = CanBind(key) ? key : Defaults[i];
                var button = PlayerPrefs.GetInt(prefix + "pad" + i, PadDefaults[i]);
                Pads[i] = (uint)button < 16 ? button : PadDefaults[i];
            }
            UpdateBrowserBindings();
        }

        private static void Save()
        {
            for (var i = 0; i < Count; ++i)
            {
                PlayerPrefs.SetInt(_prefix + "key" + i, (int)Keys[i]);
                PlayerPrefs.SetInt(_prefix + "pad" + i, Pads[i]);
            }
            PlayerPrefs.Save();
            Clear();
            UpdateBrowserBindings();
            BindingsChanged?.Invoke();
        }

        internal static string BrowserCode(KeyCode key)
        {
            if (key >= KeyCode.A && key <= KeyCode.Z) return "Key" + key.ToString().ToUpperInvariant();
            if (key >= KeyCode.Alpha0 && key <= KeyCode.Alpha9) return "Digit" + ((int)key - (int)KeyCode.Alpha0);
            switch (key)
            {
                case KeyCode.LeftArrow: return "ArrowLeft";
                case KeyCode.RightArrow: return "ArrowRight";
                case KeyCode.UpArrow: return "ArrowUp";
                case KeyCode.DownArrow: return "ArrowDown";
                case KeyCode.Return: return "Enter";
                case KeyCode.Space: return "Space";
                case KeyCode.Escape: return "Escape";
                case KeyCode.LeftShift: return "ShiftLeft";
                case KeyCode.RightShift: return "ShiftRight";
                default: return null;
            }
        }

        private static void UpdateBrowserBindings()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (!_driver) return;
            if (_suspended) { VhrInputDispose(); return; }
            var bindings = new string[Count];
            for (var i = 0; i < Count; ++i) bindings[i] = BrowserCode(Keys[i]) + ":" + Pads[i];
            VhrInputBind(string.Join(",", bindings));
#endif
        }

        internal static void Sample()
        {
            if (!_driver) Enable();
            if (_frame == Time.frameCount) return;
            _frame = Time.frameCount;
            if (_gameId != VhrSdk.SettingsGameId) LoadBindings();
            _previous = _current;
            if (Suspended || VhrPauseScope.IsPaused || !Application.isFocused) { Clear(); return; }
#if UNITY_EDITOR
            if (Playback != null) { _current = Playback.Invoke() & 255; return; }
#endif
            _current = _touch | _touchTaps;
            _touchTaps = 0;
#if UNITY_WEBGL && !UNITY_EDITOR
            _current |= VhrInputRead();
#else
            for (var i = 0; i < Count; i++)
            {
                var pressed = Keyboard?.Invoke(Keys[i]) == true || Gamepad?.Invoke(Pads[i]) == true;
#if ENABLE_LEGACY_INPUT_MANAGER
                if (Keyboard == null) pressed |= Input.GetKey(Keys[i]);
                if (Gamepad == null) pressed |= Input.GetKey((KeyCode)((int)KeyCode.JoystickButton0 + Pads[i]));
#endif
                if (pressed) _current |= 1 << i;
            }
#endif
#if UNITY_EDITOR
            Sampled?.Invoke(_current);
#endif
        }
    }
}
