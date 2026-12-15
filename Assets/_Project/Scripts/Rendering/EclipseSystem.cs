using System.Collections.Generic;
using UnityEngine;

// Затмения: тени тел друг на друге (лунное и солнечное затмения, тень Луны на Земле и т. д.).
// На каждое тело вешается прозрачная оболочка с шейдером SolarSys/EclipseOverlay, а положения и радиусы тел
// передаются в шейдер глобальными массивами. Переключатель: поле show или чип в HUD.
[DefaultExecutionOrder(170)]
public class EclipseSystem : MonoBehaviour
{
    public SimulationManager sim;
    public bool show = true;
    [Range(0f, 1f)] public float strength = 1f;

    const int Max = 12;
    readonly Vector4[] sph = new Vector4[Max];
    readonly float[] atm = new float[Max];
    readonly Dictionary<CelestialBody, GameObject> overlays = new Dictionary<CelestialBody, GameObject>();
    readonly List<CelestialBody> list = new List<CelestialBody>();
    Material mat;
    float nextCheck;

    void Start()
    {
        if (sim == null) sim = FindAnyObjectByType<SimulationManager>();
        var sh = Shader.Find("SolarSys/EclipseOverlay");
        if (sh == null) { Debug.LogWarning("EclipseSystem: не найден шейдер SolarSys/EclipseOverlay"); enabled = false; return; }
        mat = new Material(sh);
    }

    static bool HasAtmosphere(CelestialBody b) => b.name == "Earth" || b.name == "Venus" || b.name == "Mars";

    void LateUpdate()
    {
        if (sim == null || sim.Bodies == null || mat == null || sim.Bodies.Length == 0) return;
        var sun = sim.Bodies[0];
        if (sun.visual == null) return;

        // оболочки: создаём недостающие
        if (Time.unscaledTime > nextCheck)
        {
            nextCheck = Time.unscaledTime + 0.5f;
            foreach (var b in sim.Bodies)
            {
                if (b == sun || b.isStar || b.kind == BodyKind.Star || b.visual == null) continue;
                if (overlays.TryGetValue(b, out var go) && go != null && go.transform.parent == b.visual) continue;
                overlays[b] = MakeOverlay(b);
            }
        }

        list.Clear();
        foreach (var b in sim.Bodies)
        {
            if (b == sun || b.isStar || b.visual == null || !b.alive) continue;
            list.Add(b);
        }
        list.Sort((x, y) => y.radius.CompareTo(x.radius));
        int n = Mathf.Min(list.Count, Max);
        for (int i = 0; i < n; i++)
        {
            var b = list[i];
            Vector3 c = b.visual.position;
            float r = b.visual.localScale.x * 0.5f;
            sph[i] = new Vector4(c.x, c.y, c.z, r);
            atm[i] = HasAtmosphere(b) ? 1f : 0f;
        }
        Shader.SetGlobalVectorArray("_EclSph", sph);
        Shader.SetGlobalFloatArray("_EclAtm", atm);
        Shader.SetGlobalFloat("_EclCount", n);
        Shader.SetGlobalFloat("_EclSunR", sun.visual.localScale.x * 0.5f);
        mat.SetFloat("_Strength", strength);

        foreach (var kv in overlays)
            if (kv.Value != null && kv.Value.activeSelf != show) kv.Value.SetActive(show);
    }

    GameObject MakeOverlay(CelestialBody b)
    {
        var go = new GameObject("EclipseOverlay");
        go.transform.SetParent(b.visual, false);
        go.transform.localScale = Vector3.one * 1.003f;
        go.AddComponent<MeshFilter>().sharedMesh = SimulationManager.GetUnitSphereMesh();
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        go.SetActive(show);
        return go;
    }
}