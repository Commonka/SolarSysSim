#ifndef SOLARSYS_RING_PROFILE
#define SOLARSYS_RING_PROFILE

float RingHash1(float x) { return frac(sin(x * 127.1 + 311.7) * 43758.5453); }

float RingNoise1(float x)
{
    float i = floor(x);
    float f = frac(x);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(RingHash1(i), RingHash1(i + 1.0), f);
}

// Оптическая плотность колец Сатурна на радиусе r (в радиусах планеты):
// кольцо C, кольцо B, деление Кассини, кольцо A со щелью Энке
float RingDensity(float r)
{
    float c = smoothstep(1.24, 1.32, r) * (1.0 - smoothstep(1.48, 1.54, r)) * 0.16;
    float b = smoothstep(1.52, 1.58, r) * (1.0 - smoothstep(1.93, 1.96, r)) * (0.78 + 0.22 * RingNoise1(r * 90.0));
    float a = smoothstep(2.02, 2.05, r) * (1.0 - smoothstep(2.25, 2.27, r)) * 0.58;
    float q = (r - 2.214) / 0.004;
    a *= 1.0 - 0.9 * exp(-q * q);
    float d = (c + b + a) * (0.80 + 0.20 * RingNoise1(r * 260.0));
    d *= 0.85 + 0.15 * RingNoise1(r * 24.0);
    return saturate(d);
}

#endif