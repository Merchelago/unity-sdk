using System;
using UnityEditor;
using UnityEngine;

namespace VhrGames.Sdk.Editor
{
    /// <summary>Standalone, deterministic checks. No token, account, network or scene required.</summary>
    public static class VhrContinuityChecks
    {
        [MenuItem("VHR Games/Проверки/Сохранения, приглашения и призраки")]
        private static void Menu()
        {
            Verify();
            Debug.Log("VHR Games · проверки сохранений, ссылок и записи пройдены.");
        }

        public static void Verify()
        {
            var run = new VhrGhostRecorder();
            Check(!run.TryAdd(1, 0, 0, 0, 0), "first frame");
            Check(!run.TryAdd(0, float.NaN, 0, 0, 0), "finite");
            Check(run.TryAdd(0, 0, 0, 0, 350), "start");
            Check(!run.TryAdd(0, 1, 0, 0, 0), "duplicate time");
            Check(run.TryAdd(100, 4, 2, -2, 10), "end");
            Check(!run.TryAdd(600001, 0, 0, 0, 0), "duration");
            var replay = run.Preview();
            var middle = replay.Sample(50);
            Check(Math.Abs(middle.X - 2) < 0.001 && Math.Abs(middle.Z + 1) < 0.001, "interpolation");
            Check(middle.Yaw < 0.01 || middle.Yaw > 359.99, "rotation");
            Check(replay.Sample(-1).Milliseconds == 0 && replay.Sample(200).Milliseconds == 100, "endpoints");
            Check(VhrLaunchLinks.Read("https://vhrgames.ru/game/1?lobby=XYZ42", "lobby") == "XYZ42", "lobby");
            Check(VhrLaunchLinks.Read("https://vhrgames.ru/game/1?checkpoint=xxxxxxxxxxxxxxxxxxxxxxxx", "checkpoint") == null, "fragment");
            Check(VhrLaunchLinks.Read("https://vhrgames.ru/game/1#checkpoint=xxxxxxxxxxxxxxxxxxxxxxxx", "checkpoint") != null, "handoff");
            Check(VhrLaunchLinks.Read("https://vhrgames.ru/game/1#ghost=../invalid", "ghost") == null, "track");
            var text = VhrSaveHistory.ConvertChecked("1|5", 1, 2, value => value[0] - '0',
                value => "2" + value.Substring(1), value => value.EndsWith("|5", StringComparison.Ordinal));
            Check(text == "2|5", "migration");
            try
            {
                VhrSaveHistory.ConvertChecked("1|5", 1, 2, value => value[0] - '0', _ => "2|0", _ => false);
                throw new InvalidOperationException("migration accepted an invalid output");
            }
            catch (VhrSdkException e) { Check(e.Code == "invalid_migration", "validation"); }
        }

        private static void Check(bool valid, string name)
        {
            if (!valid) throw new InvalidOperationException("VHR continuity check failed: " + name);
        }
    }
}
