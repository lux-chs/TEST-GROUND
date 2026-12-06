Shader "Deadweight/BlackwaterLighthouseBeam"
{
    Properties
    {
        _Color ("Beam Color", Color) = (1.0, 0.90, 0.62, 1)
        _Intensity ("Beam Intensity", Range(0.0, 3.0)) = 0.85
        _EdgeSoftness ("Edge Fresnel Softness", Range(1.0, 5.0)) = 2.15
        _LengthFalloff ("Length Falloff Power", Range(0.8, 4.0)) = 1.65
    }

    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "IgnoreProjector"="True" }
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
            float _EdgeSoftness;
            float _LengthFalloff;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float3 worldNormal : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                if (_Intensity <= 0.002)
                    return fixed4(0, 0, 0, 0);

                float3 viewDir = normalize(_WorldSpaceCameraPos.xyz - i.worldPos);
                float3 n = normalize(i.worldNormal);

                // Silky feathered cone edges (strongest down the beam center, zero hard polygon edges)
                float fresnelEdge = pow(abs(dot(n, viewDir)), _EdgeSoftness);

                // Smooth fade-in right at the lantern lens and long atmospheric taper out across the bay
                float tipFade = smoothstep(0.0, 0.06, i.uv.y);
                float distFade = pow(saturate(1.0 - i.uv.y), _LengthFalloff);

                // Brighter core near the lantern transitioning to soft golden haze further out;
                // boost visibility slightly when viewed from far out at sea so the sweeping beam cuts through night fog!
                float camDist = length(_WorldSpaceCameraPos.xyz - i.worldPos);
                float farSeaBoost = lerp(1.0, 1.85, saturate((camDist - 55.0) / 160.0));
                float alpha = saturate(fresnelEdge * tipFade * distFade * _Intensity * 0.44 * farSeaBoost);
                float3 col = _Color.rgb * (1.0 + (1.0 - i.uv.y) * 0.75) * lerp(1.0, 1.35, saturate((camDist - 70.0) / 160.0));

                return fixed4(col, alpha);
            }
            ENDCG
        }
    }
    Fallback Off
}
