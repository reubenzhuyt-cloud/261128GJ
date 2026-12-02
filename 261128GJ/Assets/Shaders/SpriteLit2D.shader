Shader "Expedition/SpriteLit2D"
{
    Properties
    {
        [MainTexture] _MainTex ("Icon (RGB / Alpha)", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _Cutoff ("Alpha Cutoff (0 = off)", Range(0, 1)) = 0

        [Header(Mask)]
        _MaskTex ("Mask (white = keep)", 2D) = "white" {}
        _MaskChannel ("Mask Channel (0=R 1=G 2=B 3=A)", Range(0, 3)) = 3
        _MaskCutoff ("Mask Cutoff", Range(0, 1)) = 0.01
        _MaskStrength ("Mask Strength", Range(0, 1)) = 1.0

        [Header(Lighting)]
        _ReliefStrength ("Relief Normal Strength", Range(0, 1)) = 0.55
        _DiffuseWrap ("Diffuse Wrap", Range(0, 1)) = 0.35
        _LightBoost ("Directional Light Boost", Range(0, 4)) = 1.35
        _AmbientBoost ("Ambient Boost", Range(0, 4)) = 1.0
        _SpecStrength ("Sheen Strength", Range(0, 2)) = 0.18
        _Gloss ("Sheen Gloss", Range(1, 64)) = 16
        _EdgeDarken ("Edge Darken", Range(0, 1)) = 0.35
        _ShadowStrength ("Received Shadow Strength", Range(0, 1)) = 1.0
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

        // SpriteRenderer 的 Renderer.color 与排序都走顶点色；
        // 因此用普通 alpha 混合（而非 premultiplied），避免顶点色 alpha 被重复相乘。
        Cull Off
        ZWrite Off
        ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha

        HLSLINCLUDE
        // Core2D.hlsl 提供 sprite 的 instanced 翻转 / 颜色 buffer（unity_SpriteFlip / unity_SpriteColor）。
        #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        TEXTURE2D(_MainTex);  SAMPLER(sampler_MainTex);
        TEXTURE2D(_MaskTex);  SAMPLER(sampler_MaskTex);

        // 由 Unity 按贴图自动填充；刻意放在 UnityPerMaterial 之外（与内置 Sprite shader 一致），
        // 既是全局 uniform 也不影响 SRP Batcher 的材质布局。
        float4 _MainTex_TexelSize;

        CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST;
            float4 _MaskTex_ST;
            half4  _BaseColor;
            half   _Cutoff;
            half   _MaskChannel;
            half   _MaskCutoff;
            half   _MaskStrength;
            half   _ReliefStrength;
            half   _DiffuseWrap;
            half   _LightBoost;
            half   _AmbientBoost;
            half   _SpecStrength;
            half   _Gloss;
            half   _EdgeDarken;
            half   _ShadowStrength;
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

        // SpriteRenderer 在 instancing 路径下把翻转放在 per-draw instanced buffer 里；
        // Core2D 已提供 SetUpSpriteInstanceProperties() 把它搬到 unity_SpriteProps。
        void SetUpSpriteInstanceProperties2D()
        {
            SetUpSpriteInstanceProperties();
        }

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
            float2 uv         : TEXCOORD0;
            float4 color      : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv         : TEXCOORD0;
            float3 positionWS : TEXCOORD1;
            float3 normalWS   : TEXCOORD2;
            float4 shadowCoord: TEXCOORD3;
            float3 viewDirWS  : TEXCOORD4;
            half4  color      : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        Varyings Vert(Attributes input)
        {
            UNITY_SETUP_INSTANCE_ID(input);

            Varyings o = (Varyings)0;
            UNITY_TRANSFER_INSTANCE_ID(input, o);
            SetUpSpriteInstanceProperties2D();
            input.positionOS.xyz = UnityFlipSprite(input.positionOS.xyz, unity_SpriteProps.xy);

            VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
            VertexNormalInputs nrm = GetVertexNormalInputs(input.normalOS);

            o.positionCS  = pos.positionCS;
            o.positionWS  = pos.positionWS;
            o.normalWS    = nrm.normalWS;
            o.viewDirWS   = GetWorldSpaceViewDir(pos.positionWS);
            o.uv          = TRANSFORM_TEX(input.uv, _MainTex);
            o.shadowCoord = GetShadowCoord(pos);
            o.color       = input.color * unity_SpriteColor;
            return o;
        }

        // 贴图亮度 × alpha（预乘）：透明边不该贡献假的高光/起伏。
        half LumaAt(float2 uv)
        {
            half4 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
            return dot(c.rgb, half3(0.299, 0.587, 0.114)) * c.a;
        }

        // 与 IconLit3D.BuildReliefNormal 同一套数学：UV 穹顶 → 切线基 → 按 _ReliefStrength 插值到几何法线。
        // 2D 面片额外加一项贴图亮度梯度（3 次采样），让图案本身也能读出起伏。
        float3 BuildReliefNormal2D(float2 uv, float3 geomNormalWS)
        {
            float2 c = uv * 2.0 - 1.0;
            float r2 = saturate(dot(c, c));
            float dome = sqrt(saturate(1.0 - r2));
            float3 nTS = normalize(float3(c.x, c.y, dome + 1e-4));

            float2 texel = max(_MainTex_TexelSize.xy, float2(1e-6, 1e-6));
            half l0 = LumaAt(uv);
            half lx = LumaAt(uv + float2(texel.x, 0.0));
            half ly = LumaAt(uv + float2(0.0, texel.y));
            float2 grad = float2(lx - l0, ly - l0);

            nTS = normalize(float3(nTS.x + grad.x * _ReliefStrength,
                                   nTS.y + grad.y * _ReliefStrength,
                                   max(nTS.z, 1e-3)));

            float3 n = normalize(geomNormalWS);
            float3 up = abs(n.y) > 0.999 ? float3(0, 0, 1) : float3(0, 1, 0);
            float3 tangent = normalize(cross(up, n));
            float3 bitangent = cross(n, tangent);

            float3 relief = nTS.x * tangent + nTS.y * bitangent + nTS.z * n;
            return normalize(lerp(n, relief, _ReliefStrength));
        }

        // 光照公式与 IconLit3D.Frag 逐项对齐（包裹漫反射 / boost / sheen / 边缘压暗 / 阴影衰减）。
        half4 Frag(Varyings input) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(input);

            half4 tex  = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
            half  mask = SampleMask(TRANSFORM_TEX(input.uv, _MaskTex));

            // 2D 版 _Cutoff 默认 0 = 不裁剪；软边交给 alpha 混合。
            clip(tex.a - _Cutoff);

            half flip = dot(normalize(input.normalWS), normalize(input.viewDirWS)) < 0.0 ? -1.0 : 1.0;
            float3 geomN = normalize(input.normalWS) * flip;
            float3 N = BuildReliefNormal2D(input.uv, geomN);
            float3 V = normalize(input.viewDirWS);

            float2 c = input.uv * 2.0 - 1.0;
            float r2 = saturate(dot(c, c));

            // 遮罩不挖洞：乘进亮度，同时在 alpha 上再乘一次以支持软遮罩。
            half3 albedo = tex.rgb * _BaseColor.rgb * mask;
            half  alpha  = tex.a * _BaseColor.a * input.color.a * mask;

            Light mainLight = GetMainLight(input.shadowCoord);
            half3 direct = 0;

            half ndl = dot(N, mainLight.direction);
            half wrapped = saturate((ndl + _DiffuseWrap) / (1.0h + _DiffuseWrap));
            half mainAtten = mainLight.distanceAttenuation *
                             lerp(1.0h, mainLight.shadowAttenuation, _ShadowStrength);
            direct += mainLight.color * (wrapped * mainAtten);

            #if defined(_ADDITIONAL_LIGHTS)
            uint lightCount = GetAdditionalLightsCount();
            LIGHT_LOOP_BEGIN(lightCount)
                Light l = GetAdditionalLight(lightIndex, input.positionWS);
                half ndlA = dot(N, l.direction);
                half wrappedA = saturate((ndlA + _DiffuseWrap) / (1.0h + _DiffuseWrap));
                half attenA = l.distanceAttenuation *
                              lerp(1.0h, l.shadowAttenuation, _ShadowStrength);
                direct += l.color * (wrappedA * attenA);
            LIGHT_LOOP_END
            #endif

            half3 ambient = SampleSH(N) * _AmbientBoost;

            half3 H = normalize(mainLight.direction + V);
            half  sheen = pow(saturate(dot(N, H)), _Gloss) * _SpecStrength * mainAtten;

            half3 color = albedo * (ambient + direct * _LightBoost);
            color += albedo * mainLight.color * sheen;
            color *= lerp(1.0h, 1.0h - _EdgeDarken, r2);

            // 顶点色（SpriteRenderer.color / Instanced 颜色）只在这里乘一次，避免重复压暗。
            color *= input.color.rgb;

            return half4(color, alpha);
        }
        ENDHLSL

        // URP Renderer2D 用 "Universal2D" 标签挑选主 pass。
        Pass
        {
            Name "Sprite2D"
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_instancing
            ENDHLSL
        }

        // 标准 Universal Renderer 用 "UniversalForward" 标签；与 2D pass 共用同一份光照数学。
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
