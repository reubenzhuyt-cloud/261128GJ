using System;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ExpeditionAnew.EditorTools
{
    /// <summary>
    /// 编译探针：batchmode 下确认项目脚本编译到 0 error。
    /// 命令行入口在工程完成导入与编译后才会执行，因此这里等编译状态归零，再用
    /// <see cref="EditorUtility.scriptCompilationFailed"/> 判定，任何编译错误都非零退出。
    /// <c>tools/ui-check.ps1</c> 的 compile 阶段调用它。
    /// </summary>
    public static class CompileProbe
    {
        private const int Attempts = 240;
        private const int SleepMs = 500;

        /// <summary>命令行入口：编译干净则退出码 0。</summary>
        public static void Run()
        {
            bool failed = false;
            string reason = null;
            try
            {
                WaitUntilIdle();
                failed = EditorUtility.scriptCompilationFailed;
                if (failed) reason = "EditorUtility.scriptCompilationFailed == true";
            }
            catch (Exception ex)
            {
                failed = true;
                reason = ex.GetType().Name + ": " + ex.Message;
            }

            var builder = new StringBuilder();
            builder.Append("UI-CHECK COMPILE ").Append(failed ? "FAIL" : "PASS");
            if (!string.IsNullOrEmpty(reason)) builder.Append(" reason=").Append(reason);
            string report = builder.ToString();

            Debug.Log(report);
            Console.Out.Write(report + "\n");
            Console.Out.Flush();
            Exit(failed ? 1 : 0);
        }

        private static void WaitUntilIdle()
        {
            for (int i = 0; i < Attempts; i++)
            {
                if (!EditorApplication.isCompiling && !EditorApplication.isUpdating) return;
                System.Threading.Thread.Sleep(SleepMs);
            }
            throw new TimeoutException("editor still compiling after " + Attempts * SleepMs + " ms");
        }

        private static void Exit(int code)
        {
            if (Application.isBatchMode) EditorApplication.Exit(code);
            else if (code != 0) throw new InvalidOperationException("scripts failed to compile");
        }
    }
}
