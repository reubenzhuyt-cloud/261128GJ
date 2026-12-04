Shader "Expedition/Water2D"
{
    // 2.5D 场景里湖泊的水面。
    //
    // 数据流：
    //   WaterReflectionFeature 把「水面以上」的精灵用世界坐标镜像画进一张预建的反射 RT，
    //   并在 pass 末尾把该 RT 设为全局 _ReflectionTex；
    //   本 shader 用**抓屏 UV**采样它，做「像素栅格量化 → 程序化 fbm 噪声位移 →
    //   纵向压缩 → 距离衰减 → 硬台阶」，再叠上水色。
    //
    // 扰动层**不使用任何贴图**：噪声是 shader 内程序化 value-noise fbm。
    //   理由：天然无缝（不会像横向条纹贴图那样上下接缝不闭合）、各向同性
    //   （两个轴分别用去相关的 fbm，不会像单图取 .rg 那样轴向相关）、
    //   且零资产零导入设置。
    //
    // 坐标约定（全文件统一）：**只用抓屏（屏幕）空间，不读 quad 的 uv 方向。**
    //   本效果完全是屏幕空间的：倒影 RT、水线、泡沫都锚在屏幕 Y 上，
    //   所以深度也只能定义成「屏幕上离水线有多远」，不能挂在 quad UV 上——
    //   quad 的 uv 朝向与相机/地面遮挡关系纠缠，翻一次就会让倒影整段被 fade 压没。
    //   belowLine = _ShorelineScreenY - screenUV.y   > 0 即水线以下
    //   depthT    = saturate(belowLine / _WaterSpan)  0 = 水线，1 = 水面最下方
    //   几何深度（depthT）驱动倒影压缩与距离衰减；色带坐标 bandT 由它经
    //   pow 曲线 + 噪声抖动派生，所以色带边界不再是直线横条。
    //
    // 水面不参与 PBR 光照（本项目水面只做像素风表现），只取主光方向做一点微光。
    // 所有表现数值全部是材质属性，代码里不写死任何数值。
    Properties
    {
        [Header(Color)]
        _ShallowColor ("Shallow Color (水线附近)", Color) = (0.35, 0.75, 0.85, 0.75)
        _DeepColor ("Deep Color (远离水线)", Color) = (0.05, 0.22, 0.42, 0.95)
        // 深度曲线：depthT = pow(depthT, _ColorCurve)，depthT 是**屏幕**上离水线的归一化距离。
        // <1 让水线附近颜色变化更快、深处更平缓，避免等距横色带；>1 反之。
        _ColorCurve ("Color Curve (深度曲线)", Range(0.3, 3)) = 0.75
        // 色带边缘的噪声抖动幅度：bandT += nx * _ColorNoise（nx 已是 Fbm2() - 0.5，有符号）。
        // 用已有的去相关噪声打破「横色带是直线」的观感，不新增采样。
        _ColorNoise ("Color Noise (色带边缘抖动)", Range(0, 1)) = 0.35
        // 深水区大块明暗起伏：只叠在 bandT 上、频率比 _NoiseCells 低一个量级，
        // 避免最深处塌成一块纯色（不产生新采样，复用 Fbm2）。
        _DeepNoise ("Deep Noise (深水大块起伏)", Range(0, 0.5)) = 0.12

        [Header(Foam)]
        // 水线泡沫带：压在岸线上的浅色破碎带，用来消掉「亮边 + 暗带」的接缝感。
        _FoamColor ("Foam Color", Color) = (0.86, 0.95, 1.0, 1.0)
        // 泡沫带宽度，单位 = **抓屏 UV**（屏幕高度的比例）。
        // 0.035 ≈ 832 高的 29px；0 = 关闭泡沫。
        _FoamWidth ("Foam Width (抓屏 UV)", Range(0, 0.2)) = 0.035
        // 泡沫边缘的破碎程度：0 = 边缘整齐，1 = 高度不规则。
        _FoamNoise ("Foam Noise (边缘破碎)", Range(0, 1)) = 0.6

        [Header(Reflection)]
        _ReflectionStrength ("Reflection Strength", Range(0, 1)) = 0.65
        _ReflectionTint ("Reflection Tint", Color) = (0.55, 0.75, 0.95, 1)
        // 倒影随「水线以下距离」衰减的指数：fade = pow(1 - depthT, _ReflectionFade)。
        // depthT 已经是「离水线多远」，所以 fade 在水线处 = 1、越往下越淡，方向不再需要翻转。
        // 0 = 不衰减；1.5 ≈ 深度 50% 处剩 35%；≥3 = 只在水线附近留一条亮边。
        _ReflectionFade ("Reflection Fade (距离衰减指数)", Range(0, 4)) = 1.5

        [Header(Squash)]
        // 倒影纵向压缩比：1 = 不压缩，越小压得越扁。越往相机侧越扁，水线处不压缩。
        _ReflectSquash ("Reflect Squash (1=不压缩)", Range(0.2, 1)) = 0.65
        // 水线在抓屏 UV 空间的归一化 Y（0 = 屏幕底，1 = 屏幕顶）。
        // 本作相机固定，按实际构图在材质里填一次即可；填错只会在中段产生轻微的
        // 竖向「收腰」，水线那一行仍然精确对齐（depthT→0 时压缩系数→1）。
        _ShorelineScreenY ("Shoreline Screen Y (抓屏 UV)", Float) = 0.5
        // 可见水面在抓屏 UV 里占的高度（水线 → 水面最下沿）。
        // 当前构图 行 306→426 / 832 ≈ 0.144，故默认 0.145。
        // depthT = (水线 - 屏幕Y) / _WaterSpan，用来把屏幕距离归一化，0=水线，1=水面最下方。
        _WaterSpan ("Water Span (抓屏 UV 高度)", Range(0.02, 0.6)) = 0.145

        [Header(Pixel Style)]
        // 量化目标分辨率（像素）。取样对齐 RT 纹素，避免双线性把倒影糊成一片。
        _PixelRes ("Pixel Resolution (x,y)", Vector) = (384, 832, 0, 0)
        // 最后的统一硬台阶数：颜色被 floor(c * _Posterize) / _Posterize 量化。
        _Posterize ("Posterize Steps (色阶数)", Range(2, 32)) = 10

        [Header(Distortion)]
        // 噪声格子数：越大格子越细（波纹越碎）；越小越接近整片缓慢起伏。
        // 这是「跨整个抓屏 UV 的格子数」，所以 18 ≈ 每个格子约占屏幕宽度的 1/18。
        _NoiseCells ("Noise Cells (噪声格子数)", Float) = 18
        // 每秒滚动多少个格子（x/y 不同速 → 斜向漂移）。噪声域本身也会先量化成格子，
        // 所以滚动时表现为「一格一格跳」的像素波动，而不是平滑蠕动。
        _NoiseScroll ("Noise Scroll (格/秒)", Vector) = (0.35, 0.18, 0, 0)
        // 噪声位移幅度，单位 = 像素（内部除以 _PixelRes 换算回 UV）。
        _DistortStrength ("Distort Strength (pixels)", Float) = 12

        [Header(Wave)]
        // 低频整体摆动：叠加在噪声之上，幅度应远小于噪声项，只负责「整条水带缓慢晃」。
        _WaveSpeed ("Wave Speed", Float) = 0.35
        _WaveFreq ("Wave Frequency", Float) = 12
        _WaveAmp ("Wave Amplitude (pixels)", Float) = 1.2
        // 噪声位移强度随时间的呼吸幅度（0 = 恒定，1 = 强度在 0..2 倍之间起伏）。
        _RefractionJitter ("Refraction Jitter (强度呼吸)", Range(0, 2)) = 0.35

        [Header(Glint)]
        // 碎光的**固定加光亮**（语义变更：原先是高次幂前的乘子，现在是阈值命中后叠加的固定量）。
        _GlintStrength ("Glint Strength (碎光加亮)", Range(0, 2)) = 0.8
        // 碎光阈值：第二路噪声归一到 [0,1] 后超过该值才补一块亮像素。
        // 越高越稀（0.86 ≈ 14% 的水面像素命中）。阈值式硬像素，不做二次量化。
        _GlintThreshold ("Glint Threshold (碎光阈值)", Range(0.5, 0.99)) = 0.86
    }

    SubShader
    {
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
            half   _ReflectSquash;
            half   _ShorelineScreenY;
            half   _WaterSpan;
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
        // 权重和为 1，因此返回值恒在 [0,1]；2.03 而非整数 2.0 是为了让各八度格子不共边，
        // 避免出现「大格子套小格子」的规则重复感。返回值 0.5 即中性。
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
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS  : SV_POSITION;
            float3 positionWS  : TEXCOORD1;
            // 抓屏空间位置（ComputeGrabScreenPos 的等价物），w 保留到片元再做透视除法。
            float4 grabPos     : TEXCOORD2;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        Varyings Vert(Attributes input)
        {
            Varyings o = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input, o);
            VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
            o.positionCS = pos.positionCS;
            o.positionWS = pos.positionWS;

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

            // (0) 抓屏 UV，并吸附到像素栅格中心（floor + 0.5）。
            //     +0.5 是为了落在纹素中心而不是边界，否则双线性会把倒影糊成半透明一片。
            //     screenUV 在整个 frag 里**冻结不动**，只给泡沫/深度做屏幕锚定用；
            //     suv 是采样空间，会被扰动与纵向压缩改写。
            float2 screenUV = input.grabPos.xy / input.grabPos.w;
            screenUV = (floor(screenUV * pixelRes) + 0.5) / pixelRes;
            float2 suv = screenUV;

            // (1) 深度轴 = **屏幕空间上到水线的距离**，完全不读 quad 的 uv。
            //     整个效果（倒影 RT、水线、泡沫、衰减）都是屏幕空间的，深度若挂在
            //     quad UV 上，一旦 quad 朝向与遮挡关系变化，轴就会反，倒影会被 fade 整段压没。
            //       belowLine = _ShorelineScreenY - screenUV.y → >0 = 水线以下，<0 = 水线以上
            //       depthT    = saturate(belowLine / _WaterSpan) → 0 = 水线，1 = 水面最下方
            //     因此 depthT 越大 = 屏幕上越往下（越靠近相机），fade / 色带 / 压缩共用这一个量。
            //     用**冻结的** screenUV 计算：这一行的值不能在扰动/压缩后重算，否则深度会跟着抖。
            half belowLine = (half)(_ShorelineScreenY - screenUV.y);
            half depthT    = saturate(belowLine / max(_WaterSpan, 0.0001));

            // (2) 两路**去相关**的 fbm 噪声位移（核心扰动层）。
            //     np 先乘上格子数再 floor，等于把噪声的定义域本身量化到格子上，
            //     所以位移场天然是「一块一块跳」的像素波动，不会出现平滑蠕动。
            //     定义域也用**抓屏 UV**（不再用 quad 的 input.uv），整片效果只剩屏幕空间这一套坐标。
            //     两路用不同的 1.31 倍频 + 不同偏移，避免 x/y 位移同源（同源会让水纹
            //     沿对角线整体拉长，看起来像「整条带子在扭」——正是要修掉的问题）。
            float2 np = suv * _NoiseCells + _NoiseScroll.xy * time;
            np = floor(np) / max(_NoiseCells, 1.0);

            float nx = Fbm2(np) - 0.5;
            float ny = Fbm2(np * 1.31 + float2(19.7, 5.3)) - 0.5;

            // _RefractionJitter = 扰动强度随时间的呼吸（0 = 恒定），不做任何坐标偏移。
            float breathe = 1.0 + _RefractionJitter * sin(time * 1.7);
            suv += float2(nx, ny) * (_DistortStrength * breathe) / pixelRes;

            // 低频整体摆动：只让整条水带缓慢横移，幅度应远小于上面那一层。
            suv.x += sin(time * _WaveSpeed + suv.y * _WaveFreq) * _WaveAmp / pixelRes.x;

            // (3) 倒影纵向压缩（透视里倒影会被压扁）。
            //     suv.y' = shoreY + (suv.y - shoreY) * scale，
            //     scale = lerp(1, 1/_ReflectSquash, depthT)
            //     → 水线那一行 scale = 1，采样原位（严格对齐，不出现接缝）；
            //       越往相机侧（深度越大）scale 越大（>1，因为 _ReflectSquash < 1），
            //       采样点被推得更远，视觉上倒影越压越扁 —— 即「水线附近压缩最少、越大越压扁」。
            float shoreY = _ShorelineScreenY;
            float squashScale = lerp(1.0, 1.0 / max(_ReflectSquash, 0.05), depthT);
            suv.y = shoreY + (suv.y - shoreY) * squashScale;

            // (4) 位移后再量化一次，保持块状而不是连续扭曲。
            suv = (floor(suv * pixelRes) + 0.5) / pixelRes;
            half4 refl = SAMPLE_TEXTURE2D(_ReflectionTex, sampler_ReflectionTex, saturate(suv));

            // (5) 水线泡沫带：锚在**可见水线**的屏幕坐标上（用第 (1) 步算好的 belowLine）。
            //       → 水线以下越深，belowLine 越大，smoothstep 快速升到 1，foam 降到 0，
            //         于是只在岸线贴一条窄带；
            //       → 水线**以上** belowLine < 0，smoothstep 钳到 0 会让 foam = 1，
            //         所以必须再乘 step(0, belowLine) 把岸上那一侧彻底压成 0
            //         （否则岸线以上会整片刷白，正是要修掉的亮边）。
            //     foamNoise 用已有去相关 fbm 打破齐边，让泡沫边缘呈不规则块状。
            //     belowLine 来自冻结的 screenUV（未被扰动/压缩改写），泡沫不会随倒影一起扭。
            half foamNoise = (half)(Fbm2(np * 2.3 + float2(7.7, 3.1)) - 0.5);
            half foamEdge  = _FoamWidth * (half)(0.65 + 0.9 * _FoamNoise);
            half foam      = 1.0 - smoothstep(0.0, max(foamEdge, 1e-4), belowLine + foamNoise * foamEdge);
            foam *= (half)step(0.0, belowLine);   // 水线以上恒 0
            foam  = Posterize(saturate(foam * 1.4));

            // (6) 水面本体色：先把几何深度改造成**不规则**的色带坐标，再做插值。
            //     ① pow 曲线把等距分层拉开（_ColorCurve < 1 → 水线附近过渡更快）；
            //     ② 加上已有去相关噪声 nx 的偏移 → 色带边界沿列起伏，不再是直线横条；
            //     ③ 再叠一层**低频**大块起伏，避免最深处塌成纯色；
            //     ④ 泡沫覆盖处把浅色权重压掉，避免泡沫下方透出一条亮镶边。
            //     复用第 (2) 步算好的 np，只多一次低倍频 Fbm2，不新增任何贴图采样。
            half bandT = saturate(pow(depthT, max(_ColorCurve, 0.01)));
            bandT = saturate(bandT + (half)(nx) * _ColorNoise);
            bandT = saturate(bandT + (half)(Fbm2(np * 0.55 + float2(3.3, 8.9)) - 0.5) * _DeepNoise);
            bandT = lerp(bandT, (half)1.0, foam);   // 泡沫下方推到深色，压掉水线亮边

            half3 waterColor = lerp(_ShallowColor.rgb, _DeepColor.rgb, bandT);
            half  waterAlpha = lerp(_ShallowColor.a,  _DeepColor.a,  bandT);

            // (7) 距离衰减：depthT 本身就是「离水线多远」，所以水线处 fade = 1、越往下越淡。
            //     不要在这里再翻一次符号（曾经出现过 1-depthT 与深度轴打架，导致倒影整段消失）。
            //     用与色带**同源**的 depthT，不受噪声偏移影响。
            half fade = pow(saturate(1.0 - depthT), max(_ReflectionFade, 0.0));

            // (8) 叠倒影：只在水里有像素时可见（refl.a），乘 tint + 衰减。
            half  reflMask  = saturate(refl.a * _ReflectionStrength * fade);
            half3 reflColor = refl.rgb * _ReflectionTint.rgb;
            half3 mixed     = lerp(waterColor, reflColor, reflMask);

            // 泡沫压在倒影之上：水线处的水花应该盖住倒影最下面那一截。
            mixed = lerp(mixed, _FoamColor.rgb, foam * _FoamColor.a);

            // (9) 像素碎光：阈值式硬像素，**不做二次 Posterize**。
            //     原先 `Posterize(pow(x, _GlintPower) * _GlintStrength)` 会先把值量化到
            //     1/_Posterize 步进，绝大多数像素被压成 0，所以幂次越小反而越看不见。
            //     现在只做一次阈值判断：噪声超过 _GlintThreshold 的像素叠一块固定亮色，
            //     step 输出严格 0/1，天然就是块状硬边（不引入任何渐变）。
            //     ny 在 [-0.5,0.5]，+0.5 归一到 [0,1]。
            half glintN  = saturate((half)(ny) + (half)0.5);
            half sparkle = step(_GlintThreshold, glintN);
            mixed += sparkle * _GlintStrength * _ReflectionTint.rgb;

            // (10) 统一硬台阶：色带必须是台阶而不是渐变。
            mixed = Posterize(mixed);

            // 水线以上（belowLine < 0）不输出任何像素：depthT 被钳到 0 只是为了让
            // 色带/衰减有定义，真正的「岸上不画水」靠这只 alpha 门控。
            // 这里必须显式乘 step(0, belowLine)，否则水面以上会留下半透明水色。
            half aboveWater = (half)step(0.0, belowLine);
            half alpha = saturate((waterAlpha + reflMask * waterAlpha) * aboveWater);
            return half4(mixed, alpha);
        }
        ENDHLSL

        Pass
        {
            Name "Water"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
