using System;
using UnityEngine;
using UnityEngine.Rendering;

// Удар сравнимых тел: планеты входят друг в друга, по линии пересечения вылетают раскалённые обломки,
// на поверхностях горят магматические трещины. В конце тела плавно сливаются (меньшее втягивается в большее)
// или, при касательном ударе, разлетаются.
public class ContactSim
{
    public enum Result { None, Merge, Separated }
    enum PhaseKind { Contact, Debris }

    const double G = Constants.G;
    const int Cap = 4000;
    static bool warned;

    public readonly CelestialBody a, b;      // a массивнее и переживёт слияние
    public bool Finished { get; private set; }
    public bool NeedsSlow => phase == PhaseKind.Contact || settleT < settleDur;
    public double RecommendedTimeScale { get; private set; }
    public int DebrisCount => dn;
    public string PhaseText => phase == PhaseKind.Contact ? "вдавливание и разрушение"
                             : settleT < settleDur ? "слияние" : "обломки оседают";

    readonly SimulationManager sim;
    readonly System.Random rng = new System.Random();
    PhaseKind phase = PhaseKind.Contact;
    bool merged, forceEnd, ownedA, ownedB;
    double elapsed, contactT, tc, v0, vEj, rSmall, maxContactT, debrisEnd, emitAcc;
    double settleT, settleDur, ra0, rb0, rm;
    Vector3d posA0, posB0, visOff0, ghostRel;
    Transform ghost;

    GameObject shellA, shellB;
    Material matA, matB;

    // обломки: абсолютные координаты (км)
    readonly Vector3d[] dp = new Vector3d[Cap];
    readonly Vector3d[] dv = new Vector3d[Cap];
    readonly float[] dh = new float[Cap];      // нагрев (км/с)², T ≈ 1000 K на единицу
    readonly float[] dr = new float[Cap];      // радиус, км
    readonly Vector4[] dcol = new Vector4[Cap];
    readonly Vector4[] posArr = new Vector4[Cap];
    readonly Vector4[] colArr = new Vector4[Cap];
    int dn;
    ComputeBuffer posBuf, colBuf;
    Material matSphere, matGlow;
    readonly MaterialPropertyBlock mpb = new MaterialPropertyBlock();

    static double Sm(double x) { x = Math.Clamp(x, 0.0, 1.0); return x * x * (3.0 - 2.0 * x); }

    public static bool ShouldUse(CelestialBody t, CelestialBody p)
    {
        if (!(t.IsSolid && p.IsSolid)) return false;
        if (p.radius < 0.05 * t.radius) return false;
        if (!warned && (Shader.Find("SolarSys/MagmaShell") == null || Shader.Find("SolarSys/GiantParticle") == null ||
                        Shader.Find("SolarSys/GiantGlow") == null))
        {
            warned = true;
            Debug.LogWarning("ContactSim: не найдены шейдеры SolarSys/MagmaShell, GiantParticle или GiantGlow. " +
                             "Вхождение планет будет работать, но без свечения, трещин и осколков.");
        }
        return true;
    }

    public ContactSim(SimulationManager sim, CelestialBody t, CelestialBody p)
    {
        this.sim = sim; a = t; b = p;
        Vector3d vrel = p.velocity - t.velocity;
        v0 = Math.Max(vrel.Magnitude, 1.0);
        rSmall = Math.Min(t.radius, p.radius);
        tc = (t.radius + p.radius) / v0;                       // время пролёта сквозь сумму радиусов
        maxContactT = 5.0 * tc + 3600.0;
        RecommendedTimeScale = Math.Max(30.0, tc / 10.0);      // контакт ~ 15 реальных секунд

        // Скорость вылета обломков: не больше ~2.5 второй космической (иначе всё разлетается за кадр)
        double vesc = Math.Sqrt(2.0 * G * (t.mass + p.mass) / (t.radius + p.radius));
        vEj = Math.Min(v0, 2.5 * vesc);

        var shMagma = Shader.Find("SolarSys/MagmaShell");
        var shSphere = Shader.Find("SolarSys/GiantParticle");
        var shGlow = Shader.Find("SolarSys/GiantGlow");
        float seed = (float)(rng.NextDouble() * 50.0);
        if (shMagma != null)
        {
            shellA = MakeShell(t, shMagma, seed, out matA);
            shellB = MakeShell(p, shMagma, seed + 7.3f, out matB);
        }
        if (shSphere != null && shGlow != null)
        {
            matSphere = new Material(shSphere);
            matGlow = new Material(shGlow);
            posBuf = new ComputeBuffer(Cap, 16);
            colBuf = new ComputeBuffer(Cap, 16);
        }

        CollisionSystem.SetContact(t, p, Math.Max(0.5, tc / 150.0));   // мелкий шаг на время вдавливания
    }

    static GameObject MakeShell(CelestialBody body, Shader sh, float seed, out Material mat)
    {
        var go = new GameObject(body.name + "Magma");
        go.transform.SetParent(body.visual, false);
        go.transform.localScale = Vector3.one * 1.004f;
        go.AddComponent<MeshFilter>().sharedMesh = SimulationManager.GetUnitSphereMesh();
        var r = go.AddComponent<MeshRenderer>();
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        mat = new Material(sh);
        mat.SetFloat("_Seed", seed);
        mat.SetFloat("_Contact", 0f);
        mat.SetFloat("_Scar", 0f);
        mat.SetFloat("_Char", 0f);
        mat.SetVector("_ScarDir", new Vector4(0, 1, 0, 0));
        mat.SetFloat("_ScarAng", 0.5f);
        mat.SetFloat("_HeatAng", 0.8f);
        r.sharedMaterial = mat;
        return go;
    }

    public void ForceEnd() { forceEnd = true; }

    // ===================== Шаг =====================
    public Result Advance(double dt)
    {
        elapsed += dt;
        Result res = Result.None;
        if (phase == PhaseKind.Contact)
        {
            res = ContactStep(dt);
            if (forceEnd && res == Result.None) res = Result.Merge;
        }
        else
        {
            if (forceEnd) settleT = settleDur;
            if (settleT < settleDur || ghost != null) { settleT += dt; ApplySettle(); }
        }

        UpdateDebris(dt);
        if (phase == PhaseKind.Debris && settleT >= settleDur && (dn == 0 || elapsed > debrisEnd || forceEnd))
            Finished = true;
        return res;
    }

    Result ContactStep(double dt)
    {
        Vector3d d = b.position - a.position;
        double dist = d.Magnitude;
        if (dist < 1e-6) return Result.Merge;
        Vector3d n = d / dist;
        double rsum = a.radius + b.radius;
        double h = rsum - dist;                               // глубина проникновения
        Vector3d vrel = b.velocity - a.velocity;
        double vn = Vector3d.Dot(vrel, n);                    // < 0: сближаются
        double M = a.mass + b.mass;

        if (h > 0)
        {
            contactT += dt;

            // Допустимая скорость сближения падает с v0 до 0.25·v0 по мере вдавливания, но не до нуля.
            double g = Math.Clamp(h / (0.7 * rsum), 0.0, 1.0);
            double allowed = v0 * (0.25 + 0.75 * (1.0 - Sm(g)));
            if (-vn > allowed)
            {
                double dvn = (-vn - allowed) * (1.0 - Math.Exp(-dt * 6.0 / tc));
                a.velocity = a.velocity - n * (dvn * b.mass / M);
                b.velocity = b.velocity + n * (dvn * a.mass / M);
            }
            // Трение по касательной гасит проскальзывание
            Vector3d vt = vrel - n * vn;
            double fr = 1.0 - Math.Exp(-dt * 1.5 * Math.Clamp(h / rSmall, 0.0, 1.0) / tc);
            a.velocity = a.velocity + vt * (fr * b.mass / M);
            b.velocity = b.velocity - vt * (fr * a.mass / M);

            Vector3d vcom = (a.velocity * a.mass + b.velocity * b.mass) / M;
            Emit(dt, h, n, dist, vcom);

            bool deep = dist < 0.30 * rsum;
            bool stalled = contactT > 2.5 * tc && -vn < 0.05 * v0;
            if (deep || stalled || contactT > maxContactT) return Result.Merge;
        }
        else if (contactT > 0 && vn > 0) return Result.Separated;   // касательный удар: разлетелись
        return Result.None;
    }

    // Обломки вылетают из линии пересечения двух сфер
    void Emit(double dt, double h, Vector3d n, double dist, Vector3d vcom)
    {
        if (posBuf == null || dn >= Cap) return;
        double act = Math.Min(1.0, h / rSmall);
        emitAcc += 1600.0 / tc * (0.2 + act) * dt;
        int count = (int)emitAcc;
        emitAcc -= count;
        if (count <= 0) return;

        double dA = (a.radius * a.radius + dist * dist - b.radius * b.radius) / (2.0 * dist);
        double rho2 = a.radius * a.radius - dA * dA;
        if (rho2 <= 0) return;                                 // одно тело целиком внутри другого
        double rho = Math.Sqrt(rho2) + 0.03 * rSmall;

        Vector3d c0 = a.position + n * dA;
        Vector3d up = Math.Abs(n.y) < 0.9 ? new Vector3d(0, 1, 0) : new Vector3d(1, 0, 0);
        Vector3d e1 = Vector3d.Cross(n, up).Normalized;
        Vector3d e2 = Vector3d.Cross(n, e1);

        for (int k = 0; k < count && dn < Cap; k++)
        {
            double ph = rng.NextDouble() * 2.0 * Math.PI;
            Vector3d radial = e1 * Math.Cos(ph) + e2 * Math.Sin(ph);
            double speed = vEj * (0.15 + 0.85 * rng.NextDouble());
            double q = rng.NextDouble();
            dp[dn] = c0 + radial * (rho * (1.0 + 0.15 * rng.NextDouble()));
            dv[dn] = vcom + radial * speed + n * ((rng.NextDouble() - 0.5) * 0.6 * vEj);
            dh[dn] = (float)(2.5 + 3.5 * rng.NextDouble());    // 2500..6000 K
            dr[dn] = (float)(rSmall * (0.008 + 0.024 * q * q));
            Color cc = Color.Lerp(new Color(0.33f, 0.26f, 0.20f), new Color(0.55f, 0.25f, 0.10f), (float)rng.NextDouble());
            dcol[dn] = new Vector4(cc.r, cc.g, cc.b, 0f);
            dn++;
        }
    }

    void UpdateDebris(double dt)
    {
        if (dn == 0) return;
        int sub = Math.Clamp((int)Math.Ceiling(dt / 20.0), 1, 200);
        double h = dt / sub;
        double gmA = G * a.mass;
        bool useB = !merged && b.alive;
        double gmB = useB ? G * b.mass : 0.0;

        for (int s = 0; s < sub; s++)
        {
            bool anyDead = false;
            for (int i = 0; i < dn; i++)
            {
                Vector3d ra = a.position - dp[i];
                double da = ra.Magnitude;
                if (da < a.radius) { dh[i] = -1f; anyDead = true; continue; }   // упал на планету
                Vector3d acc = ra * (gmA / (da * da * da));
                if (useB)
                {
                    Vector3d rb = b.position - dp[i];
                    double db = rb.Magnitude;
                    if (db < b.radius) { dh[i] = -1f; anyDead = true; continue; }
                    acc = acc + rb * (gmB / (db * db * db));
                }
                dv[i] = dv[i] + acc * h;
                dp[i] = dp[i] + dv[i] * h;
            }
            if (anyDead) Compact();
        }

        float cool = (float)Math.Exp(-dt / 8000.0);
        for (int i = 0; i < dn; i++) dh[i] *= cool;
    }

    void Compact()
    {
        int w = 0;
        for (int i = 0; i < dn; i++)
            if (dh[i] >= 0f)
            {
                if (w != i) { dp[w] = dp[i]; dv[w] = dv[i]; dh[w] = dh[i]; dr[w] = dr[i]; dcol[w] = dcol[i]; }
                w++;
            }
        dn = w;
    }

    // ===================== Завершение фазы контакта =====================
    // Вызывается ДО CollisionSystem.Merge: запоминаем состояние для плавного слияния
    public void BeforeMerge()
    {
        ra0 = a.radius; rb0 = b.radius;
        posA0 = a.position; posB0 = b.position;
        MakeScar(a, shellA, matA, b, Devastation(a, 1.0));     // шрам и опустошение остаются на выжившей планете
        ownedA = matA != null && shellA != null;
        shellA = null;
    }

    // Вызывается ПОСЛЕ Merge и ДО RemoveBody(b): забираем визуал b как «призрак»
    public void AfterMerge()
    {
        merged = true;
        phase = PhaseKind.Debris;
        debrisEnd = elapsed + 3.0 * 86400.0;

        rm = a.radius; a.radius = ra0;                 // радиус плавно вырастет до rm
        visOff0 = posA0 - a.position;                  // визуал a остаётся на месте и плавно сдвигается к центру масс
        a.visualOffset = visOff0;
        ghost = b.visual; b.visual = null;
        ghostRel = posB0 - posA0;                      // положение «призрака» относительно визуала a (не абсолютное!)
        settleT = 0; settleDur = Math.Max(600.0, 1.5 * tc);
    }

    public void OnSeparated()
    {
        MakeScar(a, shellA, matA, b, Devastation(a, 0.6));
        MakeScar(b, shellB, matB, a, Devastation(b, 0.6));
        ownedA = matA != null && shellA != null;
        ownedB = matB != null && shellB != null;
        shellA = shellB = null;
        phase = PhaseKind.Debris;
        debrisEnd = elapsed + 3.0 * 86400.0;
    }

    void ApplySettle()
    {
        double s = Sm(settleT / Math.Max(settleDur, 1e-6));
        a.radius = ra0 + (rm - ra0) * s;
        a.visualOffset = visOff0 * (1.0 - s);
        if (settleT >= settleDur && ghost != null)
        {
            UnityEngine.Object.Destroy(ghost.gameObject); ghost = null;
            if (matB != null) { UnityEngine.Object.Destroy(matB); matB = null; }
        }
    }

    // Степень разрушения 0..1 по E/U связи тела (метеорит ~0, E/U >~ 0.1 даёт почти 1)
    double Devastation(CelestialBody body, double factor)
    {
        double mu = a.mass * b.mass / (a.mass + b.mass);
        double E = 0.5 * mu * (v0 * 1e3) * (v0 * 1e3);
        double U = 0.6 * Constants.GSI * body.mass * body.mass / (body.radius * 1e3);
        double r = E / Math.Max(U, 1e-30);
        return Math.Clamp((Math.Log10(Math.Max(r, 1e-12)) + 5.0) / 4.0, 0.0, 1.0) * factor;
    }

    void MakeScar(CelestialBody body, GameObject shell, Material mat, CelestialBody other, double dev)
    {
        if (shell == null || mat == null || body.visual == null) return;
        Vector3d d = other.position - body.position;
        double dist = Math.Max(d.Magnitude, 1e-3);
        double cosT = (body.radius * body.radius + dist * dist - other.radius * other.radius) / (2.0 * body.radius * dist);
        double ang = Math.Clamp(Math.Acos(Math.Clamp(cosT, -1.0, 1.0)), 0.25, 1.4);
        Vector3 dirL = body.visual.InverseTransformDirection(d.Normalized.ToVector3()).normalized;
        mat.SetVector("_ScarDir", new Vector4(dirL.x, dirL.y, dirL.z, 0f));
        mat.SetFloat("_ScarAng", (float)ang);
        // Жар шрама продолжает то, что было до слияния: контактный жар доходил за линию пересечения на reach
        double f = Math.Clamp((body.radius + other.radius - dist) / rSmall, 0.0, 1.0);
        double reachAng = rSmall * (0.45 + 0.6 * f) / body.radius;
        mat.SetFloat("_HeatAng", (float)Math.Clamp(ang + reachAng, 0.3, 2.2));
        shell.AddComponent<MagmaScar>().Init(sim, mat, body, (float)ang, dev);
    }


    // ===================== Рендер =====================
    public void Present(Vector3d camPos)
    {
        if (phase == PhaseKind.Contact)
        {
            double rsum = a.radius + b.radius;
            double h = rsum - (b.position - a.position).Magnitude;
            float k = (float)Math.Clamp(h / (0.04 * rSmall), 0.0, 1.0);
            float f = (float)Math.Clamp(h / rSmall, 0.0, 1.0);
            float reach = (float)(rSmall * 0.001 * (0.45 + 0.6 * f));
            SetShell(matA, b.position, b.radius, camPos, k, reach);
            SetShell(matB, a.position, a.radius, camPos, k, reach);
        }
        else if (ghost != null)
        {
            // «Призрак» едет к центру визуала a по прямой в системе отсчёта a (орбитальное движение не мешает)
            double s = Sm(settleT / Math.Max(settleDur, 1e-6));
            Vector3d aVis = a.position + a.visualOffset;
            Vector3d pos = aVis + ghostRel * (1.0 - s);
            ghost.position = ((pos - camPos) * 0.001).ToVector3();
            double shrink = 1.0 - Sm((s - 0.6) / 0.4);          // уменьшается только в самом конце, когда уже внутри
            ghost.localScale = Vector3.one * (float)(2.0 * rb0 * shrink * 0.001);
            SetShell(matB, aVis, a.radius, camPos, (float)(1.0 - 0.5 * s), (float)(rb0 * 0.001 * 0.8));
        }
        RenderDebris(camPos);
    }

    static void SetShell(Material m, Vector3d otherPos, double otherRadius, Vector3d cam, float k, float reach)
    {
        if (m == null) return;
        Vector3d p = (otherPos - cam) * 0.001;
        m.SetVector("_OtherPos", new Vector4((float)p.x, (float)p.y, (float)p.z, (float)(otherRadius * 0.001)));
        m.SetFloat("_Contact", k);
        m.SetFloat("_Reach", reach);
    }

    void RenderDebris(Vector3d camPos)
    {
        if (dn == 0 || posBuf == null) return;
        for (int i = 0; i < dn; i++)
        {
            Vector3d q = (dp[i] - camPos) * 0.001;
            posArr[i] = new Vector4((float)q.x, (float)q.y, (float)q.z, dr[i] * 0.001f);
            var c = dcol[i]; c.w = dh[i]; colArr[i] = c;
        }
        posBuf.SetData(posArr, 0, 0, dn);
        colBuf.SetData(colArr, 0, 0, dn);
        mpb.SetBuffer("_Pos", posBuf);
        mpb.SetBuffer("_Col", colBuf);
        mpb.SetVector("_Origin", Vector4.zero);

        var bounds = new Bounds(Vector3.zero, Vector3.one * 1e7f);
        var rp = new RenderParams(matSphere) { worldBounds = bounds, matProps = mpb, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
        Graphics.RenderPrimitives(rp, MeshTopology.Triangles, 6, dn);
        var rg = new RenderParams(matGlow) { worldBounds = bounds, matProps = mpb, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
        Graphics.RenderPrimitives(rg, MeshTopology.Triangles, 6, dn);
    }

    public void Dispose()
    {
        if (merged) { a.radius = rm; a.visualOffset = Vector3d.zero; }
        if (ghost != null) { UnityEngine.Object.Destroy(ghost.gameObject); ghost = null; }
        if (matB != null && !ownedB) UnityEngine.Object.Destroy(matB);
        if (matA != null && !ownedA) UnityEngine.Object.Destroy(matA);
        matA = matB = null;
        posBuf?.Release(); colBuf?.Release(); posBuf = colBuf = null;
        if (matSphere) UnityEngine.Object.Destroy(matSphere);
        if (matGlow) UnityEngine.Object.Destroy(matGlow);
    }
}