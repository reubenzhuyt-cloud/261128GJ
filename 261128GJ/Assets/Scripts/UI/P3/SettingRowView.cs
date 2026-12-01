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
        // ON: 金色轨道 #a3833f + 近白滑块 #fffdf8，滑块靠右。
        // OFF: 灰色轨道 #bdb4a4 + 米色滑块 #efe7d6，滑块靠左。
        private static readonly Color TrackOn = new Color32(0xa3, 0x83, 0x3f, 0xff);
        private static readonly Color TrackOff = new Color32(0xbd, 0xb4, 0xa4, 0xff);
        private static readonly Color KnobOn = new Color32(0xff, 0xfd, 0xf8, 0xff);
        private static readonly Color KnobOff = new Color32(0xef, 0xe7, 0xd6, 0xff);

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
        [SerializeField] private SettingKind kind = SettingKind.Text;

        public event Action<float> SliderChanged;
        public event Action<bool> ToggleChanged;
        public event Action ButtonClicked;

        public SettingKind Kind => kind;

        private void Awake()
        {
            InferKindFromRoots();
            Wire();
            if (toggle) ApplySwitchVisual(toggle.isOn);
        }

        // 只读推断：kind 仍为默认 Text 且另有变体根处于激活态时，按其反推 kind。
        // 只用 activeSelf 读取预制体手工编排的显隐，绝不调用 SetActive 改动任何激活状态。
        private void InferKindFromRoots()
        {
            if (kind != SettingKind.Text) return;
            if (rangeRoot && rangeRoot.activeSelf) kind = SettingKind.Range;
            else if (switchRoot && switchRoot.activeSelf) kind = SettingKind.Switch;
            else if (buttonRoot && buttonRoot.activeSelf) kind = SettingKind.Button;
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

            // 轨道宽度可能在运行时变化（不同行宽 / 布局重排），每次都重新测量，
            // 不用任何硬编码像素值。
            var track = switchKnob && switchKnob.parent
                ? switchKnob.parent as RectTransform
                : switchTrack ? switchTrack.rectTransform : null;
            if (!switchKnob || !track) return;

            float trackExtent = track.rect.width;
            float knobExtent = switchKnob.rect.width;
            float travel = trackExtent - knobExtent;
            if (travel <= 0f || trackExtent <= 0f) return;

            // 锚点统一到左侧中点：位移只在 [0, travel] 之间移动，ON 贴右、OFF 贴左。
            switchKnob.anchorMin = new Vector2(0f, .5f);
            switchKnob.anchorMax = new Vector2(0f, .5f);
            switchKnob.pivot = new Vector2(0f, .5f);

            var pos = switchKnob.anchoredPosition;
            pos.x = on ? travel : 0f;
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
            // 禁用时用半透明压暗，而不是把标签藏起来——预览里曾出现「有色按钮但一个字的没有」。
            var group = button ? button.GetComponent<CanvasGroup>() : null;
            if (!group && interactable) return;
            if (!group && button) group = button.gameObject.AddComponent<CanvasGroup>();
            if (!group) return;
            group.alpha = interactable ? 1f : DisabledAlpha;
            // alpha 已负责视觉禁用，交互关闭交给 Button.interactable，两者不冲突。
            group.blocksRaycasts = false;
        }

        /// <summary>禁用态透明度，0.45 已足够看出「不可按」但仍能读清文字。</summary>
        private const float DisabledAlpha = .45f;

        public void SetButtonLabel(string value)
        {
            if (!button) return;
            var text = button.GetComponentInChildren<Text>(true);
            if (!text) return;
            // 无论按钮是否可交互，标签都必须可渲染且有字。
            text.enabled = true;
            text.text = value ?? string.Empty;
        }
    }
}
