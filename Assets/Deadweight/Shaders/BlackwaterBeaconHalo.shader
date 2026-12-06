Shader "Deadweight/BlackwaterBeaconHalo"
{
    Properties
    {
        _Color ("Halo Color", Color) = (1.0, 0.92, 0.68, 1)
        _Intensity ("Halo Intensity", Range(0.0, 6.0)) = 2.2
    }

    SubShader
    {
        Tags { "Queue"="Transparent+6" "RenderType"="Transparent" "IgnoreProjector"="True" }
        LOD 100
        Cull Off
        ZWrite Off
        Blend SrcAlpha One

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            fixed4 _Color;
            float _Intensity;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                if (_Intensity <= 0.002)
                    return fixed4(0, 0, 0, 0);

                float2 centered = (i.uv - 0.5) * 2.0;
                float r = length(centered);
                if (r >= 1.0)
                    return fixed4(0, 0, 0, 0);

                // Bright incandescent lighthouse core + wide misty fog-piercing halo + subtle horizontal lens flare
                float core = exp(-r * r * 18.0);
                float halo = pow(saturate(1.0 - r), 2.6) * 0.65;
                float horizStreak = exp(-abs(centered.y) * 14.0) * pow(saturate(1.0 - abs(centered.x)), 1.8) * 0.42;

                float glow = (core + halo + horizStreak) * _Intensity;
                float3 col = _Color.rgb * (1.0 + core * 1.4);
                return fixed4(col, saturate(glow));
            }
            ENDCG
        }
    }
    Fallback Off
}
