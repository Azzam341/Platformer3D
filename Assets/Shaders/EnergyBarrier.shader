// Translucent flowing energy wall for EnergyBarrier (URP, unlit, transparent, two-sided).
// Everything is procedural (no textures): noise-warped energy flowing along _FlowDirection, travelling wave bands,
// a faint containment grid, bright soft edges, view-angle rim glow and a subtle brightness flicker.
// Patterns are measured in metres (the quad's world scale is read in the vertex shader), so every barrier has the
// same density whatever its size. "Distortion" warps the energy pattern itself; the scene behind is not refracted
// (that would need URP's Opaque Texture, which is expensive on mobile and WebGL).
// _Fill and _Dissolve are driven per renderer by EnergyBarrier.cs (MaterialPropertyBlock):
//   _Fill     0..1  forms the wall from the floor up with a bright leading edge.
//   _Dissolve 0..1  breaks the wall up with glowing noise edges, then fades it out.
// Output is premultiplied alpha; colours are HDR so the scene's Bloom picks them up.
Shader "Platformer/Energy Barrier"
{
    Properties
    {
        [HDR] _Color ("Energy Colour", Color) = (0.15, 0.65, 1.3, 1)
        [HDR] _EdgeColor ("Edge Colour", Color) = (0.55, 1.3, 2.4, 1)
        _Emission ("Emission Intensity", Range(0, 8)) = 1.8
        _Alpha ("Transparency (base opacity)", Range(0, 1)) = 0.22
        _WaveSpeed ("Wave Speed", Range(0, 5)) = 0.7
        _WaveScale ("Wave Scale (per metre)", Range(0.05, 4)) = 0.55
        _FlowDirection ("Flow Direction (xy on the surface)", Vector) = (0.15, 1, 0, 0)
        _Distortion ("Distortion Strength", Range(0, 1)) = 0.35
        _EdgeWidth ("Edge Width (metres)", Range(0.01, 1)) = 0.3
        _GridDensity ("Grid Lines per metre (0 = off)", Range(0, 6)) = 1.25
        _Flicker ("Brightness Variation", Range(0, 1)) = 0.18
        [HideInInspector] _Fill ("Fill (runtime)", Range(0, 1)) = 1
        [HideInInspector] _Dissolve ("Dissolve (runtime)", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "EnergyBarrier"
            Tags { "LightMode" = "UniversalForward" }

            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _EdgeColor;
                float _Emission;
                float _Alpha;
                float _WaveSpeed;
                float _WaveScale;
                float4 _FlowDirection;
                float _Distortion;
                float _EdgeWidth;
                float _GridDensity;
                float _Flicker;
                float _Fill;
                float _Dissolve;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float2 size       : TEXCOORD1; // surface size in metres (x = width, y = height)
                float3 normalWS   : TEXCOORD2;
                float3 viewDirWS  : TEXCOORD3;
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float a = Hash21(i);
                float b = Hash21(i + float2(1, 0));
                float c = Hash21(i + float2(0, 1));
                float d = Hash21(i + float2(1, 1));
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float Fbm(float2 p)
            {
                float v = 0.0;
                float a = 0.5;
                for (int k = 0; k < 3; k++)
                {
                    v += a * ValueNoise(p);
                    p = p * 2.03 + 17.0;
                    a *= 0.5;
                }
                return v; // 0..~0.875
            }

            Varyings vert (Attributes input)
            {
                Varyings o;
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = pos.positionCS;
                o.uv = input.uv;
                float3x3 m = (float3x3)GetObjectToWorldMatrix();
                o.size = float2(length(mul(m, float3(1, 0, 0))), length(mul(m, float3(0, 1, 0))));
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.viewDirWS = GetWorldSpaceViewDir(pos.positionWS);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float2 metres = i.uv * i.size;
                float t = _Time.y * _WaveSpeed;
                float2 dir = normalize(_FlowDirection.xy + float2(1e-5, 1e-5));
                float2 p = metres * _WaveScale;

                // Rippling: warp the pattern with slowly moving noise.
                float2 warp = float2(Fbm(p * 0.7 + float2(0.0, t * 0.5)), Fbm(p * 0.7 + float2(5.2, -t * 0.4))) - 0.44;
                float2 q = p + warp * (_Distortion * 2.0);

                // Flowing energy and travelling wave bands along the flow direction.
                float flow = Fbm(q * 1.3 - dir * t * 1.6);
                float along = dot(q, dir);
                float bands = pow(saturate(sin((along - t * 2.2) * 3.14159) * 0.5 + 0.5), 8.0);
                float bands2 = pow(saturate(sin((along * 0.45 - t * 1.1 + flow) * 3.14159) * 0.5 + 0.5), 14.0);

                // Faint containment grid.
                float2 g = abs(frac(metres * _GridDensity + warp * 0.25) - 0.5);
                float grid = _GridDensity > 0.0 ? smoothstep(0.46, 0.5, max(g.x, g.y)) : 0.0;

                // Soft luminous edges (distance to the nearest border in metres).
                float2 dEdge = min(metres, i.size - metres);
                float edge = 1.0 - smoothstep(0.0, _EdgeWidth, min(dEdge.x, dEdge.y));

                // Rim glow at grazing view angles.
                float ndv = abs(dot(normalize(i.normalWS), normalize(i.viewDirWS)));
                float rim = pow(1.0 - saturate(ndv), 3.0);

                // Slightly varying brightness.
                float flicker = 1.0 - _Flicker * ValueNoise(float2(_Time.y * 4.0, 0.0)) * (0.6 + 0.4 * sin(_Time.y * 23.0 + flow * 6.0));

                float energy = 0.3 + flow * 0.75 + bands * 0.9 + bands2 * 0.6 + grid * 0.35 + rim * 0.5;
                float3 col = lerp(_Color.rgb, _EdgeColor.rgb, saturate(edge + bands * 0.6 + bands2 * 0.4)) * energy * _Emission * flicker;
                float alpha = saturate(_Alpha * (0.55 + flow) + bands * 0.3 + bands2 * 0.2 + grid * 0.12 + edge * 0.55 + rim * 0.2);

                // Forming: visible below the fill line, with a bright leading edge while it rises.
                float front = i.uv.y - _Fill;
                float reveal = 1.0 - smoothstep(-0.01, 0.0, front);
                float frontGlow = exp(-abs(front) * i.size.y * 6.0) * step(_Fill, 0.999);

                // Dissipating: noise threshold with glowing break-up edges, then an overall fade.
                float dn = Fbm(metres * 1.4 + 3.1);
                float threshold = _Dissolve * 1.05;
                float keep = smoothstep(threshold - 0.04, threshold, dn);
                float burnEdge = (1.0 - smoothstep(0.0, 0.07, abs(dn - threshold))) * step(0.001, _Dissolve);
                float fadeOut = 1.0 - smoothstep(0.75, 1.0, _Dissolve);

                float mask = reveal * keep;
                float glow = (frontGlow + burnEdge) * fadeOut;
                col = col * mask + _EdgeColor.rgb * _Emission * glow * 2.0;
                alpha = saturate(alpha * mask + glow * 0.8) * fadeOut;

                return half4(col * alpha, alpha); // premultiplied
            }
            ENDHLSL
        }
    }
}
