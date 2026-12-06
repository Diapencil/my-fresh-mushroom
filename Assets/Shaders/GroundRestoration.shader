Shader "My Fresh Mushroom/2D/Ground Restoration"
{
    Properties
    {
        [PerRendererData] _MainTex("Sprite Texture", 2D) = "white" {}
        _MaskTex("Mask", 2D) = "white" {}
        _NormalMap("Normal Map", 2D) = "bump" {}
        [HideInInspector] _Color("Tint", Color) = (1, 1, 1, 1)
        [HideInInspector] _RestorationProgress("Restoration Progress", Float) = 0
        [HideInInspector] _RestorationFootprint("Centre XY, Inverse Radius, Noise Scale", Vector) = (0, 0, 1, 5)
        [HideInInspector] _RestorationEdge("Noise Strength, Edge Softness", Vector) = (0.28, 0.035, 0, 0)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "CanUseSpriteAtlas" = "True"
        }
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float _RestorationProgress;
            float4 _RestorationFootprint;
            float4 _RestorationEdge;
        CBUFFER_END

        float HashCell(float2 cell)
        {
            float3 seed = frac(cell.xyx * 0.1031);
            seed += dot(seed, seed.yzx + 33.33);
            return frac((seed.x + seed.y) * seed.z);
        }

        float ValueNoise(float2 coordinate)
        {
            float2 cell = floor(coordinate);
            float2 t = frac(coordinate);
            t = t * t * (3.0 - 2.0 * t);
            float bottom = lerp(HashCell(cell), HashCell(cell + float2(1, 0)), t.x);
            float top = lerp(HashCell(cell + float2(0, 1)), HashCell(cell + float2(1, 1)), t.x);
            return lerp(bottom, top, t.y);
        }

        float2 RestorationOffset(float3 positionOS)
        {
            // Use the drawn world-space footprint independently of sprite UVs and atlas packing.
            return (TransformObjectToWorld(positionOS).xy - _RestorationFootprint.xy) * _RestorationFootprint.z;
        }

        half GroundVisibility(float2 offset)
        {
            if (_RestorationProgress <= 0.0) return 1.0;
            if (_RestorationProgress >= 1.0) return 0.0;

            float2 coordinate = offset * _RestorationFootprint.w + float2(7.3, 13.1);
            float noise = ValueNoise(coordinate) * 0.7 + ValueNoise(coordinate * 2.07) * 0.3;
            float strength = _RestorationEdge.x;
            float softness = _RestorationEdge.y;
            // Modulate the distance so the centre is always the first point to dissolve.
            float distance = length(offset) * (1.0 + (noise * 2.0 - 1.0) * strength);
            float threshold = lerp(-softness, 1.0 + strength + softness, _RestorationProgress);
            return smoothstep(threshold - softness, threshold + softness, distance);
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex RestorationVertex
            #pragma fragment RestorationFragment
            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
            };

            struct Varyings
            {
                COMMON_2D_LIT_OUTPUTS
                half4 color : COLOR;
                float2 restorationOffset : TEXCOORD4;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Lit2DCommon.hlsl"

            Varyings RestorationVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
                Varyings output = CommonLitVertex(input);
                output.color = input.color * _Color * unity_SpriteColor;
                output.restorationOffset = RestorationOffset(input.positionOS);
                return output;
            }

            half4 RestorationFragment(Varyings input) : SV_Target
            {
                input.color.a *= GroundVisibility(input.restorationOffset);
                return CommonLitFragment(input, input.color);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "NormalsRendering" }

            HLSLPROGRAM
            #pragma vertex RestorationNormalsVertex
            #pragma fragment RestorationNormalsFragment
            #pragma multi_compile_instancing

            struct Attributes
            {
                COMMON_2D_NORMALS_INPUTS
                half4 color : COLOR;
            };

            struct Varyings
            {
                COMMON_2D_NORMALS_OUTPUTS
                half4 color : COLOR;
                float2 restorationOffset : TEXCOORD4;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Normals2DCommon.hlsl"

            Varyings RestorationNormalsVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
                Varyings output = CommonNormalsVertex(input);
                output.color = input.color * _Color * unity_SpriteColor;
                output.restorationOffset = RestorationOffset(input.positionOS);
                return output;
            }

            half4 RestorationNormalsFragment(Varyings input) : SV_Target
            {
                input.color.a *= GroundVisibility(input.restorationOffset);
                return CommonNormalsFragment(input, input.color);
            }
            ENDHLSL
        }
    }
}
