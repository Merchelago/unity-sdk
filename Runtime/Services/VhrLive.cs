using System;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace VhrGames.Sdk
{
    [Serializable] public sealed class VhrActivity
    {
        public string key, kind, title, from, until, reward, variant;
        public int value;
        public bool claimed;
    }

    [Serializable] public sealed class VhrCalendar
    {
        public string now;
        public VhrActivity[] items;
        public VhrActivity Find(string key) => Array.Find(items ?? Array.Empty<VhrActivity>(), a => a.key == key);
    }

    [Serializable] public sealed class VhrActivityGrant { public string reward; public bool first; }
    [Serializable] public sealed class VhrChallengeResult
    {
        public string id, revision;
        public int stars, durationMs, lines;
        public bool published, mine;
    }
    [Serializable] public sealed class VhrChallengePost
    {
        public string id, revision, resultId, kind, body, status;
        public bool mine;
    }
    [Serializable] public sealed class VhrChallengePage
    {
        public VhrChallengeResult mine;
        public VhrChallengeResult[] results;
        public VhrChallengePost[] posts;
    }

    public static partial class VhrSdk
    {
        private static string LiveUrl(string path)
        {
            if (!IsInitialized || _api == null || _options == null) throw new InvalidOperationException("Initialize VhrSdk first.");
            return _options.GamesBaseUrl.TrimEnd('/') + "/api/sdk/" + path;
        }

        private static string LiveKey(string key)
        {
            if (string.IsNullOrEmpty(key) || !Regex.IsMatch(key, @"\A[a-z0-9][a-z0-9_-]{0,39}\z"))
                throw new ArgumentException("Expected 1..40 lowercase ASCII letters, numbers, - or _.", nameof(key));
            return key;
        }

        /// <summary>WebGL analytics and the live calendar. Fetch the calendar at a menu or level boundary.</summary>
        public static class Live
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            [DllImport("__Internal")] private static extern void VhrJourneySignal(string kind, string key, int value);
#endif
            public static event Action<string,string,int> OnLocalSignal;
            internal static void Reset() => OnLocalSignal=null;
            private static void Emit(string kind, string key, int value = 0)
            {
                LiveKey(key);
#if UNITY_WEBGL && !UNITY_EDITOR
                VhrJourneySignal(kind,key,value);
#endif
                var listeners=OnLocalSignal;
                if(listeners==null)return;
                foreach(Action<string,string,int> handler in listeners.GetInvocationList())
                {
                    try { handler(kind,key,value); }
                    catch(Exception) { UnityEngine.Debug.LogWarning("VHR: local signal listener failed."); }
                }
            }
            public static void Enter(string key) => Emit("enter",key);
            public static void Win(string key) => Emit("win",key);
            public static void Lose(string key) => Emit("lose",key);
            public static void Converted(string experiment) => Emit("convert",experiment);
            public static void Rate(string survey, int rating)
            {
                if (rating < 1 || rating > 5) throw new ArgumentOutOfRangeException(nameof(rating));
                Emit("rating",survey,rating);
            }
            public static int Parameter(VhrCalendar calendar, string key, int fallback)
            {
                var a = calendar?.Find(LiveKey(key));
                if (a == null || a.kind != "experiment") return fallback;
                Emit("expose",key);
                return a.value;
            }
            public static Task<VhrCalendar> CurrentAsync(CancellationToken ct = default)
            {
                var url = LiveUrl("live/current");
                return _api.SendAsync<VhrCalendar>("GET",url,ct:ct);
            }
            public static Task<VhrActivityGrant> ClaimAsync(string key,CancellationToken ct = default)
            {
                var url = LiveUrl("live/"+LiveKey(key)+"/claim");
                return _api.SendAsync<VhrActivityGrant>("POST",url,ct:ct);
            }
        }

        /// <summary>One best result per task. Separate opt-in is required for publication of solution text.</summary>
        public static class Challenges
        {
            [Serializable] private sealed class Score { public int stars,durationMs,lines; public bool publish; }
            [Serializable] private sealed class Draft { public string kind,body,revision; }
            private static string Url(string key, string action) => LiveUrl("challenges/"+LiveKey(key)+"/"+action);
            public static Task<VhrChallengeResult> SubmitAsync(string key,int stars,int durationMs,int lines,
                bool publish=false,CancellationToken ct=default)
            {
                if(stars<1 || stars>3 || durationMs<1 || durationMs>86400000 || lines<1 || lines>100000)
                    throw new ArgumentException("Invalid stars, time or logical line count.");
                var url=Url(key,"score");
                return _api.SendAsync<VhrChallengeResult>("POST",url,new Score
                    {stars=stars,durationMs=durationMs,lines=lines,publish=publish},ct:ct);
            }
            public static Task<VhrChallengePage> TopAsync(string key,CancellationToken ct=default)
            {
                var url=Url(key,"top");
                return _api.SendAsync<VhrChallengePage>("GET",url,ct:ct);
            }
            public static Task SetVisibleAsync(string key,string revision,bool publish,CancellationToken ct=default)
            {
                var url=Url(key,"visibility?revision="+Guid.Parse(revision)+"&publish="+(publish?"true":"false"));
                return _api.SendRawAsync("PUT",url,ct:ct);
            }
            public static Task<VhrChallengePost> DiscussAsync(string key,string revision,string text,
                bool publishCode=false,CancellationToken ct=default)
            {
                if(string.IsNullOrWhiteSpace(text) || text.Length>(publishCode?4096:500)) throw new ArgumentException(nameof(text));
                var url=Url(key,"discussion");
                return _api.SendAsync<VhrChallengePost>("POST",url,new Draft
                    {revision=Guid.Parse(revision).ToString(),kind=publishCode?"code":"comment",body=text},ct:ct);
            }
            public static Task ReportAsync(string key,string postId,CancellationToken ct=default)
            {
                var url=Url(key,"posts/"+Guid.Parse(postId)+"/report");
                return _api.SendRawAsync("POST",url,ct:ct);
            }
            public static Task RemoveAsync(string key,string postId,CancellationToken ct=default)
            {
                var url=Url(key,"posts/"+Guid.Parse(postId));
                return _api.SendRawAsync("DELETE",url,ct:ct);
            }
        }
    }
}
