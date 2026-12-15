// River / pool water for the forest (2026-12-14). Replaces the Polytope water shader, which needs the camera depth and
// opaque textures and rendered as an invisible or mirror-flat sheet in game. This one needs neither:
//   • two normal-map layers scroll along the water strip (the mesh's V axis = downstream) at Flow Speed, so the
//     surface visibly flows (under the rafts too);
//   • colour runs from the shallow edge colour to the deep centre colour across the strip (UV1.x = -1..1 across);
//   • lit by the main light (soft diffuse + a sharp sun glint) and the scene's sky reflection with a fresnel term;
//   • drifting foam patches along the banks and, for rivers, a few streaks in the current;
//   • transparent, no depth write, with fog. URP.
Shader "Platformer3D/Flowing Water"
{
    Properties
    {
        _ShallowColor ("Shallow Colour", Color) = (0.22, 0.38, 0.34, 1)
        _DeepColor ("Deep Colour", Color) = (0.03, 0.13, 0.14, 1)
        _Alpha ("Centre Opacity", Range(0, 1)) = 0.88
        _EdgeAlpha ("Edge Opacity", Range(0, 1)) = 0.6
        [NoScaleOffset][Normal] _NormalMap ("Wave Normal Map", 2D) = "bump" {}
        _WaveScale ("Wave Size (m per tile)", Range(0.5, 20)) = 3.5
        _NormalStrength ("Wave Strength", Range(0, 2)) = 0.7
        _FlowSpeed ("Flow Speed (m/s, along the strip)", Range(0, 5)) = 0.9
        _ReflectionStrength ("Sky Reflection", Range(0, 2)) = 0.85
        _FresnelBias ("Face-on Reflection", Range(0, 1)) = 0.04
        _SpecPower ("Sun Glint Sharpness", Range(8, 1024)) = 220
        _SpecStrength ("Sun Glint Strength", Range(0, 4)) = 1.4
        _FoamColor ("Foam Colour", Color) = (0.88, 0.94, 0.93, 1)
        _BankFoam ("Bank Foam", Range(0, 1)) = 0.6
        _StreamFoam ("Current Streaks", Range(0, 1)) = 0.25
        _FoamScale ("Foam Size (m per tile)", Range(1, 30)) = 7
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            Name "FlowingWater"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _ShallowColor;
                float4 _DeepColor;
                float _Alpha;
                float _EdgeAlpha;
                float _WaveScale;
                float _NormalStrength;
                float _FlowSpeed;
                float _ReflectionStrength;
                float _FresnelBias;
                float _SpecPower;
                float _SpecStrength;
                float4 _FoamColor;
                float _BankFoam;
                float _StreamFoam;
                float _FoamScale;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv0 : TEXCOORD0;
                float2 uv1 : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 tangentWS : TEXCOORD2;
                float2 metres : TEXCOORD3;   // across, along (m)
                float across : TEXCOORD4;    // -1..1 across the strip
                float fogFactor : TEXCOORD5;
            };

            Varyings vert (Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                VertexNormalInputs n = GetVertexNormalInputs(v.normalOS, v.tangentOS);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = n.normalWS;
                o.tangentWS = float4(n.tangentWS, v.tangentOS.w);
                o.metres = v.uv0 * 10.0; // the strip's UVs are 0.1 per metre
                o.across = v.uv1.x;
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            float3 SampleWaves(float2 coord, float strength)
            {
                return UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, coord), strength);
            }

            half4 frag (Varyings i) : SV_Target
            {
                float t = _Time.y;
                float2 m = i.metres;
                // Two wave layers drifting downstream at different speeds and sizes (no visible repeat).
                float2 c1 = float2(m.x, m.y - t * _FlowSpeed) / _WaveScale;
                float2 c2 = float2(m.x * 0.8 + 0.37, m.y * 0.8 - t * _FlowSpeed * 0.62 + 0.21) / (_WaveScale * 0.55);
                float3 n1 = SampleWaves(c1, _NormalStrength);
                float3 n2 = SampleWaves(c2, _NormalStrength * 0.7);
                float3 nTS = normalize(float3(n1.xy + n2.xy, n1.z * n2.z));

                float3 N = normalize(i.normalWS);
                float3 T = normalize(i.tangentWS.xyz);
                float3 B = cross(N, T) * (i.tangentWS.w > 0.0 ? 1.0 : -1.0);
                float3 nWS = normalize(nTS.x * T + nTS.y * B + nTS.z * N);

                float3 V = normalize(GetWorldSpaceViewDir(i.positionWS));
                Light sun = GetMainLight();
                float3 L = normalize(sun.direction);

                // Depth across the strip: shallow at the banks, deep in the middle.
                float edge = saturate(abs(i.across));
                float depth = pow(saturate(1.0 - edge), 0.6);
                float3 body = lerp(_ShallowColor.rgb, _DeepColor.rgb, depth);
                float3 ambient = SampleSH(nWS);
                float3 diffuse = body * (sun.color * (0.3 + 0.7 * saturate(dot(nWS, L))) * 0.8 + ambient * 0.7);

                float3 R = reflect(-V, nWS);
                float3 sky = GlossyEnvironmentReflection(R, 0.06, 1.0) * _ReflectionStrength;
                float fresnel = _FresnelBias + (1.0 - _FresnelBias) * pow(1.0 - saturate(dot(nWS, V)), 5.0);
                float3 H = normalize(L + V);
                float glint = pow(saturate(dot(nWS, H)), _SpecPower) * _SpecStrength;

                float3 col = lerp(diffuse, sky, saturate(fresnel)) + sun.color * glint;

                // Foam: drifting patches from the wave map, along the banks and (for rivers) streaks in the current.
                float2 fc1 = float2(m.x * 0.6, m.y - t * _FlowSpeed * 1.1) / _FoamScale;
                float2 fc2 = float2(m.x * 1.1 + 0.5, m.y * 0.7 - t * _FlowSpeed * 0.8) / (_FoamScale * 0.45);
                // Green only: it holds the normal's Y in every normal-map compression (BC5 and DXT5nm).
                float f1 = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, fc1).g;
                float f2 = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, fc2).g;
                float noise = saturate((f1 - 0.5) * 2.2 + (f2 - 0.5) * 2.2 + 0.5);
                float bank = smoothstep(0.72, 0.95, edge) * _BankFoam;
                float stream = _StreamFoam * smoothstep(0.62, 0.9, noise) * (1.0 - smoothstep(0.75, 0.9, edge));
                float foam = saturate(bank * smoothstep(0.35, 0.75, noise) + stream);
                float3 foamLit = _FoamColor.rgb * (sun.color * (0.45 + 0.55 * saturate(L.y)) + ambient * 0.6);
                col = lerp(col, foamLit, foam);

                float alpha = saturate(lerp(_EdgeAlpha, _Alpha, depth) + fresnel * 0.25 + foam * 0.5);
                col = MixFog(col, i.fogFactor);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
