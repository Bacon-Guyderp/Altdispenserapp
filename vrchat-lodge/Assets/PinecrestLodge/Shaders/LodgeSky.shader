// A simple Northwoods sky for the skybox: deep blue overhead fading to a pale horizon.
Shader "Pinecrest/Sky"
{
    Properties { _Top ("Top", Color) = (0.25,0.5,0.85,1) _Horizon ("Horizon", Color) = (0.85,0.92,0.95,1) _Ground ("Ground", Color) = (0.2,0.3,0.22,1) }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Top, _Horizon, _Ground;
            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                float y = normalize(i.dir).y;
                return y > 0 ? lerp(_Horizon, _Top, pow(saturate(y), 0.6)) : lerp(_Horizon, _Ground, saturate(-y * 6));
            }
            ENDCG
        }
    }
}
