Shader "Expedition/Sprite3DOutline"
{
    // 2.5D HD 立牌 + 向内的 1 像素描边。
    //
    // 本文件是 Expedition/Sprite3D 的逐字副本，只额外提供「描边」能力。
    // Sprite3D 被背景 / 装备地板 / 物品检视等多个材质共用，所以描边能力刻意
    // 放在独立 shader 里，避免污染共用方。除 Properties 的 Outline 段、CBUFFER
    // 里对应的三个成员、以及 ForwardLit 片元里的描边逻辑外，其余（ResolveSpriteUV、
    // ApplyAspect、_FlipU/_FlipV、金属/粗糙度槽位、ShadowCaster 的 Cull Off、
    // _CASTING_PUNCTUAL_LIGHT_SHADOW）与 Sprite3D 完全一致，可作为等价替换品。
    //
    // 2.5D HD 立牌：真正的 3D 四边形面片 + 2D 立绘贴图 + URP 标准 PBR 光照。
    //
    // 设计目标：平 Quad 立牌看起来就是一块「受光的平面卡片」。
    //   - 默认 Cull Back，仅从法线一侧渲染（不做双面 / 背面 UV 翻转）。
    //   - 只用 mesh 的几何法线（经 TransformObjectToWorldNormal），不做任何伪浮雕/假凹凸。
    //   - 不采样贴图邻域、不用 ddx/ddy 构造法线 —— 那是上一版摩尔纹的来源。
    //   - 着色直接走 URP 的 UniversalFragmentPBR，金属度/光滑度由它内部走标准 GGX。
    //
    // 渲染路径：本 shader 只提供 LightMode = "UniversalForward"（不写 UniversalGBuffer）。
    //   - Forward / Forward+ 渲染器：走 forward pass。
    //   - Deferred 渲染器：无 GBuffer pass 的材质回落到 forward 补充渲染（URP 官方支持路径）；
    //     且 Queue = AlphaTest + RenderType = TransparentCutout，本来就不会进 GBuffer。
    //   项目当前 PC_Renderer 为 Forward+（m_RenderingMode = 2），走 _CLUSTER_LIGHT_LOOP。
    Properties
    {
        [MainTexture] _MainTex ("Sprite (RGB / Alpha)", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1, 1, 1, 1)

        [Header(Alpha)]
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Alpha Clip", Float) = 1
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5

        [Header(Aspect)]
        // Stretch = 原样拉伸铺满；Fit = 完整显示并留透明边；Cover = 铺满并裁切。
        // 默认 Stretch：几何已由 SpriteAspectFitter 按贴图比例缩放，shader 无需任何 UV 重映射。
        // Fit / Cover 保留给「不想改几何」的场景（例如一个 quad 上轮流换宽高比不同的图）。
        [Enum(Stretch,0,Fit,1,Cover,2)] _AspectMode ("比例模式", Float) = 0
        // 仅在 _AspectMode != 0 时使用。几何已按贴图比例缩放（Stretch）时本项不参与计算。
        // 值 <= 0 在 ApplyAspect 内按 1.0 处理（即「quad 是 1×1 基准」）。
        // 手动用非均匀 localScale 且仍要 Fit/Cover 时，这里填 localScale 的宽高比（宽/高）。
        _QuadAspect ("几何宽高比", Float) = 1.0
        // 内置 Plane 的 UV 原点在上下方向上与贴图相反，默认翻 V 修正显示方向。
        [Toggle] _FlipV ("翻转 V（修内置 Plane 的 UV 上下反）", Float) = 1
        // 水平镜像。翻转在**帧内局部坐标**完成（见 ResolveSpriteUV），所以配 _MainTex_ST
        // 定位图集帧时只会镜像这一帧，不会跳到水平对称的另一帧。
        [Toggle] _FlipU ("翻转 U（水平镜像）", Float) = 1
        // 注意：使用 Fit / Cover 时建议 _MainTex tiling=1、offset=0，
        // 否则 tiling 会把映射范围带偏，比例校正的结果不再精确。

        [Header(Normal)]
        // 默认关闭：平 Quad 用几何法线即可。只有给了真正的法线贴图才打开。
        [Toggle(_NORMALMAP)] _UseBumpMap ("Use Normal Map", Float) = 0
        [Normal][NoScaleOffset] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Range(0, 2)) = 1.0

        [Header(PBR)]
        [Toggle] _UseMetallicMap ("Use Metallic / Smoothness Map", Float) = 0
        // 通道约定（与 URP/Lit 的 _MetallicGlossMap 一致，方便美术从 URP/Lit 迁移）：
        //   R = Metallic
        //   A = Smoothness
        //   G / B 未使用
        // _UseMetallicMap == 0 时改用下面的 _Metallic / _Smoothness 标量。
        [NoScaleOffset] _MetallicGlossMap ("Metallic (R) / Smoothness (A)", 2D) = "white" {}
        _Metallic ("Metallic", Range(0, 1)) = 0
        _Smoothness ("Smoothness", Range(0, 1)) = 0.5

        [NoScaleOffset] _OcclusionMap ("Occlusion (G)", 2D) = "white" {}
        _OcclusionStrength ("Occlusion Strength", Range(0, 1)) = 1.0

        [Header(Mask)]
        _MaskTex ("Mask (white = keep)", 2D) = "white" {}
        _MaskChannel ("Mask Channel (0=R 1=G 2=B 3=A)", Range(0, 3)) = 3
        _MaskCutoff ("Mask Cutoff", Range(0, 1)) = 0.01
        _MaskStrength ("Mask Strength", Range(0, 1)) = 1.0

        [Header(Style)]
        _LightBoost ("Direct Light Boost", Range(0, 4)) = 1.0
        // 近似项：URP 的间接光已在 UniversalFragmentPBR 内部加完，无法单独取出，
        // 因此这里用 _AmbientBoost 对「背光面」做补偿（见 frag 里的 lerp 注释）。
        _AmbientBoost ("Ambient Boost (back-lit approximation)", Range(0, 4)) = 1.0
        _EdgeDarken ("Edge Darken", Range(0, 1)) = 0.0

        [Header(Outline)]
        // 向内描边：用来盖掉抠图残留的白边。只在 ForwardLit 生效。
        // 判定只用 alpha 通道 + 同一个 _Cutoff：中心像素 alpha >= _Cutoff（实心），
        // 且 4 邻域里有任一像素 alpha < _Cutoff（空心）→ 该像素输出 _OutlineColor。
        // 与 alpha clip 共用 _Cutoff，保证描边边界与裁剪边界严格重合，不会出现
        // 「像素已被 clip 掉、邻居却按另一套阈值算成实心」的边界不一致。
        // 因为描边向内覆盖，外轮廓不变，角色视觉尺寸不会变大。
        // 默认开启：本 shader 就是专为角色做的；共用方仍用 Sprite3D，不受影响。
        // 刻意不用 shader_feature 关键字：本 shader 已有大量 multi_compile，
        // 再加变体会成倍放大编译量；uniform 分支在关闭时由 UNITY_BRANCH 直接跳过。
        [Toggle] _OutlineEnabled ("描边", Float) = 1
        _OutlineColor ("描边颜色", Color) = (0, 0, 0, 1)
        // 单位是「源图像素」，不是屏幕像素。
        _OutlineWidth ("描边宽度（像素）", Range(0, 4)) = 1

        [Header(Render State)]
        // 默认 Cull Back：立牌只从法线一侧渲染。调试时可手动改回 Cull Off（0）。
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        // 已废弃：阴影 / 深度的 alpha clip 现已与主 pass 共用 _Cutoff（同一轮廓）。
        // 保留属性与 CBUFFER 成员只为不破坏既有材质数据与 SRP Batcher 布局，运行时不再读取。
        _ShadowCutoff ("[Deprecated] Shadow Caster Alpha Cutoff", Range(0, 1)) = 0.5
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "TransparentCutout"
            "Queue" = "AlphaTest"
            "IgnoreProjector" = "True"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        // 光照库里才有 UniversalFragmentPBR / InputData / SurfaceData。
        // 刻意放在 HLSLINCLUDE 而不是主 pass 内部：主 pass 与 WaterMirror pass 共用
        // 同一个片元主体 FragCore，而这个主体必须能在这里看到光照函数。
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        // Rect / Area Light（URP 17 的 LightType.Rectangle）没有独立采样函数：
        // CPU 侧把它作为 punctual light 塞进 _AdditionalLights* 数组，
        // 由 GetAdditionalLight 的 DistanceAttenuation × AngleAttenuation 统一处理。
        // 因此下面的附加光循环已覆盖 Point / Spot / Rect，无需额外代码。

        TEXTURE2D(_MainTex);          SAMPLER(sampler_MainTex);
        TEXTURE2D(_MaskTex);          SAMPLER(sampler_MaskTex);
        TEXTURE2D(_BumpMap);          SAMPLER(sampler_BumpMap);
        TEXTURE2D(_MetallicGlossMap); SAMPLER(sampler_MetallicGlossMap);
        TEXTURE2D(_OcclusionMap);     SAMPLER(sampler_OcclusionMap);

        // 由 Unity 按 _MainTex 自动填充，刻意放在 UnityPerMaterial 之外
        // （与内置 Sprite shader 一致）：它是全局 uniform，不属于材质布局。
        // zw = (width, height)，比例校正要用。
        float4 _MainTex_TexelSize;

        // 水面高度，由场景里 WaterMirrorSource 用 Shader.SetGlobalFloat 每帧写入。
        // **刻意放在 CBUFFER 之外、且不进 Properties**：
        //   - 进 UnityPerMaterial 会被 SRP Batcher 按材质常量覆盖，SetGlobalFloat 不生效；
        //   - 进 Properties 会变成材质属性，同样拿不到全局值。
        // 代码里不写任何数值兜底：水面高度只来自场景摆放。
        float _WaterPlaneY;

        // SRP Batcher 要求 UnityPerMaterial 的布局与 Properties 一一对应；
        // 贴图槽位本身不进来，只放 _ST。
        CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST;
            float4 _MaskTex_ST;
            half4  _BaseColor;
            half   _AlphaClip;
            half   _Cutoff;
            half   _AspectMode;
            half   _QuadAspect;
            half   _FlipV;
            half   _FlipU;
            half   _UseBumpMap;
            half   _BumpScale;
            half   _UseMetallicMap;
            half   _Metallic;
            half   _Smoothness;
            half   _OcclusionStrength;
            half   _MaskChannel;
            half   _MaskCutoff;
            half   _MaskStrength;
            half   _LightBoost;
            half   _AmbientBoost;
            half   _EdgeDarken;
            half   _Cull;
            half   _ShadowCutoff;
            // 描边（只 ForwardLit 使用；CBUFFER 由所有 pass 共享，布局必须一致，
            // 否则 SRP Batcher 失效）。顺序与 Properties 一致。
            half   _OutlineEnabled;
            half4  _OutlineColor;
            half   _OutlineWidth;
        CBUFFER_END

        half SampleMask(float2 uv)
        {
            half4 m = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, uv);
            half v;
            if (_MaskChannel < 0.5)      v = m.r;
            else if (_MaskChannel < 1.5) v = m.g;
            else if (_MaskChannel < 2.5) v = m.b;
            else                         v = m.a;
            return lerp(half(1.0), v, _MaskStrength);
        }

        // 显式 LOD 0 版本：描边是纯轮廓测试，必须避免「隐式 LOD 在动态分支里
        // 梯度未定义」的隐患（D3D 对非一致控制流里的采样不保证行为），
        // 同时保证轮廓判定与主采样落在同一 mip，不会出现「mip 模糊后轮廓变胖」。
        half SampleMaskLod0(float2 uv)
        {
            half4 m = SAMPLE_TEXTURE2D_LOD(_MaskTex, sampler_MaskTex, uv, 0.0);
            half v;
            if (_MaskChannel < 0.5)      v = m.r;
            else if (_MaskChannel < 1.5) v = m.g;
            else if (_MaskChannel < 2.5) v = m.b;
            else                         v = m.a;
            return lerp(half(1.0), v, _MaskStrength);
        }

        // 比例校正：把 quad 的 UV 映射到贴图 UV，保持贴图原始宽高比。
        //   ratio = quadAspect / texAspect
        //   Fit   → 整张贴图可见，在「贴图相对更宽/更高」的那条轴上留透明边（除以 ratio 放大采样范围）。
        //   Cover → 铺满 quad，把超出的那条轴裁掉（乘以 ratio 收缩到采样区间）。
        // 验算（贴图 2:1 = 256×128，quad 1:1）：texAspect=2，quadAspect=1，ratio=0.5
        //   Fit  : 贴图相对更宽 → 上下的 v 留边 → uv.y = (uv.y-0.5)/0.5+0.5 = 2uv.y-0.5
        //          uv.y∈[0,1] → 采样 v∈[-0.5,1.5]；v∈[0,1] 只对应 quad 中间 50% 的高度，
        //          即 256px 高的 quad 上内容占 128px、上下各留 64px 透明。✔
        //   Cover: 贴图相对更宽 → 左右裁切 → uv.x = (uv.x-0.5)*0.5+0.5
        //          uv.x∈[0,1] → 采样 u∈[0.25,0.75]，只看贴图中间一半宽度。✔
        float2 ApplyAspect(float2 uv)
        {
            if (_AspectMode < 0.5) return uv;                    // Stretch：原样

            float2 texSize = max(_MainTex_TexelSize.zw, float2(1.0, 1.0));
            float texAspect = texSize.x / texSize.y;
            // 几何本身已按贴图比例缩放时 _QuadAspect 保持 0：视为 1，即「quad 是 1×1 基准」，
            // 此时若仍用 Fit/Cover，请把 _QuadAspect 填成与 localScale 一致的宽高比。
            float quadAspect = _QuadAspect > 0.0 ? _QuadAspect : 1.0;
            float ratio = quadAspect / texAspect;

            if (_AspectMode < 1.5)                               // Fit：留透明边
            {
                if (ratio < 1.0) uv.y = (uv.y - 0.5) / ratio + 0.5;  // 贴图更宽 → 上下留边
                else             uv.x = (uv.x - 0.5) / ratio + 0.5;  // 贴图更高 → 左右留边
            }
            else                                                 // Cover：裁切
            {
                if (ratio < 1.0) uv.x = (uv.x - 0.5) * ratio + 0.5;  // 左右裁切
                else             uv.y = (uv.y - 0.5) * ratio + 0.5;  // 上下裁切
            }
            return uv;
        }

        // 所有需要采样 _MainTex 的 pass（含 ShadowCaster / DepthOnly / DepthNormals 的 alpha clip）
        // 必须走同一条 UV 链，否则翻转 / 比例校正后轮廓与主画面不一致。
        //
        // 翻转语义：**帧内局部镜像**，不是整 UV 空间镜像。
        //   整空间镜像对单图（_MainTex_ST = 1,1,0,0）没问题，但用来定位图集帧时会翻到
        //   水平对称的另一帧（tiling=1/12、offset=k/12 翻转后采样区间变成
        //   [1-(k+1)/12, 1-k/12]，取到的是从右数第 k 帧）。所以先把 uv 拉回帧内 [0,1]，
        //   在局部空间做 1-x，再映射回图集空间。
        //
        // 帧内归一化坐标 [0,1]（已含 _FlipU/_FlipV，未经 ApplyAspect、未乘 tiling）。
        // 描边邻域采样必须用这个坐标：ApplyAspect 之后 UV 已不是标准帧内坐标，
        // 按它推邻域会错位。
        float2 ResolveSpriteFrameLocal(float2 rawUV)
        {
            float2 local = rawUV;
            if (_FlipU > 0.5) local.x = 1.0 - local.x;
            if (_FlipV > 0.5) local.y = 1.0 - local.y;
            return local;
        }

        // 与 Sprite3D 逐字一致：tiling/offset → 帧内翻转 → 映射回 → 比例校正。
        // 描边没有改动这条链的任何一步，所以 _OutlineEnabled=0 时输出与 Sprite3D 逐像素相同。
        float2 ResolveSpriteUV(float2 rawUV)
        {
            float4 st = _MainTex_ST;

            // tiling 为 0（材质未初始化 / 故意退化）时不要走除法：
            // local 会变成天文数字，翻不翻转都是垃圾采样。直接退化为常量采样 offset，
            // 让整片 quad 取同一个纹素，比「随机大片色块」可预期。
            if (abs(st.x) < 1e-6 || abs(st.y) < 1e-6)
            {
                return st.zw;
            }

            float2 uv = rawUV * st.xy + st.zw;   // tiling/offset，映射到图集空间

            // 帧内归一化坐标：把 uv 从 [offset, offset+tiling] 映射回 [0,1]。
            float2 local = (uv - st.zw) / st.xy;

            if (_FlipU > 0.5) local.x = 1.0 - local.x;
            if (_FlipV > 0.5) local.y = 1.0 - local.y;

            uv = local * st.xy + st.zw;
            uv = ApplyAspect(uv);                // 比例校正
            return uv;
        }

        // 当前帧的像素尺寸 = 整张图集尺寸 × 该帧在整图里的占比（tiling）。
        float2 FramePixelSize()
        {
            return max(_MainTex_TexelSize.zw, float2(1.0, 1.0)) * abs(_MainTex_ST.xy);
        }

        // 在「帧矩形」内做邻域采样，绝不越界到相邻图集帧。
        //   frameLocalUV : 帧内归一化坐标 [0,1]（ResolveSpriteFrameLocal 的结果）
        //   offsetPixels : 以源图像素为单位的 4 邻域偏移
        // 返回该点的「裁剪后覆盖率」= alpha × _BaseColor.a × mask，与主 pass 的 alpha clip
        // 用的是同一个量，因此描边边界与裁剪边界严格重合。
        //
        // 帧外处理：采样点落在 [0,1] 之外（像素本身在帧边缘，邻居在帧外）→ 返回 0，
        // 视为透明。于是帧边缘会被描边包住，而不是被裁掉。
        //
        // 抗串帧：图集 256×256 紧密排布、无 padding，双线性过滤的足迹一旦越过帧边界
        // 就会混进相邻帧的纹素。因此先把采样点夹到「帧内首/末纹素中心」，
        // 此时双线性足迹恰好止于帧边界，不会跨帧（越界点已被上面的 early-return 挡掉）。
        half SampleFrameCoverage(float2 frameLocalUV, float2 offsetPixels)
        {
            float2 framePx = FramePixelSize();
            if (framePx.x < 1.0 || framePx.y < 1.0) return 0.0;

            float2 local = frameLocalUV + offsetPixels / framePx;

            // 显式边界判断：任一轴越界即帧外，视为透明。
            if (any(local < 0.0) || any(local > 1.0)) return 0.0;

            // 夹到纹素中心：把足迹锁在帧内，杜绝过滤跨帧。
            float2 halfTexel = 0.5 / framePx;
            local = clamp(local, halfTexel, 1.0 - halfTexel);

            float2 atlasUV = local * _MainTex_ST.xy + _MainTex_ST.zw;
            half a = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, atlasUV, 0.0).a;
            half m = SampleMaskLod0(atlasUV * _MaskTex_ST.xy + _MaskTex_ST.zw);
            return a * _BaseColor.a * m;
        }

        // 向内描边：中心实心、4 邻域有任一空心 → 判为描边像素。
        // 只用 alpha（经 _BaseColor.a 与 mask 修正后的覆盖率）与同一个 _Cutoff，
        // 不采样 RGB：纹理采样是一次性的，省掉 RGB 不省带宽，但意图更清晰
        // （描边只关心轮廓，不关心颜色）。仅 ForwardLit 调用，其它 pass 不引入差异。
        bool IsOutlinePixel(float2 frameLocalUV, half centerCoverage)
        {
            half w = (half)_OutlineWidth;
            half n0 = SampleFrameCoverage(frameLocalUV, float2(0.0,  w));
            half n1 = SampleFrameCoverage(frameLocalUV, float2(0.0, -w));
            half n2 = SampleFrameCoverage(frameLocalUV, float2( w, 0.0));
            half n3 = SampleFrameCoverage(frameLocalUV, float2(-w, 0.0));
            half minNeighbor = min(min(n0, n1), min(n2, n3));
            return centerCoverage >= _Cutoff && minNeighbor < _Cutoff;
        }

        // Fit 模式刻意让 UV 越界到 [0,1] 之外，越界区间就是「留边」。
        // 主 pass 靠它 discard 掉留边，阴影 / 深度 pass 必须用同一判断才不出现轮廓错位。
        bool IsFitPadding(float2 uv)
        {
            return _AspectMode > 0.5 && _AspectMode < 1.5 &&
                   (any(uv < 0.0) || any(uv > 1.0));
        }

        // ===================== 顶点 / 片元（主 pass 与水面镜像 pass 共用）=====================
        // 放在 HLSLINCLUDE 里的唯一原因：WaterMirror pass 必须与主 pass 用**同一份**
        // 顶点/片元代码，否则镜像体的光照、阴影、描边、图集帧都会和原帧对不上。
        // 各 pass 只在 HLSLPROGRAM 里各写自己的 #pragma（关键字集合必须一致）。

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
            float4 tangentOS  : TANGENT;
            float2 uv         : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS  : SV_POSITION;
            float2 uv          : TEXCOORD0;
            float3 positionWS  : TEXCOORD1;
            float3 normalWS    : TEXCOORD2;
            half4  tangentWS   : TEXCOORD3;
            float4 shadowCoord : TEXCOORD4;
            half   fogFactor   : TEXCOORD5;
            // 水面裁剪距离：主视图写 1e4（恒正，clip 不掉任何像素），
            // 镜像视图写 (positionWS.y - _WaterPlaneY)，于是水面以下被裁掉，
            // 只有「水面及以上物体」的倒影进入反射贴图。
            float  clipAbove   : TEXCOORD7;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        // 主 pass 与镜像 pass 共用的顶点主体：除裁剪空间位置外的所有输出都在这里算，
        // 且全部用**原始**世界坐标（normalWS / shadowCoord 不随镜像翻转）。
        void BuildVaryings(Attributes input, out Varyings o, out VertexPositionInputs pos)
        {
            o = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input, o);

            pos = GetVertexPositionInputs(input.positionOS.xyz);
            VertexNormalInputs nrm = GetVertexNormalInputs(input.normalOS, input.tangentOS);

            o.positionCS  = pos.positionCS;
            o.positionWS  = pos.positionWS;
            // 唯一法线来源：mesh 几何法线。
            o.normalWS    = nrm.normalWS;
            o.tangentWS   = half4(nrm.tangentWS.xyz, input.tangentOS.w * GetOddNegativeScale());
            // UV 保持原始 [0,1]，_ST / 比例校正在 frag 里按固定顺序做。
            o.uv          = input.uv;
            o.shadowCoord = GetShadowCoord(pos);
            o.fogFactor   = ComputeFogFactor(pos.positionCS.z);
        }

        Varyings Vert(Attributes input)
        {
            Varyings o;
            VertexPositionInputs pos;
            BuildVaryings(input, o, pos);
            // 主视图永不裁剪水面线以下的像素。
            o.clipAbove = 1e4;
            return o;
        }

        Varyings VertMirror(Attributes input)
        {
            Varyings o;
            VertexPositionInputs pos;
            BuildVaryings(input, o, pos);

            // 只在最后覆盖裁剪空间位置：把世界坐标按水面 y 镜像，再投影。
            // 位置镜像（而不是镜像相机）不会改变绕序以外的东西，法线/阴影/UV 全复用原值，
            // 因此倒影与本体逐像素一致；绕序反转由 pass 里硬编码的 Cull Off 抵消。
            float3 mirrored = pos.positionWS;
            mirrored.y = 2.0 * _WaterPlaneY - mirrored.y;
            o.positionCS  = TransformWorldToHClip(mirrored);
            o.clipAbove   = pos.positionWS.y - _WaterPlaneY;
            return o;
        }

        // 主 pass 与镜像 pass 共用的片元主体（光照 + alpha clip + 描边）。
        // 描边逻辑随主体一起复用：镜像体也必须带内描边，否则倒影轮廓和本体对不上。
        half4 FragCore(Varyings input)
        {
            // 两个片元入口都先过这一刀：主视图恒过（1e4），镜像视图裁掉水面以下部分。
            clip(input.clipAbove);

            UNITY_SETUP_INSTANCE_ID(input);

            // UV 链统一由 ResolveSpriteUV 提供（tiling/offset → 翻 V → 比例校正），
            // 所有采样 _MainTex 的 pass 共用同一条链，保证轮廓一致。
            float2 uv = ResolveSpriteUV(input.uv);

            // Fit 模式会刻意让 UV 越界到 [0,1] 之外；这段区间就是「留边」，
            // 直接丢弃，绝不依赖贴图的 wrapMode（Clamp 会把边缘像素无限拉长）。
            if (IsFitPadding(uv)) discard;

            half4 tex  = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
            half  mask = SampleMask(uv * _MaskTex_ST.xy + _MaskTex_ST.zw);
            const half coverage = tex.a * _BaseColor.a * mask;
            half drawAlpha = coverage;

            // ---- 向内描边（只在 ForwardLit 生效）----
            // 中心实心、4 邻域任一空心 → 判为描边像素。
            // 这里只把 drawAlpha 抬到 1（必须在下面的 clip 之前，否则描边会被 _Cutoff 剪掉），
            // 颜色在光照之后整体覆盖成 _OutlineColor，保证描边是纯色、不被光照/增益染色。
            bool outlined = false;
            half outlineW = (half)_OutlineWidth;
            // tiling 退化（材质未初始化）时帧矩形无定义，直接跳过描边，
            // 与 ResolveSpriteUV 的退化分支保持一致。
            UNITY_BRANCH
            if (_OutlineEnabled > 0.5 && outlineW > 0.0 &&
                abs(_MainTex_ST.x) > 1e-6 && abs(_MainTex_ST.y) > 1e-6)
            {
                outlined = IsOutlinePixel(ResolveSpriteFrameLocal(input.uv), coverage);
                if (outlined) drawAlpha = 1.0;
            }

            #ifdef _ALPHATEST_ON
            clip(drawAlpha - _Cutoff);
            #endif
            clip(mask - _MaskCutoff);

            // ---- 法线：几何法线；可选法线贴图（无切线时用固定正交基）----
            half3 normalWS = NormalizeNormalPerPixel(input.normalWS);

            #ifdef _NORMALMAP
            half4 nSample = SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv);
            half3 normalTS = UnpackNormalScale(nSample, _BumpScale);

            // IconQuad / 内置 Plane 没有 TANGENT 通道（tangentOS 为 0），
            // 此时退化为固定正交基 —— quad 是平的，这套基是精确的，不需要导数重建。
            float3 tangentWS = input.tangentWS.xyz;
            if (dot(tangentWS, tangentWS) < 1e-6)
            {
                float3 up = abs(normalWS.y) > 0.999 ? float3(0, 0, 1) : float3(0, 1, 0);
                tangentWS = normalize(cross(up, normalWS));
            }
            float3 bitangentWS = cross(normalWS, tangentWS);
            half3x3 tangentToWorld = half3x3(tangentWS, bitangentWS, normalWS);
            normalWS = NormalizeNormalPerPixel(TransformTangentToWorld(normalTS, tangentToWorld));
            #endif

            // ---- 金属度 / 光滑度 ----
            half metallic   = _Metallic;
            half smoothness = _Smoothness;
            UNITY_BRANCH
            if (_UseMetallicMap > 0.5)
            {
                half4 metallicMap = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, uv);
                metallic   = metallicMap.r * _Metallic;    // R = Metallic
                smoothness = metallicMap.a * _Smoothness;  // A = Smoothness
            }
            smoothness = max(smoothness, 1e-3);

            // ---- 环境光遮蔽 ----
            half occlusion = SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, uv).g;
            occlusion = lerp(half(1.0), occlusion, _OcclusionStrength);

            SurfaceData surfaceData = (SurfaceData)0;
            surfaceData.albedo     = tex.rgb * _BaseColor.rgb;
            surfaceData.alpha      = drawAlpha;
            surfaceData.metallic   = saturate(metallic);
            surfaceData.smoothness = saturate(smoothness);
            surfaceData.occlusion  = occlusion;
            surfaceData.normalTS   = half3(0, 0, 1);
            surfaceData.emission   = half3(0, 0, 0);
            surfaceData.specular   = half3(0, 0, 0);
            surfaceData.clearCoatMask       = half(0.0);
            surfaceData.clearCoatSmoothness = half(0.0);

            InputData inputData = (InputData)0;
            inputData.positionWS              = input.positionWS;
            inputData.positionCS              = input.positionCS;
            inputData.normalWS                = normalWS;
            inputData.viewDirectionWS         = GetWorldSpaceNormalizeViewDir(input.positionWS);
            inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
            inputData.shadowMask              = half4(1, 1, 1, 1);
            inputData.bakedGI                 = SampleSH(normalWS);
            #if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
            inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
            #else
            inputData.shadowCoord = float4(0, 0, 0, 0);
            #endif
            #if defined(_ADDITIONAL_LIGHTS_VERTEX)
            inputData.vertexLighting = VertexLighting(input.positionWS, normalWS);
            #endif
            inputData.fogCoord = InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor);

            // ---- 标准 URP PBR ----
            // 内部已完成：主光 + 附加光（LIGHT_LOOP/cluster）+ 附加光阴影 + cookies
            //              + GGX（由 metallic/smoothness 驱动）+ SH 间接光。
            half4 color = UniversalFragmentPBR(inputData, surfaceData);

            // ---- 风格化后处理（近似，刻意保持简单）----
            // UniversalFragmentPBR 把直接光与间接光合流后返回，无法干净拆分，因此：
            //   _LightBoost   整体乘（主要作用于受光面，视觉上等价于直接光增益）；
            //   _AmbientBoost 只对背光面加权（1-ndl 越大越生效），用来提亮环境。
            //   默认 1.0 = 完全不改变结果。
            half ndl = saturate(dot(normalWS, GetMainLight().direction));
            color.rgb *= _LightBoost;
            color.rgb *= lerp(_AmbientBoost, 1.0, ndl);

            // 边缘压暗：UV 到中心的归一化半径，纯风格化项，默认 0 = 关闭。
            float2 c = uv * 2.0 - 1.0;
            color.rgb *= lerp(1.0h, 1.0h - _EdgeDarken, saturate(dot(c, c)));

            // 描边是纯色覆盖：放在光照与风格化之后，避免被 _LightBoost / 雾染成别的颜色。
            UNITY_BRANCH
            if (outlined) color.rgb = _OutlineColor.rgb;

            color.rgb = MixFog(color.rgb, inputData.fogCoord);
            return color;
        }

        half4 Frag(Varyings input) : SV_Target
        {
            return FragCore(input);
        }

        // 镜像 pass 的片元入口：与主 pass 完全同一份主体，唯一的差别是 clipAbove
        // 已在 vertMirror 里写成「到水面的高度」，水面以下被 clip 掉。
        half4 FragMirror(Varyings input) : SV_Target
        {
            return FragCore(input);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull [_Cull]
            ZWrite On
            ZTest LEqual
            Blend One Zero

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local _NORMALMAP

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            // URP 17 的 Forward+ 关键字是 _CLUSTER_LIGHT_LOOP（_FORWARD_PLUS 已废弃）。
            // 项目 PC_Renderer 为 Forward+，附加光循环依赖它才能拿到 cluster 索引。
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            // 顶点 / 片元主体全部在 HLSLINCLUDE 里（BuildVaryings / Vert / FragCore / Frag），
            // 本 pass 只提供关键字集合。WaterMirror pass 用同一组关键字，
            // 保证 MPB 的 _MainTex / _MainTex_ST / _FlipU / _FlipV 走同一条变体。
            ENDHLSL
        }

        // 水面倒影专用 pass：世界坐标按 _WaterPlaneY 镜像后画进预建的反射 RT。
        // 只由 WaterReflectionFeature 用 ShaderTagId("ExpeditionMirror") 收集，
        // 主相机 / 阴影 / 深度 pass 都不会走这里（它们各自按 LightMode 取别的 pass）。
        Pass
        {
            Name "WaterMirror"
            Tags { "LightMode" = "ExpeditionMirror" }

            // 必须硬编码 Cull Off：镜像把 y 取反，绕序整体反转，
            // 读 _Cull（材质里是 2 = Back）会让单面 quad 被整片剔除，倒影全空。
            Cull Off
            ZWrite On
            ZTest LEqual
            // 与主 pass 一致的混合状态：本 pass 只负责把镜像体型进 RT，
            // 变暗/水色叠加交给水面材质（Water2D.shader）。
            Blend One Zero

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex VertMirror
            #pragma fragment FragMirror

            // 关键字必须与 ForwardLit 完全一致：MPB 写的 _MainTex / _MainTex_ST /
            // _FlipU / _FlipV 是材质/shader 变体级别的常量，走错变体会取到首帧或静态图。
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local _NORMALMAP

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            // 刻意写死 Cull Off，不跟材质的 _Cull 联动。
            // 立牌是单面 Plane，若按 Cull Back 剔除，当点光 / 聚光位于面片背面时
            // （阴影 pass 从光源视角看过去只看到背面），整个面片会被剔除、不写进 shadow map，
            // 表现为「方向光有影、点光 / 聚光没影」。URP 的 ShadowCaster 本身不受背面剔除约束。
            Cull Off
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct ShadowVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            ShadowVaryings ShadowVert(ShadowAttributes input)
            {
                ShadowVaryings o = (ShadowVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS   = TransformObjectToWorldNormal(input.normalOS);
                float3 lightWS    = _LightDirection;

                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                lightWS = normalize(_LightPosition - positionWS);
                #endif

                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightWS));
                positionCS = ApplyShadowClamping(positionCS);

                o.positionCS = positionCS;
                // 传原始 UV，_ST / 翻 V / 比例校正在 frag 里由 ResolveSpriteUV 统一处理。
                o.uv = input.uv;
                return o;
            }

            half4 ShadowFrag(ShadowVaryings input) : SV_Target
            {
                // 与主 pass 完全一致：同一条 UV 链 + 同一个 alpha 公式。
                // 阴影 pass 虽然不输出 albedo，但 alpha clip 必须与主画面一致，
                // 否则翻转 / 比例校正后投出的轮廓与可见图像对不上。
                float2 uv = ResolveSpriteUV(input.uv);

                if (IsFitPadding(uv)) discard;

                half4 tex  = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                half  mask = SampleMask(uv * _MaskTex_ST.xy + _MaskTex_ST.zw);

                #ifdef _ALPHATEST_ON
                clip(tex.a * _BaseColor.a * mask - _Cutoff);
                #endif
                clip(mask - _MaskCutoff);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            Cull [_Cull]
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_instancing

            struct DepthAttributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            DepthVaryings DepthVert(DepthAttributes input)
            {
                DepthVaryings o = (DepthVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                // 传原始 UV，交给 ResolveSpriteUV。
                o.uv = input.uv;
                return o;
            }

            half4 DepthFrag(DepthVaryings input) : SV_Target
            {
                // 与主 pass 完全一致的 UV 链与 alpha clip。
                float2 uv = ResolveSpriteUV(input.uv);

                if (IsFitPadding(uv)) discard;

                half4 tex  = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                half  mask = SampleMask(uv * _MaskTex_ST.xy + _MaskTex_ST.zw);

                #ifdef _ALPHATEST_ON
                clip(tex.a * _BaseColor.a * mask - _Cutoff);
                #endif
                clip(mask - _MaskCutoff);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            Cull [_Cull]
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthNormalsVert
            #pragma fragment DepthNormalsFrag
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_instancing

            struct DNAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct DNVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            DNVaryings DepthNormalsVert(DNAttributes input)
            {
                DNVaryings o = (DNVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs nrm = GetVertexNormalInputs(input.normalOS);
                o.positionCS = pos.positionCS;
                o.normalWS   = nrm.normalWS;
                // 传原始 UV，交给 ResolveSpriteUV。
                o.uv         = input.uv;
                return o;
            }

            half4 DepthNormalsFrag(DNVaryings input) : SV_Target
            {
                // 与主 pass 完全一致的 UV 链与 alpha clip。
                float2 uv = ResolveSpriteUV(input.uv);

                if (IsFitPadding(uv)) discard;

                half4 tex  = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                half  mask = SampleMask(uv * _MaskTex_ST.xy + _MaskTex_ST.zw);

                #ifdef _ALPHATEST_ON
                clip(tex.a * _BaseColor.a * mask - _Cutoff);
                #endif
                clip(mask - _MaskCutoff);
                return half4(NormalizeNormalPerPixel(input.normalWS) * 0.5 + 0.5, 0.0);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
