using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace VhrGames.Sdk.Editor
{
    [Flags]
    internal enum VhrFeature
    {
        Profile = 1, Cloud = 2, Access = 4, Shop = 8, Ads = 16,
        Scores = 32, Achievements = 64, Scenes = 128, AutoQuality = 256, Tester = 512
    }

    internal static class VhrStarter
    {
        internal static bool ValidId(string id) => Guid.TryParseExact(id, "D", out var guid) && guid != Guid.Empty;
        internal static bool ValidName(string name) =>
            Regex.IsMatch(name ?? "", @"\AVhr[A-Z][A-Za-z0-9_]{0,60}\z") && name != "VhrSdk";

        internal static string Source(string name, string id, VhrFeature features)
        {
            if (!ValidName(name) || !ValidId(id)) throw new ArgumentException("Проверьте имя класса и ID игры.");
            bool Has(VhrFeature flag) => (features & flag) != 0;
            var text = new StringBuilder();
            text.AppendLine(@"// Добавьте компонент на объект стартовой сцены. Дождитесь Ready перед вызовами.
using System;
using System.Threading.Tasks;
using UnityEngine;
using VhrGames.Sdk;

public sealed class " + name + @" : MonoBehaviour
{
    public bool Ready { get; private set; }

    private async void Start()
    {
        try
        {
            await VhrSdk.InitializeAsync(new VhrSdkOptions { GameId = """ + Guid.Parse(id).ToString("D") + @""" });
            if (!this) return;");
            if (Has(VhrFeature.AutoQuality))
                text.AppendLine("            if (!VhrAdaptiveQuality.Enabled) VhrAdaptiveQuality.Mode = VhrQualityMode.Auto;");
            if (Has(VhrFeature.Tester))
                text.AppendLine("#if UNITY_EDITOR || DEVELOPMENT_BUILD\n            VhrTesterPanel.Visible = true;\n#endif");
            if (Has(VhrFeature.Access))
                text.AppendLine(@"            var access = await VhrSdk.Access.GetAsync();
            if (!this) return;
            VhrSdk.Access.AccessChanged += ApplyAccess;
            ApplyAccess(access);");
            text.AppendLine(@"            Ready = true;
        }
        catch (Exception ex) { Debug.LogWarning(""VHR initialization failed · "" + ex.GetType().Name); }
    }

    private void RequireReady()
    {
        if (!Ready || !VhrSdk.IsInitialized) throw new InvalidOperationException(""VHR is not ready"");
    }");
            if (Has(VhrFeature.Access))
                text.AppendLine(@"
    public VhrAccessState Access { get; private set; }
    private void ApplyAccess(VhrAccessState state) => Access = state;
    private void OnDestroy()
    {
        if (VhrSdk.Access != null) VhrSdk.Access.AccessChanged -= ApplyAccess;
    }");
            void Method(string result, string signature, string call)
            {
                text.AppendLine();
                text.AppendLine("    public Task<" + result + "> " + signature);
                text.AppendLine("    {");
                text.AppendLine("        RequireReady();");
                text.AppendLine("        return VhrSdk." + call + ";");
                text.AppendLine("    }");
            }
            if (Has(VhrFeature.Profile)) Method("VhrUser", "PlayerAsync()", "Profile.GetMeAsync()");
            if (Has(VhrFeature.Cloud))
            {
                Method("VhrSaveLoadResult", "LoadAsync(string slot)", "Saves.LoadAsync(slot)");
                // Never generate an unconditional write or overwrite cloud data after a failed read.
                text.AppendLine(@"
    public Task<VhrSaveWriteResult> SaveAsync(VhrSaveLoadResult loaded, string data)
    {
        RequireReady();
        if (loaded == null || loaded.FromCache || loaded.FromPending ||
            (loaded.Error != VhrSaveError.NotFound && (!loaded.Found || loaded.Error != VhrSaveError.None)))
            throw new InvalidOperationException(""Load the cloud slot first"");
        return VhrSdk.Saves.SaveAsync(loaded.Slot, data, loaded.Version);
    }");
            }
            if (Has(VhrFeature.Access)) Method("VhrAccessPurchaseResult", "BuyFullVersionAsync()", "Access.OpenPurchaseAsync()");
            if (Has(VhrFeature.Shop)) Method("VhrPurchaseResult", "BuyAsync(string itemId)", "Economy.PurchaseAsync(itemId)");
            if (Has(VhrFeature.Ads)) Method("VhrAdResult", "RewardedAsync()", "Ads.ShowRewardedAsync()");
            if (Has(VhrFeature.Scores)) Method("VhrScoreResult", "PostScoreAsync(long score)", "Leaderboard.SubmitAsync(score)");
            if (Has(VhrFeature.Achievements)) Method("VhrUnlockResult", "UnlockAsync(string slug)", "Achievements.UnlockAsync(slug)");
            if (Has(VhrFeature.Scenes))
                text.AppendLine(@"
    public AsyncOperation GoToScene(string scene) => VhrPerformance.LoadSceneAsync(scene);");
            return text.AppendLine("}").ToString();
        }
    }

    public sealed class VhrStarterGenerator : EditorWindow
    {
        private string _id = "", _name = "VhrGameStart";
        private VhrFeature _features = VhrFeature.Profile | VhrFeature.Cloud | VhrFeature.Access;
        private Vector2 _scroll;

        [MenuItem("VHR/Стартовый код")]
        private static void Open() => GetWindow<VhrStarterGenerator>("VHR · Старт");

        private void Choice(string label, VhrFeature feature)
        {
            if (EditorGUILayout.ToggleLeft(label, (_features & feature) != 0)) _features |= feature;
            else _features &= ~feature;
        }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUILayout.LabelField("Компонент стартовой сцены", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Укажите публичный ID из кабинета разработчика. Вставлять секретные ключи не нужно. Если инициализация уже есть, перенесите в неё только нужные методы.", MessageType.Info);
            _id = EditorGUILayout.TextField("ID игры", _id).Trim();
            _name = EditorGUILayout.TextField("Имя класса", _name).Trim();
            Choice("Профиль", VhrFeature.Profile);
            Choice("Загрузка и запись по версии слота", VhrFeature.Cloud);
            Choice("Доступ и покупка полной версии", VhrFeature.Access);
            Choice("Покупка предмета", VhrFeature.Shop);
            Choice("Реклама за награду", VhrFeature.Ads);
            Choice("Рейтинг", VhrFeature.Scores);
            Choice("Достижения", VhrFeature.Achievements);
            Choice("Измерение загрузки сцен", VhrFeature.Scenes);
            Choice("Автоматическое качество графики", VhrFeature.AutoQuality);
            Choice("Панель тестировщика", VhrFeature.Tester);
            EditorGUILayout.Space();
            if (!VhrStarter.ValidId(_id) || !VhrStarter.ValidName(_name))
                EditorGUILayout.HelpBox("Нужны GUID игры и имя класса вида VhrGameStart с заглавной латинской буквой после Vhr.", MessageType.Info);
            else if (GUILayout.Button("Создать компонент в Assets", GUILayout.Height(32)))
            {
                string folder = EditorUtility.OpenFolderPanel("Папка в Assets", Application.dataPath, "");
                if (!string.IsNullOrEmpty(folder)) Save(folder);
            }
            EditorGUILayout.EndScrollView();
        }

        private void Save(string folder)
        {
            string relative = FileUtil.GetProjectRelativePath(Path.Combine(folder, _name + ".cs").Replace('\\','/'));
            if (string.IsNullOrEmpty(relative) || !relative.StartsWith("Assets/", StringComparison.Ordinal) ||
                relative.IndexOf("/Editor/", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                ShowNotification(new GUIContent("Выберите папку в Assets вне Editor."));
                return;
            }
            try
            {
                var source = VhrStarter.Source(_name, _id, _features);
                using (var file = new FileStream(relative, FileMode.CreateNew, FileAccess.Write))
                using (var output = new StreamWriter(file, new UTF8Encoding(false))) output.Write(source);
                AssetDatabase.ImportAsset(relative);
                EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<MonoScript>(relative));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                EditorUtility.DisplayDialog("VHR", "Файл уже существует или папка недоступна. Выберите другое имя или папку.", "Закрыть");
            }
        }
    }
}
