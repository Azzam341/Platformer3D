// Editor-only render passes for the comic panel studio (ComicPanelStudio): every renderer of a staged shot is
// switched to this shader to write view-space normals (_Mode 0), linear depth packed into R+G (_Mode 1) or a flat
// mask colour (_Mode 2). The comic stylizer (Docs/tools/comic_stylize.py) turns these into ink lines and shading.
// Alpha-clipped materials (leaves) keep their cut-outs. Not used by the game; not included in builds.
Shader "Hidden/Platformer3D/ComicPass"
{
    Properties
    {
        _BaseMap ("Base", 2D) = "white" {}
        _Cutoff ("Cutoff", Float) = 0.5
        _Clip ("Clip", Float) = 0
        _Mode ("Mode", Float) = 0
        _Far ("Far", Float) = 200
        _MaskColor ("Mask", Color) = (0,0,0,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off
        ZWrite On
        ZTest LEqual
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _BaseMap;
            float4 _BaseMap_ST;
            float _Cutoff, _Clip, _Mode, _Far;
            float4 _MaskColor;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 vn : TEXCOORD1; float depth : TEXCOORD2; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                float3 wn = UnityObjectToWorldNormal(v.normal);
                o.vn = mul((float3x3)UNITY_MATRIX_V, wn);
                o.depth = -UnityObjectToViewPos(v.vertex.xyz).z;
                return o;
            }

            float4 frag(v2f i, float facing : VFACE) : SV_Target
            {
                if (_Clip > 0.5) clip(tex2D(_BaseMap, i.uv).a - _Cutoff);
                if (_Mode < 0.5)
                {
                    float3 n = normalize(i.vn) * (facing > 0 ? 1.0 : -1.0);
                    return float4(n * 0.5 + 0.5, 1);
                }
                if (_Mode < 1.5)
                {
                    float d = saturate(i.depth / _Far) * 255.0;
                    float hi = floor(d);
                    return float4(hi / 255.0, d - hi, 0, 1);
                }
                return _MaskColor;
            }
            ENDCG
        }
    }
}
