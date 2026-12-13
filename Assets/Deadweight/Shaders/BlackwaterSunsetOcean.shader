Shader "Deadweight/BlackwaterSunsetOcean"
{
    Properties
    {
        [Header(Water Palette)]
        _DeepColor ("Deep Water Color", Color) = (0.075, 0.042, 0.052, 1)
        _ShallowColor ("Shallow / Shore Water Color", Color) = (0.145, 0.082, 0.078, 1)
        _FoamColor ("Wave Crest / Shore Foam Color", Color) = (0.85, 0.64, 0.48, 1)

        [Header(Waves and Ripples)]
        _BumpMap ("Ripple Normal Map", 2D) = "bump" {}
        _WaveScale ("Wave Scale", Range(0.01, 0.5)) = 0.085
        _WaveSpeed ("Wave Speed", Range(0.0, 2.0)) = 0.42
        _WaveStrength ("Normal Wave Strength", Range(0.02, 0.6)) = 0.16
        _VertexWaveAmp ("Vertex Swell Amplitude", Range(0.0, 0.12)) = 0.022

        [Header(Reflections and Sun Glitter)]
        _FresnelPower ("Fresnel Power", Range(1.5, 8.0)) = 4.2
        _ReflectionStrength ("Sky Reflection Strength", Range(0.0, 1.2)) = 0.54
        _SunGlintSharpness ("Sun Sparkle Sharpness", Range(32.0, 512.0)) = 180.0
        _SunGlintIntensity ("Sun Sparkle Intensity", Range(0.0, 4.0)) = 1.65
        _SunSheenSharpness ("Broad Sun Sheen Sharpness", Range(8.0, 80.0)) = 28.0
        _SunSheenIntensity ("Broad Sun Sheen Intensity", Range(0.0, 2.0)) = 0.48

        [Header(Shore and Foam)]
        _ShorelineZ ("Shoreline World Z", Float) = 7.5
        _ShoreFoamWidth ("Shore Foam Width", Range(0.1, 4.0)) = 1.25
        _CrestFoamAmount ("Wave Crest Foam", Range(0.0, 1.0)) = 0.16

        [Header(Fallback Sky Uniforms)]
        _FallbackZenith ("Fallback Sky Zenith", Color) = (0.24, 0.11, 0.14, 1)
        _FallbackMid ("Fallback Sky Mid", Color) = (0.62, 0.26, 0.20, 1)
        _FallbackHorizon ("Fallback Sky Horizon", Color) = (0.96, 0.66, 0.36, 1)
        _FallbackSunColor ("Fallback Sun Color", Color) = (1.0, 0.88, 0.60, 1)
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+5" }
        LOD 250
        Cull Back
        ZWrite On

        Pass
        {
            Tags { "LightMode"="ForwardBase" }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "Lighting.cginc"

            fixed4 _DeepColor;
            fixed4 _ShallowColor;
            fixed4 _FoamColor;

            sampler2D _BumpMap;
            float _WaveScale;
            float _WaveSpeed;
            float _WaveStrength;
            float _VertexWaveAmp;

            float _FresnelPower;
            float _ReflectionStrength;
            float _SunGlintSharpness;
            float _SunGlintIntensity;
            float _SunSheenSharpness;
            float _SunSheenIntensity;

            float _ShorelineZ;
            float _ShoreFoamWidth;
            float _CrestFoamAmount;

            fixed4 _FallbackZenith;
            fixed4 _FallbackMid;
            fixed4 _FallbackHorizon;
            fixed4 _FallbackSunColor;

            // Global uniforms pushed live by InsanityManager / BlackwaterAtmospherePresets
            float4 _BlackwaterSkyZenith;
            float4 _BlackwaterSkyMid;
            float4 _BlackwaterSkyHorizon;
            float4 _BlackwaterSunColor;
            float4 _BlackwaterSunDir;
            float4 _BlackwaterWaterDeep;
            float4 _BlackwaterWaterShallow;
            float4 _BlackwaterFogColor;
            float4 _BlackwaterFogSunColor;
            float4 _BlackwaterAtmosphereParams; // x = fogDensity, y = sunGlowStrength, z = skyActiveFlag, w = waterSpecularMult
            float _BlackwaterWaveCalm;          // 0 = normal waves, 1 = mirror-like calm golden sea
            float4 _BlackwaterBloodPool;        // xyz = boss world center, w = blood-red water stain intensity (0..1)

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
                float3 worldPos : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float2 safeNormalize2(float2 v)
            {
                float len = length(v);
                return len > 1e-4 ? (v / len) : float2(0.0, 1.0);
            }

            float hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.5);
                return frac(p.x * p.y);
            }

            // Smooth organic value noise + analytic derivatives (zero periodic grid stripes or moire!)
            float3 smoothNoiseD(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float2 du = 6.0 * f * (1.0 - f);

                float a = hash21(i);
                float b = hash21(i + float2(1.0, 0.0));
                float c = hash21(i + float2(0.0, 1.0));
                float d = hash21(i + float2(1.0, 1.0));

                float k0 = a;
                float k1 = b - a;
                float k2 = c - a;
                float k3 = a - b - c + d;

                float val = k0 + k1 * u.x + k2 * u.y + k3 * u.x * u.y;
                float2 grad = du * float2(k1 + k3 * u.y, k2 + k3 * u.x);
                return float3(val, grad.x, grad.y);
            }

            // Gentle low-amplitude vertex swell
            float evalVertexWave(float2 xz, float t)
            {
                float deepFactor = saturate((xz.y - 10.0) / 42.0);
                float calmScale = lerp(1.0, 0.10, saturate(_BlackwaterWaveCalm));
                float amp = lerp(0.25, 1.0, deepFactor) * _VertexWaveAmp * calmScale;
                float w1 = sin(xz.y * 0.18 - t * 1.15 + xz.x * 0.07);
                float w2 = cos(xz.x * 0.21 + t * 0.88 - xz.y * 0.11) * 0.5;
                return (w1 + w2) * amp;
            }

            // Organic multi-scale ocean wave normals with strong distance anti-aliasing
            float3 evalOrganicWaveNormal(float2 xz, float t, float viewDist, out float crestMask)
            {
                float sp = _WaveSpeed;
                float sc = _WaveScale;

                // Smoothly attenuate higher octaves with distance so the far sea NEVER shimmers or moires
                float nearFade = 1.0 - smoothstep(18.0, 95.0, viewDist);
                float midFade  = 1.0 - smoothstep(45.0, 185.0, viewDist);
                float farFade  = 1.0 - smoothstep(110.0, 260.0, viewDist);

                // Non-harmonic rotated UV frames (prevents any straight-line interference patterns)
                float2x2 rotA = float2x2(0.92, -0.39, 0.39, 0.92);
                float2x2 rotB = float2x2(0.64,  0.77, -0.77, 0.64);

                // Layer 1: Broad rolling ocean swells (readable across the whole bay)
                float2 p1 = mul(rotA, xz * (sc * 1.15)) + float2(t * 0.22 * sp, -t * 0.42 * sp);
                float3 n1 = smoothNoiseD(p1);
                float2 g1 = mul(transpose(rotA), n1.yz) * (0.58 * (0.28 + 0.72 * farFade));

                // Layer 2: Medium organic sea chop
                float2 p2 = mul(rotB, xz * (sc * 2.45)) + float2(-t * 0.34 * sp, t * 0.51 * sp);
                float3 n2 = smoothNoiseD(p2);
                float2 g2 = mul(transpose(rotB), n2.yz) * (0.42 * midFade);

                // Layer 3: Soft foreground water ripples (fades out cleanly before aliasing)
                float2 p3 = xz * (sc * 5.20) + float2(t * 0.55 * sp, -t * 0.68 * sp);
                float3 n3 = smoothNoiseD(p3);
                float2 g3 = n3.yz * (0.24 * nearFade);

                // Mipmapped normal-map micro detail (hardware trilinear mipmaps prevent aliasing!)
                float2 uvA = xz * (sc * 0.85) + float2(t * 0.028 * sp, -t * 0.036 * sp);
                float2 uvB = mul(rotA, xz * (sc * 1.35)) + float2(-t * 0.022 * sp, t * 0.031 * sp);
                float3 bA = UnpackNormal(tex2D(_BumpMap, uvA));
                float3 bB = UnpackNormal(tex2D(_BumpMap, uvB));
                float2 texGrad = (bA.xy + bB.xy) * (0.32 * (0.22 + 0.78 * midFade));

                float calmWaveMult = lerp(1.0, 0.14, saturate(_BlackwaterWaveCalm));
                float2 totalGrad = (g1 + g2 + g3 + texGrad) * (_WaveStrength * calmWaveMult);
                crestMask = saturate(n1.x * 0.55 + n2.x * 0.35 + n3.x * 0.10) * lerp(1.0, 0.15, saturate(_BlackwaterWaveCalm));

                return normalize(float3(-totalGrad.x, 1.0, -totalGrad.y));
            }

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float4 worldPos = mul(unity_ObjectToWorld, v.vertex);
                worldPos.y += evalVertexWave(worldPos.xz, _Time.y * _WaveSpeed);

                o.worldPos = worldPos.xyz;
                o.pos = mul(UNITY_MATRIX_VP, worldPos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                bool useGlobal = _BlackwaterAtmosphereParams.z > 0.5;
                float3 skyZenith = useGlobal ? _BlackwaterSkyZenith.rgb : _FallbackZenith.rgb;
                float3 skyMid = useGlobal ? _BlackwaterSkyMid.rgb : _FallbackMid.rgb;
                float3 skyHorizon = useGlobal ? _BlackwaterSkyHorizon.rgb : _FallbackHorizon.rgb;
                float3 sunCol = useGlobal ? _BlackwaterSunColor.rgb : _FallbackSunColor.rgb;
                float3 sunDir = (useGlobal && dot(_BlackwaterSunDir.xyz, _BlackwaterSunDir.xyz) > 0.01)
                    ? normalize(_BlackwaterSunDir.xyz)
                    : normalize(_WorldSpaceLightPos0.xyz);
                float3 deepCol = useGlobal ? _BlackwaterWaterDeep.rgb : _DeepColor.rgb;
                float3 shallowCol = useGlobal ? _BlackwaterWaterShallow.rgb : _ShallowColor.rgb;
                float specMult = useGlobal ? _BlackwaterAtmosphereParams.w : 1.0;

                float3 viewVec = _WorldSpaceCameraPos.xyz - i.worldPos;
                float viewDist = length(viewVec);
                float3 viewDir = viewVec / max(viewDist, 0.001);

                float crestMask;
                float3 N = evalOrganicWaveNormal(i.worldPos.xz, _Time.y, viewDist, crestMask);

                // 1. Rich warm ocean body color with soft ambient sky bounce so foreground waves stay readable
                float distFromShore = max(0.0, i.worldPos.z - _ShorelineZ);
                float shallowT = exp(-distFromShore * 0.12);
                float3 waterBody = lerp(deepCol, shallowCol, shallowT);

                // Gentle ambient sky fill + warm wave-slope lighting so waves read cleanly instead of black
                float waveLight = saturate(dot(N, normalize(float3(sunDir.x, max(sunDir.y, 0.35), sunDir.z))));
                waterBody += skyMid * (0.14 + waveLight * 0.16);

                // 2. Smooth Fresnel reflection of the sunset sky
                float NdotV = saturate(dot(N, viewDir));
                float fresnel = pow(1.0 - NdotV, _FresnelPower);
                fresnel = saturate(0.14 + fresnel * 0.80);

                float3 reflDir = reflect(-viewDir, N);
                float reflY = saturate(reflDir.y);
                float3 reflSky = lerp(skyHorizon * 0.78, skyMid * 0.90, saturate(pow(reflY, 0.35) * 1.35));
                reflSky = lerp(reflSky, skyZenith * 0.95, pow(reflY, 0.78));

                float reflBoost = lerp(_ReflectionStrength, max(_ReflectionStrength, 0.92), saturate(_BlackwaterWaveCalm));
                float3 col = lerp(waterBody, reflSky * reflBoost, fresnel);

                // Localized blood-red water stain around the Boss during Act III Resurrection
                if (_BlackwaterBloodPool.w > 0.001)
                {
                    float2 dBlood = i.worldPos.xz - _BlackwaterBloodPool.xz;
                    float distBlood = length(dBlood);
                    float pulse = sin(distBlood * 1.45 - _Time.y * 4.2) * 0.18 + 0.82;
                    float bloodMask = (1.0 - smoothstep(1.2, 11.5, distBlood)) * saturate(_BlackwaterBloodPool.w);
                    float innerCore = (1.0 - smoothstep(0.4, 5.2, distBlood)) * saturate(_BlackwaterBloodPool.w);
                    float3 crimsonWater = lerp(float3(0.32, 0.015, 0.02), float3(0.68, 0.04, 0.05), pulse);
                    col = lerp(col, crimsonWater, bloodMask * 0.88);
                    col += float3(0.45, 0.02, 0.03) * (innerCore * pulse * 0.45);
                }

                // 3. Focused Shimmering Golden Sun Path (localized strictly beneath the sun, NOT whole-screen!)
                float2 viewForwardXZ = safeNormalize2(-viewDir.xz);
                float2 sunXZ = safeNormalize2(sunDir.xz);
                float azimAlign = saturate(dot(viewForwardXZ, sunXZ));

                // Tight ribbon mask for bright golden sparkles + slightly softer mask for warm golden reflection trail
                float tightPathMask = pow(azimAlign, 22.0);
                float softPathMask = pow(azimAlign, 7.0);

                // Use slightly softer normal for the sun-path reflection so sparkles stay silky & unbroken
                float3 specN = normalize(lerp(float3(0, 1, 0), N, 0.72));
                float3 specSunDir = normalize(float3(sunDir.x, max(sunDir.y, 0.10), sunDir.z));
                float3 H = normalize(specSunDir + viewDir);
                float NdotH = saturate(dot(specN, H));

                // Smoothly taper specular right at the horizon so it merges softly into the glowing sun
                float distFadeSpec = 1.0 - smoothstep(130.0, 230.0, viewDist);
                float glitter = pow(NdotH, _SunGlintSharpness) * _SunGlintIntensity * tightPathMask;
                float broadSheen = pow(NdotH, _SunSheenSharpness) * _SunSheenIntensity * softPathMask;

                // Warm amber-gold sheen + creamy gold sparkle crests (softly clamped so it never blinds the eye)
                float3 sunReflect = sunCol * min(glitter, 1.85) + lerp(skyMid, skyHorizon, 0.65) * broadSheen;
                col += sunReflect * specMult * (0.28 + 0.72 * distFadeSpec);

                // 4. Subtle dark-sea wave foam wisps near shore & tallest swells
                float shoreWave = sin(i.worldPos.x * 0.45 + _Time.y * 1.4) * 0.25 + 0.75;
                float shoreFoam = (1.0 - smoothstep(0.0, _ShoreFoamWidth, distFromShore)) * shoreWave * 0.42;
                float crestFoam = smoothstep(0.76, 0.94, crestMask) * _CrestFoamAmount * (1.0 - smoothstep(25.0, 105.0, viewDist));
                float foamAmt = saturate(shoreFoam + crestFoam);
                float3 tintedFoam = lerp(_FoamColor.rgb * skyMid * 0.85, skyHorizon * 0.82, 0.45);
                col = lerp(col, tintedFoam, foamAmt * 0.55);

                // 5. Seamless Directional Atmospheric Horizon Dissolve
                float fogDen = useGlobal ? _BlackwaterAtmosphereParams.x : 0.0076;
                float3 baseFog = useGlobal ? _BlackwaterFogColor.rgb : unity_FogColor.rgb;
                float3 sunFog = useGlobal ? _BlackwaterFogSunColor.rgb : skyHorizon;
                float sunFogAmt = pow(saturate(dot(-viewDir, sunDir)), 3.2) * (useGlobal ? _BlackwaterAtmosphereParams.y : 0.90);
                float3 directionalFogCol = lerp(baseFog, sunFog, saturate(sunFogAmt));

                float expFog = 1.0 - exp(-pow(viewDist * (fogDen * 0.55), 2.0));
                float horizonDissolve = smoothstep(145.0, 255.0, viewDist);
                float finalFog = saturate(max(expFog, horizonDissolve * 0.95));

                col = lerp(col, directionalFogCol, finalFog);

                return fixed4(col, 1.0);
            }
            ENDCG
        }
    }
    Fallback "Standard"
}
