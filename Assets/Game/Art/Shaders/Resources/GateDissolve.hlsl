// The Wisdom Veil's three-octave UV noise, threshold and luminous edge,
// applied to the existing lit gate surfaces instead of replacing their appearance.
float _Dissolve;
half4 _EdgeColor;
float _EdgeWidth;
float _GateMagic, _EmissionStrength, _PulseSpeed, _PulseAmount, _RimPower, _RimStrength;

float GateRandom(float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }
float GateValueNoise(float2 uv)
{
    float2 cell = floor(uv), f = frac(uv);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(GateRandom(cell), GateRandom(cell + float2(1, 0)), f.x),
                lerp(GateRandom(cell + float2(0, 1)), GateRandom(cell + 1), f.x), f.y);
}
float GateDissolveEdge(float2 uv)
{
    float field = GateValueNoise(uv * 22) * .125
                + GateValueNoise(uv * 11) * .25
                + GateValueNoise(uv * 5.5) * .5;
    clip(field - _Dissolve * 1.02);
    return (1 - smoothstep(0, max(_EdgeWidth, .001), field - _Dissolve)) * saturate(_Dissolve * 25);
}
