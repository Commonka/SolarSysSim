using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Три режима:
//   Classic: плиты по всей планете, потемнение, замена ядром, плиты отходят на ~0.5 R (прежний сценарий).
//   Cap:     плиты коры вокруг места контакта; после раскола летят по баллистическим орбитам вокруг планеты.
//   Chunks:  крупные клиновидные части малой планеты; после раскола падают на большую планету.
public class PlanetShatter
{
    public static bool Enabled = true;
    public static int TargetPieces = 220;           // Classic
    public static int CapPieces = 220;              // Cinematic: плиты большой планеты
    public static bool Reaccrete = true;                       // самые крупные куски обеих планет стягиваются в новый «шарик» (без слияния)
    public static int ClusterKeep = 8;                         // сколько кусков от каждой планеты
    const double AccStart = 1.8, AccRamp = 1.5, AccPeriod = 2.5, AccSpin = 22.0;   // в единицах времени пролёта tc
    public static bool Scatter = true;              // Cinematic: обе планеты разлетаются на крупные куски (false: откус + мелкие осколки)
    public static int ScatterPieces = 28;           // Scatter: крупные плиты коры большой планеты по всей сфере
    public static int ScatterChunks = 22;           // Scatter: клинья малой планеты
    public static int ChunkPieces = 56;             // Cinematic: части малой планеты (много мелких: планета разрушается полностью)
    public static double TimelineScale = 1.0;       // >1: весь сценарий медленнее
    public const double BreakTau = 0.45;            // момент раскола (Cinematic), в единицах времени пролёта

    public enum Kind { Classic, Cap, Chunks }

    const int IcoLevel = 5;                         // 10242 вершины
    const float CoreFrac = 0.80f;
    const float Jitter = 0.03f;
    const float DispMin = 0.42f, DispMax = 0.58f;   // Classic: отход плиты, в долях радиуса
    const float TumbleDeg = 7f;                     // Classic: максимальный поворот плиты
    const float TopLift = 1.008f;                   // плиты чуть выше поверхности, без мерцания
    const double BuildBudgetMs = 5.0;               // сколько мс на кадр тратить на построение мешей
    const double G = Constants.G;
    const double LifeMaxSec = 3.0 * 86400.0;

    // Classic: таймлайн
    const double CrackEnd = 0.6, DarkStart = 0.15, DarkEnd = 0.95, SwapAt = 1.0, RelStart = 1.05, RelEnd = 1.8;
    const double RiseMin = 0.75, RiseMax = 1.0, TauEnd = RelEnd + RiseMax + 0.05;
    // Cinematic: таймлайн
    const double CCrackEnd = 0.40, CDarkStart = 0.03, CDarkEnd = 0.45;
    const double CapRelStart = BreakTau, CapRelEnd = 0.95, BusyEnd = 3.0;

    class Plate
    {
        public int idx;
        public List<int> faces;
        public Vector3 meanL;                       // направление центра в системе планеты
        public float angDist, slack, thick, taper, rnd, maxF;
        public double cLen, disp, riseTau, relTau, size, relSim;
        public bool built, released, gone, hit, keeper;
        public int slot;
        public Transform tr;
        public Mesh mesh;
        public Vector3 tumbleAxis;
        public float tumbleAng;
        // баллистика (Cinematic)
        public Vector3d rel, vel, orbitAxis;
        public Quaternion q;
        public Vector3 w;
        public int mode;                            // 0 возврат, 1 уход, 2 захват на орбиту
        public double rInsert, relaxTimer;
        public float scale = 1f;
        public double absorbT;
    }

    // ===================== Икосфера =====================
    static Vector3[] icoV;
    static int[] icoF;

    static long Key(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

    static int Mid(List<Vector3> v, Dictionary<long, int> mid, int a, int b)
    {
        long k = Key(a, b);
        if (mid.TryGetValue(k, out int m)) return m;
        v.Add(((v[a] + v[b]) * 0.5f).normalized);
        mid[k] = v.Count - 1;
        return v.Count - 1;
    }

    public static void Warmup() { BuildIco(); }

    static void BuildIco()
    {
        if (icoV != null) return;
        float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
        var v = new List<Vector3>
        {
            new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
            new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
            new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1)
        };
        for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
        var f = new List<int>
        {
            0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11,
            1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
            3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9,
            4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
        };
        for (int l = 0; l < IcoLevel; l++)
        {
            var mid = new Dictionary<long, int>();
            var nf = new List<int>(f.Count * 4);
            for (int i = 0; i < f.Count; i += 3)
            {
                int a = f[i], b = f[i + 1], c = f[i + 2];
                int ab = Mid(v, mid, a, b), bc = Mid(v, mid, b, c), ca = Mid(v, mid, c, a);
                nf.Add(a); nf.Add(ab); nf.Add(ca);
                nf.Add(b); nf.Add(bc); nf.Add(ab);
                nf.Add(c); nf.Add(ca); nf.Add(bc);
                nf.Add(ab); nf.Add(bc); nf.Add(ca);
            }
            f = nf;
        }
        for (int i = 0; i < f.Count; i += 3)    // все треугольники смотрят наружу
        {
            Vector3 a = v[f[i]], b = v[f[i + 1]], c = v[f[i + 2]];
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0f) { int tmp = f[i + 1]; f[i + 1] = f[i + 2]; f[i + 2] = tmp; }
        }
        icoV = v.ToArray();
        icoF = f.ToArray();
    }

    // ===================== Шум и вспомогательное =====================
    static float Frac(float x) => x - Mathf.Floor(x);

    static float Hash(Vector3 p)
    {
        p = new Vector3(Frac(p.x * 0.1031f), Frac(p.y * 0.1031f), Frac(p.z * 0.1031f));
        float d = p.x * (p.z + 31.32f) + p.y * (p.y + 31.32f) + p.z * (p.x + 31.32f);
        p += new Vector3(d, d, d);
        return Frac((p.x + p.y) * p.z);
    }

    static float Noise(Vector3 p)
    {
        var i = new Vector3(Mathf.Floor(p.x), Mathf.Floor(p.y), Mathf.Floor(p.z));
        Vector3 f = p - i;
        f = new Vector3(f.x * f.x * (3f - 2f * f.x), f.y * f.y * (3f - 2f * f.y), f.z * f.z * (3f - 2f * f.z));
        float a = Hash(i), b = Hash(i + new Vector3(1, 0, 0)), c = Hash(i + new Vector3(0, 1, 0)), d = Hash(i + new Vector3(1, 1, 0));
        float e = Hash(i + new Vector3(0, 0, 1)), g = Hash(i + new Vector3(1, 0, 1)), h = Hash(i + new Vector3(0, 1, 1)), k = Hash(i + new Vector3(1, 1, 1));
        return Mathf.Lerp(Mathf.Lerp(Mathf.Lerp(a, b, f.x), Mathf.Lerp(c, d, f.x), f.y),
                          Mathf.Lerp(Mathf.Lerp(e, g, f.x), Mathf.Lerp(h, k, f.x), f.y), f.z);
    }

    static Vector3 RandDir(System.Random r)
    {
        double z = r.NextDouble() * 2.0 - 1.0, a = r.NextDouble() * 2.0 * Math.PI, s = Math.Sqrt(1.0 - z * z);
        return new Vector3((float)(s * Math.Cos(a)), (float)z, (float)(s * Math.Sin(a)));
    }

    static Vector3 Fib(int i, int n)
    {
        float gold = Mathf.PI * (3f - Mathf.Sqrt(5f));
        float y = 1f - (i + 0.5f) * 2f / n;
        float r = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
        float th = gold * i;
        return new Vector3(Mathf.Cos(th) * r, y, Mathf.Sin(th) * r);
    }

    static Vector3d V(Vector3 v) => new Vector3d(v.x, v.y, v.z);
    static double Sm(double x) { x = Math.Clamp(x, 0.0, 1.0); return x * x * (3.0 - 2.0 * x); }
    static double Lerp(double a, double b, double t) => a + (b - a) * t;
    static double Ease(double x) { x = Math.Clamp(x, 0.0, 1.0); double u = 1.0 - x; return 1.0 - u * u * u; }

    // ===================== Создание =====================
    public static PlanetShatter Create(SimulationManager sim, CelestialBody body, Vector3 contactDirLocal, float seed, double tcSeconds)
        => Make(sim, body, contactDirLocal, seed, tcSeconds, Kind.Classic, TargetPieces, Mathf.PI);

    public static PlanetShatter CreateCap(SimulationManager sim, CelestialBody body, Vector3 contactDirLocal, float seed, double tcSeconds, float capAng)
        => Make(sim, body, contactDirLocal, seed, tcSeconds, Kind.Cap, Scatter ? ScatterPieces : CapPieces, capAng);

    public static PlanetShatter CreateChunks(SimulationManager sim, CelestialBody body, Vector3 contactDirLocal, float seed, double tcSeconds)
        => Make(sim, body, contactDirLocal, seed, tcSeconds, Kind.Chunks, Scatter ? ScatterChunks : ChunkPieces, Mathf.PI);

    static PlanetShatter Make(SimulationManager sim, CelestialBody body, Vector3 contactDirLocal, float seed, double tcSeconds,
                              Kind kind, int pieces, float capAng)
    {
        if (!Enabled || body.visual == null) return null;
        var sh = Shader.Find("SolarSys/ShardSurface");
        if (sh == null) { Debug.LogWarning("PlanetShatter: шейдер SolarSys/ShardSurface не найден."); return null; }
        BuildIco();
        return new PlanetShatter(sim, body, sh, contactDirLocal, seed, tcSeconds, kind, pieces, capAng);
    }

    readonly SimulationManager sim;
    readonly CelestialBody body;
    readonly Kind kind;
    readonly float capAng;
    CelestialBody anchor;
    Vector3d offset;
    readonly double R, coreR, unit, tStartSim, relaxTau;
    readonly Vector3 contactL;
    readonly Transform vis;
    readonly Quaternion rotStart;
    readonly Vector3 spinAxis;
    readonly float spinW;
    readonly int n;
    readonly System.Random rng;
    int[] lab;
    float[] score, sc1, sc2;
    readonly List<Plate> plates = new List<Plate>();
    readonly Material mat, coreMat;
    GameObject coreGo, driverGo;
    AtmosphereShell atmo;
    float atmoOrig;
    bool atmoShowOrig = true;
    bool swapped, adopted, skip, finished, disposed;
    int lastFrame = -1, buildPtr;
    double BurstScale => kind == Kind.Chunks ? Math.Clamp(14.0 / Math.Max(n, 1), 0.25, 1.0) : 1.0;
    double heatT0 = -1, lastT = -1, cineTau;

    public bool Outward;                                      // полный разлёт: куски летят от центра планеты без гравитации и тают
    public double impactSpeed = 20.0;                         // км/с, задаёт ContactSim
    public Action<Vector3d, double, int> OnBurst;             // (позиция относительно якоря, размер км, число искр)
    public float ReleaseAngle { get; private set; }           // угол волны отрыва (для лавовой чаши), рад
    public Vector3 ContactDirLocal => contactL;
    public float CapAngle => capAng;                          // угол «откушенной» области (Cap), рад
    public Func<Vector3d, double> SurfaceFactor;              // множитель радиуса поверхности по направлению (вмятина от откуса)

    public bool Busy => !disposed && (kind == Kind.Classic ? !finished : cineTau < BusyEnd);
    public bool Active
    {
        get
        {
            if (disposed) return false;
            if (kind == Kind.Classic) return !finished;
            if (cineTau < BusyEnd) return true;
            foreach (var p in plates) if (!p.gone && !(p.keeper && clusDone)) return true;
            return false;
        }
    }

    PlanetShatter(SimulationManager sim, CelestialBody body, Shader sh, Vector3 contactDirLocal, float seed, double tcSeconds,
                  Kind kind, int pieces, float capAng)
    {
        this.sim = sim; this.body = body; this.kind = kind; this.capAng = capAng; anchor = body;
        R = body.radius; coreR = CoreFrac * R;
        unit = Math.Max(tcSeconds, 1.0);
        relaxTau = Math.Max(30.0, 0.12 * unit);
        tStartSim = sim.SimTime;
        contactL = contactDirLocal.sqrMagnitude > 1e-6f ? contactDirLocal.normalized : Vector3.up;
        vis = body.visual;
        rotStart = vis.rotation;
        Quaternion tilt = Quaternion.AngleAxis((float)-body.axialTilt, Vector3.forward);
        spinAxis = tilt * Vector3.up;
        spinW = body.rotationPeriod != 0 ? (float)(-2.0 * Math.PI / body.rotationPeriod) : 0f;
        rng = new System.Random((int)(seed * 1000f) + 17);

        bool chunks = kind == Kind.Chunks;
        n = Mathf.Clamp(pieces, 4, 260);
        int nV = icoV.Length, nF = icoF.Length / 3;

        // семена ячеек
        var pts = new Vector3[n];
        var wgt = new float[n];
        bool scatterCap = kind == Kind.Cap && Scatter;
        if (chunks || scatterCap)
        {
            Quaternion rr = Quaternion.AngleAxis((float)(rng.NextDouble() * 360.0), RandDir(rng));
            for (int i = 0; i < n; i++)
            {
                pts[i] = (rr * Fib(i, n) + RandDir(rng) * 0.10f).normalized;        // равномерно: крупные части одного порядка
                wgt[i] = (float)((rng.NextDouble() - 0.5) * 0.06);
            }
        }
        else
        {
            for (int i = 0; i < n; i++)
            {
                pts[i] = i < (n * 2) / 5 ? (contactL + RandDir(rng) * 0.9f).normalized : RandDir(rng);   // у контакта мельче
                wgt[i] = (float)((rng.NextDouble() - 0.5) * 0.12);
            }
        }

        score = new float[nV * n];
        lab = new int[nV];
        sc1 = new float[nV];
        sc2 = new float[nV];
        float jitAmp = kind == Kind.Classic ? Jitter : 0.10f;
        Vector3 sd = new Vector3(seed, seed * 0.7f, seed * 1.3f);
        for (int v = 0; v < nV; v++)
        {
            Vector3 p = icoV[v];
            Vector3 jit = new Vector3(Noise(p * 3.5f + sd) - 0.5f,
                                      Noise(p * 3.5f + sd + new Vector3(17f, 3f, 9f)) - 0.5f,
                                      Noise(p * 3.5f + sd + new Vector3(5f, 31f, 2f)) - 0.5f) * jitAmp;
            Vector3 q = (p + jit).normalized;
            float b1 = -9f, b2 = -9f; int l1 = 0;
            for (int i = 0; i < n; i++)
            {
                float s = Vector3.Dot(q, pts[i]) + wgt[i];
                score[v * n + i] = s;
                if (s > b1) { b2 = b1; b1 = s; l1 = i; } else if (s > b2) b2 = s;
            }
            lab[v] = l1; sc1[v] = b1; sc2[v] = b2;
        }

        var faceList = new List<int>[n];
        for (int i = 0; i < n; i++) faceList[i] = new List<int>();
        for (int f = 0; f < nF; f++)
        {
            int la = lab[icoF[f * 3]], lb = lab[icoF[f * 3 + 1]], lc = lab[icoF[f * 3 + 2]];
            faceList[la].Add(f);
            if (lb != la) faceList[lb].Add(f);
            if (lc != la && lc != lb) faceList[lc].Add(f);
        }
        var meanSum = new Vector3[n];
        var maxF = new float[n];
        for (int v = 0; v < nV; v++)
        {
            meanSum[lab[v]] += icoV[v];
            maxF[lab[v]] = Mathf.Max(maxF[lab[v]], sc1[v] - sc2[v]);
        }

        float thMin = chunks ? 0.80f : (scatterCap ? 0.14f : 0.025f), thMax = chunks ? 0.92f : (scatterCap ? 0.26f : 0.06f);
        float tpMin = chunks ? 0.30f : 0.25f, tpMax = chunks ? 0.45f : 0.45f;
        for (int i = 0; i < n; i++)
        {
            if (faceList[i].Count == 0 || meanSum[i].sqrMagnitude < 1e-8f) continue;
            var p = new Plate { idx = i, faces = faceList[i], meanL = meanSum[i].normalized, maxF = maxF[i] };
            p.angDist = Mathf.Acos(Mathf.Clamp(Vector3.Dot(p.meanL, contactL), -1f, 1f));
            if (kind == Kind.Cap && p.angDist > capAng) continue;       // плиты только вокруг места контакта
            p.slack = (float)rng.NextDouble() * 0.10f;
            p.thick = thMin + (thMax - thMin) * (float)rng.NextDouble();
            p.taper = tpMin + (tpMax - tpMin) * (float)rng.NextDouble();
            p.rnd = 0.6f + 0.4f * (float)rng.NextDouble();
            p.cLen = R * TopLift - p.thick * R * 0.5;                      // центр плиты на оси
            p.disp = R * (DispMin + (DispMax - DispMin) * rng.NextDouble());
            p.riseTau = RiseMin + (RiseMax - RiseMin) * rng.NextDouble();
            p.tumbleAxis = RandDir(rng);
            p.tumbleAng = (float)((rng.NextDouble() * 2.0 - 1.0) * TumbleDeg);
            plates.Add(p);
        }
        plates.Sort((x, y) => x.angDist.CompareTo(y.angDist));              // сначала плиты рядом с контактом

        mat = new Material(sh);
        mat.SetVector("_ContactDir", new Vector4(contactL.x, contactL.y, contactL.z, 0f));
        mat.SetFloat("_CrackFront", -1f);
        mat.SetFloat("_DarkFront", -1f);
        mat.SetFloat("_Heat", 1f);
        mat.SetFloat("_InteriorOnly", 0f);
        mat.SetFloat("_RimMax", kind == Kind.Classic ? 0.48f : (chunks ? 0.42f : 0.65f));
        coreMat = new Material(sh);
        coreMat.SetFloat("_InteriorOnly", 1f);
        coreMat.SetFloat("_Heat", 1f);

        foreach (var a in UnityEngine.Object.FindObjectsByType<AtmosphereShell>())
            if (a.bodyName == body.name) { atmo = a; atmoOrig = a.sunIntensity; }

        driverGo = new GameObject("PlanetShatterDriver");
        var drv = driverGo.AddComponent<PlanetShatterDriver>();
        drv.target = this; drv.sim = sim;
        Debug.Log($"PlanetShatter[{kind}]: {body.name}: {plates.Count} плит");
    }

    // ===================== Построение меша плиты =====================
    void BuildMesh(Plate p)
    {
        float Rtop = (float)R * TopLift;
        float thickA = p.thick * (float)R;
        float riP = Rtop - thickA;
        Vector3 nL = p.meanL;
        Vector3 cKm = nL * (Rtop - thickA * 0.5f);
        float tp = p.taper;
        float maxF = Mathf.Max(p.maxF, 1e-6f);
        int i = p.idx;

        var vp = new List<Vector3>(256); var vn = new List<Vector3>(256); var vuv = new List<Vector3>(256); var vcol = new List<Color>(256);
        var tris = new List<int>(768);
        var F = new float[3];
        var d = new Vector3[3];
        var pd = new Vector3[4];
        var pf = new float[4];
        var pn = new bool[4];
        var T = new Vector3[4];
        var B = new Vector3[4];

        foreach (int f in p.faces)
        {
            for (int e = 0; e < 3; e++)
            {
                int g = icoF[f * 3 + e];
                d[e] = icoV[g];
                float other = lab[g] == i ? sc2[g] : sc1[g];
                F[e] = score[g * n + i] - other;     // >= 0 внутри ячейки
            }

            int cnt = 0;
            for (int e = 0; e < 3; e++)
            {
                int e2 = (e + 1) % 3;
                float fa = F[e], fb = F[e2];
                if (fa >= 0f) { pd[cnt] = d[e]; pf[cnt] = fa; pn[cnt] = false; cnt++; }
                if ((fa >= 0f) != (fb >= 0f))
                {
                    float t = fa / (fa - fb);
                    pd[cnt] = Vector3.Lerp(d[e], d[e2], t).normalized; pf[cnt] = 0f; pn[cnt] = true; cnt++;
                }
            }
            if (cnt < 3) continue;

            for (int k = 0; k < cnt; k++)
            {
                T[k] = pd[k] * Rtop;                                         // верх на сфере: плита дугообразная
                Vector3 b0 = pd[k] * riP;
                float al = Vector3.Dot(b0, nL);
                B[k] = nL * al + (b0 - nL * al) * (1f - tp);                 // низ сужается к оси плиты
            }

            // верх: b = расстояние до границы, 0 на трещине и 1 в центре плиты
            int bs = vp.Count;
            for (int k = 0; k < cnt; k++)
            {
                float fn = Mathf.Clamp01(pf[k] / maxF);
                vp.Add((T[k] - cKm) * 0.001f); vn.Add(pd[k]); vuv.Add(pd[k]); vcol.Add(new Color(0f, 0f, fn, p.rnd));
            }
            for (int k = 1; k < cnt - 1; k++) { tris.Add(bs); tris.Add(bs + k); tris.Add(bs + k + 1); }

            // низ (смотрит к центру)
            int bi = vp.Count;
            for (int k = 0; k < cnt; k++)
            {
                float fn = Mathf.Clamp01(pf[k] / maxF);
                vp.Add((B[k] - cKm) * 0.001f); vn.Add(-pd[k]); vuv.Add(pd[k]); vcol.Add(new Color(1f, 1f, fn, p.rnd));
            }
            for (int k = 1; k < cnt - 1; k++) { tris.Add(bi); tris.Add(bi + k + 1); tris.Add(bi + k); }

            // стенки по линии обрезки
            for (int k = 0; k < cnt; k++)
            {
                int k2 = (k + 1) % cnt;
                if (!(pn[k] && pn[k2])) continue;
                Vector3 ta = (T[k] - cKm) * 0.001f, tb = (T[k2] - cKm) * 0.001f;
                Vector3 ba = (B[k] - cKm) * 0.001f, bb = (B[k2] - cKm) * 0.001f;
                Vector3 nrm = Vector3.Cross(ba - ta, tb - ta);
                if (nrm.sqrMagnitude < 1e-20f) continue;
                Vector3 mid = (ta + tb) * 0.5f;
                Vector3 lat = mid - nL * Vector3.Dot(mid, nL);               // нормаль стенки смотрит от оси плиты
                bool outward = Vector3.Dot(nrm, lat) > 0f;
                Vector3 nn = (outward ? nrm : -nrm).normalized;
                int ws = vp.Count;
                vp.Add(ta); vn.Add(nn); vuv.Add(pd[k]); vcol.Add(new Color(1f, 0f, 0f, p.rnd));
                vp.Add(ba); vn.Add(nn); vuv.Add(pd[k]); vcol.Add(new Color(1f, 1f, 0f, p.rnd));
                vp.Add(tb); vn.Add(nn); vuv.Add(pd[k2]); vcol.Add(new Color(1f, 0f, 0f, p.rnd));
                vp.Add(bb); vn.Add(nn); vuv.Add(pd[k2]); vcol.Add(new Color(1f, 1f, 0f, p.rnd));
                if (outward) { tris.Add(ws); tris.Add(ws + 1); tris.Add(ws + 2); tris.Add(ws + 2); tris.Add(ws + 1); tris.Add(ws + 3); }
                else { tris.Add(ws); tris.Add(ws + 2); tris.Add(ws + 1); tris.Add(ws + 1); tris.Add(ws + 2); tris.Add(ws + 3); }
            }
        }
        if (tris.Count == 0) return;

        var mesh = new Mesh { name = "Shard" + i, indexFormat = IndexFormat.UInt32 };
        mesh.SetVertices(vp); mesh.SetNormals(vn); mesh.SetUVs(1, vuv); mesh.SetColors(vcol);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        p.mesh = mesh;
        p.size = mesh.bounds.extents.magnitude * 1000.0;                     // км
    }

    void BuildOne(Plate p)
    {
        p.built = true;
        BuildMesh(p);
        if (p.mesh == null) { p.gone = true; return; }
        var go = new GameObject("Shard" + p.idx);
        go.AddComponent<MeshFilter>().sharedMesh = p.mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        p.tr = go.transform;
    }

    void Kill(Plate p)
    {
        p.gone = true;
        if (p.tr != null) UnityEngine.Object.Destroy(p.tr.gameObject);
        if (p.mesh != null) UnityEngine.Object.Destroy(p.mesh);
        p.tr = null; p.mesh = null;
    }

    // ===================== Управление из ContactSim =====================
    public void Shift(Vector3d delta) { offset = offset + delta; }

    public void Reanchor(CelestialBody newAnchor)
    {
        offset = offset + (anchor.position - newAnchor.position);
        anchor = newAnchor;
    }

    // Импульс: после слияния якорь движется со скоростью центра масс, а каждая из планет имела свою.
    // drift — скорость планеты относительно якоря (км/с); части сохраняют её до отрыва и уносят с собой.
    Vector3d drift; double driftT0 = -1;
    Vector3d clusC; double clusRc, tAcc; int clusSlot0, clusK; bool clusOn, clusSel, clusDone;
    public void SetDrift(Vector3d v, double simT) { drift = v; driftT0 = simT; }
    // cC — центр масс системы относительно якоря (он неподвижен в системе якоря), Rc — радиус нового шарика
    public void SetCluster(Vector3d cC, double Rc, int slot0, int K, double simT)
    {
        clusOn = Reaccrete && Outward && kind == Kind.Chunks;
        clusC = cC; clusRc = Rc; clusSlot0 = slot0; clusK = Math.Max(K, 1);
        tAcc = simT + AccStart * unit * TimelineScale;
    }
    public bool HasCluster
    {
        get
        {
            if (disposed || !clusOn || !clusSel) return false;
            foreach (var p in plates) if (p.keeper && !p.gone) return true;
            return false;
        }
    }
    Vector3d DriftOffset(double simT) => driftT0 >= 0 ? drift * Math.Max(0.0, simT - driftT0) : new Vector3d(0, 0, 0);

    public void AdoptVisual() { adopted = true; }   // визуал тела больше не обновляет симуляция
    public void Skip() { skip = true; }

    public void Advance(double dt) { }              // оставлено для совместимости со старым SimulationManager
    public void Present(Vector3d cam) { }

    public void Abort()
    {
        if (atmo != null) atmo.sunIntensity = atmoOrig;
        Dispose();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (atmo != null && kind == Kind.Chunks && swapped) atmo.show = atmoShowOrig;
        foreach (var p in plates)
        {
            if (p.tr != null) UnityEngine.Object.Destroy(p.tr.gameObject);
            if (p.mesh != null) UnityEngine.Object.Destroy(p.mesh);
        }
        plates.Clear();
        if (mat != null) UnityEngine.Object.Destroy(mat);
        if (coreMat != null) UnityEngine.Object.Destroy(coreMat);
        if (driverGo != null) UnityEngine.Object.Destroy(driverGo);
        if (kind == Kind.Chunks && adopted && vis != null) UnityEngine.Object.Destroy(vis.gameObject);
    }

    // ===================== Баллистический отрыв (Cinematic) =====================
    void ReleaseBallistic(Plate p, Quaternion qBase)
    {
        p.released = true;
        p.relSim = sim.SimTime;
        if (heatT0 < 0) heatT0 = sim.SimTime;

        double GM = G * anchor.mass;
        double Ra = Math.Max(anchor.radius, 1.0);
        Vector3d relPos = offset + V(qBase * p.meanL) * p.cLen + DriftOffset(sim.SimTime);
        p.rel = relPos; p.q = qBase;
        Vector3d spinV = Vector3d.Cross(V(spinAxis * spinW), V(qBase * p.meanL) * p.cLen);   // скорость вращения самой планеты, км/с

        if (kind == Kind.Chunks && Outward)
        {
            // полный разлёт: каждый кусок улетает от центра своей планеты (реализм не нужен, нужно эффектно)
            Vector3d outA = V(qBase * p.meanL);
            Vector3d dirO = (outA + V(RandDir(rng)) * 0.45).Normalized;
            p.vel = dirO * (impactSpeed * (0.14 + 0.30 * rng.NextDouble())) + spinV * 0.3 + drift;   // + собственный импульс планеты
            p.mode = 0;
            OnBurst?.Invoke(p.rel, p.size, Math.Max(30, (int)(200 * BurstScale)));
        }
        else if (kind == Kind.Chunks)
        {
            // части малой планеты: продолжают лететь к большой с разбросом
            Vector3d nAB = offset.SqrMagnitude > 0 ? offset.Normalized : new Vector3d(0, 1, 0);
            Vector3d outB = V(qBase * p.meanL);
            p.vel = nAB * (-impactSpeed * (0.55 + 0.25 * rng.NextDouble()))
                  + outB * (impactSpeed * (0.10 + 0.22 * rng.NextDouble()))
                  + spinV;
            p.mode = 0;
        }
        else
        {
            Vector3d radial = relPos.Normalized;
            double vesc = Math.Sqrt(2.0 * GM / Ra);
            Vector3d nW = V(qBase * contactL);
            double frac = Scatter ? 0.3 : (capAng > 0f ? Math.Min(1.0, p.angDist / capAng) : 0.0);
            double roll = rng.NextDouble();
            double pEsc = 0.05 + 0.40 * (1.0 - frac), pOrb = 0.18;
            Vector3d dir = Scatter ? (radial * 1.0 + nW * 0.10 + V(RandDir(rng)) * 0.35).Normalized
                                   : (radial * 0.85 + nW * 0.45 + V(RandDir(rng)) * 0.30).Normalized;
            if (roll < pEsc)
            {
                p.mode = 1;
                p.vel = dir * (vesc * (1.15 + 0.9 * rng.NextDouble())) + spinV;
            }
            else if (roll < pEsc + pOrb)
            {
                p.mode = 2;
                p.rInsert = Ra * (1.35 + 1.0 * rng.NextDouble());
                p.orbitAxis = Vector3d.Cross(radial, V(RandDir(rng))).Normalized;
                Vector3d tan = Vector3d.Cross(p.orbitAxis, radial).Normalized;
                p.vel = (radial * 0.9 + tan * 0.35).Normalized * (vesc * (0.65 + 0.25 * rng.NextDouble())) + spinV;
            }
            else
            {
                p.mode = 0;
                p.vel = dir * (vesc * (0.45 + 0.55 * rng.NextDouble())) + spinV;     // было 0.30 + 0.55
            }
        }
        p.w = spinAxis * spinW + RandDir(rng) * (0.00004f + 0.0006f * (float)rng.NextDouble());
    }

    // Притяжение крупных кусков друг к другу: пружина-«магнит» к своему месту на поверхности нового шарика + выравнивание
    // куска наружной гранью наружу. Без слияния — куски остаются отдельными телами.
    void FlyKeeper(Plate p, double dt, double simT)
    {
        double span = unit * TimelineScale;
        double u = (simT - tAcc) / (AccRamp * span);
        double g = Sm(u);
        double w0 = 2.0 * Math.PI / (AccPeriod * span);
        double wc = 2.0 * Math.PI / (AccSpin * span);
        Vector3 ax = new Vector3(0.3f, 1f, 0.2f).normalized;
        Vector3 dirT = Quaternion.AngleAxis(Mathf.Rad2Deg * (float)(wc * (simT - tAcc)), ax) * Fib(p.slot, clusK);
        Vector3d T = clusC + V(dirT) * clusRc;
        Vector3d Tv = Vector3d.Cross(V(ax * (float)wc), T - clusC);
        if (dt > 0)
        {
            double w = w0 * g;
            if (u >= 1.0 && w0 * dt > 5.0) { p.rel = T; p.vel = Tv; }
            else
            {
                int steps = (int)Math.Clamp(Math.Ceiling(dt * w0 * 10.0), 1.0, 400.0);
                double h = dt / steps;
                for (int k = 0; k < steps; k++)
                {
                    Vector3d acc = (p.rel - T) * (-w * w) + (p.vel - Tv) * (-2.0 * 0.8 * w);
                    p.vel = p.vel + acc * h;
                    p.rel = p.rel + p.vel * h;
                }
            }
            float kq = 1f - Mathf.Exp(-(float)(dt * g / (0.5 * span)));
            Vector3 curOut = p.q * p.meanL;
            Quaternion want = Quaternion.FromToRotation(curOut, dirT) * p.q;
            p.q = Quaternion.Slerp(p.q, want, kq);
            p.w *= (1f - kq);
        }
    }

    void Fly(Plate p, double dt, double GM, double Ra, double simT)
    {
        if (!p.keeper && simT - p.relSim > LifeMaxSec) { Kill(p); return; }
        if (Outward && kind == Kind.Chunks)
        {
            if (p.keeper && clusOn && simT >= tAcc) { FlyKeeper(p, dt, simT); return; }
            if (p.keeper) { p.rel = p.rel + p.vel * dt; return; }
            double age = simT - p.relSim, life = 9.0 * unit, fade = 6.0 * unit;
            if (age > life) { Kill(p); return; }
            p.scale = (float)(1.0 - Sm((age - fade) / (life - fade)));
            p.rel = p.rel + p.vel * dt;
            return;
        }
        double r = Math.Max(p.rel.Magnitude, 1.0);
        double sub = 0.04 * Math.Sqrt(r * r * r / GM);
        int steps = (int)Math.Clamp(Math.Ceiling(dt / sub), 1.0, 200.0);
        double h = dt / steps;
        for (int k = 0; k < steps; k++)
        {
            r = Math.Max(p.rel.Magnitude, 1.0);
            p.vel = p.vel + p.rel * (-GM / (r * r * r) * 0.5 * h);

            if (p.mode == 2 && p.relaxTimer < 4.0 * relaxTau && r >= 0.8 * p.rInsert)
            {
                // захват на орбиту: плавно разворачиваем скорость к круговой
                p.relaxTimer += h;
                Vector3d rad = p.rel / r;
                Vector3d tan = Vector3d.Cross(p.orbitAxis, rad).Normalized;
                double vc = Math.Sqrt(GM / r);
                Vector3d target = tan * vc + rad * (vc * 0.02);
                double kk = 1.0 - Math.Exp(-h / relaxTau);
                p.vel = p.vel + (target - p.vel) * kk;
            }

            if (kind == Kind.Chunks && p.hit)
            {
                // осколок малой планеты в толще большой: тормозится, плавится и сжимается (насквозь не пролетает)
                p.vel = p.vel * Math.Exp(-h / (0.05 * unit));
                p.absorbT += h;
                p.scale = (float)(1.0 - Sm(p.absorbT / (0.35 * unit)));
                if (p.scale <= 0.03f) { OnBurst?.Invoke(p.rel, p.size, Math.Max(20, (int)(160 * BurstScale))); Kill(p); return; }
            }

            p.rel = p.rel + p.vel * h;
            r = Math.Max(p.rel.Magnitude, 1.0);
            p.vel = p.vel + p.rel * (-GM / (r * r * r) * 0.5 * h);

            if (kind == Kind.Chunks)
            {
                double raHit = SurfaceFactor != null ? Ra * Math.Clamp(SurfaceFactor(p.rel), 0.5, 1.05) : Ra;
                if (!p.hit && r - 0.35 * p.size < raHit)
                {
                    p.hit = true;
                    OnBurst?.Invoke(p.rel, p.size, Math.Max(40, (int)(420 * BurstScale)));   // вспышка при ударе о поверхность
                }
            }
            else if (r < Ra * 0.995)
            {
                OnBurst?.Invoke(p.rel, p.size, 24);
                Kill(p); return;
            }
            if (r > 80.0 * Ra) { Kill(p); return; }
        }
    }

    // ===================== Сценарий =====================
    void DoSwap()
    {
        swapped = true;
        if (vis != null) vis.gameObject.SetActive(false);
        coreGo = new GameObject(body.name + "Core");
        coreGo.AddComponent<MeshFilter>().sharedMesh = SimulationManager.GetUnitSphereMesh();
        var r = coreGo.AddComponent<MeshRenderer>();
        r.sharedMaterial = coreMat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        if (atmo != null) atmo.sunIntensity = 0f;
    }

    public void Tick(Vector3d cam)
    {
        if (Time.frameCount == lastFrame || disposed) return;
        lastFrame = Time.frameCount;

        double t = sim.SimTime;
        double dt = lastT < 0 ? 0.0 : Math.Max(0.0, t - lastT);
        lastT = t;
        double ts = t - tStartSim;
        double tau = ts / (unit * TimelineScale);
        if (skip) tau = Math.Max(tau, kind == Kind.Classic ? TauEnd + 0.5 : BusyEnd + 0.5);
        cineTau = tau;

        // постепенная постройка мешей: ближайшие к контакту плиты первыми
        if (buildPtr < plates.Count)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (buildPtr < plates.Count && sw.Elapsed.TotalMilliseconds < BuildBudgetMs) BuildOne(plates[buildPtr++]);
            if (buildPtr >= plates.Count) { lab = null; score = null; sc1 = null; sc2 = null; }
        }

        // фронты: трещины, затем потемнение
        bool classic = kind == Kind.Classic;
        double cr = Lerp(0.10, Math.PI + 0.5, Sm(tau / (classic ? CrackEnd : CCrackEnd)));
        double dkT = classic ? Sm((tau - DarkStart) / (DarkEnd - DarkStart)) : Sm((tau - CDarkStart) / (CDarkEnd - CDarkStart));
        double dk = Lerp(0.10, Math.PI + 0.45, dkT);
        mat.SetFloat("_CrackFront", (float)cr);
        mat.SetFloat("_DarkFront", (float)dk);
        if (atmo != null && !swapped) atmo.sunIntensity = atmoOrig * (float)(1.0 - (classic ? 1.0 : 0.85) * dkT);

        double hs = heatT0 < 0 ? 0.0 : t - heatT0;
        mat.SetFloat("_Heat", Mathf.Exp(-(float)(hs / (20.0 * 86400.0))));
        coreMat.SetFloat("_Heat", Mathf.Max(0.3f, Mathf.Exp(-(float)(hs / (365.0 * 86400.0)))));

        Quaternion rs = Quaternion.AngleAxis(Mathf.Rad2Deg * spinW * (float)ts, spinAxis);
        Quaternion qBase = rs * rotStart;

        if (classic) TickClassic(tau, ts, cam, qBase);
        else TickCine(tau, dt, t, cam, qBase);
    }

    void TickClassic(double tau, double ts, Vector3d cam, Quaternion qBase)
    {
        if (!swapped && tau >= SwapAt) DoSwap();

        if (tau >= RelStart)
        {
            if (heatT0 < 0) heatT0 = sim.SimTime;
            double relF = Lerp(-0.05, Math.PI + 0.35, Sm((tau - RelStart) / (RelEnd - RelStart)));
            foreach (var p in plates)
            {
                if (p.released || !p.built || p.mesh == null) continue;
                if (skip) { p.released = true; p.relTau = tau - 10.0; }
                else if (relF >= p.angDist - p.slack) { p.released = true; p.relTau = tau; }
            }
        }

        Vector3d center = anchor.position + offset;
        if (adopted && !swapped && vis != null)
        {
            vis.position = ((center - cam) * 0.001).ToVector3();
            vis.rotation = qBase;
            vis.localScale = Vector3.one * (float)(2.0 * R * 0.001);
        }

        foreach (var p in plates)
        {
            if (p.tr == null) continue;
            double e = p.released ? Ease((tau - p.relTau) / p.riseTau) : 0.0;
            Vector3 dirW = qBase * p.meanL;
            Vector3d rel = V(dirW) * (p.cLen + p.disp * e);
            p.tr.position = ((center + rel - cam) * 0.001).ToVector3();
            p.tr.rotation = qBase * Quaternion.AngleAxis(p.tumbleAng * (float)e, p.tumbleAxis);
        }

        if (coreGo != null)
        {
            coreGo.transform.position = ((center - cam) * 0.001).ToVector3();
            coreGo.transform.rotation = qBase;
            coreGo.transform.localScale = Vector3.one * (float)(2.0 * coreR * 0.001);
        }

        if (!finished && tau >= TauEnd && buildPtr >= plates.Count) finished = true;
    }

    void TickCine(double tau, double dt, double t, Vector3d cam, Quaternion qBase)
    {
        if (kind == Kind.Chunks && !swapped && tau >= BreakTau)
        {
            swapped = true;                                   // планета заменяется своими осколками
            if (vis != null) vis.gameObject.SetActive(false);
            if (atmo != null) { atmoShowOrig = atmo.show; atmo.show = false; }      // голубой круг атмосферы не должен остаться
        }

        if (clusOn && !clusSel && t >= tAcc)
        {
            clusSel = true;
            var list = plates.FindAll(q => !q.gone && q.released);
            list.Sort((x, y) => y.size.CompareTo(x.size));
            for (int i = 0; i < list.Count && i < ClusterKeep; i++) { list[i].keeper = true; list[i].slot = clusSlot0 + i; }
        }
        if (clusSel && !clusDone && t >= tAcc + (AccRamp + 2.0 * AccPeriod) * unit * TimelineScale)
        {
            bool rest = false;
            foreach (var q in plates) if (!q.gone && !q.keeper) { rest = true; break; }
            if (!rest) clusDone = true;
        }

        double relF = -1.0;
        if (kind == Kind.Cap && tau >= CapRelStart)
        {
            relF = Lerp(-0.05, capAng + 0.35, Sm((tau - CapRelStart) / (CapRelEnd - CapRelStart)));
            ReleaseAngle = (float)Math.Min(relF, capAng + 0.1);
            if (skip) ReleaseAngle = capAng + 0.1f;
        }

        foreach (var p in plates)
        {
            if (p.gone || p.released || !p.built || p.mesh == null) continue;
            bool go = kind == Kind.Chunks ? tau >= BreakTau + p.slack * 0.6
                                          : (skip || relF >= p.angDist - p.slack);
            if (go) ReleaseBallistic(p, qBase);
        }

        Vector3d aPos = anchor.position;
        double GM = G * anchor.mass;
        double Ra = Math.Max(anchor.radius, 1.0);
        foreach (var p in plates)
        {
            if (p.gone || p.tr == null) continue;
            if (!p.released)
            {
                Vector3d rel = offset + V(qBase * p.meanL) * p.cLen + DriftOffset(t);
                p.tr.position = ((aPos + rel - cam) * 0.001).ToVector3();
                p.tr.rotation = qBase;
            }
            else
            {
                if (dt > 0) Fly(p, dt, GM, Ra, t);
                if (p.gone || p.tr == null) continue;
                p.tr.position = ((aPos + p.rel - cam) * 0.001).ToVector3();
                p.tr.rotation = p.q;
                p.tr.localScale = Vector3.one * p.scale;
                if (p.w.sqrMagnitude > 1e-14f && dt > 0)
                    p.q = Quaternion.AngleAxis(Mathf.Rad2Deg * p.w.magnitude * (float)dt, p.w.normalized) * p.q;
            }
        }
    }
}

[DefaultExecutionOrder(150)]
public class PlanetShatterDriver : MonoBehaviour
{
    [System.NonSerialized] public PlanetShatter target;
    [System.NonSerialized] public SimulationManager sim;

    void LateUpdate()
    {
        if (target != null && sim != null && sim.spaceCamera != null) target.Tick(sim.spaceCamera.position);
    }
}