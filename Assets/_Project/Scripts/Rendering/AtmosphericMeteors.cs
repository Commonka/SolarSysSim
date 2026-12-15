using System.Collections.Generic;
using UnityEngine;

// Метеоры в атмосферах: короткие яркие росчерки на ночной стороне Земли (реже у Венеры и Марса),
// когда камера недалеко от планеты. Размер подгоняется под расстояние, чтобы вспышки были видны и издалека.
[DefaultExecutionOrder(175)]
public class AtmosphericMeteors : MonoBehaviour
{
    public SimulationManager sim;
    public bool show = true;
    [Range(0f, 5f)] public float rate = 1f;                 // общий множитель частоты
    [Tooltip("Камера дальше этого расстояния (в радиусах планеты) метеоров не создаёт")]
    public float maxDistanceRadii = 25f;
    public int poolSize = 48;

    [System.Serializable]
    public class Target { public string body; public float perSecond; public bool nightOnly; public Color color; }
    public Target[] targets =
    {
        new Target { body = "Earth", perSecond = 2.2f, nightOnly = true,  color = new Color(1.0f, 0.92f, 0.75f) },
        new Target { body = "Venus", perSecond = 0.5f, nightOnly = true,  color = new Color(1.0f, 0.85f, 0.6f) },
        new Target { body = "Mars",  perSecond = 0.25f, nightOnly = true, color = new Color(0.8f, 0.9f, 1.0f) },
    };

    class Meteor
    {
        public LineRenderer lr;
        public CelestialBody body;
        public Vector3d dirLocal;      // единичный вектор от центра планеты к точке входа (в мировых осях, км)
        public Vector3d travelDir;
        public double h0Km, lenKm, travelKm;
        public float life, age, pxLen, width;
        public Color color;
        public bool bolide;
    }

    readonly List<Meteor> pool = new List<Meteor>();
    readonly List<Meteor> active = new List<Meteor>();
    readonly Dictionary<string, float> acc = new Dictionary<string, float>();
    Material mat;
    Camera cam;

    void Start()
    {
        if (sim == null) sim = FindAnyObjectByType<SimulationManager>();
        var sh = Shader.Find("SolarSys/GlowLine");
        if (sh == null) { Debug.LogWarning("AtmosphericMeteors: не найден шейдер SolarSys/GlowLine"); enabled = false; return; }
        mat = new Material(sh);
        mat.SetFloat("_Intensity", 3f);
        for (int i = 0; i < poolSize; i++)
        {
            var go = new GameObject("Meteor");
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.alignment = LineAlignment.View;
            lr.positionCount = 2;
            lr.sharedMaterial = mat;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.enabled = false;
            pool.Add(new Meteor { lr = lr });
        }
    }

    void LateUpdate()
    {
        if (sim == null || sim.Bodies == null || mat == null) return;
        if (cam == null && sim.spaceCamera != null) cam = sim.spaceCamera.GetComponent<Camera>();
        if (cam == null) return;
        float dt = Time.unscaledDeltaTime;

        if (show)
            foreach (var t in targets)
            {
                CelestialBody b = null;
                foreach (var x in sim.Bodies) if (x != null && x.name == t.body && x.alive) { b = x; break; }
                if (b == null || b.visual == null) continue;

                float R = b.visual.localScale.x * 0.5f;
                float dist = b.visual.position.magnitude;
                if (dist > R * maxDistanceRadii) continue;

                acc.TryGetValue(t.body, out float a);
                a += t.perSecond * rate * dt;
                int guard = 0;
                while (a >= 1f && guard++ < 4) { a -= 1f; Spawn(b, t, R); }
                acc[t.body] = Mathf.Min(a, 2f);
            }

        // обновление
        Vector3d camPos = sim.spaceCamera.position;
        for (int i = active.Count - 1; i >= 0; i--)
        {
            var m = active[i];
            m.age += dt;
            if (m.age >= m.life || m.body == null || !m.body.alive || m.body.visual == null)
            {
                m.lr.enabled = false; active.RemoveAt(i); continue;
            }
            float t = m.age / m.life;

            // положение: от точки входа вдоль траектории, вниз и вперёд
            double travel = m.travelKm * t;
            double h = m.h0Km * (1.0 - 0.55 * t);
            Vector3d centerKm = m.body.position;
            double Rkm = m.body.radius;
            Vector3d tailDir = m.travelDir;
            Vector3d headPos = centerKm + m.dirLocal * (Rkm + h) + tailDir * travel;
            double fade = System.Math.Min(1.0, t * 5.0);
            Vector3d tailPos = headPos - tailDir * (m.lenKm * fade);

            Vector3 hp = ((headPos - camPos) * 0.001).ToVector3();
            Vector3 tp = ((tailPos - camPos) * 0.001).ToVector3();

            // минимальная длина в пикселях: у далёкой камеры росчерк остаётся заметным
            float distU = Mathf.Max(hp.magnitude, 1e-3f);
            float pxWorld = 2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Screen.height * distU;
            Vector3 dirV = hp - tp;
            float len = dirV.magnitude;
            float minLen = pxWorld * m.pxLen * (float)fade;
            if (len < minLen && len > 1e-6f) tp = hp - dirV / len * minLen;
            else if (len <= 1e-6f) tp = hp - (cam.transform.right * minLen);

            m.lr.SetPosition(0, tp);
            m.lr.SetPosition(1, hp);
            m.lr.widthMultiplier = Mathf.Max(pxWorld * m.width, 1e-4f);
            float al = Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp01(t)), 0.7f);
            m.lr.startColor = new Color(m.color.r, m.color.g, m.color.b, 0f);
            m.lr.endColor = new Color(m.color.r, m.color.g, m.color.b, al);
        }
    }

    void Spawn(CelestialBody b, Target t, float Ru)
    {
        Meteor m = null;
        foreach (var p in pool) if (!p.lr.enabled) { m = p; break; }
        if (m == null) return;

        // точка входа: видимая камере сторона, ночная (если требуется)
        Vector3 center = b.visual.position;
        Vector3 toCam = (-center).normalized;
        Vector3 sunDir = (sim.Bodies[0].visual.position - center).normalized;
        Vector3 n = Vector3.up;
        bool ok = false;
        for (int tries = 0; tries < 12 && !ok; tries++)
        {
            n = Random.onUnitSphere;
            if (Vector3.Dot(n, toCam) < 0.12f) continue;
            if (t.nightOnly && Vector3.Dot(n, sunDir) > 0.02f) continue;
            ok = true;
        }
        if (!ok) return;

        Vector3 tan = Vector3.Cross(n, Random.onUnitSphere).normalized;
        if (tan.sqrMagnitude < 0.01f) return;
        float ang = Random.Range(18f, 55f) * Mathf.Deg2Rad;
        Vector3 dirTravel = (tan * Mathf.Cos(ang) - n * Mathf.Sin(ang)).normalized;

        bool bolide = Random.value < 0.06f;
        m.body = b;
        m.dirLocal = new Vector3d(n.x, n.y, n.z);
        m.travelDir = new Vector3d(dirTravel.x, dirTravel.y, dirTravel.z);
        m.h0Km = Random.Range(95f, 120f);
        m.lenKm = bolide ? Random.Range(120f, 260f) : Random.Range(35f, 110f);
        m.travelKm = bolide ? Random.Range(250f, 500f) : Random.Range(60f, 220f);
        m.life = bolide ? Random.Range(1.4f, 2.6f) : Random.Range(0.45f, 1.1f);
        m.age = 0f;
        m.pxLen = bolide ? Random.Range(26f, 48f) : Random.Range(10f, 26f);
        m.width = bolide ? 2.6f : Random.Range(1.2f, 1.9f);
        m.bolide = bolide;
        Color c = bolide ? new Color(0.75f, 1f, 0.8f) : t.color;
        m.color = Color.Lerp(c, Color.white, 0.25f);
        m.lr.enabled = true;
        active.Add(m);
    }
}