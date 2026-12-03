using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(100)]
public class OrbitRenderer : MonoBehaviour
{
    public static CelestialBody Highlight;     // выставляет BodyInspector

    public SimulationManager sim;
    public bool showOrbits = true;
    public float widthFactor = 0.003f;
    public float alpha = 0.35f;
    [Range(0.1f, 3f)] public float opacityMul = 1f;   // слайдер в HUD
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

    readonly Dictionary<CelestialBody, Orbit> orbits = new Dictionary<CelestialBody, Orbit>();
    readonly List<CelestialBody> dead = new List<CelestialBody>();
    Material mat;

    void Create(CelestialBody b)
    {
        var center = sim.FindPrimary(b);
        if (center == null) return;

        bool isMoonLike = center != sim.Bodies[0];
        int seg = isMoonLike ? SegMoon : SegPlanet;

        Vector3d rel = b.position - center.position;
        Vector3d vr = b.velocity - center.velocity;
        double r = rel.Magnitude;
        if (r <= 0) return;

        // Плоскость орбиты по моменту импульса (для тел, созданных пользователем, она может быть наклонной)
        Vector3d h = Vector3d.Cross(rel, vr);
        if (h.SqrMagnitude < 1e-12) h = new Vector3d(0, 1, 0);
        Vector3d e1 = rel.Normalized;
        Vector3d e2 = Vector3d.Cross(h.Normalized, e1);

        var go = new GameObject(b.name + "Orbit");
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
            Vector3d p = (e1 * System.Math.Cos(a) + e2 * System.Math.Sin(a)) * (r * UnitsPerKm);
            pts[k] = p.ToVector3();
        }
        lr.SetPositions(pts);

        orbits[b] = new Orbit
        {
            body = b, center = center, lr = lr,
            baseColor = Color.Lerp(b.color, tint, 0.55f)
        };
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
        if (Keyboard.current != null && Keyboard.current.oKey.wasPressedThisFrame)
            showOrbits = !showOrbits;

        var bodies = sim.Bodies;

        // Убираем орбиты удалённых тел (и тел, чей центр удалён: они пересоздадутся)
        dead.Clear();
        foreach (var kv in orbits)
            if (System.Array.IndexOf(bodies, kv.Key) < 0 || System.Array.IndexOf(bodies, kv.Value.center) < 0)
                dead.Add(kv.Key);
        foreach (var b in dead) { Destroy(orbits[b].lr.gameObject); orbits.Remove(b); }

        // Новые тела (включая созданные пользователем); ударники орбит не получают
        for (int i = 1; i < bodies.Length; i++)
        {
            var b = bodies[i];
            if (b.kind == BodyKind.Impactor || orbits.ContainsKey(b)) continue;
            Create(b);
        }

        Vector3d cam = sim.spaceCamera.position;
        foreach (var o in orbits.Values)
        {
            if (o.lr.gameObject.activeSelf != showOrbits) o.lr.gameObject.SetActive(showOrbits);
            if (!showOrbits) continue;

            o.lr.transform.position = ((o.center.position - cam) * UnitsPerKm).ToVector3();

            bool hl = ReferenceEquals(Highlight, o.body);
            Color c = hl ? new Color(0.3f, 0.9f, 1f, 0.9f)
                         : new Color(o.baseColor.r, o.baseColor.g, o.baseColor.b, Mathf.Clamp01(alpha * opacityMul));
            o.lr.startColor = o.lr.endColor = c;

            double d = (o.body.position - cam).Magnitude * UnitsPerKm;
            o.lr.widthMultiplier = Mathf.Max(0.02f, (float)(d * widthFactor)) * (hl ? 2f : 1f);
        }
    }

    // Кнопки слева сохранены: BodyInspector.OverUI учитывает эту область (y 125..200)
    void OnGUI()
    {
        float s = Mathf.Max(0.5f, Screen.height / 1080f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
        showOrbits = GUI.Toggle(new Rect(10, 130, 220, 28), showOrbits, "  Орбиты (O)", GUI.skin.button);
        if (GUI.Button(new Rect(10, 165, 220, 28), "  Обзор системы")) Overview();
    }
}