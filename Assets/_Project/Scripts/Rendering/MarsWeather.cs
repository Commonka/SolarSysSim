using UnityEngine;

// Погода Марса: сезонные полярные шапки и пылевые бури (шейдер SolarSys/MarsWeather поверх планеты).
[DefaultExecutionOrder(171)]
public class MarsWeather : MonoBehaviour
{
    public SimulationManager sim;
    public string bodyName = "Mars";
    public bool show = true;
    [Range(0f, 2f)] public float dust = 1f;
    [Range(0f, 1f)] public float caps = 1f;
    [Tooltip("Секунд реального времени на цикл бури (чем меньше, тем чаще бури)")]
    public float cycleSeconds = 70f;

    Material mat;
    GameObject overlay;
    CelestialBody body;

    void Start()
    {
        if (sim == null) sim = FindAnyObjectByType<SimulationManager>();
        var sh = Shader.Find("SolarSys/MarsWeather");
        if (sh == null) { Debug.LogWarning("MarsWeather: не найден шейдер SolarSys/MarsWeather"); enabled = false; return; }
        mat = new Material(sh);
    }

    void LateUpdate()
    {
        if (sim == null || sim.Bodies == null || mat == null) return;
        if (body == null || !body.alive)
        {
            body = null; overlay = null;
            foreach (var b in sim.Bodies) if (b != null && b.name == bodyName) { body = b; break; }
            if (body == null) return;
        }
        if (body.visual == null) return;

        if (overlay == null || overlay.transform.parent != body.visual)
        {
            overlay = new GameObject("MarsWeatherOverlay");
            overlay.transform.SetParent(body.visual, false);
            overlay.transform.localScale = Vector3.one * 1.004f;
            overlay.AddComponent<MeshFilter>().sharedMesh = SimulationManager.GetUnitSphereMesh();
            var r = overlay.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
        if (overlay.activeSelf != show) overlay.SetActive(show);
        mat.SetFloat("_Dust", dust);
        mat.SetFloat("_Caps", caps);
        mat.SetFloat("_Cycle", cycleSeconds);
    }
}