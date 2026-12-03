using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Круговые орбиты вокруг главного тела; пересоздаются при изменении списка тел.
[DefaultExecutionOrder(100)]
public class OrbitRenderer : MonoBehaviour
{
    public static CelestialBody Highlight;   // выставляет BodyInspector при выделении

    public SimulationManager sim;
    public bool showOrbits = true;
    public float widthFactor = 0.003f;
    public float alpha = 0.35f;
    public float opacityMul = 1f;            // слайдер «Прозрачность орбит» в HUD
    public Color tint = new Color(0.60f, 0.65f, 0.70f);

    const double UnitsPerKm = 0.001;
    const int SegPlanet = 8192;
    const int SegMoon = 720;

    class Orbit
    {
        public CelestialBody body, center;
        public LineRenderer lr;
        public Color baseColor;
    }
    readonly List<Orbit> orbits = new List<Orbit>();
    Material mat;
    int syncedVersion = -1;

    void Start()
    {
        mat = new Material(Shader.Find("SolarSys/OrbitLine"));
    }

    CelestialBody FindEarth() => System.Array.Find(sim.Bodies, b => b.name == "Earth");

    void CreateOrbit(CelestialBody body, CelestialBody earth)
    {
        bool isMoon = earth != null && (body.kind == BodyKind.Moon || body.name == "Moon");
        var center = isMoon ? earth : sim.Bodies[0];
        int seg = isMoon ? SegMoon : SegPlanet;
        double r = (body.position - center.position).Magnitude;
        if (r <= 0) return;

        var go = new GameObject(body.name + "Orbit");
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.loop = true;
        lr.alignment = LineAlignment.View;
        lr.positionCount = seg;
        lr.numCornerVertices = 4;
        lr.sharedMaterial = mat;
        lr.startWidth = lr.endWidth = 1f;

        var pts = new Vector3[seg];
        for (int k = 0; k < seg; k++)
        {
            double a = k / (double)seg * 2 * System.Math.PI;
            pts[k] = new Vector3(
                (float)(System.Math.Cos(a) * r * UnitsPerKm), 0,
                (float)(System.Math.Sin(a) * r * UnitsPerKm));
        }
        lr.SetPositions(pts);

        orbits.Add(new Orbit
        {
            body = body,
            center = center,
            lr = lr,
            baseColor = Color.Lerp(body.color, tint, 0.55f)
        });
    }

    // Добавляет орбиты новым телам и убирает линии удалённых
    void Sync()
    {
        var earth = FindEarth();

        for (int i = orbits.Count - 1; i >= 0; i--)
        {
            var o = orbits[i];
            if (System.Array.IndexOf(sim.Bodies, o.body) < 0 ||
                System.Array.IndexOf(sim.Bodies, o.center) < 0)
            {
                if (o.lr != null) Destroy(o.lr.gameObject);
                orbits.RemoveAt(i);
            }
        }

        for (int i = 1; i < sim.Bodies.Length; i++)
        {
            var body = sim.Bodies[i];
            if (body.kind == BodyKind.Impactor) continue;
            bool exists = false;
            foreach (var o in orbits) if (ReferenceEquals(o.body, body)) { exists = true; break; }
            if (!exists) CreateOrbit(body, earth);
        }

        syncedVersion = sim.Version;
    }

    public void Overview()
    {
        var sun = sim.Bodies[0];
        double h = 0;
        foreach (var b in sim.Bodies)
            h = System.Math.Max(h, (b.position - sun.position).Magnitude);
        h *= 1.15;
        sim.spaceCamera.position = sun.position + new Vector3d(0, h, -h * 0.35);
        sim.spaceCamera.LookAt(sun.position);
    }

    void Update()
    {
        if (sim == null || sim.Bodies == null) return;
        if (mat == null) mat = new Material(Shader.Find("SolarSys/OrbitLine"));
        if (syncedVersion != sim.Version) Sync();

        if (Keyboard.current != null && Keyboard.current.oKey.wasPressedThisFrame)
            showOrbits = !showOrbits;

        Vector3d cam = sim.spaceCamera.position;
        foreach (var o in orbits)
        {
            bool on = showOrbits && o.body.alive && o.center.alive;
            if (o.lr.gameObject.activeSelf != on) o.lr.gameObject.SetActive(on);
            if (!on) continue;

            o.lr.transform.position = ((o.center.position - cam) * UnitsPerKm).ToVector3();

            double d = (o.body.position - cam).Magnitude * UnitsPerKm;
            bool hl = ReferenceEquals(Highlight, o.body);
            o.lr.widthMultiplier = Mathf.Max(0.02f, (float)(d * widthFactor)) * (hl ? 2f : 1f);

            Color c = hl
                ? new Color(0.3f, 0.9f, 1f, 0.9f)
                : new Color(o.baseColor.r, o.baseColor.g, o.baseColor.b, Mathf.Clamp01(alpha * opacityMul));
            o.lr.startColor = o.lr.endColor = c;
        }
    }

    // Кнопки слева: BodyInspector.OverUI учитывает эту область (y 125..200)
    void OnGUI()
    {
        float s = Mathf.Max(0.5f, Screen.height / 1080f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
        showOrbits = GUI.Toggle(new Rect(10, 130, 220, 28), showOrbits, "  Орбиты (O)", GUI.skin.button);
        if (GUI.Button(new Rect(10, 165, 220, 28), "  Обзор системы")) Overview();
    }
}