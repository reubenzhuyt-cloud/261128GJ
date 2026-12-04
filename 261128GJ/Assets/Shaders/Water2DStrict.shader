Shader "Expedition/Water2DStrict"
{
    // 2.5D 场景里湖泊的**严格平面反射**水面。
    //
    // 与 Water2D 的关系：Water2D 保留不动，本文件是它的严格版替代品，
    // 只新建、不改任何既有资产（WaterLake.mat / feature / mirror source 全部不碰）。
    //
    // 为什么「严格」：
    //   平面反射的精确性来自共线 —— 眼睛 E、水面像素 W、镜像点 P′ 三点共线，
    //   所以**直接用 W 自己的抓屏 UV 去采样 RT 就是精确解**。真实透视已经在投影矩阵里，
    //   shader 不需要、也不该再补任何透视。Water2D 里有三处是近似，这里全部去掉：
    //     1. `_ReflectSquash` 纵向压缩 —— 假透视，会把倒影整体压扁，删除。
    //     2. `_ShorelineScreenY` / `_WaterSpan` 屏幕空间标定 —— 屏幕常量依赖构图，
    //        相机一动就得重标；改成**世界空间沿湖的 Z 距离**，相机怎么动都不用改。
    //     3. 假设场景只有寥寥几个精灵 —— 反射 pass 负责镜像，本 shader 不做任何
    //        关于「有几个物体 / 谁遮挡谁」的假设，多物体不同深度都能正确合成。
    //
    // 数据流：
    //   WaterReflectionFeature 把水面以上物体用世界坐标镜像画进反射 RT，
    //   并在 pass 末尾 SetGlobalTextureAfterPass("_ReflectionTex") 绑定为全局贴图；
    //   本 shader 用抓屏 UV 采样它，做「栅格量化 → fbm 位移 → 量化 → 采样 → 衰减 → 硬台阶」。
    //
    // 坐标约定：
    //   input.positionWS.z 是世界 Z；depthT 由它相对 `_LakeShoreZ` / `_LakeOpenZ` 归一化，
    //   **不读抓屏 Y、不读 quad 的 UV 朝向**。相机移动 / 旋转不影响 depthT 的含义。
    //
    // 扰动层不使用任何贴图：噪声是 shader 内程序化 value-noise fbm（同 Water2D）。
    // 水面不参与 PBR 光照，只做像素风表现。
    Properties
    {
        [Header(Color)]
        _ShallowColor ("Shallow Color (岸线附近)", Color) = (0.35, 0.75, 0.85, 0.75)
        _DeepColor ("Deep Color (开阔端)", Color) = (0.05, 0.22, 0.42, 0.95)
        // 深度曲线：bandT = pow(depthT, _ColorCurve)。<1 让岸线附近颜色变化更快、深处更平缓。
        _ColorCurve ("Color Curve (深度曲线)", Range(0.3, 3)) = 0.75
        // 色带边缘的噪声抖动幅度：bandT += nx * _ColorNoise（nx 已是 Fbm2() - 0.5，有符号）。
        _ColorNoise ("Color Noise (色带边缘抖动)", Range(0, 1)) = 0.35
        // 深水区大块明暗起伏：频率比 _NoiseCells 低一个量级，避免最深处塌成纯色。
        _DeepNoise ("Deep Noise (深水大块起伏)", Range(0, 0.5)) = 0.12

        [Header(Foam)]
        _FoamColor ("Foam Color", Color) = (0.86, 0.95, 1.0, 1.0)
        // 泡沫带宽度，单位 = **depthT**（整条湖面的比例），不是屏幕 UV。
        // 岸线侧 depthT 从 0 增长，超出该宽度后 smoothstep 归零（0 = 关闭泡沫）。
        // 0.035：照搬 Water2D.mat 当前的观感比例（旧版是抓屏 UV 0.035 / 水面高度 0.145 ≈ 0.24）。
        _FoamWidth ("Foam Width (depthT 比例)", Range(0, 0.5)) = 0.035
        // 泡沫边缘的破碎程度：0 = 边缘整齐，1 = 高度不规则。
        _FoamNoise ("Foam Noise (边缘破碎)", Range(0, 1)) = 0.6

        [Header(Reflection)]
        _ReflectionStrength ("Reflection Strength", Range(0, 1)) = 0.65
        _ReflectionTint ("Reflection Tint", Color) = (0.55, 0.75, 0.95, 1)
        // 倒影随 depthT 衰减的指数：fade = pow(1 - depthT, _ReflectionFade)。
        // depthT 已经是「离岸线多远」，所以岸线处 fade = 1、越往开阔端越淡，不再翻符号。
        _ReflectionFade ("Reflection Fade (衰减指数)", Range(0, 4)) = 1.5
        // 阴影对**水体本体色与倒影**的衰减强度：0 = 阴影完全无效，1 = 完全按主光阴影衰减。
        // 注意它只作用于「阴影衰减」，不会把 diffuse 再乘一遍（反射内容已经烘过光照）。
        _ShadowStrength ("Shadow Strength (阴影衰减强度)", Range(0, 1)) = 1.0

        [Header(Lighting)]
        // ===== 水体本体色的手写 Lambert（不引入 PBR / BRDF 表）=====
        // 地基亮度：像素色本身就是 albedo，光只当乘数；这一项保证低环境光下不会被乘死。
        // 默认 0.55 → 纯水区 meanL ≈ 0.28（与无光照版对齐）。
        _LightFloor ("Light Floor (地基亮度)", Range(0, 2)) = 0.55
        // ambient：SampleSH 天空盒量级的球谐环境光。
        _AmbientStrength ("Ambient Strength (ambient 强度)", Range(0, 2)) = 1.0
        // 主光 diffuse：水体色 * mainLight.color * (ndl * 强度 * 阴影衰减)。
        _DiffuseStrength ("Diffuse Strength (主光 diffuse 强度)", Range(0, 2)) = 0.6
        // 水面高光（Blinn-Phong 半程向量）强度；与碎光分开，不复用 _GlintStrength。
        _SpecStrength ("Spec Strength (高光强度)", Range(0, 4)) = 0.8
        // 高光锐度：越大越集中在一条窄高光带。
        _SpecPower ("Spec Power (高光锐度)", Range(2, 256)) = 48
        // 波纹噪声对水平法线的扰动强度：0 = 镜面平整，1 = 法线完全由噪声主导。
        _WaveNormalStrength ("Wave Normal Strength (法线扰动)", Range(0, 1)) = 0.35

        [Header(Lake Extent)]
        // ===== 世界空间标定，改水面 quad 位置/尺寸才需重测；相机移动不受影响 =====
        // 岸线侧的世界 Z（depthT = 0）。默认取当前水面 quad 的远端顶点 z = +4.84。
        _LakeShoreZ ("Lake Shore Z (世界 Z, depthT=0)", Float) = 4.84
        // 开阔端的世界 Z（depthT = 1）。默认取当前水面 quad 的近端顶点 z = -2.66。
        _LakeOpenZ ("Lake Open Z (世界 Z, depthT=1)", Float) = -2.66

        [Header(Pixel Style)]
        // 量化目标分辨率（像素）。取样对齐 RT 纹素，避免双线性把倒影糊成一片。
        _PixelRes ("Pixel Resolution (x,y)", Vector) = (384, 832, 0, 0)
        // 最后的统一硬台阶数：颜色被 floor(c * _Posterize) / _Posterize 量化。
        _Posterize ("Posterize Steps (色阶数)", Range(2, 32)) = 10

        [Header(Distortion)]
        // 噪声格子数：越大格子越细（波纹越碎）；越小越接近整片缓慢起伏。
        _NoiseCells ("Noise Cells (噪声格子数)", Float) = 18
        // 每秒滚动多少个格子（x/y 不同速 → 斜向漂移）。
        _NoiseScroll ("Noise Scroll (格/秒)", Vector) = (0.35, 0.18, 0, 0)
        // 噪声位移幅度，单位 = 像素（内部除以 _PixelRes 换算回 UV）。
        _DistortStrength ("Distort Strength (pixels)", Float) = 12

        [Header(Wave)]
        // 低频整体摆动：叠加在噪声之上，幅度应远小于噪声项。
        _WaveSpeed ("Wave Speed", Float) = 0.35
        _WaveFreq ("Wave Frequency", Float) = 12
        _WaveAmp ("Wave Amplitude (pixels)", Float) = 1.2
        // 噪声位移强度随时间的呼吸幅度（0 = 恒定，1 = 强度在 0..2 倍之间起伏）。
        _RefractionJitter ("Refraction Jitter (强度呼吸)", Range(0, 2)) = 0.35

        [Header(Glint)]
        // 高光的**额外加亮乘数**（语义已改：原先是一个独立的阈值碎光项，
        // 现在只是 specular 结果的增益，真正的阈值判断走下面的 _GlintThreshold）。
        _GlintStrength ("Glint Strength (高光增益)", Range(0, 2)) = 0.8
        // 高光硬像素阈值：Blinn-Phong 结果超过该值才补一块亮像素（复用同一条阈值）。
        // 越高高光越窄、越稀。
        _GlintThreshold ("Glint Threshold (高光阈值)", Range(0.5, 0.99)) = 0.86
    }

    SubShader
    {
        // 渲染队列 = Transparent（3000）。
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
        }

        Cull Off
        ZWrite Off
        ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        // Lighting.hlsl 已经带上 RealtimeLights / Shadows / GlobalIllumination，
        // 因此 GetMainLight() / GetShadowCoord() / MainLightRealtimeShadow() / SampleSH() 全部可用。
        // 刻意**不**引 UniversalFragmentPBR：水体只要手写 Lambert + Blinn-Phong，不要 BRDF 表。
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        // 反射 RT 刻意**不是**材质属性，只走全局贴图：
        // WaterReflectionFeature 每帧用 SetGlobalTextureAfterPass("_ReflectionTex") 绑定它。
        // 若把它写进 Properties，SRP Batcher 会按材质绑定自己的副本，全局绑定就被覆盖，
        // 水面会永远采样到一张静态的旧 RT（与 URP 的 _CameraOpaqueTexture 同理）。
        TEXTURE2D(_ReflectionTex);
        SAMPLER(sampler_ReflectionTex);

        // 全局 uniform，由 WaterMirrorSource 用 Shader.SetGlobalFloat 写入。
        // 刻意放在 UnityPerMaterial 之外、且不进 Properties：
        // 放进材质布局会被 SRP Batcher 用材质常量覆盖，SetGlobalFloat 就不生效了。
        float _WaterPlaneY;

        // SRP Batcher 要求 UnityPerMaterial 的布局与 Properties 一一对应（顺序 + 类型宽度）。
        // 本 shader 没有任何贴图槽，只有下面的标量/向量/颜色。
        CBUFFER_START(UnityPerMaterial)
            half4  _ShallowColor;
            half4  _DeepColor;
            half   _ColorCurve;
            half   _ColorNoise;
            half   _DeepNoise;
            half4  _FoamColor;
            half   _FoamWidth;
            half   _FoamNoise;
            half   _ReflectionStrength;
            half4  _ReflectionTint;
            half   _ReflectionFade;
            half   _ShadowStrength;
            half   _LightFloor;
            half   _AmbientStrength;
            half   _DiffuseStrength;
            half   _SpecStrength;
            half   _SpecPower;
            half   _WaveNormalStrength;
            // 世界空间标定：Float 属性在这里就是 float（保持精度，量级约 ±5）。
            float  _LakeShoreZ;
            float  _LakeOpenZ;
            float4 _PixelRes;
            half   _Posterize;
            float  _NoiseCells;
            // Vector 属性在材质布局里是 float4（不是 float2），只用 .xy。
            float4 _NoiseScroll;
            half   _DistortStrength;
            float  _WaveSpeed;
            float  _WaveFreq;
            half   _WaveAmp;
            half   _RefractionJitter;
            half   _GlintStrength;
            half   _GlintThreshold;
        CBUFFER_END

        // ============================ 程序化噪声 ============================
        // 经典 sin-frac hash：把二维坐标散列成 [0,1) 的伪随机值。
        // 只依赖 Math，不需要任何贴图或额外依赖，URP 17.5 各后端均可编译。
        float Hash21(float2 p)
        {
            return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453123);
        }

        // 值噪声：格子四角取 hash，用 smoothstep 做双线性插值。
        // smoothstep(f) = f*f*(3-2f) 让格子之间的过渡在边界处导数为 0，
        // 因此不会看到格子网格线（这是纯双线性的典型破绽）。
        float ValueNoise(float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            float2 u = f * f * (3.0 - 2.0 * f);

            float a = Hash21(i + float2(0.0, 0.0));
            float b = Hash21(i + float2(1.0, 0.0));
            float c = Hash21(i + float2(0.0, 1.0));
            float d = Hash21(i + float2(1.0, 1.0));

            return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
        }

        // 3 八度 fbm：基频权重 0.5，之后 2.03 倍频 / 0.25 权重、4.07 倍频 / 0.25 权重。
        // 权重和为 1，因此返回值恒在 [0,1]；2.03 而非整数 2.0 是为了让各八度格子不共边。
        float Fbm2(float2 p)
        {
            float sum = ValueNoise(p) * 0.5;
            sum += ValueNoise(p * 2.03 + 17.13) * 0.25;
            sum += ValueNoise(p * 4.07 + 41.71) * 0.25;
            return sum;
        }

        // 硬台阶：把连续值吸附成 _Posterize 级色阶（像素画不想要平滑渐变）。
        half Posterize(half v)
        {
            return floor(v * _Posterize) / max(_Posterize, 1.0);
        }

        half3 Posterize(half3 v)
        {
            return floor(v * _Posterize) / max(_Posterize, 1.0);
        }

        struct Attributes
        {
            float4 positionOS : POSITION;
            float2 uv         : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS  : SV_POSITION;
            float2 uv          : TEXCOORD0;
            float3 positionWS  : TEXCOORD1;
            // 抓屏空间位置（ComputeGrabScreenPos 的等价物），w 保留到片元再做透视除法。
            float4 grabPos     : TEXCOORD2;
            // 主光阴影坐标。取法与 Sprite3D.shader:258 / :285 完全一致（GetShadowCoord）。
            float4 shadowCoord : TEXCOORD3;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        Varyings Vert(Attributes input)
        {
            Varyings o = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input, o);

            VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
            o.positionCS = pos.positionCS;
            o.uv         = input.uv;

            // 世界坐标：深度轴挂在世界 Z 上，所以顶点必须给出世界位置（照 Sprite3D 的先例）。
            // UNITY_SETUP_INSTANCE_ID 已把 unity_ObjectToWorld 设成本实例的矩阵，
            // 因此这里天然支持 multi_compile_instancing。
            o.positionWS = mul(unity_ObjectToWorld, float4(input.positionOS.xyz, 1.0)).xyz;

            // 阴影坐标：与 Sprite3D.shader:285 同一入口（GetShadowCoord(pos)）。
            // 它内部在 _MAIN_LIGHT_SHADOWS_SCREEN 且非透明时走屏幕空间阴影，
            // 否则走 TransformWorldToShadowCoord(positionWS)；本 shader 是 Transparent，
            // 因此 _SURFACE_TYPE_TRANSPARENT 未定义会走屏幕空间分支 —— 与 Sprite3D 一致。
            o.shadowCoord = GetShadowCoord(pos);

            // ---- 抓屏 UV（**不要**用 ComputeScreenPos + _ProjectionParams.x）----
            // 反射贴图是**独立的渲染目标**，采样它要的是「抓屏」约定：
            //   在 D3D / Vulkan（UNITY_UV_STARTS_AT_TOP）上 RT 内部 y 朝下，
            //   所以 y 在映射到 [0,1] 之前先取反一次。
            // ComputeScreenPos 走的是另一套（乘 _ProjectionParams.x，渲染进贴图时该值为 -1），
            // 两者在渲染到贴图的那一帧会差一次翻转，倒影就会上下颠倒。
            // 这里逐字照 ComputeGrabScreenPos：不乘 _ProjectionParams.x，只按平台 flip。
            float4 grabPos = pos.positionCS * 0.5;
            #if UNITY_UV_STARTS_AT_TOP
            grabPos.y = -grabPos.y;
            #endif
            grabPos.xy += grabPos.w;
            grabPos.zw  = pos.positionCS.zw;
            o.grabPos   = grabPos;
            return o;
        }

        half4 Frag(Varyings input) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(input);

            // 水面线以上不输出：岸上的物体不该被水色盖住。
            // clip 参数必须 >= 0 才保留，所以写 (_WaterPlaneY - y)。
            // _WaterPlaneY 未绑定时为 0，quad 若整片在水面之上就会整体消失（这是预期：
            // 水面节点被挪到水面以下才该显示），WaterMirrorSource 每帧负责写入真实高度。
            clip(_WaterPlaneY - input.positionWS.y + 1e-4);

            float2 pixelRes = max(_PixelRes.xy, float2(1.0, 1.0));
            float  time = _Time.y;

            // (0) 深度轴 = **世界空间沿湖的 Z 距离**，不读抓屏 Y、不读 quad 的 UV 朝向。
            //     depthT = (z - _LakeShoreZ) / (_LakeOpenZ - _LakeShoreZ)
            //       → 0 恒为岸线侧，1 恒为开阔端。
            //     分母**必须保留符号**：本场景 _LakeOpenZ(-2.66) < _LakeShoreZ(+4.84)，
            //     跨度天然是负数（-7.5）；套 max(..., 1e-4) 会把分母掰成正数、
            //     分子却仍是 z-4.84，整片一路 saturate 成 0。这里只防除零，
            //     符号原样保留，不取绝对值 —— 方向反过来（_LakeOpenZ > _LakeShoreZ）也自洽。
            //     用 float 而不是 half：1e-4 在 half 里是次正规数，可能被 flush 成 0。
            float zSpan = _LakeOpenZ - _LakeShoreZ;
            zSpan = (zSpan < 0.0) ? min(zSpan, -1e-4) : max(zSpan, 1e-4);
            half depthT = saturate((half)((input.positionWS.z - _LakeShoreZ) / zSpan));

            // (1) 抓屏 UV，吸附到纹素中心（+0.5 → 落在纹素中心而不是边界，
            //     否则双线性会把倒影糊成半透明一片）。
            float2 suv = input.grabPos.xy / input.grabPos.w;
            suv = (floor(suv * pixelRes) + 0.5) / pixelRes;

            // (2) 两路**去相关**的 fbm 噪声位移（核心扰动层）。
            //     np 先把定义域量化到格子上 → 位移场天然是「一块一块跳」的像素波动。
            //     两路用不同倍频 + 不同偏移，避免 x/y 位移同源（同源会让水纹沿对角线拉长）。
            float2 np = input.uv * _NoiseCells + _NoiseScroll.xy * time;
            np = floor(np) / max(_NoiseCells, 1.0);

            float nx = Fbm2(np) - 0.5;
            float ny = Fbm2(np * 1.31 + float2(19.7, 5.3)) - 0.5;

            // _RefractionJitter = 扰动强度随时间的呼吸（0 = 恒定），不做任何坐标偏移。
            float breathe = 1.0 + _RefractionJitter * sin(time * 1.7);
            suv += float2(nx, ny) * (_DistortStrength * breathe) / pixelRes;

            // 低频整体摆动：只让整条水带缓慢横移，幅度远小于上面那一层。
            suv.x += sin(time * _WaveSpeed + suv.y * _WaveFreq) * _WaveAmp / pixelRes.x;

            // (3) 位移后再量化一次，保持块状而不是连续扭曲。
            //     **严格采样**：这里就是 W 自身的抓屏 UV，不做 1-y、不做 squash、
            //     不做任何额外翻转 —— 共线性保证它本身就是精确解。
            suv = (floor(suv * pixelRes) + 0.5) / pixelRes;
            half4 refl = SAMPLE_TEXTURE2D(_ReflectionTex, sampler_ReflectionTex, saturate(suv));

            // (4) 距离衰减：只跟 depthT 有关。岸线处 fade = 1，越往开阔端越淡。
            half fade = pow(saturate((half)1.0 - depthT), max(_ReflectionFade, 0.0));

            // (5) 岸线泡沫带：贴着 depthT 起点的一条窄带。
            //     foamNoise 用已有去相关 fbm 打破齐边，呈不规则块状。
            //     `foam *= step(0, depthT)`：depthT 已被 saturate，是冗余保险，
            //     但保留它可以让「岸侧以外」在将来引入负 depthT 时自动不收泡沫。
            half foamNoise = (half)(Fbm2(np * 2.3 + float2(7.7, 3.1)) - 0.5);
            half foam      = (half)1.0 - smoothstep(0.0, max(_FoamWidth, 1e-4), depthT + foamNoise * _FoamWidth);
            foam *= (half)step(0.0, depthT);
            foam  = Posterize(saturate(foam * 1.4));

            // (6) 色带坐标：几何深度 → pow 曲线 → 两种去相关噪声抖动 → 泡沫处压深。
            half bandT = saturate(pow(depthT, max(_ColorCurve, 0.01)));
            bandT = saturate(bandT + (half)(nx) * _ColorNoise);
            bandT = saturate(bandT + (half)(Fbm2(np * 0.55 + float2(3.3, 8.9)) - 0.5) * _DeepNoise);
            bandT = lerp(bandT, (half)1.0, foam);   // 泡沫下方推到深色，压掉岸线亮边

            half3 waterColor = lerp(_ShallowColor.rgb, _DeepColor.rgb, bandT);
            half  waterAlpha = lerp(_ShallowColor.a,  _DeepColor.a,  bandT);

            // (7) 光照：手写 Lambert + Blinn-Phong，**不引入 PBR / BRDF 表**。
            //     ---- 不变量（别「顺手修好」）----
            //     lightTerm（ambient + diffuse）**只能**乘在 waterColor 上。
            //     refl.rgb **永远不许**乘 ambient/diffuse，只许乘 lerp(1, atten, _ShadowStrength)：
            //     RT 里的像素是主相机渲出来的、**已经烘过光照**的精灵，再乘一次就是双重曝光。
            //     受光只作用于三样：① 水体本体色 waterColor；② 水面高光；③ 阴影衰减。
            half3 ambient = SampleSH(float3(0.0, 1.0, 0.0)) * _AmbientStrength;

            // GetMainLight(shadowCoord) 内部就会把 MainLightRealtimeShadow(shadowCoord)
            // 写进 light.shadowAttenuation（RealtimeLights.hlsl:110-115），
            // 所以直接读这个字段，不再单独调一次 MainLightRealtimeShadow —— 避免两次 shadowmap 采样。
            Light mainLight = GetMainLight(input.shadowCoord);

            // 水面恒水平 → 世界法线固定 (0,1,0)，**不读 mesh normal**。
            // 前提：水面 quad 不倾斜；若将来要支持倾斜水面，法线必须改为几何法线。
            half3 N = normalize(float3(nx * _WaveNormalStrength, 1.0, ny * _WaveNormalStrength));

            half ndl = saturate(dot(N, mainLight.direction));

            // 主光阴影衰减：0 = 完全在阴影里，1 = 全亮。
            // 无阴影编译分支时 MainLightRealtimeShadow 内部直接返回 1。
            half atten = (half)mainLight.shadowAttenuation;

            half3 diffuse = mainLight.color * (ndl * _DiffuseStrength * atten);

            // 光照乘数：**_LightFloor 是地基亮度**，让颜色被当 albedo 用时不会被低环境光乘死
            // （否则遮挡区 ambient 掉到个位数，水面整体暗 40%+）。
            half3 lightTerm = (half3)_LightFloor + ambient + diffuse;

            // 附加光：照抄 Sprite3D / URP 的 LIGHT_LOOP_BEGIN/END（Forward+ 走 cluster 迭代，
            // 非 cluster 退化为 for 循环）。宏内部**按名字引用 `inputData`**，
            // 所以这个局部变量必须叫 inputData，不能改名。
            // 仍然只有简单 Lambert（ndl × distance/shadow 衰减），不引入 PBR 表。
            // 累加进 lightTerm（而不是直接写 waterLit），保证「光只乘 albedo 一次」。
            #if defined(_ADDITIONAL_LIGHTS) || defined(_ADDITIONAL_LIGHTS_VERTEX)
            InputData inputData = (InputData)0;
            inputData.positionWS              = input.positionWS;
            inputData.positionCS              = input.positionCS;
            inputData.normalWS                = N;
            inputData.viewDirectionWS         = GetWorldSpaceNormalizeViewDir(input.positionWS);
            inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
            inputData.shadowMask              = half4(1, 1, 1, 1);

            uint addLightCount = GetAdditionalLightsCount();
            LIGHT_LOOP_BEGIN(addLightCount)
                Light addLight = GetAdditionalLight(lightIndex, input.positionWS);
                half addNdl   = saturate(dot(N, addLight.direction));
                half addAtten = (half)(addLight.distanceAttenuation * addLight.shadowAttenuation);
                lightTerm += addLight.color * (addNdl * _DiffuseStrength * addAtten);
            LIGHT_LOOP_END
            #endif

            // 水体本体色 = albedo × 光照乘数。光照**只在这里乘一次**。
            half3 waterLit = waterColor * lightTerm;

            // 高光：Blinn-Phong 半程向量 → 硬像素化（step 输出严格 0/1）。
            // 原 (8) 基于 ny 的阈值碎光已被真实 specular 取代；_GlintThreshold 现在
            // 就是这条高光的阈值，_GlintStrength 是它的额外增益。
            half3 viewDir = normalize(_WorldSpaceCameraPos - input.positionWS);
            half3 H = normalize(mainLight.direction + viewDir);
            half  spec = pow(saturate(dot(N, H)), max(_SpecPower, 1.0)) * _SpecStrength * atten;
            spec = (half)step(_GlintThreshold, spec);
            waterLit += spec * _GlintStrength * mainLight.color;

            // (8) 叠倒影：反射只乘 tint、衰减与**阴影衰减**，不乘任何光照项。
            half  reflMask = saturate(refl.a * _ReflectionStrength * fade);
            half3 reflLit  = refl.rgb * lerp((half3)1.0, (half3)atten, _ShadowStrength);
            half3 mixed    = lerp(waterLit, reflLit * _ReflectionTint.rgb, reflMask);

            // 泡沫压在倒影之上：岸线处的水花应该盖住倒影最下面那一截。
            // 泡沫是**扁平风格色**，刻意不吃 diffuse/ambient（受光只作用于水体色 + 高光
            // + 阴影衰减这三样）；它只是最后叠在合成结果上的一层贴花。
            mixed = lerp(mixed, _FoamColor.rgb, foam * _FoamColor.a);

            // (9) 统一硬台阶：色带必须是台阶而不是渐变。
            mixed = Posterize(mixed);

            return half4(mixed, saturate(waterAlpha));
        }
        ENDHLSL

        Pass
        {
            Name "WaterStrict"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            // 关键字集合与 Sprite3D.shader:458-468 逐条一致，保证主光阴影 / 附加光 /
            // Forward+ cluster 循环在这个 pass 里真的编译进来（否则只是恒亮）。
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            // URP 17 的 Forward+ 关键字是 _CLUSTER_LIGHT_LOOP（_FORWARD_PLUS 已废弃）。
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
