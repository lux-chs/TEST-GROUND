Shader "Deadweight/BlackwaterSunsetSkybox"
{
    Properties
    {
        [Header(Sky Gradient)]
        _ZenithColor ("Zenith Color", Color) = (0.24, 0.11, 0.14, 1)
        _MidSkyColor ("Mid Sky Color", Color) = (0.64, 0.26, 0.21, 1)
        _HorizonColor ("Horizon Color", Color) = (1.0, 0.68, 0.36, 1)
        _HorizonGlowColor ("Horizon Sun Glow Color", Color) = (1.0, 0.89, 0.64, 1)
        _GroundColor ("Ground / Sea Horizon Base", Color) = (0.16, 0.08, 0.09, 1)
        _SkyTint ("Legacy Sky Tint Multiplier", Color) = (1.0, 1.0, 1.0, 1)

        [Header(Sun)]
        _SunColor ("Sun Core Color", Color) = (1.0, 0.96, 0.84, 1)
        _SunHaloColor ("Sun Halo Color", Color) = (1.0, 0.62, 0.28, 1)
        _SunSize ("Sun Disc Size", Range(0.01, 0.25)) = 0.085
        _SunSizeConvergence ("Sun Softness", Range(1.0, 12.0)) = 4.5
        _SunIntensity ("Sun Intensity", Range(0.0, 5.0)) = 2.4
        _SunDirOverride ("Sun Direction Override (xyz, w>0.5 active)", Vector) = (0, 0.075, 1, 0)

        [Header(Clouds)]
        _CloudColorLit ("Cloud Lit Color", Color) = (1.0, 0.62, 0.38, 1)
        _CloudColorRim ("Cloud Sun Rim Color", Color) = (1.0, 0.86, 0.56, 1)
        _CloudColorDark ("Cloud Shadow Color", Color) = (0.35, 0.14, 0.18, 1)
        _CloudCoverage ("Cloud Coverage", Range(0.0, 1.0)) = 0.56
        _CloudDensity ("Cloud Opacity", Range(0.0, 1.2)) = 0.88
        _CloudSpeed ("Cloud Drift Speed", Range(0.0, 0.08)) = 0.009
        _CloudScale ("Cloud Scale", Range(0.4, 4.0)) = 1.35

        [Header(Atmosphere and Night)]
        _AtmosphereThickness ("Atmosphere Thickness", Range(0.1, 3.0)) = 1.35
        _HorizonHazePower ("Horizon Haze Tightness", Range(2.0, 24.0)) = 8.5
        _HorizonHazeIntensity ("Horizon Haze Intensity", Range(0.0, 2.0)) = 0.95
        _StarIntensity ("Night Star Intensity", Range(0.0, 1.5)) = 0.0
        _Exposure ("Exposure", Range(0.1, 3.0)) = 1.05
    }

    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            fixed4 _ZenithColor;
            fixed4 _MidSkyColor;
            fixed4 _HorizonColor;
            fixed4 _HorizonGlowColor;
            fixed4 _GroundColor;
            fixed4 _SkyTint;

            fixed4 _SunColor;
            fixed4 _SunHaloColor;
            float _SunSize;
            float _SunSizeConvergence;
            float _SunIntensity;
            float4 _SunDirOverride;

            fixed4 _CloudColorLit;
            fixed4 _CloudColorRim;
            fixed4 _CloudColorDark;
            float _CloudCoverage;
            float _CloudDensity;
            float _CloudSpeed;
            float _CloudScale;

            float _AtmosphereThickness;
            float _HorizonHazePower;
            float _HorizonHazeIntensity;
            float _StarIntensity;
            float _Exposure;

            struct appdata
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 viewDir : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.viewDir = v.vertex.xyz;
                return o;
            }

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float valueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);

                float a = hash21(i);
                float b = hash21(i + float2(1.0, 0.0));
                float c = hash21(i + float2(0.0, 1.0));
                float d = hash21(i + float2(1.0, 1.0));

                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float fbmCloud(float2 p)
            {
                float total = 0.0;
                float amp = 0.52;
                float2x2 rot = float2x2(0.80, 0.60, -0.60, 0.80);

                for (int i = 0; i < 4; i++)
                {
                    total += valueNoise(p) * amp;
                    p = mul(rot, p) * 2.08 + float2(17.1, 9.7);
                    amp *= 0.50;
                }
                return total;
            }

            // Painterly stretched coastal sunset clouds with domain warp
            float sampleCloudLayer(float2 uv, float timeOffset)
            {
                float2 wind = float2(timeOffset * 1.15, timeOffset * 0.42);
                // Slight horizontal stretch so clouds form wispy sunset bands across the horizon
                float2 p = uv * float2(0.72, 1.28) * _CloudScale + wind;
                float warp = fbmCloud(p * 0.55 - wind * 0.35);
                float baseNoise = fbmCloud(p + float2(warp * 1.15, -warp * 0.65));
                float wisps = valueNoise(p * 3.1 + float2(warp * 2.0, timeOffset * 1.8));
                float combined = baseNoise * 0.78 + wisps * 0.22;

                float threshold = lerp(0.76, 0.28, saturate(_CloudCoverage));
                return smoothstep(threshold, threshold + 0.34, combined);
            }

            float sampleStars(float3 dir)
            {
                float2 starUV = dir.xz / (max(dir.y, 0.05) + 0.35);
                float2 cell = floor(starUV * 145.0);
                float2 local = frac(starUV * 145.0) - 0.5;
                float rnd = hash21(cell);
                if (rnd < 0.965) return 0.0;

                float2 offset = (float2(hash21(cell + 13.7), hash21(cell + 71.3)) - 0.5) * 0.65;
                float dist = length(local - offset);
                float sparkle = smoothstep(0.14, 0.0, dist);
                float twinkle = 0.65 + 0.35 * sin(_Time.y * (2.5 + rnd * 4.0) + rnd * 90.0);
                return sparkle * twinkle * smoothstep(0.08, 0.38, dir.y);
            }

            float2 safeNormalize2(float2 v)
            {
                float len = length(v);
                return len > 1e-4 ? (v / len) : float2(0.0, 1.0);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 dir = normalize(i.viewDir);
                float3 sunDir = _SunDirOverride.w > 0.5
                    ? normalize(_SunDirOverride.xyz)
                    : normalize(_WorldSpaceLightPos0.xyz);

                float y = dir.y;
                float upY = saturate(y);
                float sunDot = dot(dir, sunDir);
                float sunDotPos = saturate(sunDot);

                // Azimuth alignment toward the sun (for golden horizon glow band)
                float2 dirXZ = safeNormalize2(dir.xz);
                float2 sunXZ = safeNormalize2(sunDir.xz);
                float azimDot = saturate(dot(dirXZ, sunXZ) * 0.5 + 0.5);

                // 1. Multi-stop sunset sky gradient (Horizon -> Mid -> Zenith)
                float atmoFactor = saturate(_AtmosphereThickness * 0.62);
                float midBlend = pow(upY, lerp(0.32, 0.52, atmoFactor));
                float zenithBlend = pow(upY, lerp(0.68, 0.95, atmoFactor));

                float3 skyCol = lerp(_HorizonColor.rgb, _MidSkyColor.rgb, saturate(midBlend * 1.45));
                skyCol = lerp(skyCol, _ZenithColor.rgb, zenithBlend);

                // 2. Luminous golden horizon mist band (warm velvety honey-apricot, never clipped white)
                float horizonBand = exp(-abs(y) * _HorizonHazePower);
                float sunHorizonBoost = lerp(0.38, 1.05, pow(azimDot, 2.2));
                skyCol = lerp(skyCol, _HorizonGlowColor.rgb, saturate(horizonBand * 0.65 * _HorizonHazeIntensity * sunHorizonBoost));
                skyCol += _HorizonGlowColor.rgb * horizonBand * pow(azimDot, 4.5) * 0.16 * _HorizonHazeIntensity;

                // 3. Broad Mie atmospheric scatter around the sun
                float wideScatter = pow(sunDotPos, 3.2) * 0.28;
                float midHalo = pow(sunDotPos, 14.0) * 0.48;
                float innerCorona = pow(sunDotPos, 85.0) * 0.78;
                skyCol += _SunHaloColor.rgb * (wideScatter + midHalo) * saturate(_SunIntensity * 0.40);
                skyCol += _SunColor.rgb * innerCorona * saturate(_SunIntensity * 0.36);

                // 4. Large soft glowing horizon sun disc
                float sunAngle = sqrt(max(0.0, 2.0 - 2.0 * sunDot));
                float discRadius = max(0.012, _SunSize);
                float softEdge = lerp(0.45, 0.14, saturate((_SunSizeConvergence - 1.0) / 10.0));
                float sunDisc = smoothstep(discRadius * (1.0 + softEdge), discRadius * (1.0 - softEdge * 0.65), sunAngle);
                // Softly clip below the horizon line so sun sits naturally on the ocean horizon
                float aboveHorizonMask = smoothstep(-0.012, 0.012, y);
                float sunFinal = sunDisc * aboveHorizonMask;
                skyCol += _SunColor.rgb * sunFinal * _SunIntensity * 1.15;

                // 5. Night stars (behind clouds, visible when _StarIntensity > 0)
                if (_StarIntensity > 0.005 && y > 0.02)
                {
                    float starVal = sampleStars(dir);
                    skyCol += float3(0.88, 0.93, 1.0) * starVal * _StarIntensity;
                }

                // 6. Layered painterly sunset clouds (drifting smoothly across dome)
                if (y > -0.015 && _CloudDensity > 0.005)
                {
                    float projY = max(y, 0.0) + 0.145;
                    float2 cloudUV = dir.xz / projY;
                    float t = _Time.y * _CloudSpeed;

                    float cMain = sampleCloudLayer(cloudUV, t);
                    // Secondary higher wispy layer
                    float cHigh = sampleCloudLayer(cloudUV * 1.65 + float2(4.2, -2.7), t * 0.62) * 0.55;
                    float cloudMask = saturate(cMain + cHigh * (1.0 - cMain * 0.65));

                    // Directional light thickness sample toward sun for glowing coral/gold rims
                    float2 sunStep = sunXZ * 0.13;
                    float cTowardSun = sampleCloudLayer(cloudUV + sunStep, t);
                    float edgeLight = saturate((cMain - cTowardSun) * 2.1 + 0.45);
                    float silverLining = pow(sunDotPos, 6.0) * (1.0 - cloudMask * 0.45);

                    float3 cloudCol = lerp(_CloudColorDark.rgb, _CloudColorLit.rgb, saturate(edgeLight * 0.85 + pow(azimDot, 1.6) * 0.35));
                    cloudCol += _CloudColorRim.rgb * (silverLining * 1.25 + pow(sunDotPos, 24.0) * 0.75 * (1.0 - cloudMask * 0.3));
                    // Lower clouds near the horizon catch warm golden mist glow
                    float lowWarmth = exp(-max(y, 0.0) * 6.5);
                    cloudCol = lerp(cloudCol, _HorizonGlowColor.rgb * 1.05, lowWarmth * 0.55);

                    // Gently veil the sun if clouds pass across its upper edge (just like the reference image!)
                    float horizonFade = smoothstep(0.004, 0.16, y);
                    float cloudAlpha = saturate(cloudMask * _CloudDensity * horizonFade);

                    // Keep the very brightest core of the sun subtly glowing through thin cloud wisps
                    float sunBleedThrough = sunFinal * (1.0 - cloudAlpha * 0.62) * _SunIntensity * 0.55;
                    skyCol = lerp(skyCol, cloudCol, cloudAlpha);
                    skyCol += _SunColor.rgb * sunBleedThrough;
                }

                // 7. Below horizon (reflected ocean hemisphere for skybox reflections & seamless horizon)
                if (y < 0.0)
                {
                    float belowT = saturate(pow(-y, 0.38) * 1.65);
                    float3 lowerHorizon = lerp(_HorizonColor.rgb, _HorizonGlowColor.rgb, 0.45 * sunHorizonBoost);
                    float3 seaBase = lerp(lowerHorizon, _GroundColor.rgb, belowT);
                    // Subtle golden sun reflection trail on the lower skybox hemisphere
                    float seaSheen = pow(azimDot, 16.0) * exp(-abs(y) * 5.0) * 0.65 * saturate(_SunIntensity * 0.5);
                    seaBase += _HorizonGlowColor.rgb * seaSheen;
                    skyCol = lerp(skyCol, seaBase, smoothstep(0.0, -0.025, y));
                }

                // Subtle legacy _SkyTint modulation (white = neutral) + exposure
                skyCol *= _SkyTint.rgb * _Exposure;

                return fixed4(skyCol, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
