// Vertex-coloured surfaces with baked-in fake sunlight: shape without any realtime lights,
// so it runs the same on PC and Quest. _Glow makes a surface emissive (glow golf, screens, signs).
Shader "Pinecrest/Lit"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _Glow ("Glow", Range(0,1)) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Cull [_Cull]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            fixed4 _Color;
            half _Glow;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; fixed4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; fixed4 col : COLOR; UNITY_FOG_COORDS(1) UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                float3 n = normalize(UnityObjectToWorldNormal(v.normal));
                float3 sun = normalize(float3(0.45, 0.8, -0.35));
                float lit = 0.62 + 0.38 * saturate(dot(n, sun)) + 0.08 * n.y;
                // vertex colours are written as sRGB hex values; Unity doesn't convert them in a Linear project, so do it here
                fixed4 vc = v.color;
                #ifndef UNITY_COLORSPACE_GAMMA
                vc.rgb = GammaToLinearSpace(vc.rgb);
                #endif
                o.col = vc * _Color;
                o.col.rgb *= lerp(lit, 1.15, _Glow);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 c = i.col;
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
    Fallback "VRChat/Mobile/Diffuse"
}
