Shader "Expedition/IconLit3D"
{
    Properties
    {
        [MainTexture] _MainTex ("Icon (RGB / Alpha)", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5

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

        [Header(Render State)]
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 0
        [Enum(Off, 0, On, 1)] _ZWrite ("ZWrite", Float) = 1
        _ShadowCutoff ("Shadow Caster Alpha Cutoff", Range(0, 1)) = 0.5
        // Cull Off 时物体翻到背面，贴图会左右镜像；开启后按面朝向翻转 U 补偿。
        [Toggle] _BackfaceFlip ("背面翻转 UV", Float) = 1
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

        TEXTURE2D(_MainTex);  SAMPLER(sampler_MainTex);
        TEXTURE2D(_MaskTex);  SAMPLER(sampler_MaskTex);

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
            half   _Cull;
            half   _ZWrite;
            half   _ShadowCutoff;
            half   _BackfaceFlip;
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

        // 用面朝向补偿 UV.x：Cull Off 的平面翻到背面时，顶点 UV 没有镜像，
        // 但观察者看到的是「翻转后的几何」，因此贴图看起来左右颠倒。
        // 翻 U 之后正反两面看到的是同一张正方向的图。_ST 必须在翻转之后再应用。
        float2 ApplyBackfaceFlipUV(float2 rawUV, float faceSign, float4 st)
        {
            float u = faceSign > 0.0 ? rawUV.x : 1.0 - rawUV.x;
            return float2(u * st.x + st.z, rawUV.y * st.y + st.w);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull [_Cull]
            ZWrite [_ZWrite]
            ZTest LEqual
            Blend One Zero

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
            #pragma shader_feature_local_fragment _BACKFACEFLIP_ON

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            // 注意 2D 贴图 UV 的竖轴方向随 _MainTex_ST 走；翻转只用 v 面的 UV 原始值。

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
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
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            // FRONT_FACE_SEMANTIC 只能出现在像素着色器输入上，因此单独包一层。
            struct FragInput
            {
                Varyings interpolated;
                FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);

                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs nrm = GetVertexNormalInputs(input.normalOS);

                o.positionCS  = pos.positionCS;
                o.positionWS  = pos.positionWS;
                o.normalWS    = nrm.normalWS;
                o.viewDirWS   = GetWorldSpaceViewDir(pos.positionWS);
                // _ST 延后到 frag 里翻转之后再应用，避免 offset 被二次偏移。
                o.uv          = input.uv;
                o.shadowCoord = GetShadowCoord(pos);
                return o;
            }

            float3 BuildReliefNormal(float2 uv, float3 geomNormalWS)
            {
                float2 c = uv * 2.0 - 1.0;
                float r2 = saturate(dot(c, c));
                float dome = sqrt(saturate(1.0 - r2));
                float3 nTS = normalize(float3(c.x, c.y, dome + 1e-4));

                float3 n = normalize(geomNormalWS);
                float3 up = abs(n.y) > 0.999 ? float3(0, 0, 1) : float3(0, 1, 0);
                float3 tangent = normalize(cross(up, n));
                float3 bitangent = cross(n, tangent);

                float3 relief = nTS.x * tangent + nTS.y * bitangent + nTS.z * n;
                return normalize(lerp(n, relief, _ReliefStrength));
            }

            half4 Frag(FragInput fin) : SV_Target
            {
                Varyings input = fin.interpolated;
                UNITY_SETUP_INSTANCE_ID(input);

                // 背面（Cull Off 时物体转了 180°）翻转 U，让正反两面看到同一方向的图。
                // _BackfaceFlip == 0 时把符号钉成 +1，退化为原行为，便于对比调试。
                float faceSign = lerp(1.0, IS_FRONT_VFACE(fin.facing, 1.0, -1.0), _BackfaceFlip);
                float2 uv = ApplyBackfaceFlipUV(input.uv, faceSign, _MainTex_ST);

                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                // 遮罩用同一套面朝向翻转，保证挖洞位置跟着贴图走。
                half  mask = SampleMask(ApplyBackfaceFlipUV(input.uv, faceSign, _MaskTex_ST));

                clip(tex.a - _Cutoff);
                clip(mask - _MaskCutoff);

                half flip = dot(normalize(input.normalWS), normalize(input.viewDirWS)) < 0.0 ? -1.0 : 1.0;
                float3 geomN = normalize(input.normalWS) * flip;
                float3 N = BuildReliefNormal(uv, geomN);
                float3 V = normalize(input.viewDirWS);

                float2 c = uv * 2.0 - 1.0;
                float r2 = saturate(dot(c, c));

                float3 albedo = tex.rgb * _BaseColor.rgb;
                half  alpha  = tex.a * _BaseColor.a * mask;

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

                return half4(color, alpha);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            Cull Off
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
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

                #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif

                o.positionCS = positionCS;
                o.uv = TRANSFORM_TEX(input.uv, _MainTex);
                return o;
            }

            half4 ShadowFrag(ShadowVaryings input) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                half  mask = SampleMask(TRANSFORM_TEX(input.uv, _MaskTex));
                clip(tex.a - _ShadowCutoff);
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
                o.uv = TRANSFORM_TEX(input.uv, _MainTex);
                return o;
            }

            half4 DepthFrag(DepthVaryings input) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                half  mask = SampleMask(TRANSFORM_TEX(input.uv, _MaskTex));
                clip(tex.a - _Cutoff);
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
                o.normalWS = nrm.normalWS;
                o.uv = TRANSFORM_TEX(input.uv, _MainTex);
                return o;
            }

            half4 DepthNormalsFrag(DNVaryings input) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                half  mask = SampleMask(TRANSFORM_TEX(input.uv, _MaskTex));
                clip(tex.a - _Cutoff);
                clip(mask - _MaskCutoff);
                return half4(normalize(input.normalWS) * 0.5 + 0.5, 0.0);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
