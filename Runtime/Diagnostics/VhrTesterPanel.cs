using UnityEngine;

namespace VhrGames.Sdk
{
    /// <summary>Local QA overlay. Visible is a no-op in release players.</summary>
    [AddComponentMenu("")]
    public sealed class VhrTesterPanel : MonoBehaviour
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private static VhrTesterPanel _instance;
        private static VhrSaveError? _lastSave;
        private float _next;
        private bool _small;
        private string _text, _headline;
        private GUIStyle _style;
        internal static void RecordSave(VhrSaveError error) => _lastSave = error;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSession()
        {
            _lastSave = null;
            _instance = null;
        }

        public static bool Visible
        {
            get => _instance != null;
            set
            {
                if (Visible == value || !Application.isPlaying || Application.isBatchMode) return;
                if (!value)
                {
                    _instance.enabled = false;
                    Destroy(_instance.gameObject);
                    _instance = null;
                    return;
                }
                VhrPerformance.EnsureRunning();
                var root = new GameObject("VHR · Tester") { hideFlags = HideFlags.HideAndDontSave };
                DontDestroyOnLoad(root);
                _instance = root.AddComponent<VhrTesterPanel>();
            }
        }

        private void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + .5f;
            int fps = VhrPerformance.FramesPerSecond;
            var network = VhrSdk.Connection;
            var access = VhrSdk.Access?.Current;
            string result = !_lastSave.HasValue ? "нет записи" : _lastSave == VhrSaveError.None ? "успешно" : _lastSave.ToString();
            _headline = $"VHR   {(fps > 0 ? fps.ToString() : "…")} FPS   •   {(network == null ? "SDK…" : network.IsOnline ? "в сети" : "офлайн")}";
            _text = $"Игра {Application.version}  •  SDK {VhrSdk.SdkVersion}\n" +
                    $"Память Unity {VhrPerformance.AllocatedMb?.ToString() ?? "—"} МБ\n" +
                    $"Сцена {VhrPerformance.LastSceneMs?.ToString() ?? "—"} мс  •  Графика {VhrAdaptiveQuality.CurrentLevel}\n" +
                    $"Доступ  {(access == null ? "—" : $"{access.GameType} {access.Access} / {access.Source}")}\n" +
                    $"Сохранение  {result}\n" +
                    $"Ждут записи  {(VhrSdk.Saves == null ? "—" : VhrSdk.Saves.HasPendingSaves ? "да" : "нет")}  •  События  {network?.PendingCount.ToString() ?? "—"}";
        }

        private void OnGUI()
        {
            if (_headline == null) return;
            using var fontScope = new VhrUi.PanelFontScope(GUI.skin);
            var safe = Screen.safeArea;
            if (safe.width < 1 || safe.height < 1) return;
            float scale = Mathf.Min(Mathf.Clamp(Screen.dpi / 155f, 1f, 2.5f), safe.width / 330f, safe.height / 196f);
            var matrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(new Vector3(safe.xMax - 326 * scale, Screen.height - safe.yMax + 4 * scale, 0), Quaternion.identity, Vector3.one * scale);
            try
            {
                _style ??= new GUIStyle(GUI.skin.label) { fontSize = 14, richText = false };
                _style.normal.textColor = Color.white;
                GUI.Box(new Rect(0, 0, 322, _small ? 44 : 186), GUIContent.none);
                if (GUI.Button(new Rect(0, 0, 274, 44), _headline + (_small ? "  +" : "  –"))) _small = !_small;
                if (!_small) GUI.Label(new Rect(10, 52, 306, 130), _text, _style);
                if (GUI.Button(new Rect(278, 0, 44, 44), "×")) Visible = false;
            }
            finally { GUI.matrix = matrix; }
        }
#else
        public static bool Visible { get => false; set { } }
#endif
    }
}
