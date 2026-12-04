using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace ExpeditionAnew.Rendering
{
    // 场景湖泊的「水面倒影」渲染特性。
    //
    // 做法：不用镜像相机，而是在两个世界精灵 shader 里加一个专用 LightMode = "ExpeditionMirror"
    // 的 pass：顶点着色器把世界坐标按水面 y 镜像后再投影，于是整个「水面以上」的场景
    // 被画进一张预建的反射 RenderTexture。水面材质（Water2D.shader）采样这张 RT 做像素量化 +
    // 波形扰动。镜像相机那套要做投影矩阵 / UV 翻转补偿、还要处理单面 quad 剔面，
    // 这里全部绕开：视图矩阵原样使用主相机，镜像只在顶点里发生。
    //
    // 该特性只服务游戏相机：SceneView / Preview / 任何渲染到 targetTexture 的相机（如
    // 图标相机 IconCamera）一律跳过，避免把反射 RT 画出不该有的内容。
    public sealed class WaterReflectionFeature : ScriptableRendererFeature
    {
        // 哪些层的物体要进倒影。由场景把「水面以上」的精灵挪到专用层来驱动，
        // 代码里不写死任何 layer 索引。
        [SerializeField]
        private LayerMask reflectLayers = 0;

        // 预建的反射 RenderTexture 资产。**绝不在这里 new**：
        // 缺引用就 LogError 并跳过，不静默补建（AGENTS.md §9）。
        //
        // 尺寸说明：本 pass 在主相机的 Render Graph 里绑定它做附件，投影矩阵仍是主相机的，
        // 内容按 NDC 铺满整张 RT，所以分辨率不同也不会错位；但建议与游戏视口同宽高比
        // （当前 384×832 竖屏），否则像素量化网格（水面材质的 _PixelRes）会与屏幕像素不同尺度。
        [SerializeField]
        private RenderTexture reflectionTexture;

        // 固定在水面 / 透明物之前渲染，保证水面材质采样时 RT 已经写好。
        // 仍暴露成可序列化字段以便 Inspector 里确认，但 Create() 会强制回这个值。
        [SerializeField]
        private RenderPassEvent renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;

        // SceneView 里要不要画倒影。默认关掉：SceneView 的光照 / 相机与游戏相机不同，
        // 倒影在编辑视图里通常是干扰。只在 AddRenderPasses 里判断，不影响游戏相机。
        [SerializeField]
        private bool disableInSceneView = true;

        private WaterReflectionPass m_Pass;

        // 缺引用 / 配置错误只报一次（AddRenderPasses 每帧每相机都会进来，逐帧 LogError 会刷屏）。
        private bool m_LoggedMissingTexture;
        private bool m_LoggedDepthBuffer;

        public override void Create()
        {
            // 事件被误改回别的值时拉回固定值：该 pass 依赖「透明物之前」这个时机。
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;

            if (m_Pass == null)
                m_Pass = new WaterReflectionPass();

            m_Pass.renderPassEvent = renderPassEvent;
            m_Pass.ReflectLayers = reflectLayers;
            m_Pass.ReflectionTexture = reflectionTexture;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            // 只服务游戏相机。SceneView / Preview / 反射探针等一律跳过——
            // 它同时覆盖了下面的 disableInSceneView：SceneView 的 cameraType 不是 Game。
            if (renderingData.cameraData.cameraType != CameraType.Game)
                return;

            // 渲染到 targetTexture 的相机（IconCamera、截图相机）也会以 Game 类型出现，
            // 它们绝不能触发世界倒影 pass。
            if (renderingData.cameraData.targetTexture != null)
                return;

            // 防御性再判一次 SceneView（万一将来 URP 把 SceneView 报成 Game）。
            if (disableInSceneView && renderingData.cameraData.isSceneViewCamera)
                return;

            // 相机门控读场景侧的水面宿主，而不是本资产的序列化引用：
            // ScriptableRendererFeature 是 PC_Renderer.asset 的 sub-asset，
            // 资产指向场景对象的引用**存不下来**（落盘只会得到 fileID: 0），
            // 所以相机引用只能由场景里的 WaterMirrorSource 持有，这里读它的静态门控。
            Camera gate = WaterMirrorSource.ActiveCamera;
            if (gate == null)
                return; // 场景没有水面（或还没启用）→ 静默跳过，不是配置错误

            // 多台 Game 相机同帧写同一张 RT 会互相覆写，倒影内容取决于 pass 顺序，
            // 因此必须精确匹配那一台。
            if (renderingData.cameraData.camera != gate)
                return;

            if (reflectionTexture == null)
            {
                if (!m_LoggedMissingTexture)
                {
                    m_LoggedMissingTexture = true;
                    Debug.LogError(
                        "[WaterReflectionFeature] reflectionTexture 未引用预建的 RenderTexture 资产，" +
                        "水面倒影 pass 已跳过。请在 Renderer 资产里填入反射 RT（不要运行时创建）。",
                        this);
                }
                return;
            }

            m_LoggedMissingTexture = false;

            // 反射 RT 必须**不带深度缓冲**：Render Graph 导入 RT 时用 depthStencilFormat 判颜色/深度，
            // 带深度的 RT 会被当成深度贴图，SetRenderAttachment 直接抛异常。
            // 镜像体需要的独立深度由 pass 自己开一张 transient 深度附件解决。
            if (reflectionTexture.depthStencilFormat != GraphicsFormat.None)
            {
                if (!m_LoggedDepthBuffer)
                {
                    m_LoggedDepthBuffer = true;
                    Debug.LogError(
                        "[WaterReflectionFeature] reflectionTexture 带了深度缓冲（Depth Stencil Format 必须为 None）。" +
                        "带深度的 RT 会被 Render Graph 当作深度贴图，无法作为颜色附件；" +
                        "请在 RT 资产上把 Depth Stencil Format 设为 None。水面倒影 pass 已跳过。",
                        this);
                }
                return;
            }

            m_LoggedDepthBuffer = false;

            if (m_Pass == null)
                return;

            // 每次 AddRenderPasses 都刷新一次引用：Inspector 里改了层 / RT 能立刻生效。
            m_Pass.ReflectLayers = reflectLayers;
            m_Pass.ReflectionTexture = reflectionTexture;
            m_Pass.renderPassEvent = renderPassEvent;

            renderer.EnqueuePass(m_Pass);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                m_Pass?.ReleaseHandles();

            m_Pass = null;
            base.Dispose(disposing);
        }

        // 真正录制 draw 的 pass。用 Render Graph API（RecordRenderGraph），
        // 兼容模式的 Execute(ScriptableRenderContext, ref RenderingData) 一律不实现。
        private sealed class WaterReflectionPass : ScriptableRenderPass
        {
            // 反射 RT 是外部资产，用 RTHandle 包一层再 ImportTexture 进图。
            private static readonly int k_ReflectionTexId = Shader.PropertyToID("_ReflectionTex");

            private readonly List<ShaderTagId> m_ShaderTags = new List<ShaderTagId>(1)
            {
                new ShaderTagId("ExpeditionMirror"),
            };

            private RTHandle m_TextureHandle;

            public LayerMask ReflectLayers { get; set; }
            public RenderTexture ReflectionTexture { get; set; }

            public WaterReflectionPass()
            {
                profilingSampler = new ProfilingSampler("Water Reflection");
            }

            // Feature 被销毁时释放 RTHandle 包装（RT 资产本身不归我们所有，transferOwnership=false）。
            public void ReleaseHandles()
            {
                m_TextureHandle?.Release();
                m_TextureHandle = null;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                if (ReflectionTexture == null)
                    return;

                UniversalRenderingData renderingData = frameData.Get<UniversalRenderingData>();
                UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
                UniversalLightData lightData = frameData.Get<UniversalLightData>();

                // RTHandle 包外部 RT（transferOwnership = false，绝不接管资产生命周期）。
                // RT 资产被替换时重建包装，避免握着已销毁的 RT。
                if (m_TextureHandle == null || m_TextureHandle.rt != ReflectionTexture)
                {
                    m_TextureHandle?.Release();
                    m_TextureHandle = RTHandles.Alloc(ReflectionTexture, false);
                }

                // 反射 RT 是竖屏尺寸的预建资产，导入时沿用资产自身描述。
                // clearOnFirstUse 关掉：清屏在 pass 内手工做（透明黑 + 深度），
                // 免得 Render Graph 在 pass 前再插一次只清颜色的 clear。
                var importParams = new ImportResourceParams
                {
                    clearOnFirstUse = false,
                    discardOnLastUse = false,
                    textureUVOrigin = TextureUVOrigin.BottomLeft,
                };

                TextureHandle reflectionHandle = renderGraph.ImportTexture(m_TextureHandle, importParams);

                // 镜像体需要自己的一份深度：用主相机的深度缓冲会把镜像体按「原位置」遮挡，
                // 倒影就整片消失。这里开一张与反射 RT 同尺寸的 transient 深度附件，
                // 它是 Render Graph 内部的临时资源，不是 new RenderTexture，也不落盘成资产。
                var depthDesc = new TextureDesc(ReflectionTexture.width, ReflectionTexture.height)
                {
                    name = "_WaterReflectionDepth",
                    // 纯深度附件：颜色格式必须显式 None，否则 TextureDesc 会带上默认颜色格式，
                    // 白白多分配一张用不到的颜色缓冲。
                    colorFormat = GraphicsFormat.None,
                    depthBufferBits = DepthBits.Depth24,
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                };
                TextureHandle depthHandle = renderGraph.CreateTexture(depthDesc);

                using (var builder = renderGraph.AddRasterRenderPass<PassData>("Water Reflection", out var passData, profilingSampler))
                {
                    // 顺序不能换：SetRenderAttachment 的校验会拒绝「已在 setGlobalsList 里的资源」，
                    // 所以必须先挂附件、再声明全局贴图（URP 自己的 DrawScreenSpaceUIPass 也是这个顺序）。
                    // 反射 RT 同时是颜色附件（写入）与全局贴图源（水面材质采样）。
                    builder.SetRenderAttachment(reflectionHandle, 0, AccessFlags.Write);
                    // 镜像 pass 里 shader 是 ZTest LEqual + ZWrite On，既要读深度也要写深度。
                    builder.SetRenderAttachmentDepth(depthHandle, AccessFlags.ReadWrite);
                    builder.SetGlobalTextureAfterPass(reflectionHandle, k_ReflectionTexId);

                    // 镜像体复用与主相机**完全相同**的 FragCore（UniversalFragmentPBR 全链路），
                    // 它读到的全局贴图随关键字/烘焙状态变化，逐条列举不可靠：
                    //   阴影   _MainLightShadowmapTexture / _AdditionalLightsShadowmapTexture /
                    //          _ScreenSpaceShadowmapTexture(_MAIN_LIGHT_SHADOWS_SCREEN)
                    //   cookie _MainLightCookieTexture / _AdditionalLightsCookieAtlasTexture
                    //   GI     urp_ReflProbes_Atlas(APV) / _GlossyEnvironmentCubeMap /
                    //          unity_SpecCube0 / unity_SpecCube1 / _ScreenSpaceIrradiance
                    //   AO     _ScreenSpaceOcclusionTexture(_SCREEN_SPACE_OCCLUSION，本 shader 已编入该变体)
                    //   lm     unity_Lightmap / unity_DynamicLightmap / unity_ShadowMask（按烘焙状态）
                    // `_SCREEN_SPACE_OCCLUSION` / APV / environment-reflection 各自由运行时关键字开关，
                    // 无法在录制期确定这一帧到底绑了哪几张；漏声明会让 Render Graph 把「看起来没被用」
                    // 的贴图释放，结果是黑阴影 / 黑环境光这类极难定位的 bug。
                    // 因此**刻意保守**：整 pass 声明读全部全局贴图，不逐条列举。
                    builder.UseAllGlobalTextures(true);

                    // 用主相机的视图 / 投影矩阵录制镜像体；不镜像视图矩阵。
                    // DrawingSettings 走 URP 官方工厂：perObjectData / mainLightIndex /
                    // instancing / stencil LOD 全部与主相机一致，倒影才能和本体同一个光照配置。
                    var sortingCriteria = cameraData.defaultOpaqueSortFlags;
                    DrawingSettings drawingSettings = RenderingUtils.CreateDrawingSettings(
                        m_ShaderTags, renderingData, cameraData, lightData, sortingCriteria);
                    var filteringSettings = new FilteringSettings(RenderQueueRange.all, ReflectLayers);

                    passData.RendererList = renderGraph.CreateRendererList(
                        new RendererListParams(renderingData.cullResults, drawingSettings, filteringSettings));
                    builder.UseRendererList(passData.RendererList);

                    // 清屏是 pass 的副作用（透明黑 + 清深度），必须禁止 culling。
                    builder.AllowPassCulling(false);

                    builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                    {
                        // 透明黑 + 清深度：镜像体要有独立深度，否则会被主视图地面深度遮挡。
                        context.cmd.ClearRenderTarget(true, true, Color.clear);
                        context.cmd.DrawRendererList(data.RendererList);
                    });
                }
            }

            private sealed class PassData
            {
                public RendererListHandle RendererList;
            }
        }
    }
}
