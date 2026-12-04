using System;

namespace ExpeditionAnew.Gameplay
{
    /// <summary>
    /// 一次战斗节拍里发生的事。UI 只消费这些事件，不再靠快照前后 diff 猜发生了什么。
    /// </summary>
    public enum CombatEventType
    {
        /// <summary>一趟远征开始（含中途重开）。</summary>
        RunStarted = 0,

        /// <summary>进入一个房间并刷出怪物。</summary>
        EncounterStarted = 1,

        /// <summary>主角命中当前目标。<see cref="CombatEvent.Killed"/> 为真时这一击是致命击。</summary>
        HeroAttacked = 2,

        /// <summary>房间内存活怪物在同一节拍内合计造成的伤害。</summary>
        EnemyAttacked = 3,

        /// <summary>某只怪死亡。<see cref="CombatEvent.TargetIndex"/> 是它死亡前的下标。</summary>
        EnemyKilled = 4,

        /// <summary>房间内所有怪已清空。</summary>
        RoomCleared = 5,

        /// <summary>抵达首领门后并转入下一层。</summary>
        Descended = 6,

        /// <summary>首领已击败，停在门后等待选择。</summary>
        AtGate = 7,

        /// <summary>一趟远征结束（撤离 / 失败 / 18:00 归途）。</summary>
        Settled = 8,

        /// <summary>
        /// 生命泉被饮用（房间之间自动回血时消耗一瓶）。
        /// <see cref="CombatEvent.Damage"/> 是这次回血的总量；UI 据此播主角喝药动画。
        /// </summary>
        PotionUsed = 9
    }

    /// <summary>
    /// 不可变战斗事件。序号在单次 <see cref="ExpeditionGame"/> 生命周期内单调递增，
    /// UI 用游标按序消费，因此「同一帧内发生了两次攻击」不会被压成一次表现。
    /// </summary>
    public readonly struct CombatEvent
    {
        public readonly long Sequence;
        public readonly CombatEventType Type;

        /// <summary>受影响/死亡的怪物下标；与事件无关时为 -1。</summary>
        public readonly int TargetIndex;

        public readonly int Damage;
        public readonly bool Crit;
        public readonly bool Killed;

        /// <summary>该节拍结算时房间内存活的怪物数量。</summary>
        public readonly int AliveCount;

        public readonly int EnemyCount;
        public readonly int EnemyHp;
        public readonly int EnemyMaxHp;
        public readonly int HeroHp;
        public readonly int HeroMaxHp;
        public readonly int Room;
        public readonly int Depth;

        /// <summary>产生此事件时的当前目标游标：UI 用它把「怪物下标」换算成可见槽位号。</summary>
        public readonly int EnemyIndex;

        public readonly string RoomName;
        public readonly string Detail;

        private CombatEvent(long sequence, CombatEventType type, int targetIndex, int damage, bool crit, bool killed,
            int aliveCount, int enemyCount, int enemyHp, int enemyMaxHp, int heroHp, int heroMaxHp, int room, int depth,
            int enemyIndex, string roomName, string detail)
        {
            Sequence = sequence;
            Type = type;
            TargetIndex = targetIndex;
            Damage = damage;
            Crit = crit;
            Killed = killed;
            AliveCount = aliveCount;
            EnemyCount = enemyCount;
            EnemyHp = enemyHp;
            EnemyMaxHp = enemyMaxHp;
            HeroHp = heroHp;
            HeroMaxHp = heroMaxHp;
            Room = room;
            Depth = depth;
            EnemyIndex = enemyIndex;
            RoomName = roomName;
            Detail = detail;
        }

        internal static CombatEvent Create(long sequence, CombatEventType type, int targetIndex, int damage, bool crit,
            bool killed, int aliveCount, int enemyCount, int enemyHp, int enemyMaxHp, int heroHp, int heroMaxHp, int room,
            int depth, int enemyIndex, string roomName, string detail) =>
            new(sequence, type, targetIndex, damage, crit, killed, aliveCount, enemyCount, enemyHp, enemyMaxHp, heroHp,
                heroMaxHp, room, depth, enemyIndex, roomName, detail);
    }
}
