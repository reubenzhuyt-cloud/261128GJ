Shader "Expedition/Water2D"
{
    // 2.5D 场景里湖泊的水面。
    //
    // 数据流：
    //   WaterReflectionFeature 把「水面以上」的精灵用世界坐标镜像画进一张预建的反射 RT，
    //   并在 pass 末尾把该 RT 设为全局 _ReflectionTex；
    //   本 shader 用**屏幕 UV** 采样它，做像素量化 + 按列正弦扰动，再叠上水色。
    //
    // 水面不参与 PBR 光照（本项目水面只做像素风表现），只取主光方向做一点高光。
    // 所有表现数值全部是材质属性，代码里不写死任何数值。
    Properties
    {
        [Header(Color)]
        _ShallowColor ("Shallow Color", Color) = (0.35, 0.75, 0.85, 0.75)
        _DeepColor ("Deep Color", Color) = (0.05, 0.22, 0.42, 0.95)

        [Header(Reflection)]
        _ReflectionStrength ("Reflection Strength", Range(0, 1)) = 0.65
        _ReflectionTint ("Reflection Tint", Color) = (0.55, 0.75, 0.95, 1)

        [Header(Pixel Style)]
        // 量化目标分辨率（像素）。倒影先按这个网格吸附再采样，得到像素风块状边缘。
        _PixelRes ("Pixel Resolution (x,y)", Vector) = (384, 832, 0, 0)
        // 横向按列正弦扰动：波长随 _WaveFreq 变密，幅度以「像素」为单位除以 _PixelRes.x。
        _WaveSpeed ("Wave Speed", Float) = 1.6
        _WaveFreq ("Wave Frequency", Float) = 42
        _WaveAmp ("Wave Amplitude (pixels)", Float) = 2.5
        _RefractionJitter ("Refraction Jitter", Range(0, 2)) = 0.6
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

        CBUFFER_START(UnityPerMaterial)
            half4  _ShallowColor;
            half4  _DeepColor;
            half   _ReflectionStrength;
            half4  _ReflectionTint;
            // Vector 属性在材质布局里是 float4（不是 float2），CBUFFER 里必须写成 float4
            // 才能与 Properties 一一对应，否则 SRP Batcher 布局错位。只用 .xy。
            float4 _PixelRes;
            float  _WaveSpeed;
            float  _WaveFreq;
            float  _WaveAmp;
            half   _RefractionJitter;
        CBUFFER_END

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
            o.uv         = input.uv;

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

            // 透视除法还原成 [0,1] 的抓屏 UV。
            float2 suv = input.grabPos.xy / input.grabPos.w;

            // ---- 按列正弦扰动 ----
            // 幅度以「像素」为单位，除以横向分辨率换算回 UV 空间，与 _PixelRes 保持一致。
            float2 pixelRes = max(_PixelRes.xy, float2(1.0, 1.0));
            float wave = sin(_Time.y * _WaveSpeed + suv.y * _WaveFreq) * _WaveAmp / pixelRes.x;
            // 第二层高频抖动，打破纯正弦的规律感；强度由材质控制。
            float jitter = sin(_Time.y * (_WaveSpeed * 2.3) + suv.y * (_WaveFreq * 3.1)) *
                           (_RefractionJitter * 0.5) / pixelRes.x;
            suv.x += wave + jitter;

            // ---- 像素量化 ----
            // 把屏幕 UV 吸附到 _PixelRes 网格，采样时得到像素风的块状倒影（不做平滑插值）。
            suv = floor(suv * pixelRes) / pixelRes;

            half4 refl = SAMPLE_TEXTURE2D(_ReflectionTex, sampler_ReflectionTex, suv);

            // ---- 水色：按本地 UV 的纵向距离在浅 / 深之间插值 ----
            // 约定 quad 顶边贴在岸线（uv.y = 1），往下的深度用 1 - uv.y 表达。
            half depthT = saturate(1.0 - input.uv.y);
            half3 baseColor = lerp(_ShallowColor.rgb, _DeepColor.rgb, depthT);
            half4 baseAlpha = lerp(_ShallowColor, _DeepColor, depthT);

            // ---- 叠倒影 ----
            // 倒影只在水里有像素时可见（refl.a），避免把透明黑当成黑色染进水面。
            // 乘 _ReflectionTint 让倒影整体偏冷，视觉上像隔着一层水。
            half3 reflColor = refl.rgb * _ReflectionTint.rgb;
            half reflMask = refl.a * _ReflectionStrength;
            half3 color = lerp(baseColor, reflColor, reflMask);

            // 可选高光：主光方向在 y 轴上的分量当一点波光，不做真实 BRDF。
            half3 mainLightDir = GetMainLight().direction;
            half glint = saturate(mainLightDir.y) * 0.08;
            color += baseColor * glint;

            half alpha = saturate(baseAlpha.a + reflMask * baseAlpha.a);
            return half4(color, alpha);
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
