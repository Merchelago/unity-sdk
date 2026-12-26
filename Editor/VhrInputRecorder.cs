using System;
using UnityEditor;
using UnityEngine;

namespace VhrGames.Sdk.Editor
{
    /// <summary>Один байт на кадр: только состояния восьми игровых действий. Запись остаётся в Editor.</summary>
    public sealed class VhrInputRecorder : EditorWindow
    {
        private const int MaxFrames = 108000;
        [SerializeField] private byte[] _frames = Array.Empty<byte>();
        [SerializeField] private int _length;
        private int _cursor;
        private bool _recording, _playing;

        [MenuItem("VHR/Запись управления")]
        private static void Open() => GetWindow<VhrInputRecorder>("Управление");

        private void OnEnable() => EditorApplication.playModeStateChanged += Transition;
        private void OnDisable()
        {
            EditorApplication.playModeStateChanged -= Transition;
            Stop();
        }
        private void Transition(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingPlayMode) Stop();
        }

        private void OnGUI()
        {
            EditorGUILayout.HelpBox("В режиме Play вернитесь в окно Game. Записываются только действия VhrInput по кадрам. " +
                "Текст, позиции касаний и сами клавиши не сохраняются. Повторите начальное состояние сцены перед воспроизведением.", MessageType.Info);
            EditorGUILayout.LabelField(_recording ? "Идёт запись" : _playing ? "Воспроизведение" : "Готово",
                _playing ? $"{_cursor} из {_length}" : $"{_length} кадров");
            using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying || _playing || _recording))
            {
                if (GUILayout.Button("Новая запись", GUILayout.Height(30)))
                {
                    _frames = new byte[MaxFrames];
                    _length = 0;
                    VhrInput.Enable();
                    VhrInput.Clear();
                    _recording = true;
                    VhrInput.Sampled += Record;
                }
                using (new EditorGUI.DisabledScope(_length == 0))
                {
                    if (GUILayout.Button("Повторить управление", GUILayout.Height(30)))
                    {
                        VhrInput.Enable();
                        VhrInput.Clear();
                        _cursor = 0;
                        _playing = true;
                        VhrInput.Playback = Next;
                    }
                    if (GUILayout.Button("Очистить запись")) { _length = 0; _frames = Array.Empty<byte>(); }
                }
            }
            using (new EditorGUI.DisabledScope(!_playing && !_recording))
                if (GUILayout.Button("Остановить", GUILayout.Height(30))) Stop();
        }

        private void Record(int bits)
        {
            if (_length < MaxFrames) _frames[_length++] = (byte)(bits & 255);
            if (_length == MaxFrames) Stop();
            if (_length % 15 == 0) Repaint();
        }

        private int Next()
        {
            if (_cursor >= _length) { Stop(); return 0; }
            if (_cursor % 15 == 0) Repaint();
            return _frames[_cursor++];
        }

        private void Stop()
        {
            if (_recording) VhrInput.Sampled -= Record;
            if (_playing && VhrInput.Playback == Next) VhrInput.Playback = null;
            _recording = _playing = false;
            Repaint();
        }
    }
}
