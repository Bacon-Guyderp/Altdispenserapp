// Cartoon blood for splats and stains: colour times vertex colour (dark middle, brighter rim) with a
// little wet highlight from the main light. Both sides drawn, pulled toward the camera so it never
// flickers against the floor or wall it lies on. Quest friendly.
Shader "FluffFight/Blood"
{
    Properties
    {
        _Color ("Color", Color) = (0.75,0.02,0.04,1)
        _Shine ("Shine", Range(0,1)) = 0.35
    }
    SubShader
    {
        Tags { "Queue"="Geometry+10" "RenderType"="Opaque" }
        Cull Off
        Offset -1, -1
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            fixed4 _Color;
            half _Shine;
            fixed4 _LightColor0;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; fixed4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float3 n : TEXCOORD0; float3 wp : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata i)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(i.vertex);
                o.color = i.color * _Color;
                o.n = UnityObjectToWorldNormal(i.normal);
                o.wp = mul(unity_ObjectToWorld, i.vertex).xyz;
                return o;
            }
            fixed4 frag (v2f i, fixed facing : VFACE) : SV_Target
            {
                float3 n = normalize(i.n) * (facing > 0 ? 1 : -1);
                float3 v = normalize(_WorldSpaceCameraPos - i.wp);
                float3 l = normalize(_WorldSpaceLightPos0.xyz + float3(0, 0.0001, 0));
                float spec = pow(saturate(dot(n, normalize(l + v))), 40) * _Shine;
                fixed3 c = i.color.rgb * (0.75 + 0.25 * saturate(dot(n, l))) + spec * _LightColor0.rgb;
                return fixed4(c, 1);
            }
            ENDCG
        }
    }
}
