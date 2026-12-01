using System;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    public enum SettingKind
    {
        Range,
        Switch,
        Text,
        Button
    }

    public sealed class SettingRowView : MonoBehaviour
    {
        private static readonly Color TrackOn = new(.64f, .51f, .25f, .55f);
        private static readonly Color TrackOff = new(.31f, .25f, .14f, .18f);
        private static readonly Color KnobOn = new(.48f, .37f, .14f, 1f);
        private static readonly Color KnobOff = new(1f, .99f, .97f, 1f);

        [SerializeField] private Text label;
        [SerializeField] private Text subLabel;
        [SerializeField] private GameObject rangeRoot;
        [SerializeField] private GameObject switchRoot;
        [SerializeField] private GameObject textRoot;
        [SerializeField] private GameObject buttonRoot;
        [SerializeField] private Image divider;
        [SerializeField] private Slider slider;
        [SerializeField] private Toggle toggle;
        [SerializeField] private Text valueText;
        [SerializeField] private Button button;
        [SerializeField] private Image switchTrack;
        [SerializeField] private RectTransform switchKnob;
        [SerializeField] private Image switchKnobImage;

        private bool wired;
        private SettingKind kind = SettingKind.Text;

        public event Action<float> SliderChanged;
        public event Action<bool> ToggleChanged;
        public event Action ButtonClicked;

        public SettingKind Kind => kind;

        private void Awake()
        {
            Wire();
            if (toggle) ApplySwitchVisual(toggle.isOn);
        }

        private void OnEnable() => Wire();

        private void OnDestroy()
        {
            if (slider) slider.onValueChanged.RemoveListener(OnSlider);
            if (toggle) toggle.onValueChanged.RemoveListener(OnToggle);
            if (button) button.onClick.RemoveListener(OnButton);
        }

        private void Wire()
        {
            if (wired) return;
            wired = true;
            if (slider) slider.onValueChanged.AddListener(OnSlider);
            if (toggle) toggle.onValueChanged.AddListener(OnToggle);
            if (button) button.onClick.AddListener(OnButton);
        }

        private void OnSlider(float value) => SliderChanged?.Invoke(value);

        private void OnToggle(bool value)
        {
            ApplySwitchVisual(value);
            ToggleChanged?.Invoke(value);
        }

        private void OnButton() => ButtonClicked?.Invoke();

        public void BindKind(SettingKind newKind, string labelText = null, string subText = null)
        {
            kind = newKind;
            if (label) label.text = labelText ?? label.text;
            if (subLabel) subLabel.text = subText ?? subLabel.text;
            if (rangeRoot) rangeRoot.SetActive(newKind == SettingKind.Range);
            if (switchRoot) switchRoot.SetActive(newKind == SettingKind.Switch);
            if (textRoot) textRoot.SetActive(newKind == SettingKind.Text);
            if (buttonRoot) buttonRoot.SetActive(newKind == SettingKind.Button);
        }

        public void SetDividerVisible(bool visible)
        {
            if (divider) divider.enabled = visible;
        }

        /// <summary>驱动 Slider.value，并补齐 fill/handle 的锚点与偏移，让填充真的随值变化。</summary>
        public void SetRange(float value, float min = 0f, float max = 1f)
        {
            if (!slider) return;
            slider.minValue = min;
            slider.maxValue = max;
            slider.SetValueWithoutNotify(Mathf.Clamp(value, min, max));
            RefreshSliderVisual();
        }

        private void RefreshSliderVisual()
        {
            if (!slider) return;
            float span = slider.maxValue - slider.minValue;
            float normalized = span > 0f ? Mathf.Clamp01((slider.value - slider.minValue) / span) : 0f;
            bool horizontal = slider.direction == Slider.Direction.LeftToRight
                || slider.direction == Slider.Direction.RightToLeft;
            bool reverse = slider.direction == Slider.Direction.RightToLeft
                || slider.direction == Slider.Direction.TopToBottom;

            var fill = slider.fillRect;
            if (fill)
            {
                var min2 = Vector2.zero;
                var max2 = Vector2.one;
                int axis = horizontal ? 0 : 1;
                if (reverse) min2[axis] = 1f - normalized;
                else max2[axis] = normalized;
                fill.anchorMin = min2;
                fill.anchorMax = max2;
                fill.offsetMin = Vector2.zero;
                fill.offsetMax = Vector2.zero;
            }

            var handle = slider.handleRect;
            if (handle)
            {
                var min2 = new Vector2(normalized, 0f);
                var max2 = new Vector2(normalized, 1f);
                if (!horizontal)
                {
                    min2 = new Vector2(0f, normalized);
                    max2 = new Vector2(1f, normalized);
                }
                if (reverse) { min2 = Vector2.one - min2; max2 = Vector2.one - max2; }
                handle.anchorMin = min2;
                handle.anchorMax = max2;
                handle.offsetMin = Vector2.zero;
                handle.offsetMax = Vector2.zero;
            }
        }

        /// <summary>开关必须视觉可分辨：轨道换色 + 滑块位移 + 滑块换色。</summary>
        public void SetSwitch(bool value)
        {
            if (toggle) toggle.SetIsOnWithoutNotify(value);
            ApplySwitchVisual(value);
        }

        private void ApplySwitchVisual(bool on)
        {
            if (switchTrack) switchTrack.color = on ? TrackOn : TrackOff;
            if (switchKnobImage) switchKnobImage.color = on ? KnobOn : KnobOff;
            if (!switchKnob) return;

            var parent = switchKnob.parent as RectTransform;
            if (!parent) return;

            float knobSize = switchKnob.rect.width;
            bool horizontal = parent.rect.width >= parent.rect.height;
            float travel = horizontal ? parent.rect.width - knobSize : parent.rect.height - knobSize;
            if (travel <= 0f) return;

            var pos = switchKnob.anchoredPosition;
            if (horizontal) pos.x = on ? travel : 0f;
            else pos.y = on ? -travel : 0f;
            switchKnob.anchoredPosition = pos;
        }

        public void SetText(string value)
        {
            if (valueText) valueText.text = value ?? string.Empty;
            else if (label) label.text = value ?? string.Empty;
        }

        public void SetButtonInteractable(bool interactable)
        {
            if (button) button.interactable = interactable;
        }

        public void SetButtonLabel(string value)
        {
            if (!button) return;
            var text = button.GetComponentInChildren<Text>(true);
            if (text) text.text = value ?? string.Empty;
        }
    }
}
