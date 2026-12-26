using System;
using System.Collections.Generic;
using UnityEngine;

namespace VhrGames.Sdk
{
    internal static class VhrErrorGroups
    {
        private static readonly HashSet<string> Seen = new HashSet<string>();
        internal static void Reset() => Seen.Clear();

        // Do not inspect the message or hash the stack verbatim. Only method names
        // before '(' are eligible. No parameters, file paths, line numbers or URLs.
        internal static string Code(string trace)
        {
            if (string.IsNullOrEmpty(trace)) return null;
            uint hash = 2166136261;
            int count = 0;
            int stop = Math.Min(4096,trace.Length);
            for (int start=0; start < stop && count < 6;)
            {
                int end=trace.IndexOf('\n',start,stop-start);
                if (end < 0) end=stop;
                int bracket=trace.IndexOf('(',start,end-start);
                if (bracket>start && bracket-start<200)
                {
                    string name=trace.Substring(start,bracket-start).Trim();
                    if(name.StartsWith("at ",StringComparison.Ordinal)) name=name.Substring(3).Trim();
                    bool ok = name.Contains(".") || name.Contains(":");
                    foreach (char c in name)
                        if (!char.IsLetterOrDigit(c) && c!='.' && c!=':' && c!='_' && c!='+' && c!='<' && c!='>' && c!='\u0060')
                            { ok=false; break; }
                    if (ok && !name.StartsWith("UnityEngine.Debug",StringComparison.Ordinal) &&
                        !name.StartsWith("UnityEngine.Logger",StringComparison.Ordinal))
                    {
                        unchecked
                        {
                            foreach (char c in name) hash=(hash^c)*16777619;
                            hash=(hash^0xff)*16777619;
                        }
                        count++;
                    }
                }
                start=end+1;
            }
            return count == 0 ? null : hash.ToString("x8");
        }

        internal static void Receive(string ignored, string trace, LogType type)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (!VhrPerformance.ShareWithHost || !VhrSdk.IsInitialized || Seen.Count >= 12) return;
            int category = type == LogType.Exception ? 0 : type == LogType.Error ? 1 : type == LogType.Assert ? 2 : -1;
            if (category < 0) return;
            var code=Code(trace);
            if (code != null && Seen.Add(category+code)) VhrPerformance.SendError(category,code);
#endif
        }
    }
}
