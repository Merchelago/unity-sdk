using System;
using System.Collections.Generic;

namespace VhrGames.Sdk.Editor
{
    // Pure checks only. They must never start an SDK session, write PlayerPrefs,
    // modify a real queue, talk to a server, log player data or change game assets.
    internal static class VhrSdkSmokeTests
    {
        internal static Dictionary<string, bool> Run()
        {
            var results = new Dictionary<string, bool>();
            void Check(string title, Func<bool> test)
            {
                try { results.Add(title, test()); }
                catch (Exception) { results[title] = false; }
            }

            Check("Обычная игра открыта без покупки", () =>
            {
                var state = VhrAccessState.Regular();
                return state.IsFull && !state.CanPurchase && !state.IsPremium;
            });
            Check("Демо переходит в полный доступ", () =>
            {
                var demo = new VhrAccessState { GameType = VhrGameType.Premium, Access = VhrAccessLevel.Demo };
                var full = new VhrAccessState { GameType = VhrGameType.Premium, Access = VhrAccessLevel.Full, Source = VhrAccessSource.Purchase };
                return demo.IsDemo && demo.CanPurchase && !full.CanPurchase && !full.SameAs(demo);
            });
            Check("Нет сети при сохранении", () =>
                VhrSimulation.Rejection("slot", true, false, false).Error == VhrSaveError.Network);
            Check("Гостевая запись недоступна", () =>
                VhrSimulation.Rejection("slot", false, true, false).Error == VhrSaveError.NotAuthenticated);
            Check("Отклонение и восстановление записи", () =>
            {
                var fail = VhrSimulation.Rejection("slot", false, false, true);
                return !fail.Ok && fail.Error == VhrSaveError.QuotaExceeded && VhrSimulation.Rejection("slot", false, false, false) == null;
            });
            Check("Отказ чтения не считается новым слотом", () =>
            {
                var fail = VhrSaveLoadResult.Fail("slot", VhrSaveError.Network, "network_error", "");
                return !fail.Found && fail.Error != VhrSaveError.NotFound;
            });
            Check("Сетевые ошибки отличимы от отказа сервера", () =>
                !VhrDeliveryRules.IsReachable(0, null) && !VhrDeliveryRules.IsReachable(502, null) &&
                VhrDeliveryRules.IsReachable(403, null) && VhrDeliveryRules.Classify(200, null) == VhrDelivery.Delivered);
            Check("Повтор после авторизации и ограничения частоты", () =>
                VhrDeliveryRules.Classify(401, null) == VhrDelivery.RetryAuth &&
                VhrDeliveryRules.Classify(429, null) == VhrDelivery.RetryRateLimited &&
                !VhrDeliveryRules.IsTransient(VhrDeliveryRules.Classify(403, "forbidden")));
            Check("Очередь достижений разделена по игрокам", () =>
            {
                var queue = new VhrOutboxQueue();
                foreach (var player in new[] { "a", "a", "b" })
                    queue.Enqueue(new VhrOutboxItem { Kind = VhrOutboxKinds.AchievementUnlock, Target = "goal", UserId = player }, null);
                return queue.Count == 2 && queue.CountFor("a") == 1 && queue.CountFor("b") == 1;
            });
            Check("Лучший турнирный результат остаётся в очереди", () =>
            {
                var queue = new VhrOutboxQueue();
                foreach (int score in new[] { 10, 15, 3 })
                    queue.Enqueue(new VhrOutboxItem { Kind = VhrOutboxKinds.TournamentScore, Target = "cup", Value = score }, n => n.ToString());
                return queue.Count == 1 && queue.Items[0].Value == 15;
            });
            Check("Группировка ошибок исключает файлы и аргументы", () =>
            {
                string a = VhrErrorGroups.Code("World.Stage.Play(x) (at Assets/A.cs:8)");
                return a != null && a.Length == 8 && a == VhrErrorGroups.Code("at World.Stage.Play(y) (at Assets/B.cs:50)") &&
                       a != VhrErrorGroups.Code("World.Stage.Stop()") && VhrErrorGroups.Code("/data/private.txt") == null;
            });
            Check("Один медленный кадр не переключает качество", () =>
            {
                var q = new VhrQualityPolicy();
                return q.Step(12, 60, 2, 3) == 2 && q.Step(60, 60, 2, 3) == 2 &&
                       q.Step(15, 60, 2, 3) == 2 && q.Step(17, 60, 2, 3) == 1 && q.Step(60, 60, 1, 3) == 1;
            });
            Check("Стабильный FPS возвращает качество", () =>
            {
                var q = new VhrQualityPolicy();
                for (int i = 0; i < 5; i++) if (q.Step(30, 30, 0, 3) != 0) return false;
                return q.Step(30, 30, 0, 3) == 1 && q.Step(12, 60, 0, 1) == 0;
            });
            Check("Генератор ограничивает входные данные", () =>
                !VhrStarter.ValidId("other") && !VhrStarter.ValidId(Guid.Empty.ToString()) &&
                !VhrStarter.ValidName("VhrGame {") && VhrStarter.ValidName("VhrGameStart"));
            Check("Стартовый код подключает только выбранные сервисы", () =>
            {
                string code = VhrStarter.Source("VhrGameStart", "11111111-2222-3333-4444-555555555555", VhrFeature.Cloud);
                return code.Contains("Saves.SaveAsync") && code.Contains("loaded.Version") &&
                    !code.Contains("Economy.") && !code.Contains("TokenProvider") && !code.Contains("Ads.");
            });
            return results;
        }
    }
}
