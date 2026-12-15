using UnityEngine;
using UnityEngine.InputSystem;

// Гравитационная сетка: горизонтальная сетка, прогибающаяся вокруг масс (клавиша G).
// Окно сетки следует за телом, к которому привязана камера (или за ближайшим), масштаб подстраивается под расстояние.
// Глубина воронок сжата (масса^0.25), иначе планеты рядом с Солнцем были бы незаметны.
[DefaultExecutionOrder(160)]
public class GravityGrid : MonoBehaviour
{
    public SimulationManager sim;
    public bool show = false;
    [Range(0.1f, 3f)] public float depth = 1f;
    [Range(0.2f, 3f)] public float brightness = 1f;
    [Range(32, 160)] public int resolution = 96;
    public Color lineColor = new Color(0.25f, 0.62f, 1f, 1f);
    public Color deepColor = new Color(1f, 0.62f, 0.25f, 1f);

    const double UnitsPerKm = 0.001;
    Mesh mesh;
    MeshRenderer mr;
    Material mat;
    Vector3[] verts;
    Color[] cols;
    int builtN;

    void Start()
    {
        if (sim == null) sim = FindAnyObjectByType<SimulationManager>();
        var sh = Shader.Find("SolarSys/GravityGrid");
        if (sh == null) { Debug.LogWarning("GravityGrid: не найден шейдер SolarSys/GravityGrid"); enabled = false; return; }
        mat = new Material(sh);
        var go = new GameObject("GravityGridMesh");
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>();
        mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        mr.enabled = false;
    }

    void BuildMesh(int n)
    {
        builtN = n;
        mesh = new Mesh { name = "GravityGrid", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.MarkDynamic();
        verts = new Vector3[n * n];
        cols = new Color[n * n];
        var idx = new int[2 * n * (n - 1) * 2];
        int k = 0;
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n - 1; i++)
            {
                idx[k++] = j * n + i; idx[k++] = j * n + i + 1;      // вдоль x
                idx[k++] = i * n + j; idx[k++] = (i + 1) * n + j;    // вдоль z
            }
        mesh.vertices = verts;
        mesh.SetIndices(idx, MeshTopology.Lines, 0);
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 4e7f);
        mr.GetComponent<MeshFilter>().sharedMesh = mesh;
    }

    static double Nice(double x)
    {
        double e = System.Math.Pow(10, System.Math.Floor(System.Math.Log10(x)));
        double m = x / e;
        double nm = m <= 1 ? 1 : m <= 2 ? 2 : m <= 5 ? 5 : 10;
        return nm * e;
    }

    void LateUpdate()
    {
        if (mr == null || sim == null || sim.Bodies == null) return;
        var kb = Keyboard.current;
        if (kb != null && kb.gKey.wasPressedThisFrame) show = !show;
        if (mr.enabled != show) mr.enabled = show;
        if (!show) return;

        int n = Mathf.Clamp(resolution, 32, 160);
        if (mesh == null || n != builtN) BuildMesh(n);

        var B = sim.Bodies;
        Vector3d cam = sim.spaceCamera.position;

        // фокус: тело, за которым летит камера, иначе ближайшее
        CelestialBody focus = sim.FollowIndex >= 0 && sim.FollowIndex < B.Length ? B[sim.FollowIndex] : null;
        if (focus == null)
        {
            double best = double.MaxValue;
            foreach (var b in B) { double d = (b.position - cam).SqrMagnitude; if (d < best) { best = d; focus = b; } }
        }
        if (focus == null) return;

        double dist = (focus.position - cam).Magnitude;
        double ext = System.Math.Clamp(System.Math.Max(dist * 2.5, focus.radius * 25), 1e3, 3e13);   // полуширина окна, км
        double cell = Nice(2 * ext / (n - 1));
        ext = cell * (n - 1) * 0.5;
        double cx = System.Math.Round(focus.position.x / cell) * cell;
        double cz = System.Math.Round(focus.position.z / cell) * cell;
        double planeY = focus.position.y;

        // тела, влияющие на окно
        double mRef = 0;
        int nb = B.Length;
        var infl = new System.Collections.Generic.List<int>(nb);
        for (int i = 0; i < nb; i++)
        {
            var b = B[i];
            if (b.kind == BodyKind.Impactor && b.mass < 1e18) continue;
            double dx = b.position.x - cx, dz = b.position.z - cz;
            if (System.Math.Abs(dx) > ext * 3 || System.Math.Abs(dz) > ext * 3) continue;
            infl.Add(i);
            if (b.mass > mRef) mRef = b.mass;
        }
        int ni = infl.Count;
        var bx = new double[ni]; var bz = new double[ni]; var amp = new double[ni]; var eps = new double[ni];
        for (int q = 0; q < ni; q++)
        {
            var b = B[infl[q]];
            bx[q] = b.position.x; bz[q] = b.position.z;
            amp[q] = 0.30 * ext * depth * System.Math.Pow(b.mass / mRef, 0.25);
            eps[q] = System.Math.Max(b.radius, cell * 1.3);
        }

        double half = (n - 1) * 0.5;
        for (int j = 0; j < n; j++)
        {
            double gz = cz + (j - half) * cell;
            for (int i = 0; i < n; i++)
            {
                double gx = cx + (i - half) * cell;
                double dip = 0;
                for (int q = 0; q < ni; q++)
                {
                    double dx = gx - bx[q], dz = gz - bz[q];
                    dip += amp[q] / System.Math.Sqrt(1 + (dx * dx + dz * dz) / (eps[q] * eps[q]));
                }
                double gy = planeY - dip;
                int vi = j * n + i;
                verts[vi] = new Vector3((float)((gx - cam.x) * UnitsPerKm), (float)((gy - cam.y) * UnitsPerKm), (float)((gz - cam.z) * UnitsPerKm));

                // цвет: глубже = теплее; к краю окна прозрачнее
                double u = (i - half) / half, w = (j - half) / half;
                float rad = (float)System.Math.Sqrt(u * u + w * w);
                float edge = 1f - Mathf.SmoothStep(0.55f, 1f, rad);
                float deep = Mathf.Clamp01((float)(dip / (0.25 * ext * depth)));
                Color c = Color.Lerp(lineColor, deepColor, Mathf.Sqrt(deep));
                c.a = edge * (0.28f + 0.45f * deep) * brightness;
                cols[vi] = c;
            }
        }
        mesh.vertices = verts;
        mesh.colors = cols;
    }
}