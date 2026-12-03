using System;
using System.IO;
using System.Text;
using ExpeditionAnew.Bootstrap;
using ExpeditionAnew.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ExpeditionAnew.EditorTools
{
    /// <summary>
    /// 命令行 UI 验收：打开 <c>ExpeditionPreview</c>、进 Play Mode、依次截取 P1 / P2 顶 / P2 底 / P3 / 世界层，
    /// 然后退出 Play Mode 并以退出码汇报结果。
    ///
    /// 进入 Play Mode 会触发域重载，静态状态随之清空，因此所有进度都存在 <see cref="SessionState"/> 里，
    /// 由 <c>[InitializeOnLoadMethod]</c> 在新域里重新挂上 update 循环接着跑。
    ///
    /// 截图走「专用正交相机 + RenderTexture」而不是 ScreenCapture：画布是 Screen Space - Overlay，
    /// Overlay 直接合成到屏幕，batchmode 下读不到稳定像素；临时切到 Screen Space - Camera 后
    /// 由同一台相机渲染，布局与尺寸都与 Overlay 一致。
    ///
    /// 用法（注意：不要加 <c>-quit</c>，本方法自己调 <c>EditorApplication.Exit</c>）：
    /// <code>Unity.exe -batchmode -projectPath ... -executeMethod ExpeditionAnew.EditorTools.UiScreenshotRunner.Run</code>
    /// </summary>
    public static class UiScreenshotRunner
    {
        private const string ScenePath = "Assets/Scenes/ExpeditionPreview.unity";
        private const string PendingKey = "Expedition.UiScreenshot.Pending";
        private const string OutKey = "Expedition.UiScreenshot.Out";
        private const string StepKey = "Expedition.UiScreenshot.Step";
        private const string WaitKey = "Expedition.UiScreenshot.WaitUntilFrame";
        private const string FailureKey = "Expedition.UiScreenshot.Failure";
        private const string ScrollKey = "Expedition.UiScreenshot.ScrollBottom";
        private const string BootKey = "Expedition.UiScreenshot.BootScheduled";

        private const string EnvOutDir = "UI_CHECK_OUT";
        private const string EnvWidth = "UI_CHECK_WIDTH";
        private const string EnvHeight = "UI_CHECK_HEIGHT";

        private const string DefaultOutDir = @"E:\261128GJ\docs\evidence\ui";

        /// <summary>与设计稿参考分辨率 430×932 同比例，避免横屏比例把纵向布局压扁。</summary>
        private const int DefaultWidth = 720;
        private const int DefaultHeight = 1560;

        /// <summary>进入 Play Mode 后等启动装配走完的帧数。</summary>
        private const int BootFrames = 90;

        /// <summary>切页 / 滚动之后等布局与淡入稳定的帧数。</summary>
        private const int SettleFrames = 20;

        private const int StepLoop = 0;
        private const int StepWaitP2Top = 1;
        private const int StepWaitP2Bottom = 2;
        private const int StepWaitP3 = 3;
        private const int StepWaitWorld = 4;
        private const int StepFinished = 5;
        private const int StepAbort = 9;

        private static bool ticking;

        private static readonly string[] FileNames = { "p1.png", "p2-top.png", "p2-bottom.png", "p3.png", "p1-world.png" };

        /// <summary>世界层截图：包含 3D 世界（cullingMask = Everything），用于验收玩家实际看到的战斗画面。</summary>
        private const string WorldFileName = "p1-world.png";

        [InitializeOnLoadMethod]
        private static void ReArmAfterDomainReload()
        {
            if (!SessionState.GetBool(PendingKey, false)) return;
            Attach();
        }

        /// <summary>命令行入口。</summary>
        public static void Run()
        {
            string outDir = Environment.GetEnvironmentVariable(EnvOutDir);
            if (string.IsNullOrEmpty(outDir)) outDir = DefaultOutDir;
            Directory.CreateDirectory(outDir);

            // 上一次失败留下的 PNG 不能冒充本次结果。
            foreach (var name in FileNames)
            {
                string stale = Path.Combine(outDir, name);
                if (File.Exists(stale)) File.Delete(stale);
            }

            SessionState.SetString(OutKey, outDir);
            SessionState.SetInt(StepKey, StepLoop);
            SessionState.SetString(FailureKey, string.Empty);
            SessionState.SetBool(ScrollKey, false);
            SessionState.SetBool(BootKey, false);
            SessionState.SetBool(PendingKey, true);

            Log("opening " + ScenePath);
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                Fail("cannot open " + ScenePath);
                Finish(1, outDir, "cannot open scene");
                return;
            }

            // 初始化后会真正进入 Play Mode；先让 update 循环接管。
            SessionState.SetString(WaitKey, "0");
            Attach();
            EditorApplication.isPlaying = true;
        }

        private static void Attach()
        {
            if (ticking) return;
            ticking = true;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        private static void Detach()
        {
            EditorApplication.update -= Tick;
            ticking = false;
        }

        private static void Tick()
        {
            int step = SessionState.GetInt(StepKey, StepLoop);
            long waitUntil = long.Parse(SessionState.GetString(WaitKey, "0"));

            if (step == StepAbort)
            {
                ExitNow();
                return;
            }

            if (step == StepFinished)
            {
                if (!EditorApplication.isPlaying && !EditorApplication.isPlayingOrWillChangePlaymode) ExitNow();
                return;
            }

            if (!EditorApplication.isPlaying)
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                // Play Mode 意外退出（或还没进去）：只在已经有推进的情况下报失败。
                if (step > StepLoop) Fail("play mode ended before capture finished");
                return;
            }

            if (Time.frameCount < waitUntil) return;

            switch (step)
            {
                case StepLoop:
                    if (!Bootstrapped())
                    {
                        if (Time.frameCount > waitUntil + BootFrames * 5)
                            Fail("boot timeout: no GameBootstrapper after play mode start");
                        return;
                    }
                    if (!SessionState.GetBool(BootKey, false))
                    {
                        // 刚进入 Play Mode：先让启动装配、首次刷新与页面淡入跑完再截。
                        SessionState.SetBool(BootKey, true);
                        SessionState.SetString(WaitKey, (Time.frameCount + BootFrames).ToString());
                        return;
                    }
                    if (!PageSettled(0)) return;
                    Canvas.ForceUpdateCanvases();
                    if (!Capture("p1.png", out string p1Error)) { Fail(p1Error); return; }
                    RequestPage(1, StepWaitP2Top);
                    return;

                case StepWaitP2Top:
                    if (!PageSettled(1)) return;
                    if (!Capture("p2-top.png", out string topError)) { Fail(topError); return; }
                    SessionState.SetBool(ScrollKey, true);
                    RequestPage(1, StepWaitP2Bottom);
                    return;

                case StepWaitP2Bottom:
                    if (!PageSettled(1)) return;
                    if (!Capture("p2-bottom.png", out string bottomError)) { Fail(bottomError); return; }
                    SessionState.SetBool(ScrollKey, false);
                    RequestPage(2, StepWaitP3);
                    return;

                case StepWaitP3:
                    if (!PageSettled(2)) return;
                    if (!Capture("p3.png", out string p3Error)) { Fail(p3Error); return; }
                    // 回到 P1 再拍世界层：世界根按页切换，只有在 P1 页时战斗物件才是激活的。
                    RequestPage(0, StepWaitWorld);
                    return;

                case StepWaitWorld:
                    if (!PageSettled(0)) return;
                    if (!CaptureWorld(WorldFileName, out string worldError)) { Fail(worldError); return; }
                    Advance(StepFinished);
                    Log("captures complete");
                    EditorApplication.isPlaying = false;
                    return;
            }
        }

        /// <summary>目标页是否已经是当前页、且它的 CanvasGroup 已经淡入到不透明。</summary>
        private static bool PageSettled(int page)
        {
            var pager = Find<PagePager>();
            if (pager && pager.CurrentPage != page) return false;

            Component view = page switch
            {
                0 => Find<P1View>(),
                1 => Find<P2View>(),
                _ => Find<P3View>()
            };
            if (!view) return false;

            var group = view.GetComponent<CanvasGroup>();
            return !group || group.alpha >= 0.999f;
        }

        private static void RequestPage(int index, int nextStep)
        {
            // Bootstrap 每次刷新走到 P2 都会把滚动复位到顶部，所以这里在截取前重新钉一次。
            ApplyScrollState();
            var pager = Find<PagePager>();
            if (!pager)
            {
                Fail("no PagePager in scene");
                return;
            }
            pager.GoTo(index, false);
            Canvas.ForceUpdateCanvases();
            Advance(nextStep);
        }

        /// <summary>P2 是否要滚到底。写的是真实 ScrollRect，随后几帧的刷新会把它复位，由 Capture 前再钉一次。</summary>
        private static void ApplyScrollState()
        {
            var scroll = FindScroll();
            if (!scroll) return;
            scroll.verticalNormalizedPosition = SessionState.GetBool(ScrollKey, false) ? 0f : 1f;
        }

        private static void Advance(int step)
        {
            SessionState.SetInt(StepKey, step);
            SessionState.SetString(WaitKey, (Time.frameCount + SettleFrames).ToString());
        }

        private static bool Bootstrapped() => Find<GameBootstrapper>() != null;

        private static T Find<T>() where T : Object
        {
#if UNITY_2022_2_OR_NEWER
            return Object.FindAnyObjectByType<T>(FindObjectsInactive.Include);
#else
            return Object.FindFirstObjectByType<T>(FindObjectsInactive.Include);
#endif
        }

        /// <summary>P2View 的 ScrollRect 是私有序列化字段；用 SerializedObject 读，避免为验收改运行时 API。</summary>
        private static ScrollRect FindScroll()
        {
            var view = Find<P2View>();
            if (!view) return null;
            var serialized = new SerializedObject(view);
            if (serialized.FindProperty("scroll")?.objectReferenceValue is ScrollRect declared) return declared;
            return view.GetComponentInChildren<ScrollRect>(true);
        }

        private static bool Capture(string fileName, out string error)
        {
            error = null;
            // 只认屏幕空间的主 UI 画布：场景里还有 HeroBar 这类 World Space Canvas，
            // 任意 Canvas 都可能被选中，选错就会把血条当成整页 UI 拍下来。
            var canvas = FindUiCanvas();
            if (!canvas)
            {
                error = "no screen-space UI Canvas in scene";
                return false;
            }

            // 截图前最后一刻再钉一次滚动位置，避免被这一帧的刷新复位。
            ApplyScrollState();
            Canvas.ForceUpdateCanvases();

            int width = ReadIntEnv(EnvWidth, DefaultWidth);
            int height = ReadIntEnv(EnvHeight, DefaultHeight);
            string outDir = SessionState.GetString(OutKey, DefaultOutDir);
            string path = Path.Combine(outDir, fileName);

            var mode = canvas.renderMode;
            var worldCamera = canvas.worldCamera;
            var planeDistance = canvas.planeDistance;
            Camera camera = null;
            RenderTexture target = null;
            Texture2D texture = null;
            GameObject worldRoot = null;
            bool worldWasActive = false;

            try
            {
                camera = CreateCamera(width, height, canvas.gameObject.layer);
                target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
                camera.targetTexture = target;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1f;

                // Canvas 与世界几何同在 layer 0，纯 cullingMask 分不开；把世界根临时关掉，
                // 只拍 UI，否则 3D 物件会被这张 UI 截图一起渲染进来（p1.png 的孤立杂点即此）。
                worldRoot = FindWorldRoot();
                if (worldRoot)
                {
                    worldWasActive = worldRoot.activeSelf;
                    worldRoot.SetActive(false);
                }

                Canvas.ForceUpdateCanvases();
                camera.Render();

                RenderTexture.active = target;
                texture = new Texture2D(width, height, TextureFormat.RGB24, false);
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                texture.Apply();
            }
            catch (Exception ex)
            {
                error = "capture failed: " + ex.Message;
                return false;
            }
            finally
            {
                RenderTexture.active = null;
                if (worldRoot) worldRoot.SetActive(worldWasActive);
                if (camera) camera.targetTexture = null;
                if (target) RenderTexture.ReleaseTemporary(target);
                if (camera) Object.DestroyImmediate(camera.gameObject);
                canvas.renderMode = mode;
                canvas.worldCamera = worldCamera;
                canvas.planeDistance = planeDistance;
            }

            if (!texture)
            {
                error = "capture produced no texture";
                return false;
            }

            try
            {
                File.WriteAllBytes(path, texture.EncodeToPNG());
            }
            catch (Exception ex)
            {
                error = "write failed: " + ex.Message;
                return false;
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }

            Log("saved " + path);
            return true;
        }

        /// <summary>
        /// 世界层截图：复制 <see cref="Camera.main"/> 的投影/位置/旋转/背景色，但把 cullingMask 设为
        /// Everything，渲染到同一尺寸的 RenderTexture 再读回。只在 Play Mode 且 P1 世界根激活时调用，
        /// 得到的就是「玩家实际看到的战斗画面」。
        /// </summary>
        private static bool CaptureWorld(string fileName, out string error)
        {
            error = null;
            var main = Camera.main;
            if (!main)
            {
                Debug.LogWarning("[UiScreenshotRunner] 没有 Camera.main，跳过世界层截图 " + fileName);
                return true;
            }

            int width = ReadIntEnv(EnvWidth, DefaultWidth);
            int height = ReadIntEnv(EnvHeight, DefaultHeight);
            string outDir = SessionState.GetString(OutKey, DefaultOutDir);
            string path = Path.Combine(outDir, fileName);

            RenderTexture target = null;
            Texture2D texture = null;
            try
            {
                target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
                // 主相机若本来渲到某张 RT（例如 inspector 用的 IconInspect），临时挂到我们的目标上，拍完还原。
                var previousTarget = main.targetTexture;
                var cullingMask = main.cullingMask;
                var clearFlags = main.clearFlags;
                var background = main.backgroundColor;
                try
                {
                    // 只换渲染目标与剔除掩码：投影/位置/旋转/近远裁剪/视野全部沿用 Camera.main，
                    // 因此这一张就是「玩家实际看到的画面」，而不是另一套凭空摆的机位。
                    main.targetTexture = target;
                    main.cullingMask = ~0;
                    main.clearFlags = CameraClearFlags.SolidColor;
                    main.backgroundColor = background;
                    main.Render();

                    RenderTexture.active = target;
                    texture = new Texture2D(width, height, TextureFormat.RGB24, false);
                    texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                    texture.Apply();
                }
                finally
                {
                    main.targetTexture = previousTarget;
                    main.cullingMask = cullingMask;
                    main.clearFlags = clearFlags;
                    main.backgroundColor = background;
                }
            }
            catch (Exception ex)
            {
                error = "world capture failed: " + ex.Message;
                return false;
            }
            finally
            {
                RenderTexture.active = null;
                if (target) RenderTexture.ReleaseTemporary(target);
            }

            if (!texture)
            {
                error = "world capture produced no texture";
                return false;
            }

            try
            {
                File.WriteAllBytes(path, texture.EncodeToPNG());
            }
            catch (Exception ex)
            {
                error = "world write failed: " + ex.Message;
                return false;
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }

            Log("saved world " + path);
            return true;
        }

        /// <summary>
        /// 世界根（<c>Game</c>）：UI 截图必须把它临时关掉，否则 3D 物件会和 Canvas 一起进图。
        /// 只按层级根下的固定名字定位，不做全场景搜索。
        /// </summary>
        private static GameObject FindWorldRoot()
        {
            var canvas = FindUiCanvas();
            if (!canvas) return null;
            var root = canvas.transform.root;
            var game = root ? root.Find("Game") : null;
            return game ? game.gameObject : null;
        }

        /// <summary>
        /// 找屏幕空间的主 UI 画布。场景里还有 HeroBar 这类 World Space Canvas，
        /// 任意取一个 Canvas 会拍到错误目标（曾因此把血条当成整页 UI 截下来）。
        /// </summary>
        private static Canvas FindUiCanvas()
        {
            var all = Find<Canvas>();
            if (all && all.renderMode != RenderMode.WorldSpace) return all;

            foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!canvas) continue;
                if (canvas.renderMode == RenderMode.WorldSpace) continue;
                if (!canvas.isRootCanvas) continue;
                return canvas;
            }

            return null;
        }

        private static Camera CreateCamera(int width, int height, int layer)        {
            var host = new GameObject("UiCheckCamera") { layer = layer };
            var camera = host.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            camera.orthographic = true;
            // 正交高度取画面高度的一半，画布 1:1 铺满渲染目标，布局与 Overlay 完全一致。
            camera.orthographicSize = height / 2f;
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = 10f;
            camera.cullingMask = 1 << layer;
            camera.allowHDR = false;
            camera.allowMSAA = false;
            camera.aspect = (float)width / height;
            return camera;
        }

        private static int ReadIntEnv(string key, int fallback) =>
            int.TryParse(Environment.GetEnvironmentVariable(key), out int value) && value > 0 ? value : fallback;

        private static void Fail(string reason)
        {
            SessionState.SetString(FailureKey, reason);
            Log("FAILED: " + reason);
            Advance(StepAbort);
            if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
        }

        private static void ExitNow()
        {
            Detach();
            string failure = SessionState.GetString(FailureKey, string.Empty);
            SessionState.SetBool(PendingKey, false);
            SessionState.EraseInt(StepKey);
            SessionState.EraseString(WaitKey);
            SessionState.EraseBool(ScrollKey);
            SessionState.EraseBool(BootKey);
            Finish(string.IsNullOrEmpty(failure) ? 0 : 1,
                SessionState.GetString(OutKey, DefaultOutDir), failure);
        }

        private static void Finish(int exitCode, string outDir, string failure)
        {
            var builder = new StringBuilder();
            builder.Append("UI-CHECK ").Append(exitCode == 0 ? "PASS" : "FAIL").Append('\n');
            builder.Append("UI-CHECK out-dir ").Append(outDir).Append('\n');
            if (!string.IsNullOrEmpty(failure)) builder.Append("UI-CHECK error ").Append(failure).Append('\n');
            foreach (var name in FileNames)
            {
                string file = Path.Combine(outDir, name);
                builder.Append("UI-CHECK png ").Append(name).Append(' ')
                    .Append(File.Exists(file) ? "ok" : "missing").Append('\n');
            }

            string report = builder.ToString();
            Debug.Log(report);
            Console.Out.Write(report);
            Console.Out.Flush();
            EditorApplication.Exit(exitCode);
        }

        private static void Log(string message) => Debug.Log("[UiScreenshotRunner] " + message);
    }
}
