// Chain-link fencing, drawn procedurally: a diamond wire mesh in world space, cut out (no texture,
// no transparency sorting). Up close you see the wires; far away it thins to a dithered haze.
Shader "SCP/Fence"
{
    Properties
    {
        _Color ("Wire colour", Color) = (0.55,0.56,0.58,1)
        _Mesh ("Diamond size (m)", Float) = 0.06
        _Wire ("Wire thickness (fraction)", Range(0.02,0.5)) = 0.12
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            fixed4 _Color;
            float _Mesh, _Wire;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 wpos : TEXCOORD0;
                float3 n : TEXCOORD1;
                float4 spos : TEXCOORD3;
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
                o.spos = ComputeScreenPos(o.pos);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                float3 n = normalize(i.n);
                float u = abs(n.x) > 0.5 ? i.wpos.z : i.wpos.x;
                float2 d = float2(u + i.wpos.y, u - i.wpos.y) / (_Mesh * 1.414);
                float2 f = abs(frac(d) - 0.5);                         // 0.5 on a wire, 0 between
                float2 w = fwidth(d);
                float cover = max(smoothstep(0.5 - _Wire - w.x, 0.5 - _Wire + w.x, f.x),
                                  smoothstep(0.5 - _Wire - w.y, 0.5 - _Wire + w.y, f.y));
                // far away: the wires are smaller than a pixel, so fade to a sparse dither
                float far = saturate((max(w.x, w.y) - 0.35) * 2.0);
                float2 sp = i.spos.xy / max(i.spos.w, 1e-4) * _ScreenParams.xy;
                float dither = frac(sin(dot(floor(sp), float2(12.9898, 78.233))) * 43758.5453);
                cover = lerp(cover, dither < 0.28 ? 1.0 : 0.0, far);
                clip(cover - 0.5);
                float light = 0.6 + 0.3 * saturate(dot(n, normalize(float3(0.35, 0.8, 0.5)))) + 0.1 * abs(n.x);
                fixed4 c = fixed4(_Color.rgb * light, 1);
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
}
