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
    const int W = 160, H = 80;

    readonly Transform vis;
    readonly MeshFilter mf;
    Mesh mesh;
    readonly Vector3[] dirs, verts, norms;
    bool deformed;

    static double Sm(double x) { x = Math.Clamp(x, 0.0, 1.0); return x * x * (3.0 - 2.0 * x); }
    static double Lerp(double a, double b, double t) => a + (b - a) * t;

    public static SphereDeformer Attach(Transform vis)
    {
        if (vis == null) return null;
        var mf = vis.GetComponent<MeshFilter>();
        if (mf == null) return null;
        return new SphereDeformer(vis, mf);
    }

    SphereDeformer(Transform vis, MeshFilter mf)
    {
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

        // нормали по сетке: поворот по долготе x поворот по широте (на полюсах запасной вариант)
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

        mesh.SetVertices(verts); mesh.SetNormals(norms);
        deformed = true;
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