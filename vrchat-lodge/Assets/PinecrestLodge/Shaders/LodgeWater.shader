// Pool water: see-through blue with moving ripples. _Wave > 0 rolls swells across the
// surface (the wave pool); _Flow drifts the ripples along X/Z (the lazy river).
Shader "Pinecrest/Water"
{
    Properties
    {
        _Color ("Deep", Color) = (0.12,0.55,0.85,0.55)
        _Light ("Ripple", Color) = (0.75,0.95,1,0.75)
        _Wave ("Wave height", Float) = 0
        _Flow ("Flow", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" }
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
            fixed4 _Color, _Light;
            float _Wave;
            float4 _Flow;
            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 wp : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                // swells roll toward -Z (the beach), a set every 10 seconds
                float set = smoothstep(0.0, 0.3, sin(_Time.y * 0.628)) ;
                wp.y += _Wave * set * sin(wp.z * 0.55 + _Time.y * 2.2);
                o.wp = wp;
                o.pos = mul(UNITY_MATRIX_VP, float4(wp, 1));
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                float2 p = i.wp.xz - _Flow.xy * _Time.y;
                float r = sin(p.x * 1.7 + _Time.y * 1.3) * sin(p.y * 1.9 - _Time.y * 1.1)
                        + 0.5 * sin((p.x + p.y) * 3.1 + _Time.y * 2.0);
                float k = smoothstep(0.75, 1.3, r);
                return lerp(_Color, _Light, k);
            }
            ENDCG
        }
    }
}
