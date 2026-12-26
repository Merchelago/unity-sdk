using UnityEngine;

namespace VhrGames.Sdk
{
    /// <summary>Установите на контейнер UI внутри полноэкранного Canvas. Фон оставьте на родительском Canvas.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(RectTransform))]
    public sealed class VhrSafeArea : MonoBehaviour
    {
        private RectTransform _rect;
        private Rect _original, _edges, _last;
        private Vector2Int _size;
        private ScreenOrientation _orientation;

        internal static Rect Normalized(Rect area, int width, int height)
        {
            if (width <= 0 || height <= 0 || area.width <= 0 || area.height <= 0)
                return new Rect(0, 0, 1, 1);
            return Rect.MinMaxRect(Mathf.Clamp01(area.xMin / width), Mathf.Clamp01(area.yMin / height),
                Mathf.Clamp01(area.xMax / width), Mathf.Clamp01(area.yMax / height));
        }

        private void OnEnable()
        {
            _rect = (RectTransform)transform;
            _original = new Rect(_rect.anchorMin, _rect.anchorMax - _rect.anchorMin);
            _edges = new Rect(_rect.offsetMin, _rect.offsetMax - _rect.offsetMin);
            _size = default;
            Update();
        }

        private void Update()
        {
            var size = new Vector2Int(Screen.width, Screen.height);
            var area = Screen.safeArea;
            if (size == _size && area == _last && _orientation == Screen.orientation) return;
            _last = area;
            _size = size;
            _orientation = Screen.orientation;
            var bounds = Normalized(area, size.x, size.y);
            _rect.anchorMin = bounds.min;
            _rect.anchorMax = bounds.max;
            _rect.offsetMin = _rect.offsetMax = Vector2.zero;
        }

        private void OnDisable()
        {
            if (!_rect) return;
            _rect.anchorMin = _original.min;
            _rect.anchorMax = _original.max;
            _rect.offsetMin = _edges.min;
            _rect.offsetMax = _edges.max;
        }
    }
}
