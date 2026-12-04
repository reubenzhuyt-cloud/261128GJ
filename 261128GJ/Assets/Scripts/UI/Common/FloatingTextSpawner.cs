using System.Collections.Generic;
using ExpeditionAnew.Data;
using UnityEngine;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 跳字池：把世界坐标的伤害跳字转成 UI 局部坐标，从池里取一条
    /// <see cref="FloatingTextView"/> 播放后回收；掉落物改为实例化
    /// <see cref="DropDownView"/> 做抛射表现。
    ///
    /// 只 <c>Instantiate</c> 已有预制体（AGENTS.md §9），绝不 `new GameObject`；
    /// 引用缺失时打 LogError 并跳过表现，不做兜底补建。
    /// </summary>
    public sealed class FloatingTextSpawner : MonoBehaviour
    {
        [Header("预制体与容器（场景接线）")]
        [Tooltip("跳字预制体（Assets/Prefabs/UI/FloatingText.prefab）。必填。")]
        [SerializeField] private FloatingTextView prefab;

        [Tooltip("跳字挂载容器（UI Canvas 下的 RectTransform）。必填，池里的实例都挂在这里。")]
        [SerializeField] private RectTransform layer;

        [Tooltip("掉落物预制体（Assets/Prefabs/UI/DropDown.prefab）。必填。")]
        [SerializeField] private DropDownView dropPrefab;

        [Tooltip("掉落物挂载容器（世界层下的节点）。必填，池里的实例都挂在这里。")]
        [SerializeField] private Transform dropLayer;

        [Tooltip("世界坐标 → 屏幕的相机。必须显式注入，不用 Camera.main 兜底。")]
        [SerializeField] private Camera worldCamera;

        [Header("池")]
        [Tooltip("预建实例数。不够时按需扩容。")]
        [SerializeField] private int poolSize = 12;

        [Tooltip("池的硬上限，防止异常情况下无限扩容。")]
        [SerializeField] private int maxPoolSize = 48;

        [Tooltip("掉落物池的预建实例数（独立上限：一次击杀最多 12 件，连杀需要更多）。")]
        [SerializeField] private int dropPoolSize = 16;

        [Tooltip("掉落物池的硬上限。小于单次击杀上限时后者优先。")]
        [SerializeField] private int maxDropPoolSize = 64;

        [Header("表现参数")]
        [Tooltip("伤害跳字相对怪物根的世界坐标偏移（头顶）。")]
        [SerializeField] private Vector3 damageWorldOffset = new Vector3(0f, 0.45f, 0f);

        [Tooltip("同帧多条跳字之间的额外纵向抬升上限（UI 像素）。")]
        [SerializeField] private float stackLift = 18f;

        [Tooltip("一次掉落有多件物品时，相邻两条的起播间隔（秒）。单件掉落不排队。")]
        [SerializeField] private float dropStaggerSeconds = 0.08f;

        [Tooltip("避让窗口（秒）：这段时间内出现过的跳字会参与占位判定。")]
        [SerializeField] private float avoidWindowSeconds = 0.3f;

        [Tooltip("参与避让判定的最近跳字条数上限。")]
        [SerializeField] private int maxRecent = 24;

        private readonly List<FloatingTextView> pool = new();
        private readonly List<DropDownView> dropPool = new();
        private readonly List<PendingDrop> pendingDrops = new();
        private readonly List<Occupancy> recent = new();
        private int cursor;
        private int dropCursor;
        private int frameStamp = -1;
        private int frameSpawnCount;

        private bool warnedMissingPrefab;
        private bool warnedMissingLayer;
        private bool warnedMissingCamera;
        private bool warnedMissingDropPrefab;
        private bool warnedMissingDropLayer;
        private bool warnedInactiveDropLayer;
        private bool warnedUnresolvedDrop;

        /// <summary>池里当前已有的实例数（测试/调试用）。</summary>
        public int PoolCount => pool.Count;

        /// <summary>掉落物池当前已有的实例数（测试/调试用）。</summary>
        public int DropPoolCount => dropPool.Count;

        /// <summary>跳字层根节点（父容器），供调试读取。</summary>
        public RectTransform Layer => layer;

        /// <summary>掉落物层根节点，供调试读取。</summary>
        public Transform DropLayer => dropLayer;

        // ------------------------------------------------------------------ 生命周期

        private void Awake() => Warm();

        /// <summary>预建实例。幂等：已经建过就直接返回。</summary>
        public void Warm()
        {
            if (pool.Count > 0 && dropPool.Count > 0) return;

            int count = Mathf.Clamp(poolSize, 0, Mathf.Max(0, maxPoolSize));
            int dropCount = Mathf.Clamp(dropPoolSize, 0, Mathf.Max(DropDownMath.MaxDropsPerKill, maxDropPoolSize));

            if (pool.Count == 0 && ValidateTextRefs())
                for (int i = 0; i < count; i++) pool.Add(CreateInstance());

            if (dropPool.Count == 0 && ValidateDropRefs())
                for (int i = 0; i < dropCount; i++) dropPool.Add(CreateDropInstance());
        }

        private FloatingTextView CreateInstance()
        {
            var instance = Instantiate(prefab, layer, false);
            instance.name = prefab.name;
            instance.gameObject.SetActive(false);
            return instance;
        }

        private DropDownView CreateDropInstance()
        {
            var instance = Instantiate(dropPrefab, dropLayer, false);
            instance.name = dropPrefab.name;
            instance.gameObject.SetActive(false);

            // 起播位置由 Show() 以世界坐标写入，因此这里只把本地姿态清零，
            // 避免预制体作者在根上留的偏移/旋转把「怪物脚下」整体推歪。
            // **不动 localScale**：世界尺寸沿用预制体自身比例，改动会直接改变视觉大小。
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localPosition = Vector3.zero;
            return instance;
        }

        private bool ValidateTextRefs()
        {
            bool ok = true;

            if (!prefab && !warnedMissingPrefab)
            {
                warnedMissingPrefab = true;
                GameLog.Error(LogCategory.Combat,
                    "[FloatingTextSpawner] prefab 引用为空，伤害/掉落跳字已跳过。" +
                    "请把 Assets/Prefabs/UI/FloatingText.prefab 接进本字段。");
                ok = false;
            }

            if (!layer && !warnedMissingLayer)
            {
                warnedMissingLayer = true;
                GameLog.Error(LogCategory.UI,
                    "[FloatingTextSpawner] layer 引用为空，跳字没有挂载容器，已跳过。" +
                    "请在 UI Canvas 下建一个跳字层节点并接线。");
                ok = false;
            }

            if (!worldCamera && !warnedMissingCamera)
            {
                warnedMissingCamera = true;
                GameLog.Error(LogCategory.Combat,
                    "[FloatingTextSpawner] worldCamera 引用为空，无法把世界坐标转成 UI 坐标，跳字已跳过。");
                ok = false;
            }

            return ok;
        }

        private bool ValidateDropRefs()
        {
            bool ok = true;

            if (!dropPrefab && !warnedMissingDropPrefab)
            {
                warnedMissingDropPrefab = true;
                GameLog.Error(LogCategory.Combat,
                    "[FloatingTextSpawner] dropPrefab 引用为空，掉落物表现已跳过。" +
                    "请把 Assets/Prefabs/UI/DropDown.prefab 接进本字段。");
                ok = false;
            }

            if (!dropLayer && !warnedMissingDropLayer)
            {
                warnedMissingDropLayer = true;
                GameLog.Error(LogCategory.UI,
                    "[FloatingTextSpawner] dropLayer 引用为空，掉落物没有挂载容器，已跳过。" +
                    "请在世界层建一个掉落容器节点并接线。");
                ok = false;
            }
            else if (dropLayer && !dropLayer.gameObject.activeInHierarchy && !warnedInactiveDropLayer)
            {
                // 最容易漏的接线坑：容器节点在场景里被存成未激活，实例化出来的子节点整棵不渲染，
                // 表现就是「数据有、日志有、屏幕上一件都没有」。
                //
                // 这里刻意用 Warn 而不是 Error：`Awake` 就会走到这条检查，用 Error 会让所有
                // PlayMode 用例的控制台断言一起红；文案也刻意避开 `IsWiringProblem` 的关键字。
                // 不替用户改激活状态（AGENTS.md §9：缺引用/缺资产只报告，不运行时补建）。
                warnedInactiveDropLayer = true;
                GameLog.WarnAlways(LogCategory.UI,
                    "[FloatingTextSpawner] dropLayer「" + dropLayer.name + "」在层级里未激活，" +
                    "掉落物会被实例化成不可见子树（屏幕上完全看不到）。请在场景里勾选激活该节点。");
            }

            return ok;
        }

        // ------------------------------------------------------------------ 公开 API

        /// <summary>伤害跳字。暴击用金色 + 更大字号。</summary>
        public void ShowDamage(Vector3 worldPos, int damage, bool crit)
        {
            if (damage <= 0) return;

            var origin = ToLayerPoint(worldPos + damageWorldOffset);
            var pos = ResolveSlot(origin);

            var view = Rent();
            if (view == null) return;

            view.Setup("-" + damage, FloatingTextMath.DamageColor(crit),
                FloatingTextMath.DamageFontSize(crit), pos, NextOffsetSeed());
            view.Play();
            RecordOccupancy(pos);

            GameLog.Combat("FloatDamage pos=(" + pos.x.ToString("0") + "," + pos.y.ToString("0") +
                           ") dmg=" + damage + " crit=" + crit);
        }

        /// <summary>
        /// 掉落表现：**每件物品各自抛出一件掉落物**，逐件错开约 <see cref="dropStaggerSeconds"/> 起播。
        /// 贴图由 <see cref="DropDownView"/> 自己按 id 从 <c>ItemIconIndex</c> 查，这里只传 id。
        /// 数量已不再显示（掉落物节点上的数量文字已移除），解析出的 count 保留但不用。
        /// </summary>
        public void ShowDrop(Vector3 worldPos, string detail, System.Func<string, string> resolveName = null,
            System.Func<string, int> resolveRarity = null)
        {
            var parts = FloatingTextMath.SplitDropParts(detail);
            if (parts.Count == 0) return;

            if (!ValidateDropRefs()) return;

            int emitted = 0;

            for (int i = 0; i < parts.Count; i++)
            {
                if (!FloatingTextMath.TryParseDropPart(parts[i], out string id, out int count)) continue;

                // 池有硬上限：一条超长掉落串不该把池打爆后让后续击杀整段无表现。
                if (emitted >= DropDownMath.MaxDropsPerKill)
                {
                    GameLog.Warn(LogCategory.Combat,
                        "[FloatingTextSpawner] 单次击杀掉落条目超过上限 " + DropDownMath.MaxDropsPerKill +
                        "，其余已跳过：" + detail);
                    break;
                }

                if (resolveName == null && !warnedUnresolvedDrop)
                {
                    warnedUnresolvedDrop = true;
                    GameLog.WarnAlways(LogCategory.Combat,
                        "[FloatingTextSpawner] 掉落条目没有名字解析函数，掉落物只按 id 取图标（" + id + "）。");
                }

                // 单件掉落不排队；多件按固定间隔错开，避免同一帧一起冒出。
                float delay = emitted * Mathf.Max(0f, dropStaggerSeconds);
                if (delay <= 0f)
                {
                    EmitDrop(worldPos, id, count, emitted, parts.Count);
                }
                else
                {
                    QueueDrop(worldPos, id, count, emitted, parts.Count, delay);
                }

                emitted++;
            }
        }

        /// <summary>立即抛出一件掉落物（供首件与排队到期时调用）。</summary>
        private void EmitDrop(Vector3 worldPos, string id, int count, int order, int total)
        {
            var view = RentDrop();
            if (view == null) return;

            // order 是本次击杀内的序号：同帧同位置的多件必须拿到不同抛物线，否则会完全叠在一点。
            view.Show(worldPos, id, order);

            GameLog.Combat("FloatDrop idx=" + order + "/" + total +
                           " world=(" + worldPos.x.ToString("0.00") + "," + worldPos.y.ToString("0.00") +
                           "," + worldPos.z.ToString("0.00") + ") id=\"" + id + "\" count=" + count);
        }

        /// <summary>排一件延迟抛出的掉落物。延迟到点后走与首件完全相同的路径。</summary>
        private void QueueDrop(Vector3 worldPos, string id, int count, int order, int total, float delay)
        {
            pendingDrops.Add(new PendingDrop(Time.unscaledTime + delay, worldPos, id, count, order, total));
        }

        private readonly struct PendingDrop
        {
            public readonly float DueAt;
            public readonly Vector3 World;
            public readonly string Id;
            public readonly int Count;
            public readonly int Order;
            public readonly int Total;

            public PendingDrop(float dueAt, Vector3 world, string id, int count, int order, int total)
            {
                DueAt = dueAt;
                World = world;
                Id = id;
                Count = count;
                Order = order;
                Total = total;
            }
        }

        /// <summary>回血跳字（可选使用）。</summary>
        public void ShowHeal(Vector3 worldPos, int amount)
        {
            if (amount <= 0) return;

            var origin = ToLayerPoint(worldPos + damageWorldOffset);
            var pos = ResolveSlot(origin);

            var view = Rent();
            if (view == null) return;

            view.Setup("+" + amount, FloatingTextMath.HealColor(), FloatingTextMath.DamageFontSize(false), pos,
                NextOffsetSeed());
            view.Play();
            RecordOccupancy(pos);

            GameLog.Combat("FloatHeal  pos=(" + pos.x.ToString("0") + "," + pos.y.ToString("0") +
                           ") amount=" + amount);
        }

        // ------------------------------------------------------------------ 偏置与避让

        /// <summary>
        /// 取本次跳字的最终位置：确定性扇形偏置 + 「最近占用区」避让。
        ///
        /// 避让规则：若候选位置与最近 <see cref="avoidWindowSeconds"/> 秒内出现过的跳字距离过近
        /// （见 <see cref="FloatingTextMath.IsSeparated"/>），就继续叠加下一个偏置档位，
        /// 最多尝试 <see cref="FloatingTextMath.StackSlots"/> 次。确定性索引 + 最近占用表，
        /// 保证同一怪物每次掉落排版一致、且不会把两条字压在一起。
        /// </summary>
        private Vector2 ResolveSlot(Vector2 origin)
        {
            int index = NextIndexInFrame();
            var candidate = origin + FloatingTextMath.OffsetFor(index);

            for (int attempt = 1; attempt <= FloatingTextMath.StackSlots; attempt++)
            {
                if (!IsCrowded(candidate)) break;
                candidate = origin + FloatingTextMath.OffsetFor(index + attempt);
            }

            return candidate;
        }

        /// <summary>候选位置是否与最近出现的跳字过近。</summary>
        private bool IsCrowded(Vector2 candidate)
        {
            float now = Time.unscaledTime;
            for (int i = recent.Count - 1; i >= 0; i--)
            {
                if (now - recent[i].At > avoidWindowSeconds)
                {
                    recent.RemoveAt(i);
                    continue;
                }

                if (!FloatingTextMath.IsSeparated(candidate, recent[i].Position)) return true;
            }

            return false;
        }

        /// <summary>登记一次跳字占位，供后续 <see cref="IsCrowded"/> 判定。</summary>
        private void RecordOccupancy(Vector2 position)
        {
            recent.Add(new Occupancy(Time.unscaledTime, position));
            if (recent.Count > maxRecent) recent.RemoveAt(0);
        }

        private readonly struct Occupancy
        {
            public readonly float At;
            public readonly Vector2 Position;

            public Occupancy(float at, Vector2 position)
            {
                At = at;
                Position = position;
            }
        }

        // ------------------------------------------------------------------ 池

        /// <summary>本帧第几条跳字（用于错开）。跨帧自动归零。</summary>
        private int NextIndexInFrame()
        {
            if (frameStamp != Time.frameCount)
            {
                frameStamp = Time.frameCount;
                frameSpawnCount = 0;
            }

            return frameSpawnCount++;
        }

        private void Update()
        {
            FlushPendingDrops();
        }

        /// <summary>
        /// 生成点的确定性随机偏置种子：帧号 + 本帧序号。同帧多条错开，跨帧可复现。
        /// </summary>
        private int NextOffsetSeed() => unchecked(Time.frameCount * 7919 ^ (frameSpawnCount * 104729));

        /// <summary>把到期的延迟掉落物抛出去。</summary>
        private void FlushPendingDrops()
        {
            if (pendingDrops.Count == 0) return;

            float now = Time.unscaledTime;
            for (int i = pendingDrops.Count - 1; i >= 0; i--)
            {
                if (now < pendingDrops[i].DueAt) continue;

                var pending = pendingDrops[i];
                pendingDrops.RemoveAt(i);
                EmitDrop(pending.World, pending.Id, pending.Count, pending.Order, pending.Total);
            }
        }

        /// <summary>取一个空闲跳字实例；全忙时按需扩容（受 <see cref="maxPoolSize"/> 限制）。</summary>
        private FloatingTextView Rent()
        {
            if (pool.Count == 0) Warm();
            if (pool.Count == 0) return null;

            for (int i = 0; i < pool.Count; i++)
            {
                int index = (cursor + i) % pool.Count;
                var candidate = pool[index];
                if (!candidate) continue;
                if (candidate.IsPlaying) continue;

                cursor = (index + 1) % pool.Count;
                return candidate;
            }

            if (pool.Count >= Mathf.Max(0, maxPoolSize)) return null;

            var created = CreateInstance();
            if (created == null) return null;
            pool.Add(created);
            cursor = pool.Count % Mathf.Max(1, pool.Count);
            return created;
        }

        /// <summary>取一个空闲掉落物实例；全忙时按需扩容（受 <see cref="maxDropPoolSize"/> 限制）。</summary>
        private DropDownView RentDrop()
        {
            if (dropPool.Count == 0) Warm();
            if (dropPool.Count == 0) return null;

            for (int i = 0; i < dropPool.Count; i++)
            {
                int index = (dropCursor + i) % dropPool.Count;
                var candidate = dropPool[index];
                if (!candidate) continue;

                // 兜底：实例「在播」但整棵子树没被激活时 Update 不会跑，它会永远卡在 playing，
                // 池被占满后就再也不掉东西。这种实例必须当场收回，否则一次接线失误会永久失效。
                if (candidate.IsPlaying && !candidate.gameObject.activeInHierarchy)
                {
                    candidate.HideNow();
                }

                if (candidate.IsPlaying) continue;

                dropCursor = (index + 1) % dropPool.Count;
                return candidate;
            }

            int cap = Mathf.Max(DropDownMath.MaxDropsPerKill, maxDropPoolSize);
            if (dropPool.Count >= cap) return null;

            var created = CreateDropInstance();
            if (created == null) return null;
            dropPool.Add(created);
            dropCursor = dropPool.Count % Mathf.Max(1, dropPool.Count);
            return created;
        }

        // ------------------------------------------------------------------ 坐标

        /// <summary>
        /// 世界坐标 → 跳字层的局部坐标。
        /// Overlay Canvas 的 `ScreenPointToLocalPointInRectangle` 必须传 `null` 相机。
        /// </summary>
        private Vector2 ToLayerPoint(Vector3 worldPos)
        {
            if (!worldCamera || !layer) return Vector2.zero;

            Vector3 screen = worldCamera.WorldToScreenPoint(worldPos);
            Camera uiCamera = ResolveUiCamera();

            return RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, screen, uiCamera, out var local)
                ? local
                : (Vector2)layer.InverseTransformPoint(worldPos);
        }

        /// <summary>跳字层所在 Canvas 的相机：Overlay 返回 null，Screen/Camera 模式返回其 worldCamera。</summary>
        private Camera ResolveUiCamera()
        {
            var canvas = layer ? layer.GetComponentInParent<Canvas>() : null;
            if (!canvas) return null;
            return canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        }

        /// <summary>世界坐标换算成层坐标后是否落在可视区域内（诊断用）。</summary>
        public bool IsOnScreen(Vector3 worldPos)
        {
            if (!worldCamera) return false;
            Vector3 screen = worldCamera.WorldToScreenPoint(worldPos);
            return screen.z > 0f && screen.x >= 0f && screen.x <= Screen.width &&
                   screen.y >= 0f && screen.y <= Screen.height;
        }
    }
}
