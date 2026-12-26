using UnityEngine;
using UnityEditor;

namespace VhrGames.Sdk.Editor
{
    public sealed class VhrPlatformSimulator : EditorWindow
    {
        private static readonly string[] Modes = { "Обычная игра", "Premium · полный доступ", "Premium · демо", "Premium · доступ закрыт" };
        private Vector2 _scroll;

        [MenuItem("VHR/Симулятор платформы")]
        private static void Open() => GetWindow<VhrPlatformSimulator>("VHR · Симулятор");

        [InitializeOnLoadMethod]
        private static void Subscribe()
        {
            AssemblyReloadEvents.beforeAssemblyReload -= VhrSimulation.Stop;
            AssemblyReloadEvents.beforeAssemblyReload += VhrSimulation.Stop;
            EditorApplication.playModeStateChanged -= OnPlayState;
            EditorApplication.playModeStateChanged += OnPlayState;
        }

        private static void OnPlayState(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingPlayMode) VhrSimulation.Stop();
        }

        private void OnDisable() => VhrSimulation.Stop();
        private void OnInspectorUpdate() => Repaint();

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            try
            {
                EditorGUILayout.LabelField("Сценарии тестирования", EditorStyles.boldLabel);
                using (new EditorGUI.DisabledScope(!Application.isPlaying))
                    VhrTesterPanel.Visible = EditorGUILayout.ToggleLeft("Панель тестировщика в игре", VhrTesterPanel.Visible);

                if (!VhrSdk.IsLocalSimulation)
                {
                    VhrSimulation.Stop();
                    EditorGUILayout.HelpBox("Выберите локальный режим, запустите Play и дождитесь VhrSdk.InitializeAsync. Для SDK с явным EditorMode задайте Simulation. Сценарии недоступны на рабочем сервере и в Live Sandbox.", MessageType.Info);
                    using (new EditorGUI.DisabledScope(Application.isPlaying))
                        if (GUILayout.Button("Выбрать Simulation для следующего запуска"))
                            VhrEditorSandbox.SelectedMode = VhrEditorMode.Simulation;
                    return;
                }

                bool active = EditorGUILayout.ToggleLeft("Включить сценарии до конца Play", VhrSimulation.Active);
                if (!active) { VhrSimulation.Stop(); return; }
                VhrSimulation.Start();
                EditorGUILayout.HelpBox("Локальная симуляция. Вызовы VhrApiClient без местной реализации остановлены. Закройте окно, чтобы вернуть исходный доступ и сеть.", MessageType.Info);

                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Профиль и сеть", EditorStyles.boldLabel);
                VhrSimulation.Guest = EditorGUILayout.ToggleLeft("Гость без авторизации", VhrSimulation.Guest);
                VhrSimulation.Offline = EditorGUILayout.ToggleLeft("Потеря сети", VhrSimulation.Offline);
                VhrSimulation.DenyWrites = EditorGUILayout.ToggleLeft("Отклонить запись и удаление", VhrSimulation.DenyWrites);
                if (VhrSimulation.Guest || VhrSimulation.Offline)
                    EditorGUILayout.HelpBox(VhrSimulation.Reason, MessageType.Warning);

                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Доступ к игре", EditorStyles.boldLabel);
                var selected = EditorGUILayout.Popup((int)VhrEditorSandbox.SimAccess, Modes);
                VhrEditorSandbox.SimAccess = (VhrEditorSandbox.SimAccessMode)selected;
                EditorGUILayout.LabelField(VhrEditorSandbox.DescribeSimAccess(), EditorStyles.wordWrappedLabel);
                using (new EditorGUI.DisabledScope(VhrSimulation.Offline || VhrSimulation.Guest || selected == 0))
                {
                    if (GUILayout.Button("Подтвердить покупку полной версии"))
                        VhrEditorSandbox.SimulateAccessPurchase(false);
                    using (new EditorGUI.DisabledScope(!VhrEditorSandbox.SimInSubscription))
                        if (GUILayout.Button("Активировать подписку Premium"))
                            VhrEditorSandbox.SimulateAccessPurchase(true);
                }
                EditorGUILayout.HelpBox("Для проверки перехода выберите демо и подтвердите покупку. Игра получит AccessChanged. Баланс останется прежним.", MessageType.None);
                if (GUILayout.Button("Сбросить и отключить сценарии")) VhrSimulation.Stop();
            }
            finally { EditorGUILayout.EndScrollView(); }
        }
    }
}
