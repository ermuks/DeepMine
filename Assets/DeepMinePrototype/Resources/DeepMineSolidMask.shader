// Second material of a terrain chunk's renderer: draws no colour, only marks the stencil (bit 1) where the chunk's picture
// is solid ground. Back wall texels carry alpha 254 (MaterialPalette.BackAlpha), sky 0, ground 255. Figures are not drawn
// where the bit is set (DeepMineCharacterLit), so ground hides them and dug space does not.
Shader "DeepMine/SolidMask"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Cull Off
        Lighting Off
        ZWrite Off
        ColorMask 0
        Stencil
        {
            Ref 1
            WriteMask 1
            Comp Always
            Pass Replace
        }
        Pass
        {
            Tags { "LightMode" = "Universal2D" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                fixed alpha : TEXCOORD1;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.alpha = v.color.a;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // 254 / 255 = 0.9961: between it and 1.
                clip(tex2D(_MainTex, i.uv).a * i.alpha - 0.998);
                return fixed4(0, 0, 0, 0);
            }
            ENDCG
        }
    }
}
