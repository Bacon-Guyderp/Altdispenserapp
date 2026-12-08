// Fur strands: thin crossed cards baked into one mesh. Vertex alpha runs 0 at the root to 1 at the tip,
// vertex rgb is a per-strand brightness. Darker roots and lighter tips make it read as fluff. Quest friendly.
Shader "FluffFight/Fur"
{
    Properties
    {
        _Color ("Tip colour", Color) = (1,0.85,0.1,1)
        _Root ("Root colour", Color) = (0.75,0.5,0.02,1)
        _Rim ("Rim light", Range(0,1)) = 0.35
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            fixed4 _Color, _Root;
            half _Rim;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; fixed4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; half3 n : TEXCOORD0; half3 v : TEXCOORD1; fixed4 c : COLOR; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata i)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(i.vertex);
                o.n = UnityObjectToWorldNormal(i.normal);
                o.v = normalize(WorldSpaceViewDir(i.vertex));
                o.c = i.color;
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                half3 n = normalize(i.n);
                half l = dot(n, normalize(half3(0.35, 0.85, -0.4))) * 0.5 + 0.5;
                half shade = lerp(0.6, 1.08, smoothstep(0.2, 0.8, l));
                half3 col = lerp(_Root.rgb, _Color.rgb, i.c.a) * i.c.rgb * shade;
                col += pow(1 - saturate(abs(dot(n, normalize(i.v)))), 3) * _Rim * i.c.a;
                return fixed4(col, 1);
            }
            ENDCG
        }
    }
}
