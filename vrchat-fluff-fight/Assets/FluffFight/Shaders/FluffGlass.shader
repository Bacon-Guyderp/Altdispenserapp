// See-through glass with brighter edges (the blender jar). Quest friendly.
Shader "FluffFight/Glass"
{
    Properties { _Color ("Tint", Color) = (0.7,0.9,1,0.15) }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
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
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; half3 n : TEXCOORD0; half3 v : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata i)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(i.vertex);
                o.n = UnityObjectToWorldNormal(i.normal);
                o.v = normalize(WorldSpaceViewDir(i.vertex));
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                half edge = pow(1 - abs(dot(normalize(i.n), normalize(i.v))), 2);
                return fixed4(_Color.rgb + edge * 0.5, saturate(_Color.a + edge * 0.6));
            }
            ENDCG
        }
    }
}
