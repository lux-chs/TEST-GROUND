Shader "Deadweight/OutlineHull"
{
    Properties
    {
        _OutlineColor ("Outline Color", Color) = (0.55, 0.98, 0.95, 1.0)
        _OutlineWidth ("Outline Width (px)", Range(0.0, 12.0)) = 4.2
        _MeshCenter ("Mesh Bounds Center", Vector) = (0, 0, 0, 0)
        _UseRadialBlend ("Radial Normal Blend", Range(0.0, 1.0)) = 0.0
    }

    SubShader
    {
        Tags { "Queue"="Transparent+11" "RenderType"="Transparent" "IgnoreProjector"="True" }
        LOD 100

        Pass
        {
            Name "OutlineHull"
            Cull Off
            ZWrite Off
            ZTest LEqual
            Offset -2, -2
            Blend SrcAlpha OneMinusSrcAlpha

            Stencil
            {
                Ref 7
                Comp NotEqual
                Pass Keep
            }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            fixed4 _OutlineColor;
            float _OutlineWidth;
            float4 _MeshCenter;
            float _UseRadialBlend;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 nrm = v.normal;
                float nLenSq = dot(nrm, nrm);
                nrm = nLenSq > 1e-6 ? (nrm * rsqrt(nLenSq)) : float3(0, 1, 0);

                if (_UseRadialBlend > 0.001)
                {
                    float3 radial = v.vertex.xyz - _MeshCenter.xyz;
                    float rLenSq = dot(radial, radial);
                    if (rLenSq > 1e-6)
                    {
                        radial *= rsqrt(rLenSq);
                        float3 blended = lerp(nrm, radial, _UseRadialBlend);
                        float bLenSq = dot(blended, blended);
                        if (bLenSq > 1e-6) nrm = blended * rsqrt(bLenSq);
                    }
                }

                float4 clipPos = UnityObjectToClipPos(v.vertex);

                // Compute isotropic screen-space expansion direction via inverse-transpose MV so non-uniform scales
                // stay crisp and diagonal edges keep uniform pixel thickness on widescreen aspect ratios.
                // Respect UNITY_MATRIX_P signs so D3D11 RenderTexture vertical flips expand outward correctly.
                float3 viewNormal = mul((float3x3)UNITY_MATRIX_IT_MV, nrm);
                float xSign = UNITY_MATRIX_P[0][0] < 0.0 ? -1.0 : 1.0;
                float ySign = UNITY_MATRIX_P[1][1] < 0.0 ? -1.0 : 1.0;
                float2 screenNormal = float2(viewNormal.x * xSign, viewNormal.y * ySign);
                float snLenSq = dot(screenNormal, screenNormal);
                float2 dir2D = snLenSq > 1e-6 ? (screenNormal * rsqrt(snLenSq)) : float2(0.0, 0.0);

                // Consistent pixel-width silhouette ring regardless of distance or screen resolution
                float2 screenPixels = max(_ScreenParams.xy, float2(1.0, 1.0));
                float2 pixelOffset = (_OutlineWidth * 2.0) / screenPixels;
                clipPos.xy += dir2D * pixelOffset * clipPos.w;

                o.pos = clipPos;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                return _OutlineColor;
            }
            ENDCG
        }
    }
    Fallback Off
}
