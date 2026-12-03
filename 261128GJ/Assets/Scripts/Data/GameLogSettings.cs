using UnityEngine;

namespace ExpeditionAnew.Data
{
    /// <summary>
    /// 日志开关资产。Bootstrap 在 <c>GameBootstrapper</c> 上以 <see cref="SerializeField"/> 注入，
    /// 启动时 <see cref="GameLog.Apply"/> 一次。改分类开关不需要改代码，只改这份资产。
    ///
    /// 出厂默认值写在字段上：总闸开、只有 <see cref="LogCategory.Combat"/> 打开。
    /// </summary>
    [CreateAssetMenu(menuName = "Expedition/Game Log Settings", fileName = "GameLogSettings")]
    public sealed class GameLogSettings : ScriptableObject
    {
        [Tooltip("总开关。关闭后任何分类（含警告/错误）都不输出。")]
        [SerializeField] private bool masterEnabled = true;

        [Tooltip("打开哪些分类。位掩码，Inspector 里可多选。默认只开战斗。")]
        [SerializeField] private LogCategory categories = LogCategory.Combat;

        public bool MasterEnabled => masterEnabled;

        public LogCategory Categories => categories & LogCategory.All;
    }
}
