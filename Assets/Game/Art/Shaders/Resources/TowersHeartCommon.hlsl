#ifndef TOWERS_HEART_COMMON
#define TOWERS_HEART_COMMON

// Shared helpers for the Tower's Heart shaders.

float Hash3(float3 p)
{
    p = frac(p * 0.3183099 + .1);
    p *= 17.0;
    return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
}

// Smooth value noise in [0, 1].
float Noise3(float3 x)
{
    float3 i = floor(x), f = frac(x);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(lerp(Hash3(i + float3(0, 0, 0)), Hash3(i + float3(1, 0, 0)), f.x),
                     lerp(Hash3(i + float3(0, 1, 0)), Hash3(i + float3(1, 1, 0)), f.x), f.y),
                lerp(lerp(Hash3(i + float3(0, 0, 1)), Hash3(i + float3(1, 0, 1)), f.x),
                     lerp(Hash3(i + float3(0, 1, 1)), Hash3(i + float3(1, 1, 1)), f.x), f.y), f.z);
}

// Shared Wisdom Veil parameters, copied from its existing material at runtime.
float4 _HeartVeilBase;
float _HeartVeilStrength, _HeartVeilScale, _HeartVeilSpeed, _HeartVeilBrightness;
float _HeartFogHeight, _HeartFogFeather, _HeartFogEnabled;
float3 HeartPalette(float t)
{
    float3 iridescence = .5 + .5 * cos(6.2831853 * (t * _HeartVeilScale + float3(0, .33, .67)));
    return lerp(_HeartVeilBase.rgb, iridescence, _HeartVeilStrength) * _HeartVeilBrightness;
}
float3 HeartVivid(float t) { return HeartPalette(t); }
// A stationary layer: only surface fragments actually inside the mist turn white.
float HeartMist(float3 world)
{
    float feather = max(.01, _HeartFogFeather);
    float surface = smoothstep(_HeartFogHeight, _HeartFogHeight + feather, world.y);
    float3 eye = GetCameraPositionWS();
    float depth = 0;
    [unroll] for (int step = 0; step < 6; step++)
    {
        float height = lerp(eye.y, world.y, (step + .5) / 6.0);
        depth += smoothstep(_HeartFogHeight, _HeartFogHeight + feather, height) / 6.0;
    }
    float throughMist = 1 - exp(-depth * distance(eye, world) * 4.0);
    return _HeartFogEnabled * saturate(max(surface, throughMist));
}
// Scales a colour so its brightest channel is at most `limit`: brightness never clips a hue into white.
float3 KeepHue(float3 c, float limit)
{
    float m = max(c.r, max(c.g, c.b));
    return m > limit ? c * (limit / m) : c;
}

#endif
