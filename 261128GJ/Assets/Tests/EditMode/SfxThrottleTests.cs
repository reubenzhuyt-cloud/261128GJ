using ExpeditionAnew.UI.Audio;
using NUnit.Framework;

/// <summary>
/// 按 id 的音效节流：同帧不同 id 都要能响，同 id 仍受最小间隔约束。
/// 纯内存断言，不碰 AudioSource / AudioMixer，也不需要音频设备。
/// </summary>
public sealed class SfxThrottleTests
{
    private const float Interval = 0.06f;

    [Test]
    public void DifferentIdsInSameFrameBothPass()
    {
        var throttle = new SfxThrottle();
        const float now = 10f;

        Assert.That(throttle.CanPlay(SfxId.EnemyKilled, true, now, Interval), Is.True, "击杀音必须放行。");
        throttle.Mark(SfxId.EnemyKilled, now);

        Assert.That(throttle.CanPlay(SfxId.Drop, true, now, Interval), Is.True,
            "同一帧的另一个 id 不能被前一个 id 吞掉。");
    }

    [Test]
    public void SameIdSecondTimeInSameFrameIsRejected()
    {
        var throttle = new SfxThrottle();
        const float now = 10f;

        Assert.That(throttle.CanPlay(SfxId.Hit, true, now, Interval), Is.True);
        throttle.Mark(SfxId.Hit, now);

        Assert.That(throttle.CanPlay(SfxId.Hit, true, now, Interval), Is.False,
            "同 id 在同一帧第二次必须被拒。");
        Assert.That(throttle.CanPlay(SfxId.Hit, true, now + Interval * 0.5f, Interval), Is.False,
            "间隔不足仍然拒绝。");
        Assert.That(throttle.CanPlay(SfxId.Hit, true, now + Interval, Interval), Is.True,
            "刚好到达间隔边界应放行。");
    }

    [Test]
    public void RejectedAttemptDoesNotPushTimestamp()
    {
        var throttle = new SfxThrottle();
        const float now = 10f;
        throttle.Mark(SfxId.Crit, now);

        // 被拒绝的尝试不得刷新时间戳，否则后续播放会被越推越远。
        Assert.That(throttle.CanPlay(SfxId.Crit, true, now + 0.01f, Interval), Is.False);
        Assert.That(throttle.LastPlayed(SfxId.Crit), Is.EqualTo(now));
        Assert.That(throttle.CanPlay(SfxId.Crit, true, now + Interval, Interval), Is.True);
    }

    [Test]
    public void DisabledBlocksEveryId()
    {
        var throttle = new SfxThrottle();
        Assert.That(throttle.CanPlay(SfxId.UiClick, false, 5f, Interval), Is.False, "关闭音效时一律不播。");
        Assert.That(throttle.CanPlay(SfxId.Victory, false, 5f, 0f), Is.False, "间隔为 0 也不放行。");
    }

    [Test]
    public void NeverPlayedIsAllowed()
    {
        var throttle = new SfxThrottle();
        Assert.That(throttle.LastPlayed(SfxId.Descend), Is.EqualTo(float.NegativeInfinity));
        Assert.That(throttle.CanPlay(SfxId.Descend, true, 0f, Interval), Is.True, "首次播放必须放行。");
    }

    [Test]
    public void ResetClearsAllTimestamps()
    {
        var throttle = new SfxThrottle();
        throttle.Mark(SfxId.Defeat, 100f);
        Assert.That(throttle.CanPlay(SfxId.Defeat, true, 100f, Interval), Is.False);

        throttle.Reset();

        Assert.That(throttle.CanPlay(SfxId.Defeat, true, 100f, Interval), Is.True, "Reset 后必须重新可播。");
    }

    [Test]
    public void OutOfRangeIdsDoNotThrow()
    {
        var throttle = new SfxThrottle();
        var tooBig = (SfxId)9999;
        var negative = (SfxId)(-5);

        Assert.DoesNotThrow(() => throttle.CanPlay(tooBig, true, 1f, Interval));
        Assert.DoesNotThrow(() => throttle.CanPlay(negative, true, 1f, Interval));
        Assert.DoesNotThrow(() => throttle.Mark(tooBig, 1f));
    }

    // ------------------------------------------------------------------ 结合战斗映射

    [Test]
    public void KillEventBothSoundsPlayInSameFrame()
    {
        // EnemyKilled 的 primary+secondary 是 (EnemyKilled, Drop)：必须都能响。
        var throttle = new SfxThrottle();
        var (primary, secondary) = CombatSfxMap.For(CombatEventForKill());
        Assert.That(primary, Is.EqualTo(SfxId.EnemyKilled));
        Assert.That(secondary, Is.EqualTo(SfxId.Drop));

        const float now = 3f;
        Assert.That(throttle.CanPlay(primary.Value, true, now, Interval), Is.True);
        throttle.Mark(primary.Value, now);
        Assert.That(throttle.CanPlay(secondary.Value, true, now, Interval), Is.True,
            "击杀本体音与掉落音必须同帧双播。");
    }

    /// <summary>真实事件由 Gameplay 产生，这里只需要「击杀」这个形状，用最小可构造来源。</summary>
    private static ExpeditionAnew.Gameplay.CombatEvent CombatEventForKill()
    {
        // CombatEvent.Create 是 internal，测试程序集没有可见性授权；
        // 改用真实游戏产生一条 EnemyKilled（与 CombatSfxMapTests 同一路径的轻量版）。
        var directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
            "SfxThrottle-" + System.Guid.NewGuid().ToString("N"));
        try
        {
            var rules = UnityEditor.AssetDatabase
                .LoadAssetAtPath<ExpeditionAnew.Data.ExpeditionItemCatalog>(
                    "Assets/Data/Items/ExpeditionItemCatalog.asset")
                .LoadRules(UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.TextAsset>(
                    "Assets/Data/Rules/ExpeditionRules.json"));
            var store = new ExpeditionAnew.Gameplay.ProfileStore(directory, rules);
            var game = new ExpeditionAnew.Gameplay.ExpeditionGame(store.Load(), rules);
            game.Enter();
            var run = game.Profile.run;
            run.enemyHealth = 1;
            run.untilPlayer = 0.2;
            run.untilEnemy = 0.9;
            game.Advance(0.2);

            var events = new System.Collections.Generic.List<ExpeditionAnew.Gameplay.CombatEvent>();
            game.CopyCombatEventsAfter(0, events);
            foreach (var ev in events)
                if (ev.Type == ExpeditionAnew.Gameplay.CombatEventType.EnemyKilled) return ev;

            Assert.Fail("前置：必须产生一条 EnemyKilled 事件。");
            return default;
        }
        finally
        {
            if (System.IO.Directory.Exists(directory)) System.IO.Directory.Delete(directory, true);
        }
    }
}
