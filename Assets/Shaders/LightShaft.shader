// Additive "volumetric" light shaft for the escape door: soft beams that fade along their length (uv.y = 0 at
// the light source, 1 at the far end) and toward their side edges (uv.x), with slowly drifting dust streaks.
// Faces seen edge-on, and parts close to the camera, fade out (no hard plane edges). URP, unlit, two-sided, no textures, no depth texture.
Shader "Platformer/Light Shaft"
{
    Properties
    {
        [HDR] _Color ("Light Colour", Color) = (1, 0.97, 0.9, 1)
        _Intensity ("Intensity", Range(0, 20)) = 2.5
        _LengthFalloff ("Length Falloff", Range(0.2, 6)) = 1.6
        _EdgeSoftness ("Edge Softness", Range(0.01, 0.5)) = 0.3
        _DustScale ("Dust Streak Scale", Range(0.5, 20)) = 6
        _DustSpeed ("Dust Drift Speed", Range(0, 2)) = 0.12
        _DustAmount ("Dust Amount", Range(0, 1)) = 0.3
        _EdgeOnFade ("Edge-on Fade", Range(0, 4)) = 1
        _NearFade ("Near-camera Fade (m)", Range(0, 6)) = 2.5
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            Name "LightShaft"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Intensity;
                float _LengthFalloff;
                float _EdgeSoftness;
                float _DustScale;
                float _DustSpeed;
                float _DustAmount;
                float _EdgeOnFade;
                float _NearFade;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 viewDirWS : TEXCOORD2; float3 positionWS : TEXCOORD3; };

            float Hash(float n) { return frac(sin(n) * 43758.5453); }
            float Noise1(float x) { float i = floor(x); float f = frac(x); f = f * f * (3 - 2 * f); return lerp(Hash(i), Hash(i + 1), f); }

            Varyings vert (Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.uv = v.uv;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewDirWS = GetWorldSpaceViewDir(p.positionWS);
                o.positionWS = p.positionWS;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float along = pow(saturate(1.0 - i.uv.y), _LengthFalloff);
                float edge = smoothstep(0.0, _EdgeSoftness, i.uv.x) * smoothstep(0.0, _EdgeSoftness, 1.0 - i.uv.x);
                float dust = Noise1(i.uv.x * _DustScale + _Time.y * _DustSpeed) * Noise1(i.uv.x * _DustScale * 2.3 - _Time.y * _DustSpeed * 0.7 + 7.0);
                float shimmer = 1.0 - _DustAmount + _DustAmount * dust * 2.0;
                float facing = pow(abs(dot(normalize(i.normalWS), normalize(i.viewDirWS))), _EdgeOnFade);
                // Fade out near the camera so walking through the beam never shows a hard plane edge.
                float nearFade = _NearFade > 0.0 ? saturate((length(GetCameraPositionWS() - i.positionWS) - 0.3) / _NearFade) : 1.0;
                float a = along * edge * shimmer * facing * nearFade;
                return half4(_Color.rgb * _Intensity * a, 0);
            }
            ENDHLSL
        }
    }
}
