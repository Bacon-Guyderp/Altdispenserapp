// Cheap toon lighting with a built-in light direction, so nothing needs realtime lights. Quest friendly.
Shader "FluffFight/Toon"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Rim ("Rim light", Range(0,1)) = 0.25
        _Shade ("Shadow strength", Range(0,1)) = 0.45
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            fixed4 _Color;
            half _Rim, _Shade;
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
                half3 n = normalize(i.n);
                half l = dot(n, normalize(half3(0.35, 0.85, -0.4))) * 0.5 + 0.5;
                half shade = lerp(1 - _Shade, 1.08, smoothstep(0.25, 0.75, l));
                half rim = pow(1 - saturate(dot(n, normalize(i.v))), 3) * _Rim;
                return fixed4(_Color.rgb * shade + rim, 1);
            }
            ENDCG
        }
    }
}
