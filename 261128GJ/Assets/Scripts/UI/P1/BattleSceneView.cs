using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// P1 的战斗场景：固定的侧视背景（天空 / 废楼 / 山脊 / 山脚雾 / 地面 / 两层飘雾）、
    /// 英雄与敌群、房间条、玩家 HUD 与暗角。背景层尺寸一律由预制体决定，代码只做切换与动画。
    /// </summary>
    public sealed class BattleSceneView : MonoBehaviour
    {
        [SerializeField] private RectTransform root;
        [SerializeField] private Image sky;
        [SerializeField] private Image ruins;
        [SerializeField] private Image ridge;
        [SerializeField] private Image foothill;
        [SerializeField] private Image ground;
        [SerializeField] private Image fogFront;
        [SerializeField] private Image fogBack;
        [SerializeField] private HeroUnitView hero;
        [SerializeField] private MobGroupView mobs;
        [SerializeField] private RoomChipBar rooms;
        [SerializeField] private PlayerHudView playerHud;
        [SerializeField] private CanvasGroup vignette;

        [SerializeField] private FloatingTextView damagePrefab;
        [SerializeField] private RectTransform heroFloatAnchor;
        [SerializeField] private RectTransform mobFloatAnchor;
        [SerializeField] private MonoBehaviour tweenProvider;

        private IUiTween tween;
        private bool tweenResolved;

        private static readonly Color[] SkyTheme =
        {
            new(.17f, .20f, .25f), new(.21f, .18f, .17f), new(.18f, .20f, .24f)
        };
        private static readonly Color DamageColor = new(1f, .96f, .84f);
        private static readonly Color CritColor = new(1f, .82f, .34f);
        private static readonly Color DropColor = new(.91f, .85f, .66f);

        private IUiTween Tween =>
            P1Tween.Resolve(tweenProvider, this, nameof(BattleSceneView), ref tween, ref tweenResolved);

        private void Awake()
        {
            if (!root) root = transform as RectTransform;
        }

        public void Show(bool visible)
        {
            if (root) root.gameObject.SetActive(visible);
            else gameObject.SetActive(visible);
            if (!visible) return;

            if (vignette)
            {
                vignette.alpha = 1f;
                vignette.blocksRaycasts = false;
                vignette.interactable = false;
            }
        }

        public void PlaySwing()
        {
            if (hero) hero.PlaySwing();
            if (mobs) mobs.PlayAttack();
        }

        public void PlayLunge()
        {
            if (hero && hero.transform is RectTransform heroRect)
                Tween?.PunchScale(heroRect, .07f, .36f);
        }

        public void SetFloorTheme(int chapter, int floor)
        {
            int theme = Mathf.Abs(chapter + floor - 1) % SkyTheme.Length;
            if (sky) sky.color = SkyTheme[theme];
            if (hero) hero.SetTheme(chapter);
            if (ridge) ridge.color = Color.Lerp(SkyTheme[theme], Color.black, .35f);
            if (ground) ground.color = Color.Lerp(SkyTheme[theme], Color.black, .55f);
        }

        public void SpawnFloatingDamage(int amount, bool crit)
        {
            if (!damagePrefab) return;
            var anchor = mobFloatAnchor ? mobFloatAnchor : root;
            if (!anchor) return;
            string content = (crit ? "暴击 " : "") + Mathf.Abs(amount).ToString();
            FloatingTextView.Spawn(anchor, damagePrefab, content, crit ? CritColor : DamageColor,
                Vector2.zero, -36f, .72f);
        }

        public void SpawnFloatingDrop(string label)
        {
            if (!damagePrefab || string.IsNullOrEmpty(label)) return;
            var anchor = mobFloatAnchor ? mobFloatAnchor : root;
            if (!anchor) return;
            FloatingTextView.Spawn(anchor, damagePrefab, label, DropColor, new Vector2(0f, -66f), -30f, 1.25f);
        }

        public void ShowMobs(System.Collections.Generic.IReadOnlyList<MobSpec> mobSpecs, int current)
        {
            if (!mobs) return;
            if (mobSpecs == null || mobSpecs.Count == 0)
            {
                mobs.Clear();
                return;
            }
            mobs.Spawn(mobSpecs, current);
            mobs.SetCurrent(current);
        }

        public void SetHeroHp(int cur, int max)
        {
            if (hero) hero.SetHp(cur, max);
        }

        public void ShowPlayerHud(bool visible, int cur, int max)
        {
            if (!playerHud) return;
            playerHud.Show(visible);
            if (visible) playerHud.SetHp(cur, max);
        }

        public void BuildRooms(int roomCount, int current, int clearedThrough)
        {
            if (rooms) rooms.Build(roomCount, current, clearedThrough);
        }
    }
}
