using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using VhrGames.Sdk;

namespace VhrGames.Sdk.Samples
{
    // Attach in an empty scene. No personal data, money, real rewards or ads in local mode.
    [RequireComponent(typeof(VhrGamePanel))]
    public sealed class VhrStudioLab : MonoBehaviour
    {
        public string GameId="";
        private VhrGamePanel _panel;
        private VhrCalendar _calendar;
        private string _status;
        private int _round;
        private bool _ready;
        private int _count;
        private Vector2 _scroll;
        private async void Start()
        {
            _panel=GetComponent<VhrGamePanel>();
            VhrUi.Language="ru";
            VhrUi.Register("ru","intro","Соберите детали до конца партии. Допустимое число нажатий задаёт эксперимент «parts».");
            VhrUi.Register("ru","finish","Сначала проверьте результат партии, затем оцените её сложность.");
            _calendar=new VhrCalendar{items=new[]{
                new VhrActivity{key="parts",kind="experiment",value=3,variant="A"},
                new VhrActivity{key="difficulty",kind="survey",title="Насколько интересной была партия?"}
            }};
            VhrSdk.Live.OnLocalSignal+=Signal;
            _status="Локальный пример";
            if(string.IsNullOrEmpty(GameId))return;
            try
            {
                var ct=destroyCancellationToken;
                await VhrSdk.InitializeAsync(new VhrSdkOptions{GameId=GameId},ct:ct);
                _ready=true;
                _calendar=await VhrSdk.Live.CurrentAsync(ct);
                _status="Календарь игры получен";
            }
            catch(Exception){_status="Календарь недоступен. Используется учебный сценарий.";}
        }
        private void Signal(string kind,string key,int value)=>_status=key+" · "+kind+" · "+value;
        private void OnDestroy(){VhrSdk.Live.OnLocalSignal-=Signal;}
        private void OnGUI()
        {
            if(!_panel || _panel.IsOpen)return;
            var scale=Mathf.Clamp(Mathf.Min(Screen.width/370f,Screen.height/460f),.7f,2);
            var style=new GUIStyle(GUI.skin.button){fontSize=(int)(16*scale),wordWrap=true,font=VhrUi.PanelFont};
            bool Tap(string text)=>GUILayout.Button(text,style,GUILayout.MinHeight(44*scale));
            var width=Mathf.Min(Screen.width-24,450*scale);
            GUILayout.BeginArea(new Rect((Screen.width-width)/2,12,width,Screen.height-24));
            _scroll=GUILayout.BeginScrollView(_scroll);
            GUILayout.Label("VHR   /   UNITY SDK   •   STUDIO", new GUIStyle(GUI.skin.label){fontStyle=FontStyle.Bold,fontSize=(int)(20*scale),font=VhrUi.PanelFont});
            GUILayout.Label(_status,new GUIStyle(GUI.skin.label){font=VhrUi.PanelFont,wordWrap=true,fontSize=(int)(14*scale)});
            if(_round==0)
            {
                if(Tap("Начать партию"))
                {
                    _round=Mathf.Clamp(VhrSdk.Live.Parameter(_calendar,"parts",3),1,30);
                    _count=0;
                    VhrSdk.Live.Enter("workshop");
                }
            }
            else
            {
                if(Tap("Собрать деталь    "+_count+" / "+_round) && ++_count>=_round)
                {
                    VhrSdk.Live.Win("workshop");
                    VhrSdk.Live.Converted("parts");
                    _round=0;
                    var question=_calendar.Find("difficulty");
                    if(question?.kind=="survey")_panel.Ask(question);
                }
                if(_round>0 && Tap("Прервать партию")){VhrSdk.Live.Lose("workshop");_round=0;}
            }
            if(Tap("Подсказки первого запуска"))
            {
                var steps=new VhrTutorial("studio_local");
                steps.Add("intro");steps.Add("finish");
                if(steps.Current==null)_status="Подсказки пройдены";else _panel.Hints(steps);
            }
            if(Tap("Пример загрузки"))_panel.Load(LoadSteps);
            if(Tap("Доступность и язык"))_panel.Accessibility();
            if(_ready)
            {
                if(Tap("Профиль"))_panel.Profile();
                if(Tap("Достижения"))_panel.Achievements();
                if(Tap("Рейтинг"))_panel.Ranking();
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
        private static async Task LoadSteps(IProgress<float> progress,CancellationToken ct)
        {
            for(int i=1;i<=5;i++)
            {
                float until=Time.realtimeSinceStartup+.3f;
                while(Time.realtimeSinceStartup<until){ct.ThrowIfCancellationRequested();await Task.Yield();}
                progress.Report(i/5f);
            }
        }
    }
}
