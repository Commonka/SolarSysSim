using System;
using System.Collections.Generic;
using UnityEngine;

// Эволюция Солнца: ползунок «возраст» (или авто-ход) меняет радиус, температуру и массу звезды.
// Потеря массы расширяет орбиты адиабатически (r → r·M₀/M, v → v·M/M₀: форма орбит сохраняется),
// спутники планет едут вместе с ними. Раздутое Солнце само поглощает планеты через систему столкновений.
// Планеты греются/остывают по светимости (PlanetThermal), свет и блики подстраиваются.
[DefaultExecutionOrder(97)]
public class StellarEvolution : MonoBehaviour
{
    public SimulationManager sim;
    public bool active;
    [Range(0f, 1f)] public float progress = PresentProgress;
    public bool autoPlay;
    [Tooltip("Множитель скорости авто-хода")] public float autoSpeed = 1f;
    [Tooltip("Секунд реального времени на весь путь при множителе 1")] public float autoSeconds = 80f;
    public bool adiabatic = true;

    const double SunR = 695700.0;
    const double SunT = 5772.0;

    struct KF { public float age, R, T, M; public string name; public KF(float a, float r, float t, float m, string n) { age = a; R = r; T = t; M = m; name = n; } }
    static readonly KF[] K =
    {
        new KF(0.0f,   0.89f,  5600f, 1.00f, "Main sequence"),
        new KF(4.6f,   1.00f,  5772f, 1.00f, "Main sequence (now)"),
        new KF(8.0f,   1.15f,  5800f, 1.00f, "Main sequence"),
        new KF(10.8f,  1.60f,  5700f, 1.00f, "End of main sequence"),
        new KF(11.4f,  2.30f,  4900f, 1.00f, "Subgiant"),
        new KF(11.9f,  30f,    4200f, 0.98f, "Red giant"),
        new KF(12.17f, 256f,   3100f, 0.75f, "Tip of the red giant branch"),
        new KF(12.3f,  10f,    4800f, 0.72f, "Horizontal branch"),
        new KF(12.4f,  170f,   3300f, 0.62f, "Asymptotic giant branch"),
        new KF(12.45f, 0.05f,  90000f, 0.54f, "Planetary nebula"),
        new KF(13.5f,  0.0126f, 30000f, 0.54f, "White dwarf"),
        new KF(20f,    0.0126f, 8000f, 0.54f, "White dwarf, cooling"),
    };
    public const float PresentProgress = 1f / 11f;

    public double CurR, CurT, CurM, CurAge;
    public string Phase = "";

    SunGlare glare;
    AsteroidBelt belt;
    float baseLight = -1f;
    bool lightTouched;
    float lastApplied = -1f;
    bool wasActive;

    static float Lerp(float a, float b, float t) => a + (b - a) * t;
    static float LogLerp(float a, float b, float t) => Mathf.Exp(Mathf.Lerp(Mathf.Log(a), Mathf.Log(b), t));

    public static void Sample(float p, out float age, out float R, out float T, out float M, out string name)
    {
        float u = Mathf.Clamp01(p) * (K.Length - 1);
        int i = Mathf.Min(Mathf.FloorToInt(u), K.Length - 2);
        float f = u - i;
        var a = K[i]; var b = K[i + 1];
        age = Lerp(a.age, b.age, f);
        R = LogLerp(a.R, b.R, f);
        T = LogLerp(a.T, b.T, f);
        M = Lerp(a.M, b.M, f);
        name = f < 0.5f ? a.name : b.name;
    }

    public string Describe(float p)
    {
        Sample(p, out float age, out _, out _, out _, out _);
        return $"{age:F2} Gyr";
    }

    public string Status
    {
        get
        {
            Sample(progress, out float age, out float R, out float T, out float M, out string name);
            return $"{name}\nR = {R:G3} R☉   T = {T:N0} K   M = {M:F2} M☉";
        }
    }

    public void SetProgress(float p) { progress = Mathf.Clamp01(p); active = true; }
    public void GoToday() { progress = PresentProgress; autoPlay = false; active = true; }
    public void Toggle() { active = !active; }

    void Update()
    {
        if (sim == null || sim.Bodies == null || sim.Bodies.Length == 0) return;

        if (active && autoPlay)
        {
            progress += Time.unscaledDeltaTime / Mathf.Max(autoSeconds, 1f) * autoSpeed;
            if (progress >= 1f) { progress = 1f; autoPlay = false; }
        }

        if (!active)
        {
            if (wasActive) RestoreLight();
            wasActive = false;
            return;
        }
        wasActive = true;
        if (Mathf.Approximately(progress, lastApplied)) return;
        lastApplied = progress;
        Apply();
    }

    void Apply()
    {
        var sun = sim.Bodies[0];
        Sample(progress, out float age, out float R, out float T, out float M, out string name);
        double Rt = R * SunR, Mt = M * Constants.SunMass;
        CurAge = age; CurR = R; CurT = T; CurM = M; Phase = name;

        if (adiabatic && sun.mass > 0)
        {
            double f = Mt / sun.mass;
            if (Math.Abs(f - 1.0) > 1e-9) ScaleOrbits(sun, f);
        }

        sun.mass = Mt;
        sun.radius = Rt;
        sun.temperature = T;
        sun.recolor = true;
        sim.ApplyScale(sun);
        sim.ApplyThermal(sun);

        // пояс астероидов расширяется вместе с орбитами
        if (belt == null) belt = FindAnyObjectByType<AsteroidBelt>();
        if (belt != null)
        {
            float k = (float)(Constants.SunMass / Mt);
            belt.orbitScale = k;
            belt.periodScale = k * k;
        }

        // свет по светимости: L ∝ R²T⁴
        if (sim.sunLight != null)
        {
            if (baseLight < 0f) baseLight = sim.sunLight.intensity;
            double L = R * R * Math.Pow(T / SunT, 4);
            sim.sunLight.intensity = baseLight * Mathf.Clamp((float)Math.Pow(L, 0.35), 0.12f, 3f);
            lightTouched = true;
        }

        sim.NotifyChanged();
    }

    void RestoreLight()
    {
        if (lightTouched && sim != null && sim.sunLight != null && baseLight > 0f) sim.sunLight.intensity = baseLight;
        lightTouched = false;
        lastApplied = -1f;
    }

    // Адиабатическое изменение массы центральной звезды: r' = r/f, v' = v·f относительно Солнца.
    void ScaleOrbits(CelestialBody sun, double f)
    {
        var B = sim.Bodies;
        var primaries = new Dictionary<CelestialBody, CelestialBody>();
        foreach (var b in B) if (b != sun) primaries[b] = sim.FindPrimary(b);

        var dPos = new Dictionary<CelestialBody, Vector3d>();
        var dVel = new Dictionary<CelestialBody, Vector3d>();
        var visiting = new HashSet<CelestialBody>();

        void Delta(CelestialBody b, out Vector3d dp, out Vector3d dv)
        {
            if (b == sun) { dp = Vector3d.zero; dv = Vector3d.zero; return; }
            if (dPos.TryGetValue(b, out dp)) { dv = dVel[b]; return; }
            var host = primaries[b];
            if (host == null || host == sun || visiting.Contains(b))
            {
                Vector3d rr = b.position - sun.position, vv = b.velocity - sun.velocity;
                dp = rr / f - rr;
                dv = vv * f - vv;
            }
            else
            {
                visiting.Add(b);
                Delta(host, out dp, out dv);       // спутник едет вместе с планетой
                visiting.Remove(b);
            }
            dPos[b] = dp; dVel[b] = dv;
        }

        var list = new List<CelestialBody>(primaries.Keys);
        foreach (var b in list) { Delta(b, out _, out _); }
        foreach (var b in list)
        {
            b.position += dPos[b];
            b.velocity += dVel[b];
        }
    }
}