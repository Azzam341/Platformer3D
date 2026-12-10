// Thin, clear glass for set dressing (the title screen's broken pod): almost invisible where you look straight
// through it, bright toward the silhouette (fresnel), with a few soft vertical reflection streaks that slide as the
// camera moves. Unlit, so it reads the same in any lighting; two-sided, premultiplied alpha. URP, with fog.
Shader "Platformer3D/Glass Fresnel"
{
    Properties
    {
        [HDR] _Tint ("Tint", Color) = (0.6, 0.85, 1, 1)
        _BaseAlpha ("Face-on Opacity", Range(0, 0.5)) = 0.03
        _RimAlpha ("Edge Opacity", Range(0, 1)) = 0.55
        _RimPower ("Edge Sharpness", Range(0.5, 8)) = 3
        _RimGlow ("Edge Brightness", Range(0, 4)) = 1.2
        _StreakAmount ("Reflection Streaks", Range(0, 1)) = 0.35
        _StreakScale ("Streak Scale", Range(1, 40)) = 9
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            Name "GlassFresnel"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _BaseAlpha;
                float _RimAlpha;
                float _RimPower;
                float _RimGlow;
                float _StreakAmount;
                float _StreakScale;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 viewDirWS : TEXCOORD1; float fogFactor : TEXCOORD2; };

            Varyings vert (Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewDirWS = GetWorldSpaceViewDir(p.positionWS);
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float3 v = normalize(i.viewDirWS);
                float facing = abs(dot(n, v)); // two-sided
                float rim = pow(1.0 - facing, _RimPower);
                // Reflection streaks: bands across the view-space horizontal direction of the normal.
                float3 nv = mul((float3x3)UNITY_MATRIX_V, n);
                float streak = pow(saturate(sin(nv.x * _StreakScale + 0.6) * 0.5 + 0.5), 12.0) * _StreakAmount;
                float a = saturate(_BaseAlpha + rim * _RimAlpha + streak * 0.5);
                float3 c = _Tint.rgb * (a + (rim + streak) * _RimGlow);
                c = MixFog(c, i.fogFactor);
                return half4(c, a);
            }
            ENDHLSL
        }
    }
}
