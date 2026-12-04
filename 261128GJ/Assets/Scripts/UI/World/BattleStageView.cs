using System;
using System.Collections.Generic;
using ExpeditionAnew.Data;
using ExpeditionAnew.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// P1 战斗表现，参照《歧路旅人》的做法：
    /// <list type="bullet">
    /// <item>敌方每个敌人**脚下一条独立短血条**（不显示长数字），只用于「一眼看出还剩多少」。</item>
    /// <item>我方 HP 集中在**固定 HUD 面板**，不跟随角色、不随相机透视。</item>
    /// <item>**单目标攻击**：一次行动只打 <c>EnemyIndex</c> 这一只，其余敌人保持常态。</item>
    /// <item>受击反馈只靠**血条瞬降 + 短暂延迟残影**，不靠闪白/抖动/受击动画。</item>
    /// </list>
    ///
    /// 本类只驱动**场景里预先摆好的**节点，不新建任何 GameObject / Mesh / UI 节点（AGENTS.md §9）；
    /// 引用缺失时报 LogError 并跳过对应表现，绝不兜底补建。
    ///
    /// 输入有两条通道，互不混用：
    /// <list type="bullet">
    /// <item><see cref="Consume"/>：一次性战斗事件流（<see cref="CombatEvent"/>），驱动攻击动画、
    ///   血条变化与死亡移除。序号单调递增。</item>
    /// <item><see cref="Apply"/>：快照，只做对齐（显示几只、血条比例、HUD 可见性），
    ///   不驱动一次性动画，且必须幂等。</item>
    /// </list>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BattleStageView : MonoBehaviour
    {
        /// <summary>最多同时显示的怪物槽位数，与规则里每房最多怪物数一致。</summary>
        public const int MaxSlots = 3;

        /// <summary>低于这个缺口（1%）就视为满血，隐藏延迟条避免与填充重合出现杂边。</summary>
        private const float TrailFullEpsilon = 0.01f;

        /// <summary>
        /// 一条血条的可视层。全部由场景提供；缺哪层就跳过哪层表现，绝不补建。
        /// 宽度只由 <see cref="fillRect"/> / <see cref="trailRect"/> 的 <c>anchorMax.x</c> 驱动，
        /// 因此不依赖任何绝对坐标，也不区分它是世界 Canvas 还是 UI Canvas。
        /// </summary>
        [Serializable]
        public sealed class BarView
        {
            [Tooltip("整条血条的根节点；隐藏整条时用它。")]
            public GameObject root;

            [Tooltip("暗底。缺失时只跳过底色。")]
            public Image background;

            [Tooltip("延迟残影（受击后短暂停留的浅色段）。可空。")]
            public Image trail;

            [Tooltip("当前血量填充。必填。")]
            public Image fill;

            [Tooltip("可选：数值文本。怪物条按《歧路旅人》设计**不接**它，留空即可。")]
            public Text label;

            [Tooltip("fill 的 RectTransform；宽度由 anchorMax.x 驱动。")]
            public RectTransform fillRect;

            [Tooltip("trail 的 RectTransform；同上。")]
            public RectTransform trailRect;

            [Tooltip("可选：文本 RectTransform。文本为空时忽略。")]
            public RectTransform labelRect;
        }

        /// <summary>一个怪物槽位：场景里的占位 plane + 可选帧动画机 + 脚下血条。</summary>
        [Serializable]
        public sealed class MonsterSlot
        {
            [Tooltip("槽位根节点（/Game/P1/Enemy1、Enemy1 (1)、Enemy1 (2)）。显示与否靠 SetActive。")]
            public GameObject root;

            [Tooltip("怪物本体渲染器。代码**不会**改它的颜色，只做显示/隐藏。")]
            public Renderer body;

            [Tooltip("可选：本体上的帧动画机。本类只换库 + 播 idle/attack/hit，不建对象。")]
            public SpriteFrameAnimator animator;

            [Tooltip("可选：该槽位脚下血条（Background + Fill + Trail）。")]
            public BarView bar;
        }        [Header("场景槽位（禁止运行时创建）")]
        [Tooltip("下标即房间内怪物下标。必须按顺序引用 /Game/P1/Enemy1、Enemy1 (1)、Enemy1 (2)。")]
        [SerializeField] private MonsterSlot[] slots = Array.Empty<MonsterSlot>();

        [Tooltip("可选自动排布：仅当为 true 时才按下面的数值写 Transform。场景摆放优先，默认关闭。")]
        [SerializeField] private bool autoLayout;

        [Header("自动排布兜底（autoLayout = true 才生效）")]
        [SerializeField] private float firstSlotX = 0.35f;
        [SerializeField] private float slotSpacingX = 0.45f;
        [SerializeField] private float slotY = 0.38f;
        [SerializeField] private float slotZ = 1.92f;

        [Tooltip("怪物血条相对本体中心的 Y 偏移（负值 = 在脚下，Octopath 式）。仅 autoLayout=true 时生效。")]
        [SerializeField] private float barBelowBody = -0.28f;

        [Header("主角血条（固定 HUD 面板，不跟随角色）")]
        [Tooltip("主角血条：Background + Fill + Trail (+ 可选 Text)。引用 UI Canvas 上的节点。")]
        [SerializeField] private BarView heroBar;

        [Header("主角血条外观")]
        [Tooltip(">50% 的填充色（绿）。")]
        [SerializeField] private Color healthyColor = new Color(0.435f, 0.604f, 0.357f, 1f);
        [Tooltip("25%–50% 的填充色（黄）。")]
        [SerializeField] private Color cautionColor = new Color(0.85f, 0.71f, 0.33f, 1f);
        [Tooltip("<=25% 的填充色（红）。")]
        [SerializeField] private Color criticalColor = new Color(0.69f, 0.29f, 0.25f, 1f);
        [Tooltip("延迟残影颜色。只覆盖缺口区，因此与填充不冲突。")]
        [SerializeField] private Color trailColor = new Color(1f, 0.93f, 0.85f, 0.75f);
        [Tooltip("低血脉动间隔（秒）。")]
        [SerializeField] private float pulseInterval = 1f;
        [Tooltip("低血脉动幅度。")]
        [SerializeField] private float pulseAmount = 0.06f;
        [Tooltip("血量满时隐藏延迟残影（避免与填充重合出现杂边）。")]
        [SerializeField] private bool hideTrailWhenFull = true;

        [Header("怪物血条外观")]
        [Tooltip("非当前目标血条的淡化倍率。")]
        [SerializeField] private float inactiveBarAlpha = 0.6f;
        [Tooltip("死亡后延迟隐藏槽位的秒数（先让残影停一下，再 SetActive(false)）。")]
        [SerializeField] private float deathHoldSeconds = 0.5f;

        [Header("怪物外观池")]
        [Tooltip("怪物外观池（5 种怪物各一套 clip）。为空时槽位不播帧动画，只做显隐与血条。")]
        [SerializeField] private MonsterAppearanceList monsterAppearances;

        [Tooltip("怪物外观抽签种子。0 表示按本局远征 id 派生；测试可注入固定值以复现。")]
        [SerializeField] private int monsterSeed;

        [Tooltip("怪物动画 clip id：站立（循环）。")]
        [SerializeField] private string monsterIdleClip = "idle";

        [Tooltip("怪物动画 clip id：攻击（单次，播完回站立）。")]
        [SerializeField] private string monsterAttackClip = "attack";

        [Tooltip("怪物动画 clip id：受击（单次，播完回站立）。")]
        [SerializeField] private string monsterHitClip = "hit";

        [Tooltip("怪物朝左。true 时统一写 _FlipU=1（水平镜像），不改材质资产。")]
        [SerializeField] private bool monsterFaceLeft = true;

        [Header("主角动画")]
        [Tooltip("玩家根节点上的状态机（Bootstrap 注入或场景引用）。只驱动 Attack。")]
        [SerializeField] private PlayerAnimationStateMachine playerMachine;

        [Header("跳字（伤害/掉落）")]
        [Tooltip("跳字池。为空时跳过所有跳字表现（只打一条告警），战斗逻辑不受影响。")]
        [SerializeField] private FloatingTextSpawner floatingText;

        private readonly float[] slotHideAt = new float[MaxSlots];
        private readonly bool[] slotVisible = new bool[MaxSlots];

        private float heroTrail = 1f;
        private float heroTrailHold;
        private float nextPulseAt;
        private int heroShownHp;
        private int heroMax;
        private bool heroHasHp;

        private int targetIndex;
        private int aliveCount;

        /// <summary>本局 3 个槽位各自的外观下标（由 <see cref="MonsterPoolMath"/> 抽取）。</summary>
        private int[] slotAppearance = Array.Empty<int>();

        /// <summary>已经在槽位上生效的外观下标；-1 表示还没绑过。</summary>
        private int[] slotBoundAppearance = Array.Empty<int>();

        /// <summary>本局第几趟（RunStarted 计一次），参与抽签种子，避免每趟都是同一组怪。</summary>
        private int runSerial;

        private bool warnedMissingSlots;
        private bool warnedMissingHeroBar;
        private bool warnedMissingMachine;
        private bool warnedHiddenHeroBar;
        private bool warnedHeroFillMismatch;
        private readonly HashSet<int> warnedSlotIndexes = new();
        private readonly HashSet<int> warnedSlotAnimators = new();

        private IUiTween tween;
        private bool tweenResolved;

        private void Update()
        {
            float now = Time.unscaledTime;
            ExpireKilledSlots(now);
            AdvanceHeroTrail();
            PulseIfCritical(now);
        }

        // ------------------------------------------------------------------ 公开 API

        /// <summary>注入玩家状态机（Bootstrap 从 P1/Player 解析后传入）。</summary>
        public void BindPlayer(Transform player)
        {
            playerMachine = player ? player.GetComponent<PlayerAnimationStateMachine>() : null;
            if (!playerMachine) WarnMissingMachine();
        }

        /// <summary>
        /// 注入怪物外观池与抽签种子。种子固定时同一局抽到的三种怪可复现；
        /// 传 0 表示由 <see cref="BattleStageView"/> 按趟次派生（每趟不同、单局内稳定）。
        /// </summary>
        public void BindMonsterPool(MonsterAppearanceList pool, int seed = 0)
        {
            monsterAppearances = pool;
            monsterSeed = seed;
            slotBoundAppearance = Array.Empty<int>();

            if (pool == null)
                GameLog.WarnAlways(LogCategory.Animation,
                    "[BattleStageView] 没有 MonsterAppearanceList，怪物帧动画已跳过（只保留显隐与血条）。");
        }

        /// <summary>本局抽签结果（下标数组，长度 = 可见槽位数）。未开局时为空。</summary>
        public int[] SlotAppearances => slotAppearance ?? Array.Empty<int>();

        /// <summary>注入 tween 门面（Bootstrap 从 P1 页的 <c>IUiTween</c> 提供者传入）。</summary>
        public void BindTween(IUiTween provider)
        {
            tween = provider;
            tweenResolved = true;
        }

        /// <summary>
        /// 注入跳字池与掉落 id→名字解析器。Bootstrap 在装配时调用，
        /// 让 UI 层不必持有规则目录（层级约束：UI 可引用 Data，但不该自己构造规则）。
        /// </summary>
        public void BindFloatingText(FloatingTextSpawner spawner,
            System.Func<string, string> resolveName = null,
            System.Func<string, int> resolveRarity = null)
        {
            floatingText = spawner;
            dropNameResolver = resolveName;
            dropRarityResolver = resolveRarity;

            if (!floatingText)
                GameLog.WarnAlways(LogCategory.Combat,
                    "[BattleStageView] 没有 FloatingTextSpawner，伤害/掉落跳字已跳过。");
        }

        private System.Func<string, string> dropNameResolver;
        private System.Func<string, int> dropRarityResolver;

        /// <summary>
        /// 消费一段战斗事件。按发生顺序逐条处理。
        /// **单目标**：一次 <see cref="CombatEventType.HeroAttacked"/> 只改它 <c>TargetIndex</c> 那只的条。
        /// </summary>
        public void Consume(IReadOnlyList<CombatEvent> events)
        {
            if (events == null || events.Count == 0) return;

            for (int i = 0; i < events.Count; i++) ConsumeOne(events[i]);
        }

        private void ConsumeOne(in CombatEvent evt)
        {
            switch (evt.Type)
            {
                case CombatEventType.RunStarted:
                case CombatEventType.Descended:
                case CombatEventType.EncounterStarted:
                case CombatEventType.RoomCleared:
                    targetIndex = 0;
                    aliveCount = evt.EnemyCount;
                    Array.Clear(slotHideAt, 0, slotHideAt.Length);
                    if (evt.Type == CombatEventType.RunStarted)
                    {
                        runSerial++;
                        RollAppearances(log: true);
                    }
                    break;

                case CombatEventType.HeroAttacked:
                    PlayAttack();
                    targetIndex = evt.TargetIndex;
                    ApplyEnemyHp(evt.TargetIndex, evt.EnemyHp, evt.EnemyMaxHp);
                    PlaySlotAnimation(evt.TargetIndex, monsterHitClip);
                    ShowDamageFloat(evt);
                    break;

                case CombatEventType.EnemyKilled:
                    targetIndex = evt.EnemyIndex;
                    aliveCount = evt.AliveCount;
                    ShowDropFloat(evt);
                    KillSlot(evt.TargetIndex);
                    break;

                case CombatEventType.EnemyAttacked:
                    // 受击反馈只靠血条；不播主角受击动画。
                    PlayLiveSlotsAttack(evt.AliveCount);
                    ApplyHeroHp(evt.HeroHp, evt.HeroMaxHp, evt.Damage);
                    break;

                case CombatEventType.PotionUsed:
                    PlayDrink();
                    ApplyHeroHp(evt.HeroHp, evt.HeroMaxHp, 0);
                    break;

                case CombatEventType.AtGate:
                case CombatEventType.Settled:
                    HideAllSlots();
                    aliveCount = 0;
                    break;
            }
        }

        /// <summary>
        /// 快照对齐。设显示数量与血条比例，不播一次性动画，且**幂等**（连续调用不产生副作用）。
        /// </summary>
        public void Apply(in P1View.P1Snapshot snapshot)
        {
            bool slotsOk = ValidateSlots();

            int count = Mathf.Clamp(snapshot.EnemyCount, 0, MaxSlots);
            bool running = snapshot.Running && !snapshot.AtGate;
            if (!running) count = 0;

            targetIndex = Mathf.Clamp(snapshot.EnemyIndex, 0, Mathf.Max(0, count));
            aliveCount = count;

            // P0 诊断：Slots 为什么会空？把判定输入原样打出来，不靠截图猜。
            GameLog.Combat(
                "APPLY atGate=" + snapshot.AtGate +
                " running=" + snapshot.Running +
                " enemyCount=" + snapshot.EnemyCount +
                " enemyIndex=" + snapshot.EnemyIndex +
                " heroHp=" + snapshot.HeroHp + "/" + snapshot.HeroMaxHp +
                " room=" + snapshot.Room + "/" + snapshot.Rooms +
                " → visibleCount=" + count +
                " (" + ApplyReason(snapshot.Running, snapshot.AtGate, count) + ")");

            if (slotsOk)
            {
                float targetRatio = HpBarMath.Ratio(snapshot.EnemyHp, snapshot.EnemyMaxHp);
                for (int i = 0; i < SlotCount && i < MaxSlots; i++)
                {
                    bool show = i >= targetIndex && i < count && slotHideAt[i] <= 0f;
                    if (!show)
                        GameLog.Combat(
                            $"APPLY hide slot={i} reason={HideReason(i, targetIndex, count, slotHideAt[i])}");

                    // 单目标：快照里只有「当前目标」的 HP。其余存活怪必须按**满血**显示，
                    // 绝不能把目标的 ratio 摊给它们（那会让三只怪一起掉血，看起来像多目标）。
                    float ratio = i == targetIndex ? targetRatio : 1f;
                    ApplySlot(slots[i], i, show, i == targetIndex, ratio);
                }
            }

            ApplyHeroBar(snapshot.Running, snapshot.HeroHp, snapshot.HeroMaxHp);
        }

        /// <summary>把「为什么隐藏这个槽位」写成一句话，便于从日志直接定位。</summary>
        private static string HideReason(int slot, int target, int count, float hideAt)
        {
            if (hideAt > 0f) return "dying(残影未结束)";
            if (count == 0) return "noEnemies(不战斗或门后)";
            if (slot < target) return "belowTarget(已清)";
            return "beyondAlive(超出存活数)";
        }

        /// <summary>整条 Apply 的可见性结论：为什么是 0 只或 N 只。</summary>
        private static string ApplyReason(bool running, bool atGate, int count)
        {
            if (!running) return "未开趟";
            if (atGate) return "在首领门后，本层怪物已清空";
            if (count == 0) return "房间内没有存活敌人";
            return "战斗中";
        }

        // ------------------------------------------------------------------ 引用校验

        /// <summary>槽位不足或关键层缺失时打 LogError 并返回 false。每个缺口只报一次。</summary>
        public bool ValidateSlots()
        {
            bool ok = true;
            int count = SlotCount;

            if (count < MaxSlots && !warnedMissingSlots)
            {
                warnedMissingSlots = true;
                GameLog.Error(LogCategory.Combat,
                    $"BattleStageView.slots 只有 {count} 个，需要 {MaxSlots} 个场景槽位" +
                    "（/Game/P1/Enemy1、Enemy1 (1)、Enemy1 (2)）。战斗表现已跳过，请补齐场景引用。");
                ok = false;
            }

            for (int i = 0; i < count && i < MaxSlots; i++)
            {
                var slot = slots[i];
                if (slot != null && slot.root) continue;

                ok = false;
                if (warnedSlotIndexes.Add(i))
                    GameLog.Error(LogCategory.Combat,
                        $"BattleStageView.slots[{i}] 缺少 root 引用，该槽位不参与表现。");
            }

            if (heroBar == null || !heroBar.fill || !heroBar.fillRect)
            {
                if (!warnedMissingHeroBar)
                {
                    warnedMissingHeroBar = true;
                    GameLog.Error(LogCategory.Combat,
                        "BattleStageView.heroBar 缺少 fill/fillRect 引用，主角血条已跳过。请在 UI Canvas 上接上 HeroBar 面板。");
                }
                ok = false;
            }

            return ok;
        }

        private int SlotCount => slots?.Length ?? 0;

        // ------------------------------------------------------------------ 怪物槽位

        private void ApplySlot(MonsterSlot slot, int index, bool show, bool target, float ratio)
        {
            if (slot == null || !slot.root) return;

            if (slot.root.activeSelf != show) slot.root.SetActive(show);
            slotVisible[index] = show;
            if (!show) return;

            BindSlotAppearance(index);

            // 默认不写任何 Transform（场景摆放优先），也不改写颜色/旋转/缩放。
            // 仅当显式打开 autoLayout 时才按数值排布槽位与脚下血条。
            if (autoLayout) LayoutSlot(index, slot);

            ApplySlotBar(index, slot, ratio, target);
        }

        /// <summary>
        /// 可选的自动排布兜底（<c>autoLayout == true</c> 才生效，默认关闭）：
        /// 槽位横排，血条挂在 body 正下方 <see cref="barBelowBody"/> 处。
        /// </summary>
        private void LayoutSlot(int index, MonsterSlot slot)
        {
            slot.root.transform.localPosition = new Vector3(firstSlotX + slotSpacingX * index, slotY, slotZ);

            var barRoot = slot.bar?.root;
            if (barRoot)
                barRoot.transform.localPosition = new Vector3(0f, barBelowBody, 0f);
        }

        /// <summary>只更新某个槽位的血条，不碰其它槽位（单目标语义）。</summary>
        private void ApplySlotBar(int index, MonsterSlot slot, float ratio, bool target)
        {
            var bar = slot?.bar;
            if (bar == null || !bar.root) return;

            bool show = bar.fill && bar.fillRect;
            if (bar.root.activeSelf != show) bar.root.SetActive(show);
            if (!show) return;

            SetFill(bar.fillRect, ratio);
            Color fill = HpBarMath.ColorForRatio(ratio, healthyColor, cautionColor, criticalColor);
            if (!target) fill.a *= Mathf.Clamp01(inactiveBarAlpha);
            WriteGraphicColor(bar.fill, fill);

            // 怪物条按 Octopath 设计不显示数字；接了 Text 也强制隐藏。
            if (bar.label && bar.label.gameObject.activeSelf) bar.label.gameObject.SetActive(false);

            // 怪物条没有延迟残影层时保持隐藏；有则只覆盖缺口。
            if (bar.trail && bar.trailRect)
            {
                bool showTrail = HpBarMath.TrailVisibleFor(ratio, TrailFullEpsilon);
                if (bar.trail.gameObject.activeSelf != showTrail)
                    bar.trail.gameObject.SetActive(showTrail);
                if (showTrail)
                {
                    SetGapFill(bar.trailRect, ratio);
                    Color trail = trailColor;
                    trail.a *= target ? 1f : Mathf.Clamp01(inactiveBarAlpha);
                    WriteGraphicColor(bar.trail, trail);
                }
            }
        }

        /// <summary>只把某一槽位的血条打到新值，其它槽位不动。</summary>
        private void ApplyEnemyHp(int index, int enemyHp, int enemyMaxHp)
        {
            if (index < 0 || index >= SlotCount || index >= MaxSlots) return;
            var slot = slots[index];
            if (slot == null || !slot.root || !slot.root.activeSelf) return;

            float ratio = HpBarMath.Ratio(enemyHp, enemyMaxHp);
            ApplySlotBar(index, slot, ratio, index == targetIndex);
        }

        // ------------------------------------------------------------------ 跳字（伤害 / 掉落）

        /// <summary>
        /// 伤害跳字：位置取被击那只怪的世界坐标 + 头顶偏移。
        /// 没有跳字池时静默跳过（装配期已有一条告警），不阻断战斗。
        /// </summary>
        private void ShowDamageFloat(in CombatEvent evt)
        {
            if (!floatingText) return;
            if (evt.Damage <= 0) return;

            Vector3 world = SlotWorldPosition(evt.TargetIndex);
            GameLog.Combat(evt.Sequence,
                $"FloatDamage slot={evt.TargetIndex} world=({world.x:0.00},{world.y:0.00},{world.z:0.00}) " +
                $"dmg={evt.Damage} crit={evt.Crit}");
            floatingText.ShowDamage(world, evt.Damage, evt.Crit);
        }

        /// <summary>
        /// 掉落跳字：`EnemyKilled.Detail` 里是 `id×N` 形态的串，交给 spawner 逐条错开播放，
        /// id→名字与稀有度由 Bootstrap 注入的解析器提供。
        /// </summary>
        private void ShowDropFloat(in CombatEvent evt)
        {
            if (!floatingText) return;
            if (string.IsNullOrWhiteSpace(evt.Detail)) return;

            Vector3 world = SlotWorldPosition(evt.TargetIndex);
            GameLog.Combat(evt.Sequence,
                $"FloatDrop  slot={evt.TargetIndex} world=({world.x:0.00},{world.y:0.00},{world.z:0.00}) " +
                $"detail=\"{evt.Detail}\"");
            floatingText.ShowDrop(world, evt.Detail, dropNameResolver, dropRarityResolver);
        }

        /// <summary>取槽位根的世界坐标；拿不到时退回本组件位置（至少不会飞到原点）。</summary>
        private Vector3 SlotWorldPosition(int index)
        {
            if (index >= 0 && index < SlotCount && index < MaxSlots)
            {
                var slot = slots[index];
                if (slot != null && slot.root) return slot.root.transform.position;
            }

            return transform.position;
        }

        /// <summary>死亡：血条先归零并留 trail 残影，<see cref="deathHoldSeconds"/> 后才隐藏槽位。</summary>
        private void KillSlot(int index)
        {
            if (index < 0 || index >= SlotCount || index >= MaxSlots) return;
            var slot = slots[index];
            if (slot == null || !slot.root) return;

            ApplySlotBar(index, slot, 0f, false);
            slotHideAt[index] = Time.unscaledTime + Mathf.Max(0f, deathHoldSeconds);
            GameLog.Combat($"[Combat] kill slot={index} hideAt={slotHideAt[index]:0.00}");
        }

        private void ExpireKilledSlots(float now)
        {
            for (int i = 0; i < SlotCount && i < MaxSlots; i++)
            {
                if (slotHideAt[i] <= 0f || now < slotHideAt[i]) continue;

                slotHideAt[i] = 0f;
                slotVisible[i] = false;
                if (slots[i] != null && slots[i].root && slots[i].root.activeSelf)
                    slots[i].root.SetActive(false);
            }
        }

        private void HideAllSlots()
        {
            for (int i = 0; i < SlotCount && i < MaxSlots; i++)
            {
                slotHideAt[i] = 0f;
                slotVisible[i] = false;
                if (slots[i] != null && slots[i].root && slots[i].root.activeSelf)
                    slots[i].root.SetActive(false);
            }
        }

        // ------------------------------------------------------------------ 主角血条（固定 HUD）

        /// <summary>
        /// 主角血条对齐。**防御性**：每次显式确保根节点激活 + CanvasGroup alpha=1，
        /// 否则「血条不见了」这类问题会静默发生且无从诊断。
        /// </summary>
        private void ApplyHeroBar(bool show, int hp, int maxHp)
        {
            if (!ValidateHeroBar()) return;

            EnsureHeroBarVisible(show);
            if (!show) return;

            float ratio = HpBarMath.Ratio(hp, maxHp);
            bool healed = heroHasHp && hp > heroShownHp;

            heroMax = Mathf.Max(0, maxHp);
            heroShownHp = hp;

            if (!heroHasHp)
            {
                // 首帧幽灵值恒为满格：满血时与 Fill 重合被隐藏；
                // 中途血量（如 96%）时缺口会以浅色残影呈现。
                heroTrail = 1f;
                heroTrailHold = 0f;
                heroHasHp = true;
            }
            else if (healed)
            {
                heroTrail = ratio;
                heroTrailHold = 0f;
            }

            WriteHero(ratio, hp, maxHp);
        }

        /// <summary>被 <see cref="CombatEventType.EnemyAttacked"/> 驱动：真实掉血 → 残影冻结后缓出。</summary>
        private void ApplyHeroHp(int hp, int maxHp, int damage)
        {
            if (!ValidateHeroBar()) return;

            EnsureHeroBarVisible(true);

            float ratio = HpBarMath.Ratio(hp, maxHp);
            bool healed = heroHasHp && hp > heroShownHp;

            heroMax = Mathf.Max(0, maxHp);
            heroShownHp = hp;
            heroHasHp = true;

            if (healed) heroTrail = ratio;

            WriteHero(ratio, hp, maxHp);

            heroTrailHold = 0f;
            GameLog.Combat($"[HpBar] hero {hp}/{maxHp} dmg={damage} trail={heroTrail:0.00}");
        }

        /// <summary>显式把主角血条拉回可见状态，并在「代码要求可见但它不可见」时告警一次。</summary>
        private void EnsureHeroBarVisible(bool show)
        {
            var root = heroBar.root;
            if (!root) return;

            if (root.activeSelf != show) root.SetActive(show);
            if (!show) return;

            var group = root.GetComponent<CanvasGroup>();
            if (group && !Mathf.Approximately(group.alpha, 1f)) group.alpha = 1f;

            if (root.activeInHierarchy) return;
            if (warnedHiddenHeroBar) return;
            warnedHiddenHeroBar = true;
            GameLog.WarnAlways(LogCategory.Combat,
                "heroBar.root 在代码要求显示时 activeInHierarchy=false（父节点被关？），主角血条不可见。");
        }

        private bool ValidateHeroBar()
        {
            if (heroBar != null && heroBar.fill && heroBar.fillRect) return true;
            ValidateSlots();
            return false;
        }

        private void WriteHero(float ratio, int hp, int maxHp)
        {
            SetFill(heroBar.fillRect, ratio);
            WriteGraphicColor(heroBar.fill, HpBarMath.ColorForRatio(ratio, healthyColor, cautionColor, criticalColor));

            WriteTrail(ratio);
            WriteHeroLabel(hp, maxHp, ratio);

            SelfCheckHeroFill(ratio, hp, maxHp);
            LogState(ratio, hp, maxHp);
        }

        /// <summary>
        /// 自检：<c>Fill.anchorMax.x</c> 必须与 <c>heroHp/heroMaxHp</c> 同源同帧。
        /// 数字与条不一致是这类 bug 最容易漏掉的形态（2024 实测踩过一次）。
        /// </summary>
        private void SelfCheckHeroFill(float ratio, int hp, int maxHp)
        {
            float fill = heroBar.fillRect.anchorMax.x;
            GameLog.Combat(
                "heroBar fill=" + fill.ToString("0.000") +
                " text=" + hp + "/" + maxHp +
                " ratio=" + ratio.ToString("0.000"));

            if (Mathf.Abs(fill - ratio) <= 0.01f) return;
            if (warnedHeroFillMismatch) return;
            warnedHeroFillMismatch = true;
            GameLog.WarnAlways(LogCategory.Combat,
                "heroBar fill 与 ratio 不一致：fill=" + fill.ToString("0.000") +
                " ratio=" + ratio.ToString("0.000") +
                "（heroHp=" + hp + "/" + maxHp + "）");
        }

        /// <summary>
        /// 延迟残影：只覆盖缺口（<c>[fill, 1]</c>），只要没满血就可见。
        /// 因为起点在填充右缘，即使场景里 Trail 排到 Fill 之上也不会把整条染成浅色。
        /// </summary>
        private void WriteTrail(float ratio)
        {
            if (!heroBar.trail || !heroBar.trailRect) return;

            bool show = !hideTrailWhenFull || HpBarMath.TrailVisibleFor(ratio, TrailFullEpsilon);
            if (heroBar.trail.gameObject.activeSelf != show) heroBar.trail.gameObject.SetActive(show);
            if (!show) return;

            SetGapFill(heroBar.trailRect, ratio);

            float gap = Mathf.Clamp01(heroTrail - ratio);
            float bright = Mathf.Clamp01(gap / 0.25f);
            Color color = trailColor;
            color.a = Mathf.Lerp(trailColor.a, Mathf.Min(1f, trailColor.a * 1.6f), bright);
            WriteGraphicColor(heroBar.trail, color);
        }

        private void WriteHeroLabel(int hp, int maxHp, float ratio)
        {
            if (heroBar.label == null || heroBar.labelRect == null) return;
            string text = HpBarMath.Text(hp, maxHp);
            if (heroBar.label.text != text) heroBar.label.text = text;
            if (!heroBar.label.enabled) heroBar.label.enabled = true;
            if (heroBar.label.gameObject.activeSelf == false) heroBar.label.gameObject.SetActive(true);

            // 不只靠条色：低血时数字同步变红（另有脉动），色盲也能分辨。
            WriteGraphicColor(heroBar.label, HpBarMath.ShouldPulse(ratio) ? criticalColor : Color.white);
        }

        private void AdvanceHeroTrail()
        {
            if (!ValidateHeroBar()) return;
            if (heroBar.root && !heroBar.root.activeInHierarchy) return;
            if (!heroBar.trail || !heroBar.trailRect) return;

            float ratio = HpBarMath.Ratio(heroShownHp, heroMax);
            float next = HpBarMath.TrailStep(heroTrail, ratio, Time.unscaledDeltaTime, ref heroTrailHold);
            if (Mathf.Approximately(next, heroTrail)) return;

            heroTrail = next;
            WriteTrail(ratio);
        }

        private void PulseIfCritical(float now)
        {
            if (!ValidateHeroBar()) return;
            if (heroBar.root && !heroBar.root.activeInHierarchy) return;
            if (heroBar.labelRect == null || !heroHasHp) return;

            float ratio = HpBarMath.Ratio(heroShownHp, heroMax);
            if (!HpBarMath.ShouldPulse(ratio))
            {
                nextPulseAt = 0f;
                return;
            }

            if (now < nextPulseAt) return;
            nextPulseAt = now + Mathf.Max(0.2f, pulseInterval);
            Tween?.PunchScale(heroBar.labelRect, pulseAmount, 0.18f);
        }

        private IUiTween Tween
        {
            get
            {
                if (!tweenResolved)
                {
                    tweenResolved = true;
                    tween = GetComponentInParent<IUiTween>(true) ?? GetComponentInChildren<IUiTween>(true);
                    if (tween == null)
                        GameLog.WarnAlways(LogCategory.UI, "[BattleStageView] 没有 IUiTween，血条脉动已跳过。");
                }

                return tween;
            }
        }

        // ------------------------------------------------------------------ 结构化自检日志

        /// <summary>
        /// 每帧最多一条的结构化战斗状态，是诊断「血条不对」的主要工具。
        /// 同帧同 key 由 <see cref="GameLog"/> 合并，不会刷屏。
        /// </summary>
        private void LogState(float ratio, int hp, int maxHp)
        {
            bool s0 = SlotCount > 0 && slotVisible[0];
            bool s1 = SlotCount > 1 && slotVisible[1];
            bool s2 = SlotCount > 2 && slotVisible[2];

            string slotsText = $"{Flag(s0)},{Flag(s1)},{Flag(s2)}";
            string barsText = $"{SlotRatio(0):0.00},{SlotRatio(1):0.00},{SlotRatio(2):0.00}";
            string heroText = $"{hp}/{maxHp}";

            GameLog.Combat(
                "[Combat] state heroHp=" + heroText +
                " heroFill=" + ratio.ToString("0.00") +
                " enemyIdx=" + targetIndex +
                " alive=" + aliveCount +
                " slots=[" + slotsText + "]" +
                " barFill=[" + barsText + "]");
        }

        private static int Flag(bool value) => value ? 1 : 0;

        private float SlotRatio(int index)
        {
            if (index < 0 || index >= SlotCount || index >= MaxSlots) return 0f;
            var bar = slots[index]?.bar;
            if (bar?.fillRect == null) return 0f;
            return bar.fillRect.anchorMax.x - bar.fillRect.anchorMin.x;
        }

        // ------------------------------------------------------------------ 通用绘制

        /// <summary>宽度用 anchorMax.x 驱动：anchorMin 固定 (0,0)、offset 归零，因此不含绝对坐标。</summary>
        private static void SetFill(RectTransform rect, float ratio)
        {
            if (!rect) return;

            float clamped = Mathf.Clamp01(ratio);
            var anchorMax = rect.anchorMax;
            if (!Mathf.Approximately(anchorMax.x, clamped) || !Mathf.Approximately(anchorMax.y, 1f))
                rect.anchorMax = new Vector2(clamped, 1f);

            var anchorMin = rect.anchorMin;
            if (!Mathf.Approximately(anchorMin.x, 0f) || !Mathf.Approximately(anchorMin.y, 0f))
                rect.anchorMin = Vector2.zero;

            if (rect.offsetMin != Vector2.zero) rect.offsetMin = Vector2.zero;
            if (rect.offsetMax != Vector2.zero) rect.offsetMax = Vector2.zero;
        }

        /// <summary>
        /// 只在 <c>[left, 1]</c> 这一截铺色。用于延迟残影：只盖住缺口，
        /// 不盖住填充，因此与场景兄弟顺序无关。
        /// </summary>
        private static void SetGapFill(RectTransform rect, float left)
        {
            if (!rect) return;

            float clamped = Mathf.Clamp01(left);
            var anchorMin = rect.anchorMin;
            if (!Mathf.Approximately(anchorMin.x, clamped) || !Mathf.Approximately(anchorMin.y, 0f))
                rect.anchorMin = new Vector2(clamped, 0f);

            var anchorMax = rect.anchorMax;
            if (!Mathf.Approximately(anchorMax.x, 1f) || !Mathf.Approximately(anchorMax.y, 1f))
                rect.anchorMax = new Vector2(1f, 1f);

            if (rect.offsetMin != Vector2.zero) rect.offsetMin = Vector2.zero;
            if (rect.offsetMax != Vector2.zero) rect.offsetMax = Vector2.zero;
        }

        private static void WriteGraphicColor(Graphic graphic, Color color)
        {
            if (graphic == null) return;
            if (graphic.color != color) graphic.color = color;
        }

        // ------------------------------------------------------------------ 玩家动画（仅攻击）

        /// <summary>主角攻击。这是唯一的角色动画；受击动画已移除。</summary>
        public void PlayAttack()
        {
            if (!ResolvePlayerMachine()) return;
            playerMachine.Force(PlayerAnimationState.Attack);
        }

        /// <summary>
        /// 主角喝药：由 <see cref="CombatEventType.PotionUsed"/> 驱动，播完由状态机的
        /// <c>nextWhenFinished</c> 回到站立。
        /// </summary>
        public void PlayDrink()
        {
            if (!ResolvePlayerMachine()) return;
            playerMachine.Force(PlayerAnimationState.Drink);
        }

        private bool ResolvePlayerMachine()
        {
            if (playerMachine) return true;
            WarnMissingMachine();
            return false;
        }

        private void WarnMissingMachine()
        {
            if (warnedMissingMachine) return;
            warnedMissingMachine = true;
            GameLog.WarnAlways(LogCategory.Animation,
                "[BattleStageView] 没有 PlayerAnimationStateMachine，攻击动画已跳过。");
        }

        // ------------------------------------------------------------------ 怪物帧动画（只换库 + 播 clip）

        /// <summary>
        /// 开新一趟：按 <see cref="MonsterPoolMath"/> 从外观池里不重复地抽 <see cref="MaxSlots"/> 个外观，
        /// 并写一条 <see cref="LogCategory.Combat"/> 记录选了哪几种怪。
        ///
        /// 只在 <see cref="CombatEventType.RunStarted"/> 时重抽，因此一局内三位槽位的外观稳定，
        /// 怪被逐个击杀也不会换脸。
        /// </summary>
        private void RollAppearances(bool log)
        {
            int typeCount = monsterAppearances != null ? monsterAppearances.Count : 0;
            if (typeCount == 0)
            {
                slotAppearance = Array.Empty<int>();
                slotBoundAppearance = Array.Empty<int>();
                return;
            }

            int baseSeed = monsterSeed != 0 ? unchecked(monsterSeed + runSerial - 1) : unchecked(runSerial * 7919 + 13);
            slotAppearance = MonsterPoolMath.Pick(typeCount, MaxSlots, baseSeed);
            slotBoundAppearance = new int[MaxSlots];
            for (int i = 0; i < slotBoundAppearance.Length; i++) slotBoundAppearance[i] = -1;

            if (!log) return;

            var names = new string[slotAppearance.Length];
            for (int i = 0; i < slotAppearance.Length; i++) names[i] = monsterAppearances.IdAt(slotAppearance[i]);

            GameLog.Combat(
                $"怪物外观池 seed={baseSeed} typeCount={typeCount} slots=[{string.Join(",", names)}]");
        }

        /// <summary>
        /// 让槽位 <paramref name="index"/> 显示它抽到的外观：只调 <see cref="SpriteFrameAnimator.SetLibrary"/>
        /// 换库并播站立。同一外观已绑过则直接复用（SetLibrary 幂等），故快照/事件重复调用不会闪帧。
        /// </summary>
        private void BindSlotAppearance(int index)
        {
            if (index < 0 || index >= SlotCount || index >= MaxSlots) return;
            if (monsterAppearances == null || index >= slotAppearance.Length) return;

            var slot = slots[index];
            if (slot == null || !slot.animator) return;

            // 朝向先对齐（幂等，只在开关真的变了时才重下发 MPB），
            // 这样「同一外观已绑过」的早退分支也不会漏掉朝向。
            ApplyMonsterFacing(slot);

            int appearance = slotAppearance[index];
            if (index < slotBoundAppearance.Length && slotBoundAppearance[index] == appearance) return;

            if (!monsterAppearances.TryGetLibrary(appearance, out SpriteAnimationLibrary library))
            {
                WarnSlotAnimatorOnce(index, "外观池里没有可用的动画库。");
                return;
            }

            slot.animator.SetLibrary(library);
            if (index < slotBoundAppearance.Length) slotBoundAppearance[index] = appearance;

            if (!string.IsNullOrEmpty(monsterIdleClip))
                slot.animator.Play(monsterIdleClip, restart: true);
        }

        /// <summary>
        /// 统一三个槽位的朝向。走 <see cref="SpriteFrameAnimator.SetFlipU"/>（MPB 写
        /// <c>_FlipU</c>），因此不改材质资产、不复制材质、不碰 transform。
        ///
        /// 放在「换库之后、播 clip 之前」：<c>SetFlipU</c> 只重下发当前帧的材质覆盖，
        /// 紧跟的 <c>Play</c> 会把新库的第 0 帧连同翻转一起写下去。
        /// </summary>
        private void ApplyMonsterFacing(MonsterSlot slot)
        {
            if (slot?.animator == null) return;
            slot.animator.SetFlipU(monsterFaceLeft);
        }

        /// <summary>给某个槽位播一次性 clip，播完自动回到站立（由 clip 的完成事件驱动）。</summary>
        private void PlaySlotAnimation(int index, string clipId, bool restart = true)
        {
            if (index < 0 || index >= SlotCount || index >= MaxSlots) return;
            if (string.IsNullOrEmpty(clipId)) return;

            var slot = slots[index];
            if (slot == null || !slot.animator) return;
            if (slot.root && !slot.root.activeSelf) return;

            BindSlotAppearance(index);
            slot.animator.PlayOnce(clipId, restart, () => ReturnSlotToIdle(index));
        }

        /// <summary>一次性动画播完：回到站立。槽位已隐藏时不再启动循环，避免看不见的画布还在跑。</summary>
        private void ReturnSlotToIdle(int index)
        {
            if (index < 0 || index >= SlotCount || index >= MaxSlots) return;

            var slot = slots[index];
            if (slot == null || !slot.animator) return;
            if (slot.root && !slot.root.activeSelf) return;

            if (!string.IsNullOrEmpty(monsterIdleClip))
                slot.animator.Play(monsterIdleClip);
        }

        /// <summary>
        /// 怪物出手：存活的那几只各播一次攻击。存活数量从 <c>EnemyAttacked.AliveCount</c> 来，
        /// 因为事件本身只带「当前目标」下标。
        /// </summary>
        private void PlayLiveSlotsAttack(int aliveCountFromEvent)
        {
            int alive = Mathf.Clamp(aliveCountFromEvent, 0, MaxSlots);
            int first = Mathf.Clamp(targetIndex, 0, MaxSlots);
            int last = Mathf.Min(SlotCount, MaxSlots);

            // 存活怪 = 从当前目标游标开始的后 alive 只（与远征的「前 N 只已被击杀」语义一致）。
            for (int offset = 0; offset < alive; offset++)
            {
                int index = first + offset;
                if (index >= last) break;
                PlaySlotAnimation(index, monsterAttackClip);
            }
        }

        private void WarnSlotAnimatorOnce(int index, string reason)
        {
            if (!warnedSlotAnimators.Add(index)) return;
            GameLog.Error(LogCategory.Animation,
                $"BattleStageView.slots[{index}] 的怪物动画已跳过：{reason}");
        }
    }
}
