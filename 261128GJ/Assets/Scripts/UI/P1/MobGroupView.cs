using System;
using System.Collections.Generic;
using UnityEngine;

namespace ExpeditionAnew.UI
{
    /// <summary>一个敌人的展示快照。只在 UI 层流转，不参与规则计算。</summary>
    [Serializable]
    public struct MobSpec
    {
        public string Name;
        public int Hp;
        public int MaxHp;
        public bool IsBoss;

        public MobSpec(string name, int hp, int maxHp, bool isBoss)
        {
            Name = name;
            Hp = hp;
            MaxHp = maxHp;
            IsBoss = isBoss;
        }
    }

    /// <summary>
    /// 一场房间内的敌人编队。只显示敌人占位块并按索引高亮当前目标。
    /// </summary>
    public sealed class MobGroupView : MonoBehaviour
    {
        [SerializeField] private RectTransform container;
        [SerializeField] private MobUnitView prefab;
        [SerializeField] private List<MobUnitView> active = new();
        [SerializeField] private MonoBehaviour tweenProvider;

        private IUiTween tween;
        private bool tweenResolved;
        private readonly List<MobUnitView> pooled = new();

        private IUiTween Tween =>
            P1Tween.Resolve(tweenProvider, this, nameof(MobGroupView), ref tween, ref tweenResolved);

        private void Awake()
        {
            if (!container) container = transform as RectTransform;
            if (active == null) active = new List<MobUnitView>();
        }

        public void Spawn(IReadOnlyList<MobSpec> mobs, int currentIndex)
        {
            Clear();
            if (mobs == null) return;
            if (!container) container = transform as RectTransform;

            for (int i = 0; i < mobs.Count; i++)
            {
                var unit = Rent();
                if (!unit) continue;
                unit.gameObject.SetActive(true);
                unit.Bind(mobs[i]);
                unit.SetCurrent(i == currentIndex);
                active.Add(unit);
            }
            if (Tween == null) return;
            for (int i = 0; i < active.Count; i++)
                if (active[i] && active[i].transform is RectTransform rt)
                    Tween?.PopIn(rt, .22f);
        }

        public void SetCurrent(int index)
        {
            for (int i = 0; i < active.Count; i++)
                if (active[i]) active[i].SetCurrent(i == index);
        }

        public void Kill(int index)
        {
            if (index < 0 || index >= active.Count) return;
            var unit = active[index];
            if (!unit) return;
            if (Tween == null)
            {
                unit.gameObject.SetActive(false);
                return;
            }
            unit.PlayDying(null);
        }

        public void Clear()
        {
            for (int i = 0; i < active.Count; i++)
            {
                var unit = active[i];
                if (!unit) continue;
                unit.gameObject.SetActive(false);
                if (!pooled.Contains(unit)) pooled.Add(unit);
            }
            active.Clear();
        }

        public void PlayAttack()
        {
            for (int i = 0; i < active.Count; i++)
                if (active[i] && active[i].gameObject.activeSelf) active[i].PlayAttack();
        }

        private MobUnitView Rent()
        {
            if (!prefab) return null;
            for (int i = 0; i < pooled.Count; i++)
                if (pooled[i] && !pooled[i].gameObject.activeSelf) return pooled[i];

            if (!container) container = transform as RectTransform;
            var made = Instantiate(prefab, container);
            made.gameObject.SetActive(false);
            pooled.Add(made);
            return made;
        }
    }
}
