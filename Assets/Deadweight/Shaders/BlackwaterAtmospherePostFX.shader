Shader "Deadweight/BlackwaterAtmospherePostFX"
{
    Properties
    {
        _MainTex ("Source", 2D) = "white" {}
        _BloomTex ("Bloom Texture", 2D) = "black" {}
    }

    CGINCLUDE
    #include "UnityCG.cginc"

    sampler2D _MainTex;
    float4 _MainTex_TexelSize;
    sampler2D _BloomTex;
    sampler2D_float _CameraDepthTexture;

    // Camera frustum corner world-space rays (TL, TR, BR, BL)
    float4 _FrustumCornerTL;
    float4 _FrustumCornerTR;
    float4 _FrustumCornerBR;
    float4 _FrustumCornerBL;

    // Atmospheric scattering & height haze parameters
    float4 _AtmoFogColor;       // rgb = away-from-sun haze color, a = haze strength (0..1)
    float4 _AtmoSunFogColor;    // rgb = toward-sun golden inscattering color, a = sun scatter power
    float4 _AtmoSunDir;         // xyz = normalized direction TO sun, w = sun scatter intensity
    float4 _AtmoHeightParams;   // x = fogStartDist, y = fogEndDist, z = heightBaseY, w = heightFalloff

    // Bloom & Filmic grading parameters
    float4 _BloomParams;        // x = threshold, y = softKnee, z = intensity, w = blurSpread
    float4 _BloomTint;          // rgb = warm golden bloom tint
    float4 _GradeParams;        // x = exposure, y = contrast, z = saturation, w = vignetteStrength
    float4 _ShadowTint;         // rgb = shadow color balance
    float4 _HighlightTint;      // rgb = highlight color balance
    float4 _MemoryFxParams;     // x = filmGrainStrength, y = timeSeed, z = unused, w = unused
    float4 _HorrorFxParams;     // x = redBlackVignette, y = chromaticAberration, z = pillWarmBloom, w = glitchSnap

    struct v2f_ray
    {
        float4 pos : SV_POSITION;
        float2 uv : TEXCOORD0;
        float2 uvDepth : TEXCOORD1;
        float3 frustumRay : TEXCOORD2;
    };

    struct v2f_simple
    {
        float4 pos : SV_POSITION;
        float2 uv : TEXCOORD0;
    };

    v2f_ray vertRay(appdata_img v)
    {
        v2f_ray o;
        o.pos = UnityObjectToClipPos(v.vertex);
        o.uv = v.texcoord;
        o.uvDepth = v.texcoord;

        #if UNITY_UV_STARTS_AT_TOP
        if (_MainTex_TexelSize.y < 0.0)
            o.uvDepth.y = 1.0 - o.uvDepth.y;
        #endif

        // Bilinearly interpolate world frustum ray from UV (bottom-left (0,0) -> top-right (1,1))
        float3 bottom = lerp(_FrustumCornerBL.xyz, _FrustumCornerBR.xyz, o.uvDepth.x);
        float3 top = lerp(_FrustumCornerTL.xyz, _FrustumCornerTR.xyz, o.uvDepth.x);
        o.frustumRay = lerp(bottom, top, o.uvDepth.y);
        return o;
    }

    v2f_simple vertSimple(appdata_img v)
    {
        v2f_simple o;
        o.pos = UnityObjectToClipPos(v.vertex);
        o.uv = v.texcoord;
        return o;
    }

    // Balanced Filmic Tone Mapping (blends soft Reinhard toe with ACES highlight roll-off
    // so shadows stay warm & readable on dark coastal wood/ocean while highlights stay silky!)
    float3 FilmicTonemap(float3 x)
    {
        float3 aces = saturate((x * (2.51 * x + 0.03)) / (x * (2.43 * x + 0.59) + 0.14));
        float3 softReinhard = x / (1.0 + x * 0.85);
        // Preserve soft open shadow detail while keeping ACES filmic roll-off in midtones/highlights
        float lum = dot(x, float3(0.2126, 0.7152, 0.0722));
        float acesWeight = smoothstep(0.06, 0.65, lum) * 0.62;
        return lerp(softReinhard, aces, acesWeight);
    }

    // Pass 0: Directional Sun-Inscattering Atmospheric Haze & Sea-Level Mist
    fixed4 fragAtmosphere(v2f_ray i) : SV_Target
    {
        float4 sceneCol = tex2D(_MainTex, i.uv);
        float hazeStrength = _AtmoFogColor.a;
        if (hazeStrength <= 0.001)
            return sceneCol;

        float rawDepth = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, i.uvDepth);
        float linear01 = Linear01Depth(rawDepth);

        // Skybox pixels sit at depth >= 0.999 -> keep crisp procedural skybox intact
        if (linear01 >= 0.9985)
            return sceneCol;

        float3 worldOffset = i.frustumRay * linear01;
        float3 worldPos = _WorldSpaceCameraPos.xyz + worldOffset;
        float dist = length(worldOffset);
        float3 viewDir = worldOffset / max(dist, 0.0001);

        // Distance fade (gentle near harbor, lush hazy aerial perspective on distant sea stacks & hills)
        float distT = saturate((dist - _AtmoHeightParams.x) / max(_AtmoHeightParams.y - _AtmoHeightParams.x, 1.0));
        float distFog = 1.0 - exp(-distT * distT * 2.65);

        // Sea-level mist wraps around the base of sea stacks, rocks, and shoreline just like the reference image
        float heightAboveSea = max(0.0, worldPos.y - _AtmoHeightParams.z);
        float heightMist = exp(-heightAboveSea * _AtmoHeightParams.w);
        float combinedFog = saturate(distFog * lerp(0.58, 1.12, heightMist) * hazeStrength);

        // Directional sun-inscattering (luminous golden glow when looking toward the low horizon sun!)
        float3 sunDir = normalize(_AtmoSunDir.xyz);
        float sunDot = saturate(dot(viewDir, sunDir));
        float sunScatter = pow(sunDot, max(1.0, _AtmoSunFogColor.a)) * _AtmoSunDir.w;

        float3 fogCol = lerp(_AtmoFogColor.rgb, _AtmoSunFogColor.rgb, saturate(sunScatter));
        // Subtle sunlit rim wrap on silhouettes near the sun azimuth
        float rimGlow = pow(sunDot, 7.0) * distT * 0.28 * _AtmoSunDir.w * hazeStrength;

        sceneCol.rgb = lerp(sceneCol.rgb, fogCol, combinedFog);
        sceneCol.rgb += _AtmoSunFogColor.rgb * rimGlow;

        return sceneCol;
    }

    // Pass 1: Bloom Prefilter (4-tap box downsample + smooth quadratic soft-knee extraction)
    fixed4 fragBloomPrefilter(v2f_simple i) : SV_Target
    {
        float2 d = _MainTex_TexelSize.xy;
        float3 c =
            tex2D(_MainTex, i.uv + float2(-d.x, -d.y)).rgb +
            tex2D(_MainTex, i.uv + float2( d.x, -d.y)).rgb +
            tex2D(_MainTex, i.uv + float2(-d.x,  d.y)).rgb +
            tex2D(_MainTex, i.uv + float2( d.x,  d.y)).rgb;
        c *= 0.25;

        // Clamp extreme spikes so bloom never flickers
        c = min(c, float3(8.0, 8.0, 8.0));

        float brightness = max(c.r, max(c.g, c.b));
        float threshold = _BloomParams.x;
        float knee = max(0.0001, threshold * _BloomParams.y);
        float soft = brightness - threshold + knee;
        soft = clamp(soft, 0.0, 2.0 * knee);
        soft = soft * soft / (4.0 * knee + 1e-5);
        float contribution = max(soft, brightness - threshold) / max(brightness, 1e-5);

        return fixed4(c * saturate(contribution), 1.0);
    }

    // Pass 2: Separable 9-tap Gaussian Blur Horizontal
    fixed4 fragBlurH(v2f_simple i) : SV_Target
    {
        float2 stepUV = float2(_MainTex_TexelSize.x * _BloomParams.w, 0.0);
        float3 sum = tex2D(_MainTex, i.uv).rgb * 0.227027;
        sum += tex2D(_MainTex, i.uv + stepUV * 1.384615).rgb * 0.316216;
        sum += tex2D(_MainTex, i.uv - stepUV * 1.384615).rgb * 0.316216;
        sum += tex2D(_MainTex, i.uv + stepUV * 3.230769).rgb * 0.070270;
        sum += tex2D(_MainTex, i.uv - stepUV * 3.230769).rgb * 0.070270;
        return fixed4(sum, 1.0);
    }

    // Pass 3: Separable 9-tap Gaussian Blur Vertical
    fixed4 fragBlurV(v2f_simple i) : SV_Target
    {
        float2 stepUV = float2(0.0, _MainTex_TexelSize.y * _BloomParams.w);
        float3 sum = tex2D(_MainTex, i.uv).rgb * 0.227027;
        sum += tex2D(_MainTex, i.uv + stepUV * 1.384615).rgb * 0.316216;
        sum += tex2D(_MainTex, i.uv - stepUV * 1.384615).rgb * 0.316216;
        sum += tex2D(_MainTex, i.uv + stepUV * 3.230769).rgb * 0.070270;
        sum += tex2D(_MainTex, i.uv - stepUV * 3.230769).rgb * 0.070270;
        return fixed4(sum, 1.0);
    }

    // Pass 4: Final Composite (Warm Sunset Bloom + ACES Filmic Tonemapping + Split Tone + Gentle Vignette + Horror/Pill FX)
    fixed4 fragComposite(v2f_simple i) : SV_Target
    {
        float2 uv = i.uv;

        // Ending 2 harsh horizontal screen tearing (dual-scale jagged slices) + scanlines
        float glitchTearScan = 1.0;
        if (_HorrorFxParams.w > 0.001)
        {
            float timeStep = floor(_MemoryFxParams.y * 52.0);
            float fineBand = floor(uv.y * 38.0);
            float macroBand = floor(uv.y * 9.0);
            float rndFine = frac(sin(dot(float2(fineBand, timeStep), float2(12.9898, 78.233))) * 43758.5453);
            float rndMacro = frac(sin(dot(float2(macroBand, timeStep * 0.7), float2(39.346, 11.135))) * 24634.6345);
            float macroTear = step(0.68, rndMacro) * (rndMacro - 0.5) * 0.085;
            uv.x += ((rndFine - 0.5) * 0.048 + macroTear) * _HorrorFxParams.w;
            glitchTearScan = 1.0 - _HorrorFxParams.w * 0.18 * step(0.5, frac(uv.y * 140.0 + timeStep * 0.25));
        }

        float4 col = tex2D(_MainTex, uv);

        // Chromatic aberration RGB split (radial pulse + sharp horizontal RGB tear split during Ending 2 glitch)
        float chroma = _HorrorFxParams.y + _HorrorFxParams.w * 0.018;
        if (chroma > 0.0002)
        {
            float2 dir = (uv - 0.5);
            float edge = saturate(length(dir) * 1.45);
            float2 radialOffset = dir * chroma * edge;
            float2 horizGlitchOffset = float2(_HorrorFxParams.w * 0.022, 0.0);
            float2 totalOffset = radialOffset + horizGlitchOffset;
            col.r = tex2D(_MainTex, uv + totalOffset).r;
            col.b = tex2D(_MainTex, uv - totalOffset).b;
        }
        col.rgb *= glitchTearScan;

        float3 bloom = tex2D(_BloomTex, uv).rgb * _BloomTint.rgb * _BloomParams.z;

        // Add soft warm bloom before tonemapping so glow rolls off photographically
        float3 hdr = max(float3(0.0, 0.0, 0.0), col.rgb + bloom);

        // Ensure ACES Filmic curve always operates in Linear light (matches both Linear & Gamma projects!)
        #ifdef UNITY_COLORSPACE_GAMMA
        hdr = GammaToLinearSpace(hdr);
        #endif

        hdr *= _GradeParams.x;

        // Balanced filmic tonemapping (silky sunset highlights without crushing dark pier/ocean shadows)
        float3 mapped = FilmicTonemap(hdr);

        // Subtle split-toning (warm shadows + golden sunset highlights)
        float lum = dot(mapped, float3(0.2126, 0.7152, 0.0722));
        float3 splitTint = lerp(_ShadowTint.rgb, _HighlightTint.rgb, smoothstep(0.12, 0.82, lum));
        mapped = lerp(mapped, mapped * splitTint, 0.28);

        // Gentle contrast & saturation polish
        mapped = saturate((mapped - 0.5) * _GradeParams.y + 0.5);
        float finalLum = dot(mapped, float3(0.2126, 0.7152, 0.0722));
        mapped = lerp(float3(finalLum, finalLum, finalLum), mapped, _GradeParams.z);

        // Subtle cinematic vignette (softly frames the sunset horizon without darkening center)
        float2 centered = i.uv - 0.5;
        float distSq = dot(centered, centered);
        float vig = 1.0 - distSq * _GradeParams.w;
        mapped *= saturate(vig);

        // Psychological dread red/black pulsing edge vignette
        if (_HorrorFxParams.x > 0.001)
        {
            float edgeMask = smoothstep(0.14, 0.58, sqrt(distSq));
            float3 dreadCol = lerp(float3(0.42, 0.02, 0.03), float3(0.02, 0.0, 0.0), smoothstep(0.32, 0.62, sqrt(distSq)));
            mapped = lerp(mapped, dreadCol, saturate(edgeMask * _HorrorFxParams.x * 0.88));
        }

        // Sanity Pill warm golden-white relief edge bloom
        if (_HorrorFxParams.z > 0.001)
        {
            float edgeGlow = smoothstep(0.12, 0.65, sqrt(distSq));
            mapped = saturate(mapped + float3(1.0, 0.92, 0.72) * (edgeGlow * 0.45 + 0.14) * _HorrorFxParams.z);
        }

        // Optional animated organic film grain (used for desaturated memory flashbacks)
        if (_MemoryFxParams.x > 0.001)
        {
            float2 grainUv = floor(i.uv * _ScreenParams.xy * 0.65);
            float tSeed = frac(_MemoryFxParams.y * 17.31);
            float n = frac(sin(dot(grainUv + tSeed * 91.7, float2(12.9898, 78.233))) * 43758.5453);
            float grain = (n - 0.5) * 2.0 * _MemoryFxParams.x;
            mapped = saturate(mapped + grain * lerp(0.55, 1.0, finalLum));
        }

        #ifdef UNITY_COLORSPACE_GAMMA
        mapped = LinearToGammaSpace(saturate(mapped));
        #endif

        return fixed4(saturate(mapped), col.a);
    }
    ENDCG

    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always

        // Pass 0: Atmospheric Haze
        Pass
        {
            CGPROGRAM
            #pragma vertex vertRay
            #pragma fragment fragAtmosphere
            #pragma target 3.0
            ENDCG
        }

        // Pass 1: Bloom Prefilter
        Pass
        {
            CGPROGRAM
            #pragma vertex vertSimple
            #pragma fragment fragBloomPrefilter
            #pragma target 3.0
            ENDCG
        }

        // Pass 2: Blur Horizontal
        Pass
        {
            CGPROGRAM
            #pragma vertex vertSimple
            #pragma fragment fragBlurH
            #pragma target 3.0
            ENDCG
        }

        // Pass 3: Blur Vertical
        Pass
        {
            CGPROGRAM
            #pragma vertex vertSimple
            #pragma fragment fragBlurV
            #pragma target 3.0
            ENDCG
        }

        // Pass 4: Composite + ACES Tonemap
        Pass
        {
            CGPROGRAM
            #pragma vertex vertSimple
            #pragma fragment fragComposite
            #pragma target 3.0
            ENDCG
        }
    }
    Fallback Off
}
