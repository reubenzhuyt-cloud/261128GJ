using System;
using System.Collections.Generic;
using UnityEngine;

namespace ExpeditionAnew.Data
{
    /// <summary>
    /// 日志分类。用 <see cref="FlagsAttribute"/> 叠成一个位掩码，开关只需一个字段。
    /// 新增分类时补在 <see cref="All"/> 里，否则默认值算不到它。
    /// </summary>
    [Flags]
    public enum LogCategory
    {
        None = 0,
        Combat = 1 << 0,
        Run = 1 << 1,
        Save = 1 << 2,
        UI = 1 << 3,
        World = 1 << 4,
        Animation = 1 << 5,
        All = Combat | Run | Save | UI | World | Animation
    }

    /// <summary>
    /// 全项目唯一的运行期日志入口。默认只开 <see cref="LogCategory.Combat"/>，其余分类静音；
    /// <see cref="MasterEnabled"/> 是总闸，关掉后连 <see cref="WarnAlways"/> / <see cref="Error"/> 都不输出。
    ///
    /// 为什么落在 Data 层：UI / Gameplay / Bootstrap 三层都要用它，而 Core 禁止 <c>UnityEngine.*</c>
    /// （本类依赖 <c>Debug</c> 与 <c>Time.frameCount</c>）。Data 已引用 Core 且允许 UnityEngine，
    /// 是三层共用的最底层位置。
    ///
    /// 输出格式统一为 <c>[分类][#序号] 正文</c>，方便 Console 里按 <c>[Combat]</c> 过滤。
    /// 同一帧内重复的同一 key 只打一行，并附 <c>(×N)</c>，防止逐帧刷屏。
    /// </summary>
    public static class GameLog
    {
        /// <summary>出厂默认：只有战斗分类打开。</summary>
        public const LogCategory DefaultCategories = LogCategory.Combat;

        private const int MaxTrackedKeys = 512;

        private struct Throttle
        {
            public int Frame;
            public int Repeats;
        }

        private static readonly Dictionary<string, Throttle> Throttles = new(StringComparer.Ordinal);
        private static long sequence;

        /// <summary>总开关。关闭后任何分类（含警告/错误）都不输出。</summary>
        public static bool MasterEnabled { get; private set; } = true;

        /// <summary>当前打开的位掩码。</summary>
        public static LogCategory EnabledCategories { get; private set; } = DefaultCategories;

        /// <summary>直接设定总闸与位掩码（测试/运行时改档共用）。</summary>
        public static void Configure(bool masterEnabled, LogCategory categories)
        {
            MasterEnabled = masterEnabled;
            EnabledCategories = categories & LogCategory.All;
            Throttles.Clear();
        }

        /// <summary>按资产注入；资产为空时回落到出厂默认（Combat 开、其余关）。</summary>
        public static void Apply(GameLogSettings settings)
        {
            if (!settings)
            {
                Reset();
                return;
            }

            Configure(settings.MasterEnabled, settings.Categories);
        }

        public static void Reset() => Configure(true, DefaultCategories);

        public static bool IsEnabled(LogCategory category) =>
            MasterEnabled && category != LogCategory.None && (EnabledCategories & category) != 0;

        // ------------------------------------------------------------------ 通用入口

        public static void Log(LogCategory category, string message) => Write(category, LogType.Log, message, false, -1);

        public static void Log(LogCategory category, long sequenceNumber, string message) =>
            Write(category, LogType.Log, message, false, sequenceNumber);

        /// <summary>受分类开关约束的警告：只在对应分类打开时出现。</summary>
        public static void Warn(LogCategory category, string message) =>
            Write(category, LogType.Warning, message, false, -1);

        /// <summary>
        /// 真正需要人看见的警告（接线缺失、存档失败、异常）：不受分类开关约束，只受总闸约束。
        /// </summary>
        public static void WarnAlways(LogCategory category, string message) =>
            Write(category, LogType.Warning, message, true, -1);

        /// <summary>错误始终输出（仍受总闸约束），并带分类前缀。</summary>
        public static void Error(LogCategory category, string message) =>
            Write(category, LogType.Error, message, true, -1);

        // ------------------------------------------------------------------ 分类快捷方式

        public static void Combat(string message) => Log(LogCategory.Combat, message);

        public static void Combat(long sequenceNumber, string message) => Log(LogCategory.Combat, sequenceNumber, message);

        public static void Run(string message) => Log(LogCategory.Run, message);

        public static void Save(string message) => Log(LogCategory.Save, message);

        public static void Ui(string message) => Log(LogCategory.UI, message);

        public static void World(string message) => Log(LogCategory.World, message);

        public static void Animation(string message) => Log(LogCategory.Animation, message);

        // ------------------------------------------------------------------ 内部

        private static void Write(LogCategory category, LogType type, string message, bool alwaysVisible,
            long sequenceOverride)
        {
            bool visible = alwaysVisible ? MasterEnabled : IsEnabled(category);
            if (!visible) return;

            long seq = sequenceOverride >= 0 ? sequenceOverride : ++sequence;
            string text = message ?? string.Empty;
            string key = ((int)category).ToString() + "|" + (int)type + "|" + text;

            int frame = Time.frameCount;
            if (Throttles.Count > MaxTrackedKeys) Throttles.Clear();

            if (Throttles.TryGetValue(key, out var throttle))
            {
                if (throttle.Frame == frame)
                {
                    throttle.Repeats++;
                    Throttles[key] = throttle;
                    return;
                }

                if (throttle.Repeats > 0) text = $"{text} (×{throttle.Repeats + 1})";
            }

            Throttles[key] = new Throttle { Frame = frame, Repeats = 0 };

            string line = $"[{category}][#{seq:0000}] {text}";
            switch (type)
            {
                case LogType.Error:
                    Debug.LogError(line);
                    break;
                case LogType.Warning:
                    Debug.LogWarning(line);
                    break;
                default:
                    Debug.Log(line);
                    break;
            }
        }
    }
}
