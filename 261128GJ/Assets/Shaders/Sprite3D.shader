Shader "Expedition/Sprite3D"
{
    // 2.5D HD 立牌：真正的 3D 四边形面片 + 2D 立绘贴图 + 完整 URP PBR 光照。
    // 和 IconLit3D 的区别：不做伪法线（默认走 mesh 几何法线），金属度 / 光滑度真的进光照。
    //
    // 渲染路径说明：本 shader 只提供 LightMode = "UniversalForward"（不写 UniversalGBuffer）。
    //   - Forward / Forward+ 渲染器：正常走 forward pass。
    //   - Deferred 渲染器：没有 GBuffer pass 的材质会回落到 forward 补充渲染
    //     （AfterGBuffer / BeforeReflections 阶段），这是 URP 官方支持的路径。
    //   - Queue = AlphaTest + RenderType = TransparentCutout：Deferred 下也一律 forward 渲染。
    //   项目当前 PC_Renderer 为 Forward+（m_RenderingMode = 2），走 _CLUSTER_LIGHT_LOOP。
    Properties
    {
        [MainTexture] _MainTex ("Sprite (RGB / Alpha)", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1, 1, 1, 1)

        [Header(Alpha)]
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Alpha Clip", Float) = 1
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5

        [Header(Normal)]
        [Toggle(_NORMALMAP)] _UseNormalMap ("Use Normal Map", Float) = 0
        [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Range(0, 2)) = 1.0
        _ReliefStrength ("Fake Relief Strength (0 = geometry normal)", Range(0, 1)) = 0

        [Header(PBR)]
        [Toggle] _UseMetallicMap ("Use Metallic / Smoothness Map", Float) = 0
        // 通道约定（与 URP/Lit 的 _MetallicGlossMap 一致，便于美术从 URP/Lit 迁移）：
        //   R = Metallic
        //   A = Smoothness
        //   G / B 未使用（留白给后续 AO 或自定义遮罩）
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
        // 这两个是 IconLit3D 遗留的手感旋钮，Sprite3D 保留它作为 PBR 结果的后处理乘子，
        // 让美术在两个 shader 间切换时不用重新调曝光。
        _LightBoost ("Light Boost (post multiplier)", Range(0, 4)) = 1.0
        _AmbientBoost ("Ambient / GI Boost", Range(0, 4)) = 1.0
        _EdgeDarken ("Edge Darken", Range(0, 1)) = 0.35
        // 已废弃（PBR 用 GGX 代替了旧的 sheen / wrap / 阴影衰减旋钮）。
        // 保留属性只为材质在两个 shader 间切换时不丢值、不报 missing，运行时不再读取。
        _SpecStrength ("[Deprecated] Sheen Strength", Range(0, 2)) = 0.18
        _DiffuseWrap ("[Deprecated] Diffuse Wrap", Range(0, 1)) = 0.35
        _Gloss ("[Deprecated] Sheen Gloss", Range(1, 64)) = 16
        _ShadowStrength ("[Deprecated] Received Shadow Strength", Range(0, 1)) = 1.0

        [Header(Render State)]
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 0
        // Cull Off 时物体绕 Y 翻 180° 会看到「几何正面、贴图左右镜像」；
        // 开启后按面朝向翻转 U 补偿，正反两面看到同一方向的图。
        [Toggle] _BackfaceFlip ("背面翻转 UV", Float) = 1
        _ShadowCutoff ("Shadow Caster Alpha Cutoff", Range(0, 1)) = 0.5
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

        // Rect / Area Light（URP 17 的 LightType.Rectangle）没有专门的采样函数：
        // 它在 CPU 侧被当作一个 punctual light 塞进 _AdditionalLights* 数组，
        // 由 GetAdditionalLight 的 DistanceAttenuation × AngleAttenuation 统一处理，
        // 因此下面的附加光循环已经覆盖 Point / Spot / Rect，不需要额外 include。

        TEXTURE2D(_MainTex);          SAMPLER(sampler_MainTex);
        TEXTURE2D(_MaskTex);          SAMPLER(sampler_MaskTex);
        TEXTURE2D(_BumpMap);          SAMPLER(sampler_BumpMap);
        TEXTURE2D(_MetallicGlossMap); SAMPLER(sampler_MetallicGlossMap);
        TEXTURE2D(_OcclusionMap);     SAMPLER(sampler_OcclusionMap);

        // SRP Batcher 要求每个材质属性在 UnityPerMaterial 里有固定布局；
        // 贴图槽位本身不放进 CBUFFER，只放它们的 _ST。
        CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST;
            float4 _MaskTex_ST;
            float4 _BumpMap_ST;
            half4  _BaseColor;
            half   _AlphaClip;
            half   _Cutoff;
            half   _UseNormalMap;
            half   _BumpScale;
            half   _ReliefStrength;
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
            half   _SpecStrength;
            half   _DiffuseWrap;
            half   _Gloss;
            half   _ShadowStrength;
            half   _Cull;
            half   _BackfaceFlip;
            half   _ShadowCutoff;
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

        // 背面补偿：面朝向为背时把 U 镜像回来。_ST 必须在翻转之后应用，
        // 否则 offset 非 0 时会产生二次偏移。
        float2 ApplyBackfaceFlipUV(float2 rawUV, float faceSign, float4 st)
        {
            float u = faceSign > 0.0 ? rawUV.x : 1.0 - rawUV.x;
            return float2(u * st.x + st.z, rawUV.y * st.y + st.w);
        }

        // IconQuad / 内置 Plane 这类极简 quad 没有 TANGENT 通道（tangentOS 全为 0），
        // 此时从屏幕空间导数重建切线基，避免法线贴图得到错误的 TBN。
        void BuildTangentBasisFromDerivatives(float3 positionWS, float2 uv,
                                             float3 normalWS,
                                             out float3 tangentWS, out float3 bitangentWS)
        {
            float3 dpdx = ddx(positionWS);
            float3 dpdy = ddy(positionWS);
            float2 duvdx = ddx(uv);
            float2 duvdy = ddy(uv);

            // 解 UV → 世界的 2x2 线性系统；行列式退化（UV 无变化）时回落到任意正交基。
            float det = duvdx.x * duvdy.y - duvdy.x * duvdx.y;
            if (abs(det) < 1e-8)
            {
                float3 up = abs(normalWS.y) > 0.999 ? float3(0, 0, 1) : float3(0, 1, 0);
                tangentWS   = normalize(cross(up, normalWS));
                bitangentWS = cross(normalWS, tangentWS);
                return;
            }

            float invDet = rcp(det);
            tangentWS   = normalize((dpdx * duvdy.y - dpdy * duvdx.y) * invDet);
            bitangentWS = normalize((dpdy * duvdx.x - dpdx * duvdy.x) * invDet);

            // 正交化，避免插值后的法线与重建切线不垂直。
            tangentWS = normalize(tangentWS - normalWS * dot(normalWS, tangentWS));
            bitangentWS = cross(normalWS, tangentWS);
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
            #pragma shader_feature_local_fragment _BACKFACEFLIP_ON
            #pragma shader_feature_local _NORMALMAP

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            // URP 17 的 Forward+ 关键字是 _CLUSTER_LIGHT_LOOP（_FORWARD_PLUS 已废弃且会发
            // #warning，所以只声明新的）。项目 PC_Renderer 为 Forward+，附加光循环依赖它。
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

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
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            // FRONT_FACE_SEMANTIC 只能作为像素着色器输入，单独包一层。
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
                VertexNormalInputs nrm = GetVertexNormalInputs(input.normalOS, input.tangentOS);

                o.positionCS  = pos.positionCS;
                o.positionWS  = pos.positionWS;
                o.normalWS    = nrm.normalWS;
                o.tangentWS   = half4(nrm.tangentWS.xyz, input.tangentOS.w * GetOddNegativeScale());
                // UV 不在这里应用 _ST：背面翻转要在 _ST 之前做，见 frag。
                o.uv          = input.uv;
                o.shadowCoord = GetShadowCoord(pos);
                o.fogFactor   = ComputeFogFactor(pos.positionCS.z);
                return o;
            }

            // 与 IconLit3D.BuildReliefNormal 同一套 UV 穹顶数学，但这里默认 _ReliefStrength = 0，
            // 也就是默认完全走 mesh 几何法线（真 3D 面片）。
            float3 BuildReliefNormal(float2 uv, float3 geomNormalWS)
            {
                float2 c = uv * 2.0 - 1.0;
                float dome = sqrt(saturate(1.0 - dot(c, c)));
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

                // 背面（Cull Off 时物体绕 Y 转 180°）翻转 U，让正反两面看到同一方向的图。
                // _BackfaceFlip == 0 时符号钉成 +1，退化为原行为，便于对比调试。
                float faceSign = lerp(1.0, IS_FRONT_VFACE(fin.facing, 1.0, -1.0), _BackfaceFlip);
                float2 uv = ApplyBackfaceFlipUV(input.uv, faceSign, _MainTex_ST);

                half4 tex  = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                half  mask = SampleMask(ApplyBackfaceFlipUV(input.uv, faceSign, _MaskTex_ST));

                #ifdef _ALPHATEST_ON
                clip(tex.a * _BaseColor.a * mask - _Cutoff);
                #endif
                clip(mask - _MaskCutoff);

                // ---- 法线：可选法线贴图 → 否则几何法线 → 可选伪浮雕 ----
                half3 normalWS = normalize(input.normalWS);

                #ifdef _NORMALMAP
                float2 uvBump = ApplyBackfaceFlipUV(input.uv, faceSign, _BumpMap_ST);
                half4 nSample = SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvBump);
                half3 normalTS = UnpackNormalScale(nSample, _BumpScale);
                // 采样时 U 被镜像过，切线空间的 X 也要跟着翻，否则高光方向相反。
                normalTS.x *= (faceSign > 0.0 ? 1.0 : -1.0);

                // mesh 带切线就用手工 TBN；IconQuad / 内置 Plane 没有 TANGENT 通道
                // （tangentOS 退化为 0），此时从导数重建切线基。
                float3 tangentWS = input.tangentWS.xyz;
                float3 bitangentWS;
                if (dot(tangentWS, tangentWS) < 1e-6)
                {
                    BuildTangentBasisFromDerivatives(input.positionWS, uv, normalWS,
                                                     tangentWS, bitangentWS);
                }
                else
                {
                    bitangentWS = input.tangentWS.w * cross(normalWS, tangentWS);
                }

                half3x3 tangentToWorld = half3x3(tangentWS, bitangentWS, normalWS);
                normalWS = NormalizeNormalPerPixel(TransformTangentToWorld(normalTS, tangentToWorld));
                #endif

                normalWS = BuildReliefNormal(uv, normalWS);
                // 双面渲染：背面时把法线翻到面向观察者的一侧，否则背光全黑。
                normalWS *= (dot(normalWS, GetWorldSpaceNormalizeViewDir(input.positionWS)) < 0.0 ? -1.0 : 1.0);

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
                surfaceData.alpha      = tex.a * _BaseColor.a * mask;
                surfaceData.metallic   = saturate(metallic);
                surfaceData.smoothness = saturate(smoothness);
                surfaceData.occlusion  = occlusion;
                surfaceData.normalTS   = half3(0, 0, 1);
                surfaceData.emission   = half3(0, 0, 0);
                surfaceData.specular   = half3(0, 0, 0);
                surfaceData.clearCoatMask       = half(0.0);
                surfaceData.clearCoatSmoothness = half(0.0);

                half3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);

                // URP 的 BRDFData 是 PBR 的核心：金属度决定 diffuse/specular 的拆分，
                // 光滑度决定 GGX 的 perceptualRoughness。这一步保证贴图/标量真的进光照。
                BRDFData brdfData;
                InitializeBRDFData(surfaceData, brdfData);
                const BRDFData noClearCoat = (BRDFData)0;
                const bool specularHighlightsOff = false;

                // 项目没开 mixed lighting，因此 shadowMask 用全白常量；
                // 若将来启用烘焙阴影掩码，改从 SAMPLE_SHADOWMASK(lightmapUV) 取。
                half4 shadowMask = half4(1, 1, 1, 1);

                // 注意：LIGHT_LOOP_BEGIN 宏内部会引用名为 inputData 的局部变量
                // （ClusterInit(inputData.normalizedScreenSpaceUV, inputData.positionWS)），
                // 所以这个结构体必须在附加光循环之前、且变量名固定为 inputData。
                InputData inputData = (InputData)0;
                inputData.positionWS              = input.positionWS;
                inputData.positionCS              = input.positionCS;
                inputData.normalWS                = normalWS;
                inputData.viewDirectionWS         = viewDirWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask              = shadowMask;
                inputData.bakedGI                 = SampleSH(normalWS);
                #if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                #else
                inputData.shadowCoord = float4(0, 0, 0, 0);
                #endif

                AmbientOcclusionFactor aoFactor = CreateAmbientOcclusionFactor(
                    inputData.normalizedScreenSpaceUV, surfaceData.occlusion);

                // ---- 主光（Directional） ----
                Light mainLight = GetMainLight(input.shadowCoord, input.positionWS, shadowMask);
                half3 bakedGI = inputData.bakedGI;
                MixRealtimeAndBakedGI(mainLight, normalWS, bakedGI);

                half3 directLight = LightingPhysicallyBased(brdfData, noClearCoat, mainLight,
                                                           normalWS, viewDirWS, 0.0, specularHighlightsOff);

                // ---- 附加光：Point / Spot / Rect(Area) / 附加 Directional ----
                // GetAdditionalLight 内部统一处理 distanceAttenuation + AngleAttenuation(spot)、
                // light cookie（_LIGHT_COOKIES）和附加光阴影（_ADDITIONAL_LIGHT_SHADOWS），
                // 所以这个循环天然覆盖 Point / Spot / Rect，不需要再按类型分支。
                // 必须用 LIGHT_LOOP_BEGIN/END：Forward+（本项目 PC_Renderer 用 _CLUSTER_LIGHT_LOOP）
                // 下它才会走 cluster 索引，手写 for 会算错光。
                #if defined(_ADDITIONAL_LIGHTS)
                uint pixelLightCount = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light addLight = GetAdditionalLight(lightIndex, input.positionWS, shadowMask);
                    // light.shadowAttenuation 已由 GetAdditionalLight 填入（含附加光阴影），
                    // LightingPhysicallyBased 会把 distanceAttenuation * shadowAttenuation 一起乘进去。
                    directLight += LightingPhysicallyBased(brdfData, noClearCoat, addLight,
                                                           normalWS, viewDirWS, 0.0, specularHighlightsOff);
                LIGHT_LOOP_END
                #endif

                #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                // 顶点光在 URP 里是「已算好的颜色」，不是 Light 结构，所以按 diffuse 系数换算。
                directLight += VertexLighting(input.positionWS, normalWS) * brdfData.diffuse;
                #endif

                // ---- 间接光 ----
                half3 indirectLight = GlobalIllumination(brdfData, noClearCoat, 0.0, bakedGI,
                                                         aoFactor.indirectAmbientOcclusion,
                                                         input.positionWS, normalWS, viewDirWS,
                                                         inputData.normalizedScreenSpaceUV);

                // _LightBoost 乘【所有直接光之和】（主光 + 点光 + 聚光 + 面光 + 附加方向光），
                // _AmbientBoost 乘【所有间接光】，语义和 IconLit3D 一致但覆盖面完整。
                half3 color = indirectLight * _AmbientBoost + directLight * _LightBoost;

                // 边缘压暗：UV 到中心的归一化半径，纯风格化项。
                float2 c = uv * 2.0 - 1.0;
                color *= lerp(1.0h, 1.0h - _EdgeDarken, saturate(dot(c, c)));

                color = MixFog(color, InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor));
                return half4(color, surfaceData.alpha);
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
                o.uv = TRANSFORM_TEX(input.uv, _MainTex);
                return o;
            }

            half4 ShadowFrag(ShadowVaryings input) : SV_Target
            {
                half4 tex  = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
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
                o.uv = TRANSFORM_TEX(input.uv, _MainTex);
                return o;
            }

            half4 DepthFrag(DepthVaryings input) : SV_Target
            {
                half4 tex  = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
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
                o.uv         = TRANSFORM_TEX(input.uv, _MainTex);
                return o;
            }

            half4 DepthNormalsFrag(DNVaryings input) : SV_Target
            {
                half4 tex  = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                half  mask = SampleMask(TRANSFORM_TEX(input.uv, _MaskTex));
                clip(tex.a - _Cutoff);
                clip(mask - _MaskCutoff);
                return half4(NormalizeNormalPerPixel(input.normalWS) * 0.5 + 0.5, 0.0);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
