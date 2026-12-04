Shader "NetcodeShooter/Shot Smoke"
{
    Properties
    {
        [MainColor] _BaseColor("Smoke Color", Color) = (1, 1, 1, 1)
        [MainTexture] _BaseMap("Smoke Texture", 2D) = "white" {}
        _TextureWeight("Texture Weight", Range(0, 1)) = 0
        _Opacity("Opacity", Range(0, 1)) = 1
        _NoiseScale("Smoke Detail", Float) = 2.2
        _FlowSpeed("Smoke Flow", Float) = 0.15
        _SoftIntersectionDistance("Soft Intersection Distance", Range(0, 1)) = 0.25
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float4 _BaseMap_ST;
                float _TextureWeight;
                float _Opacity;
                float _NoiseScale;
                float _FlowSpeed;
                float _SoftIntersectionDistance;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                half fogFactor : TEXCOORD1;
            };

            float Hash(float2 p)
            {
                float3 p3 = frac(p.xyx * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            float Noise(float2 p)
            {
                float2 cell = floor(p);
                float2 t = frac(p);
                t = t * t * (3.0 - 2.0 * t);
                return lerp(lerp(Hash(cell), Hash(cell + float2(1, 0)), t.x),
                    lerp(Hash(cell + float2(0, 1)), Hash(cell + 1), t.x), t.y);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv * 2.0 - 1.0;
                float2 flow = float2(_Time.y * _FlowSpeed, -_Time.y * _FlowSpeed * 0.4);
                float coarse = Noise(uv * _NoiseScale + flow);
                float detail = Noise(uv * (_NoiseScale * 2.7) - flow * 0.6 + 7.3);
                float2 warp = (float2(coarse, detail) - 0.5) * 0.3;
                float profile = 1.0 - smoothstep(0.18, 0.98, length(uv + warp));
                float density = smoothstep(0.08, 0.9, coarse * 0.65 + detail * 0.35);
                half textureAlpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap,
                    TRANSFORM_TEX(input.uv, _BaseMap)).a;
                half mask = profile * lerp(1.0, textureAlpha, _TextureWeight) * lerp(0.35, 1.0, density);
                // Every contribution to the smoke is attenuated by the particle's alpha.
                half alpha = saturate(mask * input.color.a * _BaseColor.a * _Opacity);
                if (_SoftIntersectionDistance > 0.0)
                {
                    float rawDepth = SampleSceneDepth(GetNormalizedScreenSpaceUV(input.positionCS));
                    float sceneDepth = unity_OrthoParams.w == 0
                        ? LinearEyeDepth(rawDepth, _ZBufferParams) : LinearDepthToEyeDepth(rawDepth);
                    float particleDepth = unity_OrthoParams.w == 0
                        ? LinearEyeDepth(input.positionCS.z, _ZBufferParams) : LinearDepthToEyeDepth(input.positionCS.z);
                    alpha *= smoothstep(0.0, _SoftIntersectionDistance, sceneDepth - particleDepth);
                }
                half3 color = MixFog(input.color.rgb * _BaseColor.rgb, input.fogFactor);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
