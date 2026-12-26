using UnityEngine;

namespace VhrGames.Sdk
{
    /// <summary>Подключите Press и Release к Pointer Down и Pointer Up компонента Event Trigger.</summary>
    [DisallowMultipleComponent]
    public sealed class VhrTouchButton : MonoBehaviour
    {
        public VhrAction Action = VhrAction.Jump;
        private bool _pressed;
        public void Press() { if (isActiveAndEnabled) { _pressed = true; VhrInput.SetTouch(Action, true); } }
        public void Release() { if (_pressed) { _pressed = false; VhrInput.SetTouch(Action, false); } }
        private void OnDisable() => Release();
    }
}
