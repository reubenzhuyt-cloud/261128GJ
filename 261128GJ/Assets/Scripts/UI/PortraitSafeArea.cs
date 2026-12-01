using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    [RequireComponent(typeof(RectTransform))]
    public sealed class PortraitSafeArea : MonoBehaviour
    {
        private RectTransform panel;
        private Rect lastSafeArea;
        private Vector2 lastScreenSize;
        private Font displayFont;

        private void Awake()
        {
            panel = (RectTransform)transform;
            displayFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "Noto Sans SC", "Arial" }, 28);
            if (displayFont)
            {
                foreach (var label in GetComponentsInChildren<Text>(true))
                    label.font = displayFont;
            }
            UpdateAnchors();
        }

        private void LateUpdate() => UpdateAnchors();

        private void OnDestroy()
        {
            if (displayFont)
                Destroy(displayFont);
        }

        public static Rect CalculateAnchors(Rect safeArea, Vector2 screenSize)
        {
            float width = Mathf.Min(safeArea.width, safeArea.height * 0.70f);
            return new Rect(
                (safeArea.center.x - width * 0.5f) / screenSize.x,
                safeArea.yMin / screenSize.y,
                width / screenSize.x,
                safeArea.height / screenSize.y);
        }

        private void UpdateAnchors()
        {
            var size = new Vector2(Screen.width, Screen.height);
            Rect safe = Screen.safeArea;
            if (size.x <= 0 || size.y <= 0 || safe.width <= 0 || safe.height <= 0 ||
                (lastSafeArea == safe && lastScreenSize == size))
                return;

            lastSafeArea = safe;
            lastScreenSize = size;
            Rect anchors = CalculateAnchors(safe, size);
            panel.anchorMin = anchors.min;
            panel.anchorMax = anchors.max;
            panel.offsetMin = panel.offsetMax = Vector2.zero;
        }
    }
}
