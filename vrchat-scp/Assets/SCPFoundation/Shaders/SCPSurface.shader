// Walls, floors and props. Fake lighting (no realtime lights, so it's cheap on Quest):
// a fixed key light, darker near the floor, darker ceilings, a tile/panel grid in world space and fog.
Shader "SCP/Surface"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Grid ("Grid size (m, 0 = none)", Float) = 1
        _GridStrength ("Grid darkness", Range(0,1)) = 0.25
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            fixed4 _Color;
            float _Grid, _GridStrength;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 wpos : TEXCOORD0;
                float3 n : TEXCOORD1;
                UNITY_FOG_COORDS(2)
                UNITY_VERTEX_OUTPUT_STEREO
            };
            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.n = UnityObjectToWorldNormal(v.normal);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                float3 n = normalize(i.n);
                float key = saturate(dot(n, normalize(float3(0.35, 0.8, 0.5))));
                float light = 0.58 + 0.32 * key + 0.1 * abs(n.x);
                if (n.y < -0.5) light = 0.55;                        // ceilings
                float ao = lerp(0.72, 1.0, saturate(i.wpos.y / 1.1));
                if (n.y > 0.5) ao = 1.0;
                float g = 1.0;
                if (_Grid > 0.001)
                {
                    float2 uv = abs(n.y) > 0.5 ? i.wpos.xz : (abs(n.x) > 0.5 ? i.wpos.zy : i.wpos.xy);
                    float2 f = abs(frac(uv / _Grid + 0.5) - 0.5) * _Grid;
                    float edge = 1.0 - saturate(min(f.x, f.y) / 0.02);
                    g = 1.0 - edge * _GridStrength;
                }
                fixed4 c = fixed4(_Color.rgb * light * ao * g, 1);
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
}
