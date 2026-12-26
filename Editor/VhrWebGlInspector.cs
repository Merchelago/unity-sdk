using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace VhrGames.Sdk.Editor
{
    [Serializable]
    internal sealed class VhrCheck
    {
        public string group, title, detail;
        public bool attention;
    }

    [Serializable]
    internal sealed class VhrWebReport
    {
        public string createdUtc, sdk, unity, build;
        public int tests, failed;
        public long bytes;
        public List<VhrCheck> checks = new List<VhrCheck>();
        internal void Add(string group, string title, string detail, bool warning = false) =>
            checks.Add(new VhrCheck { group = group, title = title, detail = detail, attention = warning });

        internal void RunTests()
        {
            foreach (var test in VhrSdkSmokeTests.Run())
            {
                tests++;
                if (!test.Value) failed++;
                Add("Тесты SDK", test.Key, test.Value ? "Пройдено" : "Ошибка. Проверьте версию и целостность пакета SDK.", !test.Value);
            }
        }
    }

    // Static hints, never a claim that code paths execute. Don't include user scripts
    // or absolute paths in the report. Never traverse links in a selected build.
    internal sealed class VhrWebGlInspector
    {
        private bool _init, _keyboard, _touch, _newInput, _native, _scene, _timing, _sdkInput;
        private int _scanned, _omitted;
        private long _total;
        private const long MiB = 1024 * 1024;

        internal void InspectScript(string text)
        {
            string code = Regex.Replace(text, @"/\*[\s\S]*?\*/|//[^\r\n]*", " ", RegexOptions.None, TimeSpan.FromMilliseconds(100));
            _scanned++;
            _init |= code.Contains("VhrSdk.InitializeAsync") || code.Contains("VhrSdkLifetimeScope");
            _keyboard |= code.Contains("Input.GetKey") || code.Contains("Input.GetAxis") || code.Contains("Input.GetButton");
            _touch |= code.Contains("Input.touch") || code.Contains("Input.GetTouch") || code.Contains("Touchscreen.") ||
                      code.Contains("IPointerDownHandler") || code.Contains("OnPointerDown") || code.Contains("VhrInput.SetTouch");
            _sdkInput |= code.Contains("VhrInput.") || code.Contains("VhrPlayerControls");
            _newInput |= code.Contains("InputAction") || code.Contains("Keyboard.current") || code.Contains("Touchscreen.");
            _native |= code.Contains("new Thread(") || code.Contains("new TcpClient(") || code.Contains("new UdpClient(") ||
                       code.Contains("new Socket(") || code.Contains("Process.Start(");
            _scene |= code.Contains("SceneManager.LoadScene");
            _timing |= code.Contains("VhrPerformance.BeginSceneLoad") || code.Contains("VhrPerformance.LoadSceneAsync");
        }

        internal void ScanFile(string path)
        {
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists || file.Length > MiB || _total + file.Length > 16 * MiB ||
                    (file.Attributes & FileAttributes.ReparsePoint) != 0) { _omitted++; return; }
                _total += file.Length;
                InspectScript(File.ReadAllText(file.FullName));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is RegexMatchTimeoutException)
            { _omitted++; }
        }

        internal void Finish(VhrWebReport report, int input)
        {
            const string group = "Код игры";
            report.Add(group, "Статический просмотр", $"Изучено скриптов в Assets — {_scanned}. Пропущено — {_omitted}. Учитывайте плагины, сцены и условную компиляцию.", _omitted > 0);
            report.Add(group, "Подключение SDK", _init ? "Найден вызов инициализации или VhrSdkLifetimeScope. Проверьте его на стартовой сцене." :
                "В просмотренном коде запуск SDK не найден. Проверьте компонент стартовой сцены или откройте VHR → Стартовый код.", !_init);
            string mode = input == 0 ? "Input Manager" : input == 1 ? "Input System" : input == 2 ? "Both" : "не определено";
            bool mismatch = input == 1 && _keyboard || input == 0 && _newInput;
            report.Add(group, "Ввод · " + mode, mismatch ? "Проверьте Active Input Handling и условную компиляцию. Обнаружен вызов другого обработчика ввода." :
                "Проверьте движение стрелками в iframe после повторного фокуса и смены ориентации.", mismatch);
            report.Add(group, "Управление на телефоне", _keyboard && !_touch && !_newInput && !_sdkInput ?
                "Есть клавиатура. Сенсорный ввод в коде не найден. Проверьте экранные кнопки, EventSystem и безопасную область." :
                "Проверьте касания, два одновременных нажатия и выход из игры на телефоне.", _keyboard && !_touch && !_newInput && !_sdkInput);
            if (_native) report.Add(group, "Платформенные вызовы", "Найдены потоки, сокеты или запуск процессов. Проверьте ветки UNITY_WEBGL и браузерную замену.", true);
            if (_scene && !_timing) report.Add(group, "Время загрузки сцен", "Для измерения используйте VhrPerformance.LoadSceneAsync или BeginSceneLoad перед сменой сцены.");
        }

        internal static void InspectBuild(VhrWebReport report, string directory, int budgetMb)
        {
            const string group = "Готовая сборка";
            if (!Directory.Exists(directory)) { report.Add(group, "Папка не найдена", "Выберите папку с index.html и Build.", true); return; }
            directory = new DirectoryInfo(directory).FullName.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var queue = new Queue<DirectoryInfo>();
            queue.Enqueue(new DirectoryInfo(directory));
            long total = 0, largest = 0;
            string part = "";
            bool wasm = false, data = false, loader = false, index = false, marker = false, partial = false;
            int visited = 0;
            while (queue.Count > 0 && visited < 20000)
            {
                var folder = queue.Dequeue();
                if ((folder.Attributes & FileAttributes.ReparsePoint) != 0) { partial = true; continue; }
                foreach (var entry in folder.EnumerateFileSystemInfos())
                {
                    if (++visited > 20000) { partial = true; break; }
                    if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) { partial = true; continue; }
                    if (entry is DirectoryInfo sub) { queue.Enqueue(sub); continue; }
                    if (!(entry is FileInfo file)) continue;
                    string path = file.Name.ToLowerInvariant();
                    if (string.Equals(file.DirectoryName, Path.GetFullPath(directory), StringComparison.OrdinalIgnoreCase))
                        index |= path == "index.html";
                    marker |= path == "vhr-sdk.json" && string.Equals(file.DirectoryName, Path.GetFullPath(Path.Combine(directory, "StreamingAssets")), StringComparison.OrdinalIgnoreCase);
                    if (path.EndsWith(".gz") || path.EndsWith(".br") || path.EndsWith(".unityweb"))
                        path = Path.GetFileNameWithoutExtension(path);
                    bool isWasm = path.EndsWith(".wasm");
                    bool isData = path.EndsWith(".data");
                    wasm |= isWasm;
                    data |= isData;
                    loader |= path.EndsWith(".loader.js");
                    total += file.Length;
                    if (file.Length > largest)
                    {
                        largest = file.Length;
                        part = isData ? "данные игры" : isWasm ? "код WebAssembly" : "другой файл";
                    }
                }
            }
            if (queue.Count > 0) partial = true;
            report.bytes = total;
            report.Add(group, "Структура WebGL", $"index.html {Mark(index)} · loader {Mark(loader)} · wasm {Mark(wasm)} · data {Mark(data)} · маркер SDK {Mark(marker)}. Для нестандартного шаблона проверьте пути загрузчика.",
                !index || !loader || !wasm || !data || !marker);
            bool heavy = total > budgetMb * MiB;
            report.Add(group, "Размер папки", $"{(partial ? "Не менее " : "")}{Size(total)}. Ориентир {budgetMb} МиБ. " +
                (heavy ? "Перенесите необязательные ресурсы из начальной загрузки." : "Объём скачивания зависит от кеша и настроек сервера."), heavy || partial);
            if (largest > 0) report.Add(group, "Самый большой файл", $"{part}, {Size(largest)}");
        }

        internal static string Size(long bytes) => $"{bytes / (double)MiB:0.##} МиБ";
        private static string Mark(bool found) => found ? "✓" : "×";
    }
}
