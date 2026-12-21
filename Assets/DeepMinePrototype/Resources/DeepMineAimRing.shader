Shader "DeepMine/AimRing"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        [HideInInspector] _RingShape ("Half size, radius, style", Vector) = (9,6,0,0)
        [HideInInspector] _Stroke ("Stroke", Color) = (1,1,1,1)
        _Ink ("Ink", Color) = (.055,.071,.094,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _RingShape;
            half4 _Stroke, _Ink;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 pixel : TEXCOORD0; };
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.pixel = (v.uv * 2.0 - 1.0) * _RingShape.x;
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                float2 p = abs(i.pixel);
                float r = _RingShape.y;
                float edge = abs(length(p) - r) - 1.0;
                // Keep the warning legible even while a discovery occupies the text slot.
                // The ring still reports reach and leaves the actual strike face unobscured.
                if (_RingShape.w > .5)
                {
                    float2 q = float2(p.x, i.pixel.y - r - 15.0);
                    float border = max(.866 * q.x + .5 * q.y - 4.0, -q.y - 6.0);
                    if (border < 1.5)
                    {
                        float bang = max(q.x - 1.5, min(abs(q.y - 1.0) - 2.5, abs(q.y + 4.0) - 1.0));
                        return half4(lerp(_Ink.rgb, half3(1,.78,.19), saturate(.5 - max(border,-bang))),
                            saturate(1.5 - border));
                    }
                }
                // WorldCursor.RingStyle. The pointer sorts above the reservation.
                if (_RingShape.z > 1.5)
                {
                    float axis = min(p.x, p.y);
                    // Four arcs for small targets. Subdivide long arcs at larger zoom levels.
                    float span = r * .70710678;
                    float period = span / max(1.0, round(span / 13.0));
                    float along = r < 14.0 ? axis : abs(frac(axis / period + .5) - .5) * period;
                    edge = max(edge, along - (r < 14.0 ? span * .55 : period * .30));
                    float tick = max(axis - 1.5, abs(max(p.x, p.y) - r - 3.0) - 3.0);
                    edge = min(edge, tick);
                }
                else if (_RingShape.z > .5)
                {
                    // A valid target that requires walking has four small diagonal gaps.
                    edge = max(edge, 2.0 - abs(p.x - p.y) * .70710678);
                }
                // Two pixels of colour between one-pixel ink edges. The centre stays transparent.
                float core = saturate(.5 - edge);
                float coverage = saturate(1.5 - edge);
                return half4(lerp(_Ink.rgb, _Stroke.rgb, core), coverage * _Stroke.a);
            }
            ENDCG
        }
    }
}
