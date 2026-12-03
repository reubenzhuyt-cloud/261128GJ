using ExpeditionAnew.Data;
using NUnit.Framework;

/// <summary>
/// 日志门面：分类位掩码、总闸、节流。全部是纯内存断言，不依赖场景，也不捕获真实 Console。
/// </summary>
public sealed class GameLogTests
{
    [TearDown]
    public void Restore() => GameLog.Reset();

    [Test]
    public void DefaultOnlyEnablesCombat()
    {
        GameLog.Reset();
        Assert.That(GameLog.IsEnabled(LogCategory.Combat), Is.True, "默认必须开战斗日志。");
        Assert.That(GameLog.IsEnabled(LogCategory.Run), Is.False, "默认关运行日志。");
        Assert.That(GameLog.IsEnabled(LogCategory.Save), Is.False, "默认关存档日志。");
        Assert.That(GameLog.IsEnabled(LogCategory.UI), Is.False, "默认关 UI 日志。");
        Assert.That(GameLog.IsEnabled(LogCategory.World), Is.False, "默认关世界日志。");
        Assert.That(GameLog.IsEnabled(LogCategory.Animation), Is.False, "默认关动画日志。");
    }

    [Test]
    public void MasterSwitchSilencesEverything()
    {
        GameLog.Configure(false, LogCategory.All);
        Assert.That(GameLog.IsEnabled(LogCategory.Combat), Is.False);
        Assert.That(GameLog.IsEnabled(LogCategory.UI), Is.False);
        Assert.That(GameLog.MasterEnabled, Is.False);
    }

    [Test]
    public void CategoriesAreIndependentBits()
    {
        GameLog.Configure(true, LogCategory.UI | LogCategory.Save);
        Assert.That(GameLog.IsEnabled(LogCategory.UI), Is.True);
        Assert.That(GameLog.IsEnabled(LogCategory.Save), Is.True);
        Assert.That(GameLog.IsEnabled(LogCategory.Combat), Is.False);
        Assert.That(GameLog.IsEnabled(LogCategory.World), Is.False);
    }

    [Test]
    public void NoneIsNeverEnabled()
    {
        GameLog.Configure(true, LogCategory.All);
        Assert.That(GameLog.IsEnabled(LogCategory.None), Is.False, "None 不是可打开的分类。");
    }

    [Test]
    public void ConfigureMasksOutUnknownBits()
    {
        GameLog.Configure(true, (LogCategory)0x4000);
        Assert.That(GameLog.EnabledCategories, Is.EqualTo(LogCategory.None), "未知位必须被掩掉。");
    }

    [Test]
    public void SettingsAssetDefaultsMatchFactoryDefaults()
    {
        var settings = UnityEngine.ScriptableObject.CreateInstance<GameLogSettings>();
        try
        {
            Assert.That(settings.MasterEnabled, Is.True, "资产默认总闸开。");
            Assert.That(settings.Categories, Is.EqualTo(LogCategory.Combat), "资产默认只开战斗。");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(settings);
        }
    }

    [Test]
    public void NullSettingsFallsBackToFactoryDefaults()
    {
        GameLog.Configure(false, LogCategory.All);
        GameLog.Apply(null);
        Assert.That(GameLog.MasterEnabled, Is.True);
        Assert.That(GameLog.EnabledCategories, Is.EqualTo(LogCategory.Combat));
    }

    [Test]
    public void AllCoversEveryNamedCategory()
    {
        var names = new[]
        {
            LogCategory.Combat, LogCategory.Run, LogCategory.Save,
            LogCategory.UI, LogCategory.World, LogCategory.Animation
        };

        foreach (var name in names)
            Assert.That((LogCategory.All & name), Is.EqualTo(name), $"{name} 必须包含在 All 里。");
    }
}
