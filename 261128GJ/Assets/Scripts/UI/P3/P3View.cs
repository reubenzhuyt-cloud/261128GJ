using UnityEngine;
using UnityEngine.UI;
using ExpeditionAnew.Data;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// P3 设置页。纯展示：把传入的值写进控件与文案，不做任何持久化。
    ///
    /// 「清除存档」按钮位于场景，其 onClick 持久监听器直接指向
    /// <c>GameBootstrapper.CmdClearSave</c>（先确认再执行），本类只负责它的可用性外观，
    /// 不再注册 C# 订阅，也不广播任何点击事件。
    ///
    /// 音乐滑条与两个开关是 SettingRow 预制体实例内部的控件，连线和广播仍在本类完成，
    /// 因为预制体内的监听器无法指向场景对象。
    /// </summary>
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

        public event System.Action<float> MusicChanged;
        public event System.Action<bool> SoundEffectsChanged;
        public event System.Action<bool> VibrationChanged;

        /// <summary>
        /// 场景里的「清除存档」按钮。点击由 Bootstrap 的 <c>CmdClearSave</c> 持久监听，
        /// 本类只暴露引用供组合根接线（视图内不再订阅，避免双触发）。
        /// </summary>
        public Button ClearSaveButton => clearSaveButton;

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
        }

        /// <summary>
        /// 只连预制体实例内部的三件控件。清除存档按钮是场景对象，由场景持久监听器负责。
        /// 每个引用缺失都只告警一次，跳过该控件，绝不因此禁用整页或抛异常。
        /// </summary>
        private void Wire()
        {
            if (wired) return;
            wired = true;

            if (musicSlider) musicSlider.onValueChanged.AddListener(OnMusic);
            else WarnOnce(nameof(musicSlider));

            if (sfxToggle) sfxToggle.onValueChanged.AddListener(OnSfx);
            else WarnOnce(nameof(sfxToggle));

            if (vibrationToggle) vibrationToggle.onValueChanged.AddListener(OnVibration);
            else WarnOnce(nameof(vibrationToggle));

            if (!clearSaveButton) WarnOnce(nameof(clearSaveButton));
        }

        private readonly System.Collections.Generic.HashSet<string> warned = new();

        /// <summary>单个序列化引用缺失时的唯一告警，避免每帧刷屏。</summary>
        private void WarnOnce(string field)
        {
            if (!warned.Add(field)) return;
            GameLog.WarnAlways(LogCategory.UI, $"[P3View] 缺少序列化引用「{field}」，对应控件已跳过（其余功能正常）。");
        }

        private void OnMusic(float value) => MusicChanged?.Invoke(value);
        private void OnSfx(bool value) => SoundEffectsChanged?.Invoke(value);
        private void OnVibration(bool value) => VibrationChanged?.Invoke(value);

        /// <summary>清档按钮文案：与视觉稿一致，且不受可交互状态影响。</summary>
        private const string ClearSaveText = "清除存档";

        private void ApplyClearSaveState()
        {
            if (clearSaveButton) clearSaveButton.interactable = devBuild;

            // 按钮底是 SettingRow 预制体 ButtonRoot 的浅色 Image（#FFFDF8），只有深色文字才够对比。
            // 这里显式写颜色，避免标签被任何来源改成浅色后变成「白字白底」。
            var label = clearSaveLabel ? clearSaveLabel : null;
            if (label)
            {
                label.enabled = true;
                label.text = ClearSaveText;
                label.color = UiTheme.TextOnLight;
            }

            if (!clearSaveButton) return;
            var group = clearSaveButton.GetComponent<CanvasGroup>();
            if (!group) group = clearSaveButton.gameObject.AddComponent<CanvasGroup>();
            // 关键：不可用时必须放行射线，否则即使 Bootstrap 挂上了 onClick，按钮也收不到点击，
            // 表现为「所有按钮点了没反应」。禁用态靠 Button.interactable 的 ColorBlock 压暗底色，
            // 不再用 CanvasGroup.alpha 整颗压暗——0.45 会把深色文字洗成 ~#a0a0a0，对白底只剩 2.5:1。
            group.alpha = 1f;
            group.blocksRaycasts = devBuild;
            group.interactable = devBuild;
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
