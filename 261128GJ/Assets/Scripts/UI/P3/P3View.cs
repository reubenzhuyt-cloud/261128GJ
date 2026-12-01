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

        private void ApplyClearSaveState()
        {
            if (clearSaveButton) clearSaveButton.interactable = devBuild;
        }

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
            if (sfxToggle) sfxToggle.SetIsOnWithoutNotify(soundEffects);
            if (vibrationToggle) vibrationToggle.SetIsOnWithoutNotify(vibration);
            if (saveStatusText) saveStatusText.text = saveStatus ?? string.Empty;
            if (versionText) versionText.text = version ?? string.Empty;
            if (headerVersionText) headerVersionText.text = version ?? string.Empty;
            ApplyClearSaveState();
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
