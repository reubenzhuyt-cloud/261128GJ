using System;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    public sealed class P3View : MonoBehaviour
    {
        [SerializeField] private Slider musicSlider;
        [SerializeField] private Toggle sfxToggle;
        [SerializeField] private Toggle vibrationToggle;
        [SerializeField] private Text saveStatusText;
        [SerializeField] private Button clearSaveButton;
        [SerializeField] private Text clearSaveLabel;
        [SerializeField] private Text versionText;
        [SerializeField] private Text headerVersionText;
        [SerializeField] private CanvasGroup pageGroup;
        [SerializeField] private MonoBehaviour tweenProvider;

        private bool wired;
        private bool devBuild;
        private IUiTween tween;
        private bool tweenResolved;

        public event Action<float> MusicChanged;
        public event Action<bool> SoundEffectsChanged;
        public event Action<bool> VibrationChanged;
        public event Action ClearSaveClicked;

        private IUiTween Tween =>
            UiTweenAccess.Resolve(tweenProvider, this, ref tween, ref tweenResolved);

        private void Awake()
        {
            Wire();
            ApplyClearSaveState();
        }

        private void OnEnable()
        {
            tweenResolved = false;
            tween = null;
            Wire();
            ApplyClearSaveState();
        }

        private void OnDestroy()
        {
            if (musicSlider) musicSlider.onValueChanged.RemoveListener(OnMusic);
            if (sfxToggle) sfxToggle.onValueChanged.RemoveListener(OnSfx);
            if (vibrationToggle) vibrationToggle.onValueChanged.RemoveListener(OnVibration);
            if (clearSaveButton) clearSaveButton.onClick.RemoveListener(OnClearSave);
        }

        private void Wire()
        {
            if (wired) return;
            wired = true;
            if (musicSlider) musicSlider.onValueChanged.AddListener(OnMusic);
            if (sfxToggle) sfxToggle.onValueChanged.AddListener(OnSfx);
            if (vibrationToggle) vibrationToggle.onValueChanged.AddListener(OnVibration);
            if (clearSaveButton) clearSaveButton.onClick.AddListener(OnClearSave);
        }

        private void OnMusic(float value) => MusicChanged?.Invoke(value);
        private void OnSfx(bool value) => SoundEffectsChanged?.Invoke(value);
        private void OnVibration(bool value) => VibrationChanged?.Invoke(value);
        private void OnClearSave() => ClearSaveClicked?.Invoke();

        /// <summary>清档按钮文案：与视觉稿一致，且不受可交互状态影响。</summary>
        private const string ClearSaveText = "清除存档";

        private void ApplyClearSaveState()
        {
            if (clearSaveButton) clearSaveButton.interactable = devBuild;

            // 文案与可交互状态解耦：按钮不可用时靠 CanvasGroup 压暗，文字照常显示。
            var label = clearSaveLabel
                ? clearSaveLabel
                : clearSaveButton ? clearSaveButton.GetComponentInChildren<Text>(true) : null;
            if (label)
            {
                label.enabled = true;
                label.text = ClearSaveText;
            }

            if (!clearSaveButton) return;
            var group = clearSaveButton.GetComponent<CanvasGroup>();
            if (!group) group = clearSaveButton.gameObject.AddComponent<CanvasGroup>();
            group.alpha = devBuild ? 1f : DisabledAlpha;
            group.blocksRaycasts = false;
        }

        /// <summary>禁用态透明度：0.45 仍能读清「清除存档」四个字。</summary>
        private const float DisabledAlpha = .45f;

        public void SetVisible(bool visible)
        {
            if (pageGroup)
            {
                pageGroup.alpha = visible ? 1f : 0f;
                pageGroup.interactable = visible;
                pageGroup.blocksRaycasts = visible;
            }
            var active = Tween;
            if (active == null || !pageGroup) return;
            if (visible) active.FadeIn(pageGroup);
            else active.FadeOut(pageGroup);
        }

        public void Bind(bool dev, float musicVolume, bool soundEffects, bool vibration,
            string saveStatus, string version)
        {
            devBuild = dev;
            if (musicSlider) musicSlider.SetValueWithoutNotify(Mathf.Clamp01(musicVolume));
            // SetIsOnWithoutNotify 不会触发 onValueChanged，开关的轨道/滑块必须显式刷新一次，
            // 否则首次绑定会沿用预制体默认外观（两个开关都显示「开」）。
            if (sfxToggle) sfxToggle.SetIsOnWithoutNotify(soundEffects);
            if (vibrationToggle) vibrationToggle.SetIsOnWithoutNotify(vibration);
            ApplySwitchVisuals(soundEffects, vibration);
            if (saveStatusText) saveStatusText.text = saveStatus ?? string.Empty;
            if (versionText) versionText.text = version ?? string.Empty;
            if (headerVersionText) headerVersionText.text = version ?? string.Empty;
            ApplyClearSaveState();
        }

        /// <summary>把存档里的开关值同步到两行的外观（轨道色 + 滑块位移）。</summary>
        private void ApplySwitchVisuals(bool soundEffects, bool vibration)
        {
            if (sfxToggle && sfxToggle.transform is RectTransform sfxRect)
            {
                var row = sfxRect.GetComponentInParent<SettingRowView>(true);
                if (row) row.SetSwitch(soundEffects);
            }
            if (vibrationToggle && vibrationToggle.transform is RectTransform vibRect)
            {
                var row = vibRect.GetComponentInParent<SettingRowView>(true);
                if (row) row.SetSwitch(vibration);
            }
        }

        public void SetSaveStatus(string status)
        {
            if (saveStatusText) saveStatusText.text = status ?? string.Empty;
        }

        public void SetDevBuild(bool dev)
        {
            devBuild = dev;
            ApplyClearSaveState();
        }
    }
}
