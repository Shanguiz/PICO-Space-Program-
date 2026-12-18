#ifndef CLASSROOMVR_DUSK_SKY_COMMON_INCLUDED
#define CLASSROOMVR_DUSK_SKY_COMMON_INCLUDED

// ---------------------------------------------------------------------------
//  Classroom VR - shared dusk sky model
//
//  Used by both:
//    * ClassroomVR/Dusk Skybox  -> background sky (object-space direction)
//    * ClassroomVR/Dusk Vista   -> the "window" quad, ray direction through the
//                                  window, so the sky shifts correctly with the
//                                  viewer's head position (parallax for free).
//
//  Everything is procedural: no textures, a handful of ALU ops per pixel.
// ---------------------------------------------------------------------------

float4 _DuskZenith;
float4 _DuskMid;
float4 _DuskHorizon;
float4 _DuskSunColor;
float4 _DuskSunDir;      // xyz = normalized direction TO the sun
float _DuskSunSize;
float _DuskSunGlow;
float _DuskHaze;
float _DuskClouds;
float4 _DuskSilhouette;
float _DuskSkyline;
float _DuskExposure;

float DuskHash11(float n)
{
    return frac(sin(n * 127.1) * 43758.5453);
}

float DuskNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);

    float a = DuskHash11(i.x + i.y * 57.0);
    float b = DuskHash11(i.x + 1.0 + i.y * 57.0);
    float c = DuskHash11(i.x + (i.y + 1.0) * 57.0);
    float d = DuskHash11(i.x + 1.0 + (i.y + 1.0) * 57.0);

    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

float DuskFbm(float2 p)
{
    float sum = 0.0;
    float amp = 0.5;

    [unroll]
    for (int i = 0; i < 4; i++)
    {
        sum += amp * DuskNoise(p);
        p = p * 2.03 + 17.0;
        amp *= 0.5;
    }

    return sum;
}

// Blocky "roofline" for the distant city. The height fades to zero at every
// quantised cell border, which keeps the function continuous across the
// +/-pi azimuth seam of a skybox.
float DuskCity(float ang)
{
    float a = ang * 21.0;
    float cell = floor(a);
    float f = frac(a);

    float h = DuskHash11(cell * 3.71 + 5.3);
    float window = smoothstep(0.0, 0.16, f) * (1.0 - smoothstep(0.84, 1.0, f));

    return h * window;
}

// dir: normalized world-space view direction.
// time: _Time.y
float3 DuskSkyColor(float3 dir, float time)
{
    dir = normalize(dir);

    float h = dir.y;

    // --- vertical gradient: warm horizon -> violet -> deep indigo ---
    float3 col = lerp(_DuskHorizon.rgb, _DuskMid.rgb, smoothstep(-0.03, 0.26, h));
    col = lerp(col, _DuskZenith.rgb, smoothstep(0.16, 0.85, h));

    float3 sunDir = normalize(_DuskSunDir.xyz);
    float sunDot = saturate(dot(dir, sunDir));

    // --- warm haze hugging the horizon, strongest toward the sun ---
    float haze = pow(sunDot, 4.0) * (1.0 - smoothstep(-0.02, 0.42, h));
    col += _DuskHorizon.rgb * haze * 1.25 * _DuskHaze;

    // --- thin high clouds ---
    float2 cloudUv = float2(atan2(dir.x, dir.z) * 1.6, h * 9.0);
    float cl = DuskFbm(cloudUv + float2(time * 0.004, 0.0));
    cl = smoothstep(0.46, 0.80, cl);
    float band = smoothstep(-0.01, 0.10, h) * (1.0 - smoothstep(0.30, 0.80, h));
    float3 cloudCol = lerp(_DuskMid.rgb * 0.65, _DuskSunColor.rgb * 1.6, pow(sunDot, 2.5));
    col = lerp(col, cloudCol, cl * band * _DuskClouds);

    // --- sun disc + corona ---
    float disc = smoothstep(1.0 - _DuskSunSize, 1.0 - _DuskSunSize * 0.35, sunDot);
    col += _DuskSunColor.rgb * disc * 8.0;
    col += _DuskSunColor.rgb * pow(sunDot, 120.0) * 3.0 * _DuskSunGlow;

    // --- distant silhouette (hills / buildings) ---
    float ang = atan2(dir.x, dir.z);
    float cityH = DuskCity(ang);
    float skyline = _DuskSkyline * (0.030 + 0.075 * cityH + 0.012 * sin(ang * 3.3 + 0.7));
    float enabled = step(0.0001, _DuskSkyline);

    float silMask = (1.0 - smoothstep(skyline - 0.0025, skyline + 0.0025, h)) * enabled;
    float groundMask = (1.0 - smoothstep(-0.025, -0.004, h)) * enabled;
    float rim = saturate(1.0 - abs(h - skyline) / 0.007) * enabled;

    col = lerp(col, _DuskSilhouette.rgb, silMask);
    col += _DuskSunColor.rgb * rim * 0.12 * pow(sunDot, 1.5);
    col = lerp(col, _DuskSilhouette.rgb * 0.55, groundMask);

    return max(col, 0.0) * _DuskExposure;
}

#endif // CLASSROOMVR_DUSK_SKY_COMMON_INCLUDED
