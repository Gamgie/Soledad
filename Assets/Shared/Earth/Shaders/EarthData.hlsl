// Surface of Soledad/Earth: an HDRP Lit standard surface whose colour, smoothness and emission are looked up per pixel
// from the direction on the unit sphere (object space: north pole +Y, Greenwich -X, 90 degrees east -Z), so the globe
// stays round and seamless whatever its mesh density. Replaces LitData.hlsl.
//   - Ground: day map, ocean / land smoothness from the water mask (the sun glints on the sea only).
//   - Clouds: cloud map over the ground (colour, smoothness), drifting by _CloudOffset turns.
//   - Night: city lights where the sun is below the horizon (from _EarthSunDirection), dimmed under the clouds.
//   - Atmosphere: a thin coloured rim on the day side, towards the limb.
//   - Dissolve: the globe is eaten from a point outwards (_EarthDissolve*, EarthGlobe.dissolve), the front torn by a
//     noise stuck to the map, a glowing rim along it and the surface burnt just behind it, like Bogota's reveal in Act 2.
//     Computed in every pass, so the part that is gone casts no shadow.

#include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/BuiltinUtilities.hlsl"
#include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/MaterialUtilities.hlsl"

float EA_Hash(float3 p)
{
    p = frac(p * 0.1031);
    p += dot(p, p.zyx + 31.32);
    return frac((p.x + p.y) * p.z);
}

float EA_ValueNoise(float3 p)
{
    float3 i = floor(p);
    float3 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = lerp(EA_Hash(i), EA_Hash(i + float3(1, 0, 0)), f.x);
    float b = lerp(EA_Hash(i + float3(0, 1, 0)), EA_Hash(i + float3(1, 1, 0)), f.x);
    float c = lerp(EA_Hash(i + float3(0, 0, 1)), EA_Hash(i + float3(1, 0, 1)), f.x);
    float d = lerp(EA_Hash(i + float3(0, 1, 1)), EA_Hash(i + float3(1, 1, 1)), f.x);
    return lerp(lerp(a, b, f.y), lerp(c, d, f.y), f.z);
}

// Four octaves, each turned so the cells never line up: blotches with ragged edges, in [0, 1]
float EA_Fbm(float3 p)
{
    const float3x3 turn = float3x3(0.00, 0.80, 0.60, -0.80, 0.36, -0.48, -0.60, -0.48, 0.64);
    float sum = 0.0, amplitude = 0.5;
    for (int i = 0; i < 4; i++)
    {
        sum += amplitude * EA_ValueNoise(p);
        p = mul(turn, p) * 2.03 + 17.1;
        amplitude *= 0.5;
    }
    return sum / 0.9375;
}

// > 0 where the globe is still there. glow: 1 right on the front, 0 a little behind it; burn: the same, wider.
// Distances are angles on the sphere (radians), from the direction of the pixel in the globe's object space
float EA_Dissolve(float3 positionRWS, out float glow, out float burn)
{
    glow = 0.0;
    burn = 0.0;
    if (_EarthDissolveEdge.w < 0.5)
        return 1.0;

    float3 dirOS = normalize(TransformWorldToObject(positionRWS));
    float angle = acos(clamp(dot(dirOS, _EarthDissolveCentre.xyz), -1.0, 1.0));
    float noise = EA_Fbm(dirOS * _EarthDissolveFront.z);
    float keep = (angle - _EarthDissolveFront.x) / max(_EarthDissolveFront.y, 1e-3) + (noise - 0.5) * _EarthDissolveFront.w;

    float width = max(_EarthDissolveEdge.x, 1e-3);
    glow = 1.0 - saturate(keep / width);
    burn = 1.0 - saturate(keep / (width * 4.0));
    return keep;
}

void EA_Surface(FragInputs input, float3 V, out float3 baseColor, out float smoothness, out float3 emission, out float3 normalWS)
{
    float3 dirOS = normalize(TransformWorldToObject(input.positionRWS));
    normalWS = normalize(TransformObjectToWorldNormal(dirOS));

    // Equirectangular coordinates; two versions of u with their wrap on opposite meridians, the pixel keeps the one
    // that does not jump across its neighbours (no seam line where u wraps)
    float lon = atan2(-dirOS.z, -dirOS.x);
    float lat = asin(clamp(dirOS.y, -1.0, 1.0));
    float u = lon * INV_TWO_PI + 0.5;
    float v = lat * INV_PI + 0.5;
    float u1 = frac(u);
    float u2 = frac(u + 0.5) - 0.5;
    float uu = fwidth(u1) <= fwidth(u2) + 1e-6 ? u1 : u2;
    float2 uv = float2(uu, v);
    float2 cloudUV = float2(uu - _CloudOffset, v);

    float3 day = SAMPLE_TEXTURE2D(_DayMap, sampler_trilinear_repeat_aniso8, uv).rgb * _DayTint.rgb;
    float water = SAMPLE_TEXTURE2D(_WaterMask, sampler_trilinear_repeat_aniso8, uv).r;
    float cloud = saturate(SAMPLE_TEXTURE2D(_CloudMap, sampler_trilinear_repeat_aniso8, cloudUV).r * _CloudOpacity);
    float3 lights = SAMPLE_TEXTURE2D(_NightMap, sampler_trilinear_repeat_aniso8, uv).rgb;

    baseColor = lerp(day, _CloudColor.rgb, cloud);
    smoothness = lerp(lerp(_LandSmoothness, _OceanSmoothness, water), _CloudSmoothness, cloud);

    // Sun height above this point's horizon (sine): the lights come up past the terminator
    float sunHeight = dot(normalWS, normalize(_EarthSunDirection.xyz + float3(0.0, 1e-6, 0.0)));
    float night = smoothstep(_TerminatorStart, _TerminatorEnd, sunHeight);
    lights = max(lights - _CityLightsBlackLevel, 0.0) / max(1.0 - _CityLightsBlackLevel, 1e-3);
    float3 city = lights * _CityLightsColor.rgb * _CityLightsIntensity * night * (1.0 - cloud * _CityLightsUnderClouds);

    float rim = pow(1.0 - saturate(dot(normalWS, V)), _AtmospherePower);
    float3 atmosphere = _AtmosphereColor.rgb * _AtmosphereIntensity * rim * saturate(sunHeight * 2.0 + 0.3);

    emission = (city + atmosphere) * lerp(GetInverseCurrentExposureMultiplier(), 1.0, _CityLightsExposureWeight);
}

void GetSurfaceAndBuiltinData(FragInputs input, float3 V, inout PositionInputs posInput, out SurfaceData surfaceData, out BuiltinData builtinData RAY_TRACING_OPTIONAL_PARAMETERS)
{
    float glow, burn;
    clip(EA_Dissolve(input.positionRWS, glow, burn));

    ZERO_INITIALIZE(SurfaceData, surfaceData);
    surfaceData.materialFeatures = MATERIALFEATUREFLAGS_LIT_STANDARD;
    surfaceData.specularOcclusion = 1.0;
    surfaceData.ambientOcclusion = 1.0;
    surfaceData.ior = 1.0;
    surfaceData.atDistance = 1.0;
    surfaceData.transmittanceColor = 1.0;
    float3 emission = 0.0;

#ifdef EARTH_FULL_SURFACE
    float3 baseColor, normalWS;
    float smoothness;
    EA_Surface(input, V, baseColor, smoothness, emission, normalWS);
    float burnt = 1.0 - _EarthDissolveEdge.y * burn * burn;
    surfaceData.baseColor = baseColor * burnt;
    surfaceData.perceptualSmoothness = smoothness * burnt;
    // The rim glows the same whatever the exposure; city lights and atmosphere burn with the surface
    emission = emission * burnt + _EarthDissolveGlow.rgb * (glow * glow) * GetInverseCurrentExposureMultiplier();
    surfaceData.normalWS = normalWS;
    surfaceData.geomNormalWS = normalWS;
    surfaceData.tangentWS = Orthonormalize(input.tangentToWorld[0], normalWS);
#else
    surfaceData.baseColor = 0.5;
    surfaceData.normalWS = float3(0.0, 1.0, 0.0);
    surfaceData.geomNormalWS = surfaceData.normalWS;
    surfaceData.tangentWS = float3(1.0, 0.0, 0.0);
#endif

#if defined(DEBUG_DISPLAY) && defined(EARTH_FULL_SURFACE)
    ApplyDebugToSurfaceData(input.tangentToWorld, surfaceData);
#endif

    float4 texCoord1 = 0.0, texCoord2 = 0.0;
    InitBuiltinData(posInput, 1.0, surfaceData.normalWS, -surfaceData.normalWS, texCoord1, texCoord2, builtinData);
    builtinData.emissiveColor = emission;
    PostInitBuiltinData(V, posInput, surfaceData, builtinData);

    RAY_TRACING_OPTIONAL_ALPHA_TEST_PASS
}
