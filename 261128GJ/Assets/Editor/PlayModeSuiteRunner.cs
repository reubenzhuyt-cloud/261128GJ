using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace ExpeditionAnew.EditorTools
{
    /// <summary>
    /// 用 TestRunnerApi 跑 PlayMode（或 EditMode）套件，输出一行机器可读汇总，并以退出码汇报。
    ///
    /// 进入 Play Mode 会触发域重载，回调对象随之丢失，所以：
    /// • 回调是 <see cref="ScriptableObject"/> + 静态注册，注册由 <c>[InitializeOnLoadMethod]</c> 在
    ///   每次域加载时补回；
    /// • 结果一旦到位就写 <see cref="SessionState"/>，新域里再写一次报告并退出，避免重复退出。
    ///
    /// 用法：
    /// <code>Unity.exe -batchmode -projectPath ... -executeMethod ExpeditionAnew.EditorTools.PlayModeSuiteRunner.Run</code>
    /// </summary>
    public static class PlayModeSuiteRunner
    {
        private const string DoneKey = "Expedition.Suite.Done";
        private const string ResultKey = "Expedition.Suite.Result";
        private const string ModeKey = "Expedition.Suite.Mode";

        private const string EnvMode = "UI_CHECK_TEST_MODE";
        private const string EnvResultFile = "UI_CHECK_TEST_RESULT";

        private static bool armed;

        [InitializeOnLoadMethod]
        private static void ReArmAfterDomainReload()
        {
            if (armed) return;
            if (string.IsNullOrEmpty(SessionState.GetString(ModeKey, string.Empty))) return;
            Attach();
        }

        /// <summary>PlayMode 套件入口。</summary>
        public static void Run() => Run(TestMode.PlayMode);

        /// <summary>EditMode 套件入口。</summary>
        public static void RunEditMode() => Run(TestMode.EditMode);

        private static void Run(TestMode mode)
        {
            string requested = Environment.GetEnvironmentVariable(EnvMode);
            if (string.Equals(requested, "editmode", StringComparison.OrdinalIgnoreCase)) mode = TestMode.EditMode;
            else if (string.Equals(requested, "playmode", StringComparison.OrdinalIgnoreCase)) mode = TestMode.PlayMode;

            SessionState.SetString(ModeKey, mode.ToString());
            SessionState.SetBool(DoneKey, false);
            Attach();

            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            api.Execute(new ExecutionSettings(new Filter { testMode = mode }));
            Debug.Log("[PlayModeSuiteRunner] started " + mode);
        }

        private static void Attach()
        {
            if (armed) return;
            armed = true;
            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            api.RegisterCallbacks(new Callbacks());
        }

        internal static void Complete(ITestResultAdaptor result)
        {
            if (SessionState.GetBool(DoneKey, false)) return;
            SessionState.SetBool(DoneKey, true);

            string summary = Summarize(result);
            SessionState.SetString(ResultKey, summary);
            WriteResultFile(summary);
            Debug.Log("[PlayModeSuiteRunner] " + summary);
            Console.Out.Write(summary + "\n");
            Console.Out.Flush();

            bool passed = result != null && result.FailCount == 0 && result.PassCount > 0;
            EditorApplication.Exit(passed ? 0 : 1);
        }

        private static string Summarize(ITestResultAdaptor result)
        {
            int pass = result?.PassCount ?? 0;
            int fail = result?.FailCount ?? 0;
            int skip = result?.SkipCount ?? 0;
            int inconclusive = result?.InconclusiveCount ?? 0;
            var failures = new List<string>();
            if (result != null) CollectFailures(result, failures);

            var builder = new StringBuilder();
            builder.Append("UI-CHECK TESTS ").Append(fail == 0 ? "PASS" : "FAIL")
                .Append(" passed=").Append(pass)
                .Append(" failed=").Append(fail)
                .Append(" skipped=").Append(skip)
                .Append(" inconclusive=").Append(inconclusive);
            foreach (var failure in failures) builder.Append("\nUI-CHECK FAILED-TEST ").Append(failure);
            return builder.ToString();
        }

        private static void CollectFailures(ITestResultAdaptor node, List<string> failures)
        {
            if (node.HasChildren)
            {
                foreach (var child in node.Children) CollectFailures(child, failures);
                return;
            }
            if (node.TestStatus != TestStatus.Failed) return;
            string message = string.IsNullOrEmpty(node.Message) ? "(no message)" : node.Message.Replace('\n', ' ');
            failures.Add(node.FullName + " :: " + message);
        }

        private static void WriteResultFile(string summary)
        {
            string path = Environment.GetEnvironmentVariable(EnvResultFile);
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                var directory = System.IO.Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory)) System.IO.Directory.CreateDirectory(directory);
                System.IO.File.WriteAllText(path, summary + Environment.NewLine);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[PlayModeSuiteRunner] cannot write result file: " + ex.Message);
            }
        }

        private sealed class Callbacks : ScriptableObject, ICallbacks
        {
            public void RunStarted(ITestAdaptor testsToRun)
            {
            }

            public void RunFinished(ITestResultAdaptor result) => Complete(result);

            public void TestStarted(ITestAdaptor test)
            {
            }

            public void TestFinished(ITestResultAdaptor result)
            {
            }
        }
    }
}
