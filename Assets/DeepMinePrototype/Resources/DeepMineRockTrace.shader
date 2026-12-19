Shader "DeepMine/RockTrace"
{
    Properties
    {
        [HideInInspector] _Aim("Aim", Vector) = (-1,0,0,0)
        [HideInInspector] _GroundTest("Ground test", Float) = 3
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        // Same solid bit as DeepMineSolidMask, but these are inclusions
        // inside the rock. Never draw into the cave backdrop or sky.
        Stencil { Ref 1 ReadMask 1 Comp [_GroundTest] Pass Keep }
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _Aim;
            struct appdata
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float3 facet : TEXCOORD0;
            };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; };
            v2f vert(appdata input)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(input.vertex);
                // The whole vein stays still. A short highlight runs to the
                // chosen impact when aiming, independent of simulation speed.
                half on = step(abs(input.facet.x - _Aim.x), .1);
                half gleam = saturate(1.0 - 4.2 * abs(input.facet.z - _Aim.z));
                half k = on * input.facet.y * (_Aim.y + gleam * _Aim.w);
                // Mesh colours come from the same sRGB palette as terrain.
                // Unlike a sprite texture, vertex bytes are not auto-decoded.
                half3 mineral = input.color.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                mineral = GammaToLinearSpace(mineral);
                #endif
                o.color = fixed4(lerp(mineral, half3(1,1,.93), k), input.color.a);
                return o;
            }
            fixed4 frag(v2f i) : SV_Target { return i.color; }
            ENDCG
        }
    }
}
