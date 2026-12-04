using System;
using UnityEngine;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 一种怪物外观：一个名字 + 一套动画 clip（id 固定为 idle / attack / hit）。
    ///
    /// 名字必须与规则里 <c>enemyPools</c> 使用的怪物名一致，这样「规则说这层出现哥布林鼓手」
    /// 与「画面上是哥布林鼓手」用的是同一个键，不需要额外的 id 映射表。
    /// </summary>
    [Serializable]
    public sealed class MonsterAppearance
    {
        [Tooltip("怪物名，必须与 ExpeditionRules.json 的 enemyPools 条目逐字一致。")]
        public string id;

        [Tooltip("该怪物的动画库，内含 idle / attack / hit 三条 clip。")]
        public SpriteAnimationLibrary library;
    }

    /// <summary>
    /// 怪物外观池：战斗槽位按 <see cref="MonsterPoolMath"/> 抽到的下标从这里取外观。
    ///
    /// 只持有资产引用，不做任何加载；<see cref="BattleStageView"/> 通过
    /// <see cref="SpriteFrameAnimator.SetLibrary"/> 把抽中的库换上去（只改材质与帧序列，
    /// 不实例化任何对象）。
    /// </summary>
    [CreateAssetMenu(menuName = "Expedition/Animation/MonsterAppearanceList", fileName = "MonsterAppearanceList")]
    public sealed class MonsterAppearanceList : ScriptableObject
    {
        [Tooltip("可选外观。空项会被跳过；顺序即抽签下标。")]
        public MonsterAppearance[] appearances;

        /// <summary>有效（非空且带库）的外观数量。</summary>
        public int Count
        {
            get
            {
                if (appearances == null)
                {
                    return 0;
                }

                int count = 0;
                for (int i = 0; i < appearances.Length; i++)
                {
                    if (IsValid(appearances[i]))
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        /// <summary>
        /// 把「第 <paramref name="index"/> 个有效外观」的库取出来。
        /// 池内可能存在空项，所以这里的下标是**压缩后**的下标，与 <see cref="MonsterPoolMath.Pick"/> 的输出一致。
        /// </summary>
        public bool TryGetLibrary(int index, out SpriteAnimationLibrary library)
        {
            library = null;
            if (index < 0 || appearances == null)
            {
                return false;
            }

            int seen = 0;
            for (int i = 0; i < appearances.Length; i++)
            {
                if (!IsValid(appearances[i]))
                {
                    continue;
                }

                if (seen == index)
                {
                    library = appearances[i].library;
                    return true;
                }

                seen++;
            }

            return false;
        }

        /// <summary>第 <paramref name="index"/> 个有效外观的怪物名；越界返回空串。</summary>
        public string IdAt(int index)
        {
            if (index < 0 || appearances == null)
            {
                return string.Empty;
            }

            int seen = 0;
            for (int i = 0; i < appearances.Length; i++)
            {
                if (!IsValid(appearances[i]))
                {
                    continue;
                }

                if (seen == index)
                {
                    return appearances[i].id;
                }

                seen++;
            }

            return string.Empty;
        }

        private static bool IsValid(MonsterAppearance appearance) =>
            appearance != null && !string.IsNullOrEmpty(appearance.id) && appearance.library != null;
    }
}
