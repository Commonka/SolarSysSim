using System;
using UnityEngine;

// Параметры деформации одной сферы относительно другой (в мировых осях)
public struct DParams
{
    public bool active;
    public Vector3 axis;                 // единичный вектор от центра этой сферы к другой
    public float D0, rim, th1, squash, k;

    public DParams Scaled(float f)
    {
        var p = this;
        p.D0 *= f; p.rim *= f; p.squash *= f;
        p.k = p.squash > 0f ? 1f / Mathf.Sqrt(1f - p.squash) - 1f : 0f;
        return p;
    }
}

// Деформируемая копия сферического меша: чаша и вал вокруг контакта, сплющивание вдоль оси удара.
// Вершины смещаются по лучам из центра, поэтому направление на сфере (по нему шейдеры берут текстуру) сохраняется.
public class SphereDeformer
{
    readonly int W, H;

    readonly Transform vis;
    readonly MeshFilter mf;
    Mesh mesh;
    readonly Vector3[] dirs, verts, norms;
    bool deformed;

    static double Sm(double x) { x = Math.Clamp(x, 0.0, 1.0); return x * x * (3.0 - 2.0 * x); }
    static double Lerp(double a, double b, double t) => a + (b - a) * t;

    public static SphereDeformer Attach(Transform vis) => Attach(vis, 160, 80, false);

    // w x h: плотность сетки; shareChildren: дети (оболочки, затмения), которые делили старый меш, переходят на новый
    public static SphereDeformer Attach(Transform vis, int w, int h, bool shareChildren)
    {
        if (vis == null) return null;
        var mf = vis.GetComponent<MeshFilter>();
        if (mf == null) return null;
        var prev = mf.sharedMesh;
        var d = new SphereDeformer(vis, mf, w, h);
        if (shareChildren && prev != null && d.mesh != null)
            foreach (var f in vis.GetComponentsInChildren<MeshFilter>(true))
                if (f != mf && f.sharedMesh == prev) f.sharedMesh = d.mesh;
        return d;
    }

    public Mesh DeformMesh => mesh;

    SphereDeformer(Transform vis, MeshFilter mf, int w, int h)
    {
        this.W = w; this.H = h;
        this.vis = vis; this.mf = mf;
        int vc = (W + 1) * (H + 1);
        dirs = new Vector3[vc]; verts = new Vector3[vc]; norms = new Vector3[vc];
        var uvs = new Vector2[vc];
        int k = 0;
        for (int y = 0; y <= H; y++)
        {
            float v = (float)y / H;
            float pitch = v * Mathf.PI;
            for (int x = 0; x <= W; x++, k++)
            {
                float u = (float)x / W;
                float yaw = u * Mathf.PI * 2f;
                var n = new Vector3(Mathf.Sin(pitch) * Mathf.Cos(yaw), Mathf.Cos(pitch), Mathf.Sin(pitch) * Mathf.Sin(yaw));
                dirs[k] = n; verts[k] = n * 0.5f; norms[k] = n; uvs[k] = new Vector2(u, v);
            }
        }
        var tris = new int[W * H * 6];
        k = 0;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int i = y * (W + 1) + x;
                tris[k++] = i; tris[k++] = i + 1; tris[k++] = i + W + 1;
                tris[k++] = i + 1; tris[k++] = i + W + 2; tris[k++] = i + W + 1;
            }
        int t0 = (H / 2) * W * 6;                       // проверка ориентации по треугольнику на экваторе
        if (Vector3.Dot(Vector3.Cross(verts[tris[t0 + 1]] - verts[tris[t0]], verts[tris[t0 + 2]] - verts[tris[t0]]), verts[tris[t0]]) < 0f)
            for (int t = 0; t < tris.Length; t += 3) { int tmp = tris[t + 1]; tris[t + 1] = tris[t + 2]; tris[t + 2] = tmp; }

        mesh = new Mesh { name = "DeformSphere" };
        mesh.MarkDynamic();
        mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs);
        mesh.SetIndices(tris, MeshTopology.Triangles, 0);
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2.5f);     // с запасом на вал и выпуклости
        mf.sharedMesh = mesh;
    }

    // Параметры деформации сферы радиуса rs, на которую давит сфера радиуса ro на расстоянии dist
    public static DParams Compute(double rs, double ro, double dist, Vector3 axis, double fade)
    {
        var p = new DParams { axis = axis };
        double h = rs + ro - dist;                                     // глубина проникновения
        if (fade <= 0.0 || h <= 0.0 || dist < 1e-3 * rs) return p;

        double act = Math.Min(1.0, h / Math.Min(rs, ro)) * fade;
        double dA = (rs * rs + dist * dist - ro * ro) / (2.0 * dist);
        double rho2 = rs * rs - dA * dA;
        double thc = rho2 > 0 ? Math.Atan2(Math.Sqrt(rho2), dA) : 0.0;  // угол окружности пересечения
        double tr = Sm((rs / ro - 0.7) / 0.6);                          // 0: малое тело, 1: большое
        double hh = Math.Min(h, ro) * fade;
        double closeK = Sm(thc / 0.45);                                 // яма закрывается, когда тело ушло под поверхность

        p.D0 = (float)(Lerp(0.0, 0.5, tr) * hh * closeK);
        p.rim = (float)(Lerp(0.15, 0.20, tr) * hh * closeK);
        p.th1 = (float)Math.Clamp(Math.Max(thc, 0.05) * 1.3, 0.05, 1.3);
        p.squash = (float)(Lerp(0.42, 0.06, tr) * act);
        p.k = p.squash > 0f ? 1f / Mathf.Sqrt(1f - p.squash) - 1f : 0f;
        p.active = true;
        return p;
    }

    public void Apply(DParams p)
    {
        if (mesh == null || vis == null) return;
        if (!p.active)
        {
            if (!deformed) return;
            for (int i = 0; i < dirs.Length; i++) { verts[i] = dirs[i] * 0.5f; norms[i] = dirs[i]; }
            mesh.SetVertices(verts); mesh.SetNormals(norms);
            deformed = false;
            return;
        }

        Quaternion q = vis.rotation;
        Quaternion iq = Quaternion.Inverse(q);
        float rv = vis.localScale.x * 500f;                             // радиус визуала в км
        if (rv < 1e-3f) return;
        float inv2R = 1f / (2f * rv);
        float th1 = p.th1, thRim = 1.1f * th1, rimW = 0.28f * th1;
        Vector3 ax = p.axis;

        for (int i = 0; i < dirs.Length; i++)
        {
            Vector3 d = q * dirs[i];
            float c = Mathf.Clamp(Vector3.Dot(d, ax), -1f, 1f);
            float th = Mathf.Acos(c);
            float r = rv;
            if (th < th1) { float x = th / th1; float b = 1f - x * x; r -= p.D0 * b * b; }   // чаша
            float w = (th - thRim) / rimW;
            r += p.rim * Mathf.Exp(-w * w);                                                 // вал / фланец

            Vector3 rel = d * r;
            if (p.squash > 1e-4f)                                                           // сплющивание с сохранением объёма
            {
                float par = Vector3.Dot(rel, ax);
                Vector3 perp = rel - ax * par;
                rel = perp * (1f + p.k) + ax * (par * (1f - p.squash));
            }
            verts[i] = iq * rel * inv2R;
        }

        RecalcNormals();
        mesh.SetVertices(verts); mesh.SetNormals(norms);
        deformed = true;
    }

    // ===================== «Откушенный» кусок (кинорежим удара) =====================
    // Локальная система тела, без поворотов: вмятина остаётся на планете и вращается вместе с ней.
    struct Bite { public Vector3 axis, bu, bv; public float theta, depth, seed; }
    Bite bite;
    bool hasBite;

    static float H3(Vector3 p)
    {
        float x = Mathf.Repeat(p.x * 0.1031f, 1f), y = Mathf.Repeat(p.y * 0.1031f, 1f), z = Mathf.Repeat(p.z * 0.1031f, 1f);
        float d = x * (z + 31.32f) + y * (y + 31.32f) + z * (x + 31.32f);
        x += d; y += d; z += d;
        return Mathf.Repeat((x + y) * z, 1f);
    }

    static float N3(Vector3 p)
    {
        var i = new Vector3(Mathf.Floor(p.x), Mathf.Floor(p.y), Mathf.Floor(p.z));
        Vector3 f = p - i;
        f = new Vector3(f.x * f.x * (3f - 2f * f.x), f.y * f.y * (3f - 2f * f.y), f.z * f.z * (3f - 2f * f.z));
        float a = H3(i), b = H3(i + Vector3.right), c = H3(i + Vector3.up), d = H3(i + new Vector3(1, 1, 0));
        float e = H3(i + Vector3.forward), g = H3(i + new Vector3(1, 0, 1)), h = H3(i + new Vector3(0, 1, 1)), k = H3(i + Vector3.one);
        return Mathf.Lerp(Mathf.Lerp(Mathf.Lerp(a, b, f.x), Mathf.Lerp(c, d, f.x), f.y),
                          Mathf.Lerp(Mathf.Lerp(e, g, f.x), Mathf.Lerp(h, k, f.x), f.y), f.z);
    }

    // множитель радиуса (1 = целая поверхность) в направлении d (единичный вектор в системе тела)
    float BiteFactor(Vector3 d)
    {
        if (!hasBite || bite.depth <= 1e-5f) return 1f;
        float c = Mathf.Clamp(Vector3.Dot(d, bite.axis), -1f, 1f);
        float th = Mathf.Acos(c);
        if (th > bite.theta * 1.7f + 0.2f) return 1f;
        float phi = Mathf.Atan2(Vector3.Dot(d, bite.bv), Vector3.Dot(d, bite.bu));
        float s = bite.seed;
        // край как след от зубов: дуги разной ширины
        float edge = bite.theta * (1f - 0.11f * Mathf.Pow(Mathf.Abs(Mathf.Sin(3f * phi + s)), 0.6f)
                                      - 0.07f * Mathf.Pow(Mathf.Abs(Mathf.Sin(5f * phi + s * 1.7f)), 0.8f)
                                      + 0.04f * Mathf.Sin(2f * phi + s * 2.3f));
        float x = th / Mathf.Max(edge, 1e-3f);
        float f = 1f;
        if (x < 1f)
        {
            float p = Mathf.Pow(Mathf.Max(0f, 1f - x * x), 0.7f);                       // чаша с крутой стенкой
            float rough = (N3(d * 7f + new Vector3(s, s * 0.7f, s * 1.3f)) - 0.5f) * 0.10f;
            f -= bite.depth * Mathf.Clamp01(p + rough * p);
        }
        f += 0.03f * bite.depth * Mathf.Exp(-Mathf.Pow((x - 1f) / 0.10f, 2f));        // валик по краю
        f += 0.018f * bite.depth * Mathf.Exp(-Mathf.Pow((x - 1.20f) / 0.22f, 2f));      // покров выбросов
        return f;
    }

    public float RadiusFactorAt(Vector3 dirLocal) => BiteFactor(dirLocal.normalized);

    public void ApplyBite(Vector3 axisLocal, float theta, float depth, float seed)
    {
        if (mesh == null) return;
        Vector3 ax = axisLocal.normalized;
        Vector3 helper = Mathf.Abs(ax.y) < 0.9f ? Vector3.up : Vector3.right;
        Vector3 bu = Vector3.Cross(ax, helper).normalized;
        bite = new Bite { axis = ax, bu = bu, bv = Vector3.Cross(ax, bu), theta = theta, depth = depth, seed = seed };
        hasBite = true;
        for (int i = 0; i < dirs.Length; i++)
        {
            verts[i] = dirs[i] * (0.5f * BiteFactor(dirs[i]));
            norms[i] = dirs[i];
        }
        RecalcNormals();
        mesh.SetVertices(verts); mesh.SetNormals(norms);
        deformed = true;
    }

    // нормали по сетке: поворот по долготе x поворот по широте (на полюсах запасной вариант)
    void RecalcNormals()
    {
        for (int y = 0; y <= H; y++)
            for (int x = 0; x <= W; x++)
            {
                int idx = y * (W + 1) + x;
                int xi = x % W;
                int xm = (xi + W - 1) % W, xp = (xi + 1) % W;
                int ym = y > 0 ? y - 1 : 0, yp = y < H ? y + 1 : H;
                Vector3 tY = verts[y * (W + 1) + xp] - verts[y * (W + 1) + xm];
                Vector3 tP = verts[yp * (W + 1) + xi] - verts[ym * (W + 1) + xi];
                Vector3 nn = Vector3.Cross(tY, tP);
                float m = nn.sqrMagnitude;
                norms[idx] = m > 1e-14f ? nn / Mathf.Sqrt(m) : verts[idx].normalized;
            }
    }

    // Вернуть обычную сферу (в том числе оболочкам-детям, которые делили этот меш)
    public void Detach()
    {
        if (vis != null)
        {
            var unit = SimulationManager.GetUnitSphereMesh();
            foreach (var f in vis.GetComponentsInChildren<MeshFilter>(true))
                if (f.sharedMesh == mesh) f.sharedMesh = unit;
        }
        if (mesh != null) UnityEngine.Object.Destroy(mesh);
        mesh = null;
    }
}