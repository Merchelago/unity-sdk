using System;
using System.Collections.Generic;
using UnityEngine;

namespace VhrGames.Sdk
{
    /// <summary>Local dictionaries and presentation settings for the optional in-game windows.</summary>
    public static class VhrUi
    {
        private static Font _bundled;
        /// <summary>Optional replacement for the bundled font in the IMGUI panels.</summary>
        public static Font Typeface { get; set; }
        public static Font PanelFont
        {
            get
            {
                if (Typeface) return Typeface;
                if (!_bundled) _bundled=Resources.Load<Font>("VhrSdk/IBMPlexSans-Medium");
                return _bundled;
            }
        }

        // The default Unity WebGL font can render ASCII and silently omit Cyrillic.
        // Restore the host game's skin even when an early return closes a panel.
        internal readonly struct PanelFontScope : IDisposable
        {
            private readonly GUISkin _skin;
            private readonly Font _previous;
            public PanelFontScope(GUISkin skin)
            {
                _skin=skin;
                _previous=skin.font;
                var font=PanelFont;
                if (font && font!=_previous) skin.font=font;
            }
            public void Dispose()
            {
                if (_skin && _skin.font!=_previous) _skin.font=_previous;
            }
        }
        private const string Prefix="vhr.ui.";
        private static readonly Dictionary<string,Dictionary<string,string>> Data = new Dictionary<string,Dictionary<string,string>>(StringComparer.OrdinalIgnoreCase);
        static VhrUi()
        {
            string[] ids={"profile","score","awards","wait","close","next","retry","failed","empty","access","contrast","motion","scale","send","done","visitor","loading","continue","settings"};
            Add("ru","Профиль|Рейтинг|Достижения|Подождите…|Закрыть|Дальше|Повторить|Не удалось загрузить|Здесь пока пусто|Доступность|Высокий контраст|Меньше движения|Размер текста|Отправить|Готово|Игрок|Загрузка|Продолжить|Настройки");
            Add("en","Profile|Ranking|Achievements|Please wait…|Close|Next|Retry|Could not load|Nothing here yet|Accessibility|High contrast|Reduce motion|Text size|Send|Done|Player|Loading|Continue|Settings");
            Add("es","Perfil|Clasificación|Logros|Un momento…|Cerrar|Siguiente|Reintentar|Error de carga|Sin datos|Accesibilidad|Alto contraste|Reducir movimiento|Tamaño del texto|Enviar|Listo|Jugador|Cargando|Continuar|Ajustes");
            void Add(string locale,string words)
            {
                var values=words.Split('|');
                for(int i=0;i<ids.Length;i++) Register(locale,ids[i],values[i]);
            }
        }
        public static string Language
        {
            get => PlayerPrefs.GetString(Prefix+"lang",Application.systemLanguage==SystemLanguage.Russian?"ru":Application.systemLanguage==SystemLanguage.Spanish?"es":"en");
            set { if(string.IsNullOrEmpty(value))PlayerPrefs.DeleteKey(Prefix+"lang");else PlayerPrefs.SetString(Prefix+"lang",value); }
        }
        public static void Register(string language,string key,string text)
        {
            if(!Data.TryGetValue(language,out var map))Data[language]=map=new Dictionary<string,string>();
            map[key]=text;
        }
        public static string Text(string key)
        {
            if(Data.TryGetValue(Language,out var map)&&map.TryGetValue(key,out var value))return value;
            return Data["en"].TryGetValue(key,out var english)?english:key;
        }
        public static float TextScale { get=>Mathf.Clamp(PlayerPrefs.GetFloat(Prefix+"scale",1f),.85f,1.8f); set=>PlayerPrefs.SetFloat(Prefix+"scale",Mathf.Clamp(value,.85f,1.8f)); }
        public static bool HighContrast { get=>PlayerPrefs.GetInt(Prefix+"contrast",0)==1;set=>PlayerPrefs.SetInt(Prefix+"contrast",value?1:0); }
        public static bool ReducedMotion { get=>PlayerPrefs.GetInt(Prefix+"motion",0)==1;set=>PlayerPrefs.SetInt(Prefix+"motion",value?1:0); }
    }

    /// <summary>Queue of onboarding steps stored per local profile and game. Never use an email for scope.</summary>
    public sealed class VhrTutorial
    {
        private readonly string _scope;
        private readonly Queue<string> _steps = new Queue<string>();
        public VhrTutorial(string scope)
        {
            if(string.IsNullOrWhiteSpace(scope))throw new ArgumentException(nameof(scope));
            _scope="vhr.hint."+scope+".";
        }
        public string Current => _steps.Count==0?null:_steps.Peek();
        public void Add(string key)
        {
            if(string.IsNullOrWhiteSpace(key))throw new ArgumentException(nameof(key));
            if(!PlayerPrefs.HasKey(_scope+key) && !_steps.Contains(key))_steps.Enqueue(key);
        }
        public void Complete()
        {
            if(Current==null)return;
            PlayerPrefs.SetInt(_scope+_steps.Dequeue(),1);
            PlayerPrefs.Save();
        }
        public void Reset(string key) => PlayerPrefs.DeleteKey(_scope+key);
    }
}
