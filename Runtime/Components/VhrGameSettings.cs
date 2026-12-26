using UnityEngine;

namespace VhrGames.Sdk
{
    /// <summary>Единая панель настроек. Добавьте на активный объект и вызовите Open из меню игры.</summary>
    [DisallowMultipleComponent]
    public sealed class VhrGameSettings : MonoBehaviour
    {
        public bool PauseWhileOpen = true;
        public bool IsOpen { get; private set; }
        private static readonly string[] Labels = { "Влево", "Вправо", "Вверх", "Вниз", "Прыжок", "Действие", "Назад", "Пауза" };
        private static readonly string[] PadLabels = { "A", "B", "X", "Y", "LB", "RB", "LT", "RT", "View", "Start", "LS", "RS", "↑", "↓", "←", "→" };
        private static readonly string[] Graphics = { "Авто", "Низкая", "Средняя", "Высокая" };
        private VhrPauseScope _pause;
        private bool _oldSuspend;
        private int _waiting = -1;
        private Vector2 _scroll;
        private string _currentGame;
        private int _padIndex = -1;

        private void OnEnable() { VhrInput.Enable(); ApplySaved(); _currentGame = VhrSdk.SettingsGameId; }
        private void Update()
        {
            if (_currentGame == VhrSdk.SettingsGameId) return;
            _currentGame = VhrSdk.SettingsGameId;
            ApplySaved();
        }

        public static void ApplySaved()
        {
            var prefix = VhrSdk.PlayerPrefsPrefix;
            if (PlayerPrefs.HasKey(prefix + "volume"))
                AudioListener.volume = Mathf.Clamp01(PlayerPrefs.GetFloat(prefix + "volume", 1f));
            var mode = PlayerPrefs.GetInt(prefix + "quality", -1);
            if ((uint)mode < Graphics.Length) VhrAdaptiveQuality.Mode = (VhrQualityMode)mode;
        }

        public void Open()
        {
            if (!isActiveAndEnabled || IsOpen) return;
            IsOpen = true;
            _oldSuspend = VhrInput.Suspended;
            VhrInput.Suspended = true;
            if (PauseWhileOpen) _pause = new VhrPauseScope();
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            _pause?.Dispose();
            _pause = null;
            VhrInput.Suspended = _oldSuspend;
            _waiting = _padIndex = -1;
            PlayerPrefs.Save();
        }

        public void Toggle() { if (IsOpen) Close(); else Open(); }
        private void OnDisable() => Close();
        private void OnApplicationPause(bool paused) { if (paused && IsOpen) PlayerPrefs.Save(); }

        private void OnGUI()
        {
            if (!IsOpen) return;
            using var fontScope = new VhrUi.PanelFontScope(GUI.skin);
            var e = Event.current;
            if (e.type == EventType.KeyDown)
            {
                if (_waiting >= 0 && VhrInput.CanBind(e.keyCode))
                {
                    VhrInput.Rebind((VhrAction)_waiting, e.keyCode);
                    _waiting = -1;
                    e.Use();
                }
                else if (e.keyCode == KeyCode.Escape)
                {
                    if (_padIndex >= 0) _padIndex = -1;
                    else Close();
                    e.Use();
                    return;
                }
            }

            var safe = Screen.safeArea;
            if (safe.width < 1 || safe.height < 1) safe = new Rect(0, 0, Screen.width, Screen.height);
            var scale = Mathf.Min(safe.width / 366f, safe.height / 238f, Mathf.Clamp(Screen.dpi / 145f, 1f, 3f));
            if (scale <= 0f) return;
            var width = Mathf.Min(460f, safe.width / scale - 12);
            var height = Mathf.Min(720f, safe.height / scale - 12);
            var oldMatrix = GUI.matrix;
            var depth = GUI.depth;
            var tint = GUI.color;
            try
            {
                GUI.depth = -10000;
                GUI.color = new Color(.015f, .05f, .09f, .93f);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.matrix = Matrix4x4.TRS(new Vector3(safe.center.x, Screen.height - safe.center.y), Quaternion.identity,
                    new Vector3(scale, scale, 1f));
                GUILayout.BeginArea(new Rect(-width * .5f, -height * .5f, width, height), GUI.skin.box);
                GUILayout.BeginHorizontal();
                GUILayout.Label("Настройки игры", new GUIStyle(GUI.skin.label) { fontSize = 19, fontStyle = FontStyle.Bold });
                if (GUILayout.Button("Готово", GUILayout.Width(90), GUILayout.Height(40))) Close();
                GUILayout.EndHorizontal();
                _scroll = GUILayout.BeginScrollView(_scroll);
                DrawControls();
                GUILayout.EndScrollView();
                GUILayout.EndArea();
            }
            finally { GUI.matrix = oldMatrix; GUI.depth = depth; GUI.color = tint; }
        }

        private void DrawControls()
        {
            var prefix = VhrSdk.PlayerPrefsPrefix;
            GUILayout.Label($"Громкость  {Mathf.RoundToInt(AudioListener.volume * 100)}%");
            var volume = GUILayout.HorizontalSlider(AudioListener.volume, 0, 1, GUILayout.Height(26));
            if (!Mathf.Approximately(volume, AudioListener.volume))
            {
                AudioListener.volume = volume;
                PlayerPrefs.SetFloat(prefix + "volume", volume);
            }
            GUILayout.Label("Качество графики");
            var mode = VhrAdaptiveQuality.Enabled ? (int)VhrAdaptiveQuality.Mode : -1;
            var selected = GUILayout.SelectionGrid(mode, Graphics, 2, GUILayout.Height(80));
            if (selected >= 0 && selected != mode)
            {
                VhrAdaptiveQuality.Mode = (VhrQualityMode)selected;
                PlayerPrefs.SetInt(prefix + "quality", selected);
            }
            GUILayout.Space(10);
            GUILayout.Label(_waiting < 0 ? "Управление     ·     клавиатура и геймпад" : "Нажмите новую клавишу или отмените выбор");
            for (int i = 0; i < Labels.Length; i++)
            {
                var action = (VhrAction)i;
                GUILayout.BeginHorizontal();
                GUILayout.Label(Labels[i], GUILayout.Width(90), GUILayout.Height(34));
                if (GUILayout.Button(_waiting == i ? "Отмена" : VhrInput.GetKey(action).ToString(), GUILayout.Height(38)))
                { _waiting = _waiting == i ? -1 : i; _padIndex = -1; }
                if (GUILayout.Button("Pad  " + PadLabels[VhrInput.GetGamepadButton(action)], GUILayout.Width(86), GUILayout.Height(38)))
                { _padIndex = _padIndex == i ? -1 : i; _waiting = -1; }
                GUILayout.EndHorizontal();
                if (_padIndex != i) continue;
                var pad = VhrInput.GetGamepadButton(action);
                var next = GUILayout.SelectionGrid(pad, PadLabels, 4, GUILayout.Height(150));
                if (next != pad) { VhrInput.RebindGamepad(action, next); _padIndex = -1; }
            }
            if (GUILayout.Button("Вернуть стандартное управление", GUILayout.Height(40)))
            { VhrInput.RestoreDefaults(); _waiting = _padIndex = -1; }
        }
    }
}
