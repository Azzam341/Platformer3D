// Additive, unlit glow used by the attack VFX (trails, impact particles).
// One shader, three procedural shapes so no textures are needed:
//   Trail   - soft falloff across the strip width (uv.y), bright core. Colour = vertex colour * _Color.
//   Radial  - soft round sprite for billboard/stretched particles.   Colour = vertex colour * _Color.
//   Fresnel - rim-lit volume for meshes (hitbox sphere).             Colour = _Color (no vertex colours).
// _Color is HDR, so values above 1 feed the scene's Bloom.
// _Opacity: 0 = pure additive glow, 1 = normal alpha blend; in between keeps colours readable on bright ground.
Shader "Platformer/VFX Additive"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1, 1, 1, 1)
        [Enum(Trail, 0, Radial, 1, Fresnel, 2)] _Shape ("Shape", Float) = 0
        _Softness ("Edge Softness", Range(0.01, 1)) = 0.7
        _Core ("Hot Core", Range(0, 2)) = 0.6
        _FresnelPower ("Fresnel Power", Range(0.5, 8)) = 2.5
        _FillAlpha ("Fill Alpha (Fresnel)", Range(0, 1)) = 0.12
        _Opacity ("Opacity (0 Additive - 1 Alpha)", Range(0, 1)) = 0.5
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

        Pass
        {
            Name "VFXAdditive"
            Tags { "LightMode" = "UniversalForward" }

            Blend One OneMinusSrcAlpha // premultiplied: additive at _Opacity 0, alpha-blended at 1
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Shape;
                half _Softness;
                half _Core;
                half _FresnelPower;
                half _FillAlpha;
                half _Opacity;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                half4  color      : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                half4  color      : COLOR;
                float3 normalWS   : TEXCOORD1;
                float3 viewDirWS  : TEXCOORD2;
            };

            Varyings vert (Attributes input)
            {
                Varyings o;
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = pos.positionCS;
                o.uv = input.uv;
                o.color = input.color;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.viewDirWS = GetWorldSpaceViewDir(pos.positionWS);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                half4 c;
                half mask;
                if (_Shape < 0.5) // Trail
                {
                    half d = abs(i.uv.y * 2.0 - 1.0);
                    mask = 1.0 - smoothstep(1.0 - _Softness, 1.0, d);
                    c = i.color * _Color;
                }
                else if (_Shape < 1.5) // Radial
                {
                    half d = length(i.uv * 2.0 - 1.0);
                    mask = 1.0 - smoothstep(1.0 - _Softness, 1.0, d);
                    mask *= mask;
                    c = i.color * _Color;
                }
                else // Fresnel
                {
                    half ndv = abs(dot(normalize(i.normalWS), normalize(i.viewDirWS)));
                    mask = _FillAlpha + pow(1.0 - saturate(ndv), _FresnelPower);
                    c = _Color;
                }

                half a = saturate(c.a * mask);
                half3 rgb = c.rgb + pow(mask, 4.0) * _Core; // white-hot centre
                return half4(rgb * a, a * _Opacity);
            }
            ENDHLSL
        }
    }
}
