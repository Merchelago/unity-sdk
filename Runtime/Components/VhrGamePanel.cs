using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace VhrGames.Sdk
{
    /// <summary>Optional IMGUI windows. Pause gameplay input in the host while IsOpen is true.</summary>
    public sealed class VhrGamePanel : MonoBehaviour
    {
        public Color Accent=new Color(.18f,.88f,.8f);
        public Color Background=new Color(.04f,.09f,.12f,.99f);
        public Font Typeface;
        public bool IsOpen => !string.IsNullOrEmpty(_window);
        public event Action<bool> VisibilityChanged;
        private string _window,_content,_survey;
        private Vector2 _scroll;
        private VhrTutorial _tutorial;
        private CancellationTokenSource _cts;
        private Action _retry;
        private bool _failed,_busy;
        private float _progress=-1;
        private int _attempt;
        private static string T(string key)=>VhrUi.Text(key);

        public void Close()
        {
            var wasOpen=IsOpen;
            _attempt++;
            _cts?.Cancel();_cts?.Dispose();_cts=null;
            _window=null; _content=""; _progress=-1; _busy=false; _retry=null; _failed=false;
            if(wasOpen)VisibilityChanged?.Invoke(false);
        }
        private void OnDisable()=>Close();
        private void Show(string window)
        {
            Close(); _window=window; _scroll=Vector2.zero;
            VisibilityChanged?.Invoke(true);
        }
        public void Accessibility()=>Show("access");
        public void Hints(VhrTutorial tutorial)
        {
            if(tutorial?.Current==null)return;
            Show("next"); _tutorial=tutorial;
        }
        public void Ask(VhrActivity survey)
        {
            if(survey==null || survey.kind!="survey")throw new ArgumentException(nameof(survey));
            Show("send");_survey=survey.key;_content=survey.title;
        }
        public void Profile() => Request("profile",async (_,ct)=>{
            var me=await VhrSdk.Profile.GetMeAsync(ct);
            return me?.nickName??me?.userName??T("visitor");
        });
        public void Ranking(string board=null) => Request("score",async (_,ct)=>{
            var top=await VhrSdk.Leaderboard.GetTopAsync(board,ct:ct);
            return string.Join("\n",Array.ConvertAll(top.entries ?? Array.Empty<VhrBoardEntry>(),
                x=>x.rank+".   "+x.name+"    "+x.formatted));
        });
        public void Achievements() => Request("awards",async (_,ct)=>{
            var items=await VhrSdk.Achievements.GetForCurrentGameAsync(ct);
            var own=await VhrSdk.Achievements.GetMineForCurrentGameAsync(ct);
            return string.Join("\n",Array.ConvertAll(items??Array.Empty<VhrAchievement>(),a=>
                (a.unlocked || Array.Exists(own??Array.Empty<VhrUserAchievement>(),x=>x.achievementId==a.id)?"✓ ":"· ")+a.title+"    "+a.points));
        });

        /// <summary>Report 0..1. Loader must honour cancellation and tolerate retry.</summary>
        public void Load(Func<IProgress<float>,CancellationToken,Task> loader,int timeoutSeconds=30)
        {
            if(loader==null)throw new ArgumentNullException(nameof(loader));
            Request("loading",async (progress,ct)=>{await loader(progress,ct);return "";},timeoutSeconds);
        }
        private async void Request(string key,Func<IProgress<float>,CancellationToken,Task<string>> loader,int seconds=15)
        {
            Show(key);
            var id=_attempt;
            _busy=true; _cts=new CancellationTokenSource();
            var token=_cts.Token;
            var progress=new Progress<float>(value=>{if(id==_attempt && _busy)_progress=Mathf.Clamp01(value);});
            _retry=()=>Request(key,loader,seconds);
            try
            {
                var job=loader(progress,token);
                // WebGL timers must also work during a paused game without a worker thread.
                var until=Time.realtimeSinceStartupAsDouble+Mathf.Clamp(seconds,1,600);
                while(!job.IsCompleted && !token.IsCancellationRequested && Time.realtimeSinceStartupAsDouble<until)
                    await Task.Yield();
                if(!job.IsCompleted)
                {
                    _=Observe(job);
                    token.ThrowIfCancellationRequested();
                    throw new TimeoutException();
                }
                var result=await job;
                if(id!=_attempt)return;
                _content=string.IsNullOrEmpty(result)?T("empty"):result;
                if(key=="loading")Close();
            }
            catch(Exception)
            {
                if(id==_attempt){_failed=true;_content=T("failed");}
            }
            finally
            {
                if(id==_attempt){_busy=false;_cts.Cancel();_cts.Dispose();_cts=null;}
            }
        }
        private static async Task Observe(Task task){try{await task;}catch(Exception){/* Cancelled or timed out. */}}

        private void OnGUI()
        {
            if(!IsOpen)return;
            var area=Screen.safeArea;
            if(area.width<1||area.height<1)return;
            float scale=Mathf.Clamp(Mathf.Min(area.width/390f,area.height/440f),.8f,3.5f);
            var rect=new Rect(area.x,Screen.height-area.yMax,area.width,area.height);
            rect.width=Mathf.Min(rect.width-12,540*scale);
            rect.height=Mathf.Min(rect.height-12,460*scale);
            rect.center=new Vector2(area.center.x,Screen.height-area.center.y);
            var old=GUI.color;
            var ink=VhrUi.HighContrast?Color.yellow:Accent;
            GUI.color=VhrUi.HighContrast?Color.black:Background;
            GUI.DrawTexture(rect,Texture2D.whiteTexture);
            GUI.color=Color.white;
            int fs=Mathf.RoundToInt(17*scale*VhrUi.TextScale);
            var label=new GUIStyle(GUI.skin.label){fontSize=fs,wordWrap=true,richText=false,font=Typeface?Typeface:VhrUi.PanelFont};
            label.normal.textColor=Color.white;
            var button=new GUIStyle(GUI.skin.button){fontSize=fs,wordWrap=true,richText=false,font=label.font};
            button.normal.textColor=ink;
            bool Tap(string title)=>GUILayout.Button(title,button,GUILayout.MinHeight(45*scale));
            rect.xMin+=10*scale;rect.xMax-=10*scale;
            GUILayout.BeginArea(rect);
            GUILayout.Space(10*scale);
            var heading=new GUIStyle(label){fontStyle=FontStyle.Bold,fontSize=fs+3};
            heading.normal.textColor=ink;
            GUILayout.Label(T(_window),heading);
            _scroll=GUILayout.BeginScrollView(_scroll);
            if(_window=="access")
            {
                GUILayout.Label(T("scale")+"   "+Mathf.RoundToInt(VhrUi.TextScale*100)+"%",label);
                GUILayout.BeginHorizontal();
                if(Tap("−"))VhrUi.TextScale-=.1f;
                if(Tap("+"))VhrUi.TextScale+=.1f;
                GUILayout.EndHorizontal();
                if(Tap((VhrUi.HighContrast?"✓ ":"")+T("contrast")))VhrUi.HighContrast=!VhrUi.HighContrast;
                if(Tap((VhrUi.ReducedMotion?"✓ ":"")+T("motion")))VhrUi.ReducedMotion=!VhrUi.ReducedMotion;
                GUILayout.BeginHorizontal();
                foreach(var lang in new[]{"ru","en","es"})if(Tap(lang.ToUpperInvariant()))VhrUi.Language=lang;
                GUILayout.EndHorizontal();
            }
            else if(_window=="next")
            {
                GUILayout.Label(T(_tutorial.Current),label);
                if(Tap(T("continue"))){_tutorial.Complete();if(_tutorial.Current==null)Close();}
            }
            else if(_window=="send")
            {
                GUILayout.Label(_content,label);
                GUILayout.BeginHorizontal();
                for(int i=1;i<=5;i++)if(Tap(i.ToString())){VhrSdk.Live.Rate(_survey,i); Close();}
                GUILayout.EndHorizontal();
            }
            else
            {
                GUILayout.Label(_busy?T("wait"):_content,label);
                if(_busy&&_progress>=0)
                {
                    GUILayout.Label(Mathf.RoundToInt(_progress*100)+"%",label);
                    var bar=GUILayoutUtility.GetRect(1,8*scale,GUILayout.ExpandWidth(true));
                    bar.width*=_progress; GUI.color=ink;GUI.DrawTexture(bar,Texture2D.whiteTexture);GUI.color=Color.white;
                }
                if(_failed && Tap(T("retry")))_retry?.Invoke();
            }
            GUILayout.EndScrollView();
            if(Tap(T("close")))Close();
            GUILayout.Space(8*scale);
            GUILayout.EndArea();
            GUI.color=old;
        }
    }
}
