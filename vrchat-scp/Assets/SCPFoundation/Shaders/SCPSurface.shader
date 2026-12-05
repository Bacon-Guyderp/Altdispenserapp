// Walls, floors and props. Fake lighting (no realtime lights, so it's cheap on Quest): a fixed key light,
// dim and warm like an old brick cell block, darker near the floor and towards the vaults, with pools of
// lamplight on the walls under the cage lamps (the builder hangs them on the same 6 m grid), a tile/panel
// grid in world space and fog. _Brick draws running-bond brickwork with mortar joints and per-brick colour
// (1: ceiling courses run along x, 2: along z); it fades to plain colour in the distance so it never shimmers.
Shader "SCP/Surface"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Grid ("Grid size (m, 0 = none)", Float) = 1
        _GridStrength ("Grid darkness", Range(0,1)) = 0.25
        _Panel ("Concrete block length (m, 0 = use grid)", Float) = 0
        _Noise ("Concrete mottling", Range(0,0.2)) = 0
        _Brick ("Brickwork (0 none, 1 courses along x, 2 along z)", Float) = 0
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
            #pragma target 3.0
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            fixed4 _Color;
            float _Grid, _GridStrength, _Panel, _Noise, _Brick;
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
                float light = 0.36 + 0.26 * key + 0.06 * abs(n.x);
                if (n.y < -0.5) light = 0.3;                         // ceilings
                float hy = i.wpos.y - FloorAt(i.wpos.y);              // height above this floor
                float ao = lerp(0.68, 1.0, saturate(hy / 1.1));
                if (n.y > 0.5) ao = 1.0;
                float fall = lerp(1.0, 0.45, saturate((hy - 3.0) / 6.0));   // the lamps are low: it gets dark up in the vaults
                float wallish = abs(n.y) < 0.5 ? 1.0 : 0.0;
                float u = abs(n.x) > 0.5 ? i.wpos.z : i.wpos.x;
                // pools of warm light on the walls around the cage lamps (one every 6 m, at u = 6k + 3, 2.7 m up)
                float du = (frac((u - 3.0) / 6.0 + 0.5) - 0.5) * 6.0, dv = hy - 2.7;
                float pool = wallish * exp(-du * du / 1.6 - dv * dv / 2.4);
                float3 col = _Color.rgb;
                float g = 1.0;
                if (_Brick > 0.5)
                {
                    float2 uv = wallish > 0.5 ? float2(u, hy) : (_Brick > 1.5 ? i.wpos.zx : i.wpos.xz);
                    float px = max(fwidth(uv.x), fwidth(uv.y));
                    float detail = saturate(1.6 - px / 0.014);          // mortar joints fade out with distance
                    float varFade = saturate(1.6 - px / 0.06);          // and then the brick-to-brick colour
                    const float CL = 0.075, BL = 0.225;
                    float row = floor(uv.y / CL);
                    float bu = uv.x / BL + 0.5 * fmod(abs(row), 2.0);
                    float eu = BL * 0.5 - abs(frac(bu) - 0.5) * BL;
                    float ev = CL * 0.5 - abs(frac(uv.y / CL) - 0.5) * CL;
                    float e = min(eu, ev);
                    float h1 = hash(float3(floor(bu), row, 7.3)), h2 = hash(float3(floor(bu), row, 1.9));
                    float3 bc = col * (0.84 + 0.26 * h1 * varFade + 0.13 * (1.0 - varFade));
                    bc *= lerp(float3(1, 1, 1), float3(1.06, 0.92, 0.86), step(0.8, h2) * varFade);   // a few redder bricks
                    bc *= lerp(float3(1, 1, 1), float3(0.76, 0.76, 0.78), step(h2, 0.1) * varFade); // and a few sooty ones
                    bc *= 0.84 + 0.16 * saturate(e / 0.02 + (1.0 - detail));                       // worn, rounded edges
                    float3 mortar = float3(0.3, 0.285, 0.27) * (0.7 + 0.6 * dot(col, float3(0.33, 0.33, 0.33)));
                    float m = (1.0 - saturate(e / 0.007)) * detail;
                    col = lerp(bc, mortar, m * 0.85);
                    // grime: soot streaks running down the walls, and dirt along the bottom
                    float streak = hash(float3(floor(u * 1.4), 0.0, 5.1)) * wallish;
                    g *= 1.0 - 0.2 * streak * saturate((hy - 0.5) / 5.0);
                    g *= lerp(0.75, 1.0, saturate(hy / 0.8));
                }
                else if (_Panel > 0.001 && abs(n.y) < 0.5)
                {
                    // concrete block walls: courses of blocks _Panel long, every other course offset by half a block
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
                float3 warm = float3(1.0, 0.9, 0.78);
                fixed4 c = fixed4(col * (light * ao * fall * g) * warm + col * g * pool * float3(0.75, 0.5, 0.25), 1);
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
}
