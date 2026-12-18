// Falling water: white streaks sliding down a see-through sheet (the bucket dump, waterfalls).
Shader "Pinecrest/Curtain"
{
    Properties { _Color ("Color", Color) = (0.9,0.97,1,0.7) _Speed ("Speed", Float) = 3 }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+1" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            fixed4 _Color;
            float _Speed;
            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 wp : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                float s = frac(sin(floor((i.wp.x + i.wp.z) * 9.0) * 12.9898) * 43758.5);
                float streak = frac(i.wp.y * 0.6 + _Time.y * _Speed * (0.7 + s));
                fixed4 c = _Color;
                c.a *= 0.45 + 0.55 * smoothstep(0.55, 1.0, streak);
                return c;
            }
            ENDCG
        }
    }
}
