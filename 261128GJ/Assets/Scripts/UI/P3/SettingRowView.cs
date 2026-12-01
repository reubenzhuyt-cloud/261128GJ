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

        private bool wired;
        private SettingKind kind = SettingKind.Text;

        public event Action<float> SliderChanged;
        public event Action<bool> ToggleChanged;
        public event Action ButtonClicked;

        public SettingKind Kind => kind;

        private void Awake() => Wire();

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
        private void OnToggle(bool value) => ToggleChanged?.Invoke(value);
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

        public void SetRange(float value, float min = 0f, float max = 1f)
        {
            if (!slider) return;
            slider.minValue = min;
            slider.maxValue = max;
            slider.SetValueWithoutNotify(Mathf.Clamp(value, min, max));
        }

        public void SetSwitch(bool value)
        {
            if (toggle) toggle.SetIsOnWithoutNotify(value);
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
