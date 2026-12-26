using UnityEngine;

namespace VhrGames.Sdk
{
    [DefaultExecutionOrder(-10000), AddComponentMenu("")]
    internal sealed class VhrPlayerControls : MonoBehaviour
    {
        private void Update() => VhrInput.Sample();
        private void OnApplicationFocus(bool focused) { if (!focused) VhrInput.Clear(); }
        private void OnApplicationPause(bool paused) { if (paused) VhrInput.Clear(); }
        private void OnDestroy() => VhrInput.Release(this);
    }
}
