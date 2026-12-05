using UnityEngine;

// Глобальное опустошение: от места удара идёт фронт, позади остаётся магматическое море,
// которое остывает до чёрной корки со светящимися трещинами. Атмосфера планеты гаснет вместе с фронтом.
public class PlanetDevastation : MonoBehaviour
{
    public static float CoolYears = 3f;    // постоянная остывания, лет симулированного времени

    SimulationManager sim;
    Material mat;
    double t0;
    float ang0, rate, extent, dev;
    AtmosphereShell atmo;
    float atmoOrig;

    public static void Create(SimulationManager sim, CelestialBody body, Vector3 dirLocal, float ang, double dev)
    {
        var sh = Shader.Find("SolarSys/PlanetDevastation");
        if (sh == null || body.visual == null)
        {
            Debug.LogWarning("PlanetDevastation: шейдер SolarSys/PlanetDevastation не найден, глобальное опустошение пропущено.");
            return;
        }
        var go = new GameObject(body.name + "Devastation");
        go.transform.SetParent(body.visual, false);
        go.transform.localScale = Vector3.one * 1.002f;
        go.AddComponent<MeshFilter>().sharedMesh = SimulationManager.GetUnitSphereMesh();
        var r = go.AddComponent<MeshRenderer>();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        var m = new Material(sh);
        r.sharedMaterial = m;
        go.AddComponent<PlanetDevastation>().Init(sim, m, body, dirLocal, ang, (float)dev);
    }

    void Init(SimulationManager s, Material m, CelestialBody body, Vector3 dirLocal, float ang, float devastation)
    {
        sim = s; mat = m; t0 = s.SimTime; dev = devastation; ang0 = ang;
        rate = (3f + 6f * dev) / Mathf.Max((float)body.radius, 1f);          // рад/с (3..9 км/с по поверхности)
        extent = ang0 + (Mathf.PI - ang0) * dev * 1.05f;                      // dev = 1: вся планета

        mat.SetVector("_ScarDir", new Vector4(dirLocal.x, dirLocal.y, dirLocal.z, 0f));
        mat.SetFloat("_Seed", Random.value * 50f);
        mat.SetFloat("_Rate", rate);
        mat.SetFloat("_Extent", extent);
        mat.SetFloat("_Tau", CoolYears * 31557600f);
        mat.SetFloat("_Front", ang0);

        foreach (var a in FindObjectsByType<AtmosphereShell>(FindObjectsSortMode.None))
            if (a.bodyName == body.name) { atmo = a; atmoOrig = a.sunIntensity; }
    }

    void Update()
    {
        if (sim == null || mat == null) return;
        double t = sim.SimTime - t0;
        float front = ang0 + rate * (float)t;
        mat.SetFloat("_Front", front);
        if (atmo != null)
        {
            float cover = Mathf.Clamp01(Mathf.Min(front, extent) / Mathf.PI);
            atmo.sunIntensity = atmoOrig * (1f - 0.95f * dev * cover);
        }
    }

    void OnDestroy() { if (mat != null) Destroy(mat); }
}