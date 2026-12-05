// Walls, floors and props. Fake lighting (no realtime lights, so it's cheap on Quest):
// a fixed key light, darker near the floor, darker ceilings, a tile/panel grid in world space and fog.
// Walls can instead have tall concrete panels (vertical seams only) and a faint concrete mottling.
Shader "SCP/Surface"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Grid ("Grid size (m, 0 = none)", Float) = 1
        _GridStrength ("Grid darkness", Range(0,1)) = 0.25
        _Panel ("Concrete block length (m, 0 = use grid)", Float) = 0
        _Noise ("Concrete mottling", Range(0,0.2)) = 0
        _Levels ("Floor heights (the site has several floors)", Vector) = (0,0,0,0)
        _Level4 ("Fifth floor height", Float) = 0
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
            float _Grid, _GridStrength, _Panel, _Noise;
            float4 _Levels; float _Level4;
            // the floor a point stands on: the highest floor at or below it
            float FloorAt(float y)
            {
                float b = -10000.0, yy = y + 0.05;
                if (_Levels.x <= yy) b = max(b, _Levels.x);
                if (_Levels.y <= yy) b = max(b, _Levels.y);
                if (_Levels.z <= yy) b = max(b, _Levels.z);
                if (_Levels.w <= yy) b = max(b, _Levels.w);
                if (_Level4 <= yy) b = max(b, _Level4);
                return b < -9999.0 ? 0.0 : b;
            }
            float hash(float3 p) { return frac(sin(dot(p, float3(12.9898, 78.233, 37.719))) * 43758.5453); }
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
                float hy = i.wpos.y - FloorAt(i.wpos.y);              // height above this floor
                float ao = lerp(0.72, 1.0, saturate(hy / 1.1));
                if (n.y > 0.5) ao = 1.0;
                float g = 1.0;
                if (_Panel > 0.001 && abs(n.y) < 0.5)
                {
                    // concrete block walls: courses of blocks _Panel long, every other course offset by half a block
                    float u = abs(n.x) > 0.5 ? i.wpos.z : i.wpos.x;
                    float course = 0.4;
                    float row = floor(hy / course);
                    float fv = abs(frac(hy / course + 0.5) - 0.5) * course;
                    float bu = u / _Panel + 0.5 * fmod(abs(row), 2.0);
                    float fu = abs(frac(bu + 0.5) - 0.5) * _Panel;
                    float edge = max(1.0 - saturate(fu / 0.012), 1.0 - saturate(fv / 0.012));
                    g = (1.0 - edge * _GridStrength) * (1.0 - 0.035 * hash(float3(floor(bu), row, 3.1)));
                }
                else if (_Grid > 0.001)
                {
                    float2 uv = abs(n.y) > 0.5 ? i.wpos.xz : (abs(n.x) > 0.5 ? i.wpos.zy : i.wpos.xy);
                    float2 f = abs(frac(uv / _Grid + 0.5) - 0.5) * _Grid;
                    float edge = 1.0 - saturate(min(f.x, f.y) / 0.02);
                    g = 1.0 - edge * _GridStrength;
                }
                if (_Noise > 0.001)
                {
                    float3 q = floor(i.wpos * 2.0);
                    float3 r = floor(i.wpos * 7.0);
                    g *= 1.0 - _Noise * (0.6 * hash(q) + 0.4 * hash(r));
                }
                fixed4 c = fixed4(_Color.rgb * light * ao * g, 1);
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
}
