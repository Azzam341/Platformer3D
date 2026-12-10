// Glowing lab monitor (title screen): shows a texture as an emissive CRT-style display with scanlines, a slow bright
// band sweeping down, brightness flicker, chromatic fringes, short glitch bursts (rows jump sideways) and optional
// drop-outs (a failing screen that blacks out now and then). Every effect runs on the shader clock (_Time), so no script
// is needed; _Seed keeps screens with the same settings out of step. URP, unlit, opaque, with fog.
Shader "Platformer3D/Monitor Screen"
{
    Properties
    {
        _MainTex ("Screen Image", 2D) = "black" {}
        [HDR] _Tint ("Tint", Color) = (1, 1, 1, 1)
        _Brightness ("Brightness", Range(0, 8)) = 1.6
        _BaseGlow ("Base Glow (black pixels)", Range(0, 0.2)) = 0.025
        _ScanlineCount ("Scanline Count", Range(50, 1200)) = 420
        _ScanlineStrength ("Scanline Strength", Range(0, 1)) = 0.22
        _BandSpeed ("Band Speed", Range(0, 1)) = 0.08
        _BandStrength ("Band Strength", Range(0, 1)) = 0.12
        _Flicker ("Flicker", Range(0, 1)) = 0.05
        _Chroma ("Chromatic Fringe", Range(0, 0.01)) = 0.0015
        _Glitch ("Glitch Rate", Range(0, 1)) = 0.15
        _Dropout ("Drop-out Rate", Range(0, 1)) = 0
        _Vignette ("Edge Darkening", Range(0, 2)) = 0.45
        _Seed ("Seed", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        Pass
        {
            Name "MonitorScreen"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Tint;
                float _Brightness;
                float _BaseGlow;
                float _ScanlineCount;
                float _ScanlineStrength;
                float _BandSpeed;
                float _BandStrength;
                float _Flicker;
                float _Chroma;
                float _Glitch;
                float _Dropout;
                float _Vignette;
                float _Seed;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float fogFactor : TEXCOORD1; };

            float Hash(float n) { return frac(sin(n * 12.9898 + 78.233) * 43758.5453); }
            float Noise1(float x) { float i = floor(x); float f = frac(x); f = f * f * (3.0 - 2.0 * f); return lerp(Hash(i), Hash(i + 1.0), f); }

            Varyings vert (Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float t = _Time.y + _Seed * 17.31;
                float2 uv = i.uv;

                // Glitch bursts: in some 1/8 s slots, bands of rows jump sideways.
                float slot = floor(t * 8.0);
                float burst = step(1.0 - _Glitch * 0.25, Hash(slot + _Seed * 3.7));
                float row = floor(uv.y * 36.0);
                uv.x += (Hash(row * 1.37 + slot * 7.3) - 0.5) * 0.05 * burst * step(0.55, Hash(row + slot));

                float2 c = float2(_Chroma * (1.0 + burst * 4.0), 0.0);
                half3 col;
                col.r = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + c).r;
                col.g = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).g;
                col.b = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv - c).b;
                col = max(col, _BaseGlow);

                float scan = 1.0 - _ScanlineStrength * (0.5 + 0.5 * sin(uv.y * _ScanlineCount * 6.2831853));
                float d = frac(uv.y + t * _BandSpeed);
                float band = exp(-pow((d - 0.5) * 9.0, 2.0)) * _BandStrength;
                float flicker = 1.0 - _Flicker * Noise1(t * 23.0);
                // Drop-outs: a failing screen goes almost black for a moment, then stutters back.
                float drop = step(1.0 - _Dropout * 0.35, Hash(floor(t * 3.0) + _Seed * 5.1));
                float power = lerp(1.0, 0.06 + 0.25 * Hash(floor(t * 30.0)), drop);
                float2 e = uv * (1.0 - uv);
                float vig = pow(saturate(e.x * e.y * 16.0), _Vignette);

                half3 rgb = (col * scan * flicker * vig + band) * _Tint.rgb * _Brightness * power;
                rgb = MixFog(rgb, i.fogFactor);
                return half4(rgb, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert (Attributes v) { Varyings o; o.positionCS = TransformObjectToHClip(v.positionOS.xyz); return o; }
            half frag (Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
