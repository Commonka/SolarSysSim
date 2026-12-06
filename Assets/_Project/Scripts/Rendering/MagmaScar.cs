using UnityEngine;

// Шрам и расходящиеся трещины. Локальный расплав остывает за дни, а фронт трещин идёт по планете,
// трещины расширяются за недели и остывают за годы. Атмосфера планеты постепенно гаснет вместе с фронтом.
public class MagmaScar : MonoBehaviour
{
    public static float CoolYears = 3f;     // постоянная остывания трещин, лет
    public static float WidenDays = 12f;    // за сколько суток трещины расширяются до максимума

    SimulationManager sim;
    Material mat;
    double t0;
    float dev, ang0, rate, extent;
    AtmosphereShell atmo;
    float atmoOrig;

    public void Init(SimulationManager s, Material m, CelestialBody body, float ang, double devastation)
    {
        sim = s; mat = m; t0 = s.SimTime;
        dev = (float)devastation; ang0 = ang;

        mat.SetFloat("_Scar", 1f);
        mat.SetFloat("_Char", 1f);
        mat.SetFloat("_Contact", 0f);
        mat.SetFloat("_Dev", dev);

        if (dev > 0.02f)
        {
            rate = (2f + 4f * dev) / Mathf.Max((float)body.radius, 1f);        // рад/с (2..6 км/с по поверхности)
            extent = ang0 + (Mathf.PI - ang0) * dev * 1.05f;                    // dev = 1: вся планета
            mat.SetFloat("_Spread", ang0);
            mat.SetFloat("_Rate", rate);
            mat.SetFloat("_Extent", extent);
            mat.SetFloat("_WidenT", WidenDays * 86400f);
            mat.SetFloat("_Tau", CoolYears * 31557600f);

            foreach (var a in FindObjectsByType<AtmosphereShell>(FindObjectsSortMode.None))
                if (a.bodyName == body.name) { atmo = a; atmoOrig = a.sunIntensity; }
        }
    }

    void Update()
    {
        if (sim == null || mat == null) return;
        double t = sim.SimTime - t0;
        mat.SetFloat("_Scar", Mathf.Exp(-(float)(t / 86400.0) / 3f));
        if (dev <= 0.02f) return;

        float front = ang0 + rate * (float)t;
        mat.SetFloat("_Spread", front);                      // не ограничиваем: от этого считается возраст трещин
        if (atmo != null)
        {
            float cover = Mathf.Clamp01(Mathf.Min(front, extent) / Mathf.PI);
            atmo.sunIntensity = atmoOrig * (1f - 0.9f * dev * cover);
        }
    }

    void OnDestroy() { if (mat != null) Destroy(mat); }
}