using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace VhrGames.Sdk.Editor
{
    /// <summary>Local WebGL checks. The normal build stays non-blocking. CI can call RunForCI explicitly.</summary>
    public sealed class VhrPublicationChecks : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        internal const string PathToReport = "Library/VhrSdk/WebGLReport.json";
        private static string BudgetKey => "vhr.webgl.budget." + PlayerSettings.productGUID;
        internal static int Budget
        {
            get => Mathf.Clamp(EditorPrefs.GetInt(BudgetKey, 50), 1, 2000);
            set => EditorPrefs.SetInt(BudgetKey, Mathf.Clamp(value, 1, 2000));
        }

        public int callbackOrder => -30;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform == BuildTarget.WebGL) Automatic(null, "Перед сборкой");
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report.summary.platform == BuildTarget.WebGL)
                Automatic(report.summary.outputPath, "После сборки · " + report.summary.result + " · " +
                    VhrWebGlInspector.Size((long)report.summary.totalSize));
        }

        private static void Automatic(string path, string state)
        {
            try
            {
                var report = Run(path, state);
                int count = report.checks.Count(c => c.attention);
                string message = $"[VHR] {state}. Автотесты {report.tests - report.failed}/{report.tests}. Замечаний {count}. VHR → Проверка WebGL · {PathToReport}";
                if (count > 0) Debug.LogWarning(message);
                else Debug.Log(message);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[VHR] Не удалось сохранить проверку WebGL · " + e.GetType().Name);
            }
        }

        public static void RunForCI()
        {
            var report = Run(null, "CI");
            if (report.failed > 0)
                throw new BuildFailedException($"[VHR] Сбоев автотестов SDK {report.failed}. Отчёт {PathToReport}");
        }

        internal static VhrWebReport Run(string folder, string state)
        {
            var report = new VhrWebReport { sdk = VhrSdk.SdkVersion, unity = Application.unityVersion,
                createdUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'"), build = state };
            report.RunTests();
            GroupTest(report, "Сохранения, приглашения и призраки", VhrContinuityChecks.Verify);
            GroupTest(report, "Демо, ввод и безопасная область", VhrPlayerToolsChecks.Verify);
            try { InspectSettings(report); }
            catch (Exception e) { report.Add("Проект", "Проверьте параметры проекта вручную", e.GetType().Name, true); }
            try { InspectScripts(report); }
            catch (Exception e) { report.Add("Код игры", "Не удалось завершить анализ", e.GetType().Name, true); }
            if (!string.IsNullOrEmpty(folder))
            {
                try { VhrWebGlInspector.InspectBuild(report, folder, Budget); }
                catch (Exception e) { report.Add("Готовая сборка", "Проверьте доступ к файлам", e.GetType().Name, true); }
            }
            else report.Add("Готовая сборка", "Размер ещё не измерен", "Выберите папку с index.html или соберите WebGL. Отчёт обновится после сборки.");
            Directory.CreateDirectory("Library/VhrSdk");
            File.WriteAllText(PathToReport, JsonUtility.ToJson(report, true));
            return report;
        }

        private static void GroupTest(VhrWebReport report, string name, Action run)
        {
            report.tests++;
            try
            {
                run();
                report.Add("Тесты SDK", name, "Пройдено");
            }
            catch (Exception)
            {
                report.failed++;
                report.Add("Тесты SDK", name, "Запустите соответствующую проверку SDK отдельно для разбора ошибки.", true);
            }
        }

        private static void InspectSettings(VhrWebReport report)
        {
            const string group = "Проект";
            bool installed = BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL);
            report.Add(group, "Модуль WebGL", installed ? "Доступен" : "Установите WebGL Build Support в Unity Hub.", !installed);
            bool target = EditorUserBuildSettings.activeBuildTarget == BuildTarget.WebGL;
            report.Add(group, "Целевая платформа", target ? "WebGL" : "Перейдите в Build Profiles и выберите профиль Web.", !target);
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            int missing = scenes.Count(path => !File.Exists(path));
            int duplicates = scenes.Length - scenes.Distinct(StringComparer.OrdinalIgnoreCase).Count();
            bool broken = scenes.Length == 0 || missing > 0 || duplicates > 0;
            report.Add(group, "Сцены", $"Включено {scenes.Length}. Не найдено {missing}. Повторов {duplicates}. " +
                (broken ? "Проверьте Scene List активного профиля." : "Убедитесь, что первой запускается нужная сцена."), broken);
            bool debug = EditorUserBuildSettings.development;
            report.Add(group, "Отладка", debug ? "Перед публичным релизом отключите Development Build и пересоберите игру." :
                "Development Build выключен в Editor.", debug);
            string compression = PlayerSettings.WebGL.compressionFormat.ToString();
            report.Add(group, "Сжатие · " + compression,
                compression == "Disabled" ? "Сравните вес и время запуска с Gzip или Brotli." :
                PlayerSettings.WebGL.decompressionFallback ? "Включена распаковка загрузчиком. Измерьте время старта на слабом устройстве." :
                "Проверьте Content-Encoding и Content-Type для wasm на целевом хостинге.", compression == "Disabled");
            if (QualitySettings.names.Length < 2)
                report.Add(group, "Один уровень графики", "Для адаптивной графики задайте несколько уровней в Quality.");
        }

        private static void InspectScripts(VhrWebReport report)
        {
            var inspector = new VhrWebGlInspector();
            foreach (string guid in AssetDatabase.FindAssets("t:MonoScript", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || path.IndexOf("/Editor/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    path.IndexOf("/Tests/", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                inspector.ScanFile(path);
            }
            int input = -1;
            var settings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (settings != null && settings.Length > 0 && settings[0])
            {
                using var serialized = new SerializedObject(settings[0]);
                input = serialized.FindProperty("activeInputHandler")?.intValue ?? -1;
            }
            inspector.Finish(report, input);
        }
    }

    public sealed class VhrChecksWindow : EditorWindow
    {
        private Vector2 _scroll;
        private VhrWebReport _report;
        private string _error;
        private bool _details;
        private DateTime _modified;

        [MenuItem("VHR/Проверка WebGL")]
        private static void Open() => GetWindow<VhrChecksWindow>("VHR · WebGL");

        private void OnEnable() => Refresh();
        private void OnInspectorUpdate()
        {
            if (_modified != File.GetLastWriteTimeUtc(VhrPublicationChecks.PathToReport))
            {
                Refresh();
                Repaint();
            }
        }

        private void Refresh()
        {
            _modified = File.GetLastWriteTimeUtc(VhrPublicationChecks.PathToReport);
            if (!File.Exists(VhrPublicationChecks.PathToReport)) { _report = null; return; }
            try
            {
                _report = JsonUtility.FromJson<VhrWebReport>(File.ReadAllText(VhrPublicationChecks.PathToReport));
                _error = null;
            }
            catch (Exception) { _error = "Отчёт недоступен. Запустите проверку снова."; }
        }

        private void Run(string path)
        {
            try
            {
                _report = VhrPublicationChecks.Run(path, string.IsNullOrEmpty(path) ? "Проект" : "Проверка папки");
                _error = null;
                _scroll = Vector2.zero;
            }
            catch (Exception e) { _error = "Ошибка проверки · " + e.GetType().Name; }
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Подготовка WebGL к выпуску", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            int budget = EditorGUILayout.DelayedIntField("Ориентир, МиБ", VhrPublicationChecks.Budget);
            if (EditorGUI.EndChangeCheck()) VhrPublicationChecks.Budget = budget;
            if (GUILayout.Button("Проверить проект и SDK", GUILayout.Height(30))) Run(null);
            if (GUILayout.Button("Проверить готовую сборку…"))
            {
                var directory = EditorUtility.OpenFolderPanel("Папка с index.html", "", "");
                if (!string.IsNullOrEmpty(directory)) Run(directory);
            }
            if (_error != null) EditorGUILayout.HelpBox(_error, MessageType.Warning);
            if (_report?.checks == null) return;
            EditorGUILayout.LabelField($"{_report.build} · {_report.createdUtc}", EditorStyles.wordWrappedLabel);
            EditorGUILayout.LabelField($"Unity {_report.unity} · SDK {_report.sdk}");
            int count = _report.checks.Count(c => c.attention);
            EditorGUILayout.LabelField($"Автотесты {_report.tests - _report.failed}/{_report.tests} · Замечания {count}", EditorStyles.boldLabel);
            if (GUILayout.Button("Показать отчёт JSON")) EditorUtility.RevealInFinder(VhrPublicationChecks.PathToReport);
            _details = EditorGUILayout.ToggleLeft("Все результаты", _details || count == 0);
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (var group in _report.checks.Where(c => _details || c.attention).GroupBy(c => c.group))
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField(group.Key, EditorStyles.boldLabel);
                foreach (var check in group.OrderByDescending(c => c.attention))
                    EditorGUILayout.HelpBox(check.title + "\n" + check.detail, check.attention ? MessageType.Warning : MessageType.None);
            }
            EditorGUILayout.EndScrollView();
        }
    }
}
