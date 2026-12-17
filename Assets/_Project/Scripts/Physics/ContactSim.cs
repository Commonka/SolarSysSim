using System;
using UnityEngine;
using UnityEngine.Rendering;

// Удар сравнимых тел. Режимы:
//   Cinematic (по умолчанию): первое касание -> трещины по обеим планетам (тела не тормозят и не замирают) ->
//                             обе планеты разлетаются на крупные куски (PlanetShatter.Scatter = true).
//   Realistic: деформация сфер (SphereDeformer) и океан магмы.
//   Classic:   плиты по обеим планетам с заменой ядрами (Realistic = false, Cinematic = false).
// Без разрушения: плавное слияние (меньшее тело втягивается в большее) или разлёт при касательном ударе.
public class ContactSim
{
    public static bool Cinematic = true;
    public static bool Realistic = true;

    public enum Result { None, Merge, Separated }
    enum PhaseKind { Contact, Debris }

    const double G = Constants.G;
    const int Cap = 20000;
    const int BigN = 9000;
    static bool warned;

    public readonly CelestialBody a, b;      // a массивнее и переживёт слияние
    public bool Finished { get; private set; }
    public bool NeedsSlow => phase == PhaseKind.Contact || settleT < settleDur || ShatterBusy;
    double recBase;
    public double RecommendedTimeScale => (cine && phase == PhaseKind.Contact && !held) ? Math.Max(8.0, recBase * 0.3) : recBase;
    double contactStartE = -1;
    Vector3d contactDirW = new Vector3d(0, 1, 0);
    public int DebrisCount => dn;
    public string PhaseText => phase == PhaseKind.Contact
                                 ? (cine ? (held ? "cracks, small planet splitting" : "penetration") : shatterMode ? "cracks and planet breakup" : "indentation and deformation")
                             : ShatterBusy ? (cineBreak ? "explosion and debris spread" : "planet breakup")
                             : settleT < settleDur ? "merging" : (separated ? "separation" : "debris settling");

    readonly SimulationManager sim;
    readonly System.Random rng = new System.Random();
    PhaseKind phase = PhaseKind.Contact;
    bool merged, forceEnd, ownedA, ownedB;
    double elapsed, contactT, tc, v0, vEj, rSmall, maxContactT, debrisEnd, emitAcc;
    double mA0, mB0, clusterR;
    Vector3d vA0, vB0;                                    // скорости планет перед слиянием (для импульса осколков)
    bool fullBreak;                                       // обе планеты полностью разлетаются кусками
    double settleT, settleDur, ra0, rb0, rm, rgEnd, rotP0, tilt0;
    float seed;
    Vector3d posA0, posB0, visOff0, ghostRel;
    Transform ghost;

    // Cinematic
    bool cine, held, cineBreak;
    double breakAt, breakElapsed, bigDur, bigAcc, debrisDt;
    Vector3d holdV, plumeN, plumeC;
    double plumeRho;

    // «откушенный» кусок большой планеты (кинорежим): остаётся навсегда
    SphereDeformer biteDef;
    float biteTh = -1f, biteDepth = -1f;

    // деформация (Realistic)
    SphereDeformer defA, defB;
    DParams lastA, lastB;
    bool separated;
    double relaxT;

    // разрушение обеих планет
    PlanetShatter shA, shB;
    bool shatterMode;
    bool ShatterBusy => (shatterMode || cine) && ((shA != null && shA.Busy) || (shB != null && shB.Busy));
    bool ShatterActive => (shatterMode || cine) && ((shA != null && shA.Active) || (shB != null && shB.Active));

    GameObject shellA, shellB;
    Material matA, matB;

    // частицы: координаты и скорости ОТНОСИТЕЛЬНО центра a (так они не «отстают» от планеты на орбите вокруг Солнца)
    readonly Vector3d[] dp = new Vector3d[Cap];
    readonly Vector3d[] dv = new Vector3d[Cap];
    readonly float[] dh = new float[Cap];      // нагрев (км/с)², T ≈ 1000 K на единицу
    readonly float[] dr = new float[Cap];      // радиус, км
    readonly float[] dc = new float[Cap];      // время остывания, с
    readonly bool[] dsoft = new bool[Cap];     // мягкий огненный шар (рисуется только свечением)
    readonly Vector4[] dcol = new Vector4[Cap];
    readonly Vector4[] posArr = new Vector4[Cap];
    readonly Vector4[] colArr = new Vector4[Cap];
    int dn;
    ComputeBuffer posBuf, colBuf;
    Material matSphere, matGlow;
    readonly MaterialPropertyBlock mpb = new MaterialPropertyBlock();

    static double Sm(double x) { x = Math.Clamp(x, 0.0, 1.0); return x * x * (3.0 - 2.0 * x); }
    static Vector3 LocalDir(CelestialBody body, Vector3d d) => body.visual.InverseTransformDirection(d.ToVector3()).normalized;

    public static bool ShouldUse(CelestialBody t, CelestialBody p)
    {
        if (!(t.IsSolid && p.IsSolid)) return false;
        if (p.radius < 0.05 * t.radius) return false;
        if (!warned && (Shader.Find("SolarSys/MagmaShell") == null || Shader.Find("SolarSys/GiantParticle") == null ||
                        Shader.Find("SolarSys/GiantGlow") == null))
        {
            warned = true;
            Debug.LogWarning("ContactSim: не найдены шейдеры SolarSys/MagmaShell, GiantParticle или GiantGlow. " +
                             "Вхождение планет будет работать, но без свечения, трещин и искр.");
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
        recBase = Math.Max(30.0, tc / 10.0);                      // 1 единица сценария ~ 10 реальных секунд

        double vesc = Math.Sqrt(2.0 * G * (t.mass + p.mass) / (t.radius + p.radius));
        vEj = Math.Min(v0, 2.5 * vesc);

        cine = Cinematic && PlanetShatter.Enabled && t.IsSolid && p.IsSolid && t.visual != null && p.visual != null
               && Shader.Find("SolarSys/ShardSurface") != null && Devastation(t, 1.0) >= MagmaScar.ShatterMinDev;

        // деформируемые меши: создаём до оболочек, чтобы оболочки делили их с планетами
        if (Realistic && !cine && t.visual != null && p.visual != null)
        {
            var da = SphereDeformer.Attach(t.visual);
            var db = SphereDeformer.Attach(p.visual);
            if (da != null && db != null) { defA = da; defB = db; }
            else { da?.Detach(); db?.Detach(); }
        }

        var shMagma = Shader.Find("SolarSys/MagmaShell");
        var shSphere = Shader.Find("SolarSys/GiantParticle");
        var shGlow = Shader.Find("SolarSys/GiantGlow");
        seed = (float)(rng.NextDouble() * 50.0);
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

        // Classic: разрушение обеих планет плитами с первого касания (если энергии хватает)
        if (!cine && !Realistic && PlanetShatter.Enabled && t.IsSolid && p.IsSolid && t.visual != null && p.visual != null
            && Shader.Find("SolarSys/ShardSurface") != null && Devastation(t, 1.0) >= MagmaScar.ShatterMinDev)
        {
            Vector3d dAB = (p.position - t.position).Normalized;
            shA = PlanetShatter.Create(sim, t, LocalDir(t, dAB), seed, tc);
            shB = PlanetShatter.Create(sim, p, LocalDir(p, -dAB), seed + 3.1f, tc);
            shatterMode = shA != null && shB != null;
        }
    }

    static GameObject MakeShell(CelestialBody body, Shader sh, float seed, out Material mat)
    {
        var go = new GameObject(body.name + "Magma");
        go.transform.SetParent(body.visual, false);
        go.transform.localScale = Vector3.one * 1.004f;
        var bodyMf = body.visual.GetComponent<MeshFilter>();
        go.AddComponent<MeshFilter>().sharedMesh = bodyMf != null && bodyMf.sharedMesh != null
            ? bodyMf.sharedMesh : SimulationManager.GetUnitSphereMesh();       // делит (возможно деформируемый) меш планеты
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
        mat.SetFloat("_HoleAng", 0f);
        r.sharedMaterial = mat;
        return go;
    }

    public void ForceEnd()
    {
        forceEnd = true;
        if (shA != null) shA.Skip();
        if (shB != null) shB.Skip();
    }

    void DetachDeform()
    {
        defA?.Detach(); defB?.Detach();
        defA = defB = null;
    }

    // ===================== Шаг =====================
    public Result Advance(double dt)
    {
        elapsed += dt;
        if (separated) relaxT += dt;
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
            if (cineBreak && elapsed - breakElapsed < bigDur) SpawnPlume(dt);
        }

        debrisDt += dt;                                       // частицы двигаем один раз за кадр (в Present)
        if (phase == PhaseKind.Debris && settleT >= settleDur && !ShatterActive && defA == null
            && (dn == 0 || elapsed > debrisEnd || forceEnd))
            Finished = true;
        return res;
    }

    void StartHold(Vector3d vcom)
    {
        Vector3d dAB = (b.position - a.position).Normalized;
        float capAng = PlanetShatter.Scatter ? Mathf.PI : (float)Math.Clamp(0.5 + 1.0 * rSmall / a.radius, 0.7, 1.3);
        var A = PlanetShatter.Scatter ? PlanetShatter.CreateChunks(sim, a, LocalDir(a, dAB), seed, tc)
                                      : PlanetShatter.CreateCap(sim, a, LocalDir(a, dAB), seed, tc, capAng);
        fullBreak = PlanetShatter.Scatter;
        if (A != null && fullBreak) A.Outward = true;
        var B = PlanetShatter.CreateChunks(sim, b, LocalDir(b, -dAB), seed + 3.1f, tc);
        if (A == null || B == null) { A?.Dispose(); B?.Dispose(); cine = false; return; }
        shA = A; shB = B;
        shA.impactSpeed = v0; shB.impactSpeed = v0;
        if (fullBreak) shB.Outward = true;
        shA.OnBurst = SpawnBurst; shB.OnBurst = SpawnBurst;
        if (!PlanetShatter.Scatter) shB.SurfaceFactor = BiteSurfaceFactor;       // осколки малой планеты влетают в чашу (режим «откуса»)
        held = true;
        holdV = vcom;                                 // скорости не фиксируем: тела продолжают сближаться без пауз
        breakAt = elapsed + PlanetShatter.BreakTau * tc * PlanetShatter.TimelineScale;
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
            if (contactStartE < 0) contactStartE = elapsed;
            contactDirW = n;
            contactT += dt;

            // кино: сценарий (трещины, потемнение) идёт, пока тела продолжают сближаться; по истечении BreakTau - раскол
            if (cine && held && elapsed >= breakAt) return Result.Merge;

            // Допустимая скорость сближения. Кино: плавно падает почти до нуля к глубине 0.5 радиуса малой планеты.
            double allowed, rate;
            if (cine)
            {
                double hT = 0.9 * rSmall;
                allowed = v0 * (0.85 + 0.15 * (1.0 - Sm(h / hT)));      // почти не тормозим: без пауз между фазами
                rate = 4.0;
            }
            else
            {
                double g = Math.Clamp(h / (0.7 * rsum), 0.0, 1.0);
                allowed = v0 * (0.25 + 0.75 * (1.0 - Sm(g)));
                rate = 6.0;
            }
            if (-vn > allowed)
            {
                double dvn = (-vn - allowed) * (1.0 - Math.Exp(-dt * rate / tc));
                a.velocity = a.velocity - n * (dvn * b.mass / M);
                b.velocity = b.velocity + n * (dvn * a.mass / M);
            }
            Vector3d vt = vrel - n * vn;
            double fr = 1.0 - Math.Exp(-dt * 1.5 * Math.Clamp(h / rSmall, 0.0, 1.0) / tc);
            a.velocity = a.velocity + vt * (fr * b.mass / M);
            b.velocity = b.velocity - vt * (fr * a.mass / M);

            Vector3d vcom = (a.velocity * a.mass + b.velocity * b.mass) / M;
            Emit(dt, h, n, dist, vcom);

            if (cine && !held) StartHold(vcom);                       // сценарий стартует с первого касания
            if (cine) return Result.None;

            bool deep = dist < 0.30 * rsum;
            bool stalled = contactT > 2.5 * tc && -vn < 0.05 * v0;
            if (deep || stalled || contactT > maxContactT) return Result.Merge;
        }
        else if (contactT > 0 && vn > 0) return Result.Separated;   // касательный удар: разлетелись
        return Result.None;
    }

    // ===================== Частицы =====================
    void AddParticle(Vector3d rel, Vector3d vel, float heat, float radius, float cool, bool soft, Color c)
    {
        if (dn >= Cap || posBuf == null) return;
        dp[dn] = rel; dv[dn] = vel; dh[dn] = heat; dr[dn] = radius; dc[dn] = cool; dsoft[dn] = soft;
        dcol[dn] = new Vector4(c.r, c.g, c.b, 0f);
        dn++;
    }

    static Color EmberColor(System.Random rng)
    {
        return Color.Lerp(new Color(0.33f, 0.26f, 0.20f), new Color(0.55f, 0.25f, 0.10f), (float)rng.NextDouble());
    }

    // Искры вылетают из линии пересечения двух сфер
    void Emit(double dt, double h, Vector3d n, double dist, Vector3d vcom)
    {
        if (posBuf == null || dn >= Cap - 6000) return;           // оставляем запас под взрыв
        double act = Math.Min(1.0, h / rSmall);
        emitAcc += (shatterMode ? 900.0 : cine ? 2600.0 : 1600.0) / tc * (0.2 + act) * dt;
        int count = (int)emitAcc;
        emitAcc -= count;
        if (count <= 0) return;

        double dA = (a.radius * a.radius + dist * dist - b.radius * b.radius) / (2.0 * dist);
        double rho2 = a.radius * a.radius - dA * dA;
        if (rho2 <= 0) return;
        double rho = Math.Sqrt(rho2) + 0.03 * rSmall;

        Vector3d c0 = n * dA;                                     // относительно центра a
        Vector3d vb = vcom - a.velocity;
        Vector3d up = Math.Abs(n.y) < 0.9 ? new Vector3d(0, 1, 0) : new Vector3d(1, 0, 0);
        Vector3d e1 = Vector3d.Cross(n, up).Normalized;
        Vector3d e2 = Vector3d.Cross(n, e1);
        double sizeK = shatterMode ? 0.5 : 1.0;                    // в кино — как в обычном режиме: полный «столб» магмы по линии пересечения

        for (int k = 0; k < count; k++)
        {
            double ph = rng.NextDouble() * 2.0 * Math.PI;
            Vector3d radial = e1 * Math.Cos(ph) + e2 * Math.Sin(ph);
            double speed = vEj * (0.15 + 0.85 * rng.NextDouble());
            double q = rng.NextDouble();
            Vector3d pos = c0 + radial * (rho * (1.0 + 0.15 * rng.NextDouble()));
            Vector3d vel = vb + radial * speed + n * ((rng.NextDouble() - 0.5) * 0.6 * vEj);
            AddParticle(pos, vel, (float)(2.5 + 3.5 * rng.NextDouble()),
                        (float)(sizeK * rSmall * (0.008 + 0.024 * q * q)), 8000f, false, EmberColor(rng));
        }
    }

    // Один выброс веером: огненный шар, раскалённые обломки и искры
    void SpawnFan(Vector3d center, Vector3d axis, double spreadR, double halfAng, double vLo, double vHi, double sizeRef, double fireProb)
    {
        Vector3d up = Math.Abs(axis.y) < 0.9 ? new Vector3d(0, 1, 0) : new Vector3d(1, 0, 0);
        Vector3d e1 = Vector3d.Cross(axis, up).Normalized;
        Vector3d e2 = Vector3d.Cross(axis, e1);
        double ph = rng.NextDouble() * 2.0 * Math.PI;
        Vector3d start = center + (e1 * Math.Cos(ph) + e2 * Math.Sin(ph)) * (spreadR * Math.Sqrt(rng.NextDouble()));
        double cosT = 1.0 - rng.NextDouble() * (1.0 - Math.Cos(halfAng));
        double sinT = Math.Sqrt(Math.Max(0.0, 1.0 - cosT * cosT));
        double ph2 = rng.NextDouble() * 2.0 * Math.PI;
        Vector3d dir = axis * cosT + (e1 * Math.Cos(ph2) + e2 * Math.Sin(ph2)) * sinT;
        double u = rng.NextDouble();
        double speed = vLo + (vHi - vLo) * u * u;
        double roll = rng.NextDouble();
        if (roll < fireProb)
        {
            // огненный шар: большой мягкий светящийся шар, остывает быстро
            AddParticle(start, dir * (speed * 0.35), (float)(5.5 + 1.5 * rng.NextDouble()),
                        (float)(sizeRef * (0.10 + 0.18 * rng.NextDouble())), 2200f, true, new Color(1f, 0.6f, 0.2f));
        }
        else if (roll < fireProb + 0.34)
        {
            double u2 = rng.NextDouble();
            AddParticle(start, dir * speed, (float)(3.0 + 2.5 * rng.NextDouble()),
                        (float)(sizeRef * (0.010 + 0.030 * u2 * u2)), 4000f, false, EmberColor(rng));
        }
        else
        {
            AddParticle(start, dir * speed, (float)(3.5 + 2.5 * rng.NextDouble()),
                        (float)(sizeRef * (0.003 + 0.009 * u)), 2600f, false, EmberColor(rng));
        }
    }

    // Главный взрыв в точке контакта: веер вдоль оси удара и кольцевой выброс по плоскости пересечения
    void SpawnPlume(double dt)
    {
        double t = Math.Clamp((elapsed - breakElapsed) / bigDur, 0.0, 1.0);
        double rate = BigN / bigDur * 2.0 * (1.0 - t);       // убывающая интенсивность, интеграл = BigN
        bigAcc += rate * dt;
        int count = (int)bigAcc;
        bigAcc -= count;
        double vesc = Math.Sqrt(2.0 * G * a.mass / Math.Max(a.radius, 1.0));
        Vector3d up = Math.Abs(plumeN.y) < 0.9 ? new Vector3d(0, 1, 0) : new Vector3d(1, 0, 0);
        Vector3d e1 = Vector3d.Cross(plumeN, up).Normalized;
        Vector3d e2 = Vector3d.Cross(plumeN, e1);
        for (int k = 0; k < count; k++)
        {
            if (rng.NextDouble() < 0.28)
            {
                double ph = rng.NextDouble() * 2.0 * Math.PI;
                Vector3d radial = e1 * Math.Cos(ph) + e2 * Math.Sin(ph);
                SpawnFan(plumeC + radial * plumeRho, radial, plumeRho * 0.15, 0.55, 0.3 * vesc, 2.0 * vesc, rSmall, 0.02);
            }
            else
            {
                SpawnFan(plumeC, plumeN, plumeRho * 0.8, 1.08, 0.15 * vesc, 2.25 * vesc, rSmall, 0.03);
            }
        }
    }

    // Вспышка при падении осколка на планету: веер искр от поверхности
    void SpawnBurst(Vector3d relPos, double size, int count)
    {
        if (posBuf == null || dn >= Cap - 500) return;
        double Ra = Math.Max(a.radius, 1.0);
        Vector3d nrm = relPos.Normalized;
        Vector3d surf = nrm * (Ra * 1.01);
        double vesc = Math.Sqrt(2.0 * G * a.mass / Ra);
        for (int k = 0; k < count; k++)
            SpawnFan(surf, nrm, size * 0.4, 0.9, 0.12 * vesc, 1.0 * vesc, size * 0.5, 0.04);
    }

    void UpdateDebris(double dt)
    {
        if (dn == 0) return;
        int sub = Math.Clamp((int)Math.Ceiling(dt / 30.0), 1, 8);
        double h = dt / sub;
        double gmA = G * a.mass;
        bool useB = !merged && b.alive;
        double gmB = useB ? G * b.mass : 0.0;
        Vector3d bRel = useB ? b.position - a.position : Vector3d.zero;
        double Ra = Math.Max(a.radius, 1.0);
        double far = 90.0 * Ra;

        for (int s = 0; s < sub; s++)
        {
            bool anyDead = false;
            for (int i = 0; i < dn; i++)
            {
                Vector3d ra = dp[i] * -1.0;                       // к центру a
                double da = ra.Magnitude;
                if (da < Ra || da > far) { dh[i] = -1f; anyDead = true; continue; }   // упал на планету или улетел
                Vector3d acc = ra * (gmA / (da * da * da));
                if (useB)
                {
                    Vector3d rb = bRel - dp[i];
                    double db = rb.Magnitude;
                    if (db < b.radius) { dh[i] = -1f; anyDead = true; continue; }
                    acc = acc + rb * (gmB / (db * db * db));
                }
                dv[i] = dv[i] + acc * h;
                dp[i] = dp[i] + dv[i] * h;
            }
            if (anyDead) Compact();
        }

        for (int i = 0; i < dn; i++) dh[i] *= (float)Math.Exp(-dt / dc[i]);
    }

    void Compact()
    {
        int w = 0;
        for (int i = 0; i < dn; i++)
            if (dh[i] >= 0f)
            {
                if (w != i) { dp[w] = dp[i]; dv[w] = dv[i]; dh[w] = dh[i]; dr[w] = dr[i]; dc[w] = dc[i]; dsoft[w] = dsoft[i]; dcol[w] = dcol[i]; }
                w++;
            }
        dn = w;
    }

    // ===================== Завершение фазы контакта =====================
    // Вызывается ДО CollisionSystem.Merge
    public void BeforeMerge()
    {
        ra0 = a.radius; rb0 = b.radius;
        vA0 = a.velocity; vB0 = b.velocity; mA0 = a.mass; mB0 = b.mass;
        posA0 = a.position; posB0 = b.position;
        rotP0 = a.rotationPeriod; tilt0 = a.axialTilt;

        cineBreak = cine && held && shA != null && shB != null;
        if (cineBreak)
        {
            Vector3d d = b.position - a.position;
            double dist = Math.Max(d.Magnitude, 1.0);
            plumeN = d / dist;
            double dA = (a.radius * a.radius + dist * dist - b.radius * b.radius) / (2.0 * dist);
            double rho2 = a.radius * a.radius - dA * dA;
            plumeRho = Math.Sqrt(Math.Max(rho2, 0.0));
            plumeC = plumeN * dA;                              // относительно центра a
            if (fullBreak) return;                             // планета исчезает целиком, шрам не нужен
            MakeScar(a, shellA, matA, b, 1.0);                 // трещины по всей большой планете
            ownedA = matA != null && shellA != null;
            shellA = null;
            return;
        }
        if (shatterMode) return;                               // планеты и так разрушаются по сценарию, шрам не нужен
        MakeScar(a, shellA, matA, b, Devastation(a, 1.0));
        ownedA = matA != null && shellA != null;
        shellA = null;
    }

    // Вызывается ПОСЛЕ Merge и ДО RemoveBody(b)
    public void AfterMerge()
    {
        merged = true;
        phase = PhaseKind.Debris;
        debrisEnd = elapsed + 3.0 * 86400.0;

        if (cineBreak)
        {
            breakElapsed = elapsed;
            bigDur = 0.8 * tc * PlanetShatter.TimelineScale;
            bigAcc = 0;
            rm = a.radius;
            a.radius = ra0;                            // визуал держит старый размер, затем растёт по мере падения осколков
            a.position = posA0;                        // не смещаем планету к центру масс (770 км не видны, зато визуал и обломки без скачка)
            a.rotationPeriod = rotP0;                  // вращение не меняем
            a.axialTilt = tilt0;
            a.visualOffset = Vector3d.zero;
            b.visual = null;                           // визуал b теперь ведёт PlanetShatter (иначе RemoveBody его удалит)
            shB.AdoptVisual();
            shB.Reanchor(a);
            if (fullBreak)
            {
                shA.SetDrift(vA0 - a.velocity, sim.SimTime); shB.SetDrift(vB0 - a.velocity, sim.SimTime);
                Vector3d cFix = (posB0 - posA0) * (mB0 / Math.Max(mA0 + mB0, 1.0));      // центр масс неподвижен в системе якоря
                clusterR = 0.6 * Math.Max(ra0, rb0);
                int K = 2 * PlanetShatter.ClusterKeep;
                shA.SetCluster(cFix, clusterR, 0, K, sim.SimTime);
                shB.SetCluster(cFix, clusterR, PlanetShatter.ClusterKeep, K, sim.SimTime);
            }
            ghost = null;
            settleT = 0; settleDur = Math.Max(900.0, 3.0 * tc * PlanetShatter.TimelineScale);
            return;
        }

        if (shatterMode)
        {
            rm = a.radius;
            a.radius = ra0;
            a.rotationPeriod = rotP0;
            a.axialTilt = tilt0;
            a.visualOffset = posA0 - a.position;
            shA.Shift(posA0 - a.position);
            b.visual = null;
            shB.AdoptVisual();
            shB.Reanchor(a);
            a.shattered = true;
            settleT = settleDur = 0; ghost = null;
            return;
        }

        rm = a.radius; a.radius = ra0;
        visOff0 = posA0 - a.position;
        a.visualOffset = visOff0;
        ghost = b.visual; b.visual = null;
        ghostRel = posB0 - a.position;
        rgEnd = rm * 0.985;
        settleT = 0; settleDur = Math.Max(900.0, 2.0 * tc);
    }

    public void OnSeparated()
    {
        if (cine)
        {
            shA?.Abort(); shB?.Abort();                // до раскола: возвращаем планеты в исходный вид
            shA = shB = null; cine = false;
        }
        MakeScar(a, shellA, matA, b, Devastation(a, 0.6));
        MakeScar(b, shellB, matB, a, Devastation(b, 0.6));
        ownedA = matA != null && shellA != null;
        ownedB = matB != null && shellB != null;
        shellA = shellB = null;
        phase = PhaseKind.Debris;
        debrisEnd = elapsed + 3.0 * 86400.0;
        separated = true; relaxT = 0;                  // деформация плавно сходит на нет
    }

    void ApplySettle()
    {
        if (a.shattered) return;
        double s = Sm(settleT / Math.Max(settleDur, 1e-6));
        a.radius = ra0 + (rm - ra0) * s;
        a.visualOffset = visOff0 * (1.0 - s);
        if (settleT >= settleDur && ghost != null)
        {
            DetachDeform();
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
        double f = Math.Clamp((body.radius + other.radius - dist) / rSmall, 0.0, 1.0);
        double reachAng = rSmall * (0.45 + 0.6 * f) / body.radius;
        mat.SetFloat("_HeatAng", (float)Math.Clamp(ang + reachAng, 0.3, 2.2));
        shell.AddComponent<MagmaScar>().Init(sim, mat, body, (float)ang, dev);
    }

    // ===================== Рендер =====================
    void ApplyDeform(Vector3d cA, double rA, Vector3d cB, double rB, double fade)
    {
        Vector3d d = cB - cA;
        double dist = d.Magnitude;
        Vector3 n = dist > 1e-6 ? (d / dist).ToVector3() : Vector3.up;
        lastA = SphereDeformer.Compute(rA, rB, dist, n, fade);
        lastB = SphereDeformer.Compute(rB, rA, dist, -n, fade);
        defA.Apply(lastA);
        defB.Apply(lastB);
    }

    public void Present(Vector3d camPos)
    {
        if (debrisDt > 0) { UpdateDebris(debrisDt); debrisDt = 0; }
        if (cine) DriveChar();
        if (phase == PhaseKind.Contact)
        {
            double rsum = a.radius + b.radius;
            double h = rsum - (b.position - a.position).Magnitude;
            float k = (float)Math.Clamp(h / (0.04 * rSmall), 0.0, 1.0);
            float f = (float)Math.Clamp(h / rSmall, 0.0, 1.0);
            float reach = (float)(rSmall * 0.001 * (0.45 + 0.6 * f));
            SetShell(matA, b.position, b.radius, camPos, k, reach);
            SetShell(matB, a.position, a.radius, camPos, k, reach);
            if (defA != null) ApplyDeform(a.position + a.visualOffset, a.radius, b.position, b.radius, 1.0);
        }
        else if (ghost != null)
        {
            // «Призрак» едет к центру визуала a по прямой в системе отсчёта a (орбитальное движение не мешает)
            double u = settleT / Math.Max(settleDur, 1e-6);
            double s = Sm(u);
            Vector3d aVis = a.position + a.visualOffset;
            Vector3d pos = a.position + ghostRel * (1.0 - s);
            ghost.position = ((pos - camPos) * 0.001).ToVector3();
            double rg = rb0 + (rgEnd - rb0) * s;
            ghost.localScale = Vector3.one * (float)(2.0 * rg * 0.001);
            SetShell(matB, aVis, a.radius, camPos, (float)(1.0 - 0.5 * s), (float)(rb0 * 0.001 * 0.8));
            if (defA != null) ApplyDeform(aVis, a.radius, pos, rg, 1.0 - Sm(u / 0.6));
        }
        else if (separated && defA != null)
        {
            float f = Mathf.Exp(-(float)(relaxT / (0.8 * tc)));
            defA.Apply(lastA.Scaled(f));
            defB.Apply(lastB.Scaled(f));
            if (f < 0.03f) DetachDeform();
        }

        UpdateBite();
        if (cineBreak && !fullBreak && matA != null && shA != null) matA.SetFloat("_HoleAng", shA.ReleaseAngle);   // лавовая чаша на месте оторвавшихся плит
        RenderDebris(camPos);
    }
    // Откус: пока отрываются плиты, сама планета получает чашу с крутыми стенками и неровным «надкушенным» краем.
    // Меш остаётся на планете после конца сценария.
    double BiteSurfaceFactor(Vector3d dirRel)
    {
        if (biteDef == null || a.visual == null || dirRel.SqrMagnitude < 1e-12) return 1.0;
        Vector3 dl = a.visual.InverseTransformDirection(dirRel.Normalized.ToVector3());
        return biteDef.RadiusFactorAt(dl);
    }

    void UpdateBite()
    {
        if (PlanetShatter.Scatter) return;                             // «откус» только в режиме Scatter = false
        if (!cineBreak || shA == null || a.visual == null) return;
        float rel = shA.ReleaseAngle;
        if (rel < 0.03f) return;
        float full = shA.CapAngle + 0.1f;
        if (biteDef == null)
        {
            biteDef = SphereDeformer.Attach(a.visual, 256, 128, true);
            if (biteDef == null) return;
        }
        float k = Mathf.Clamp01(rel / full);
        float amt = k * k * (3f - 2f * k);
        float theta = Mathf.Min(rel, full) * 0.9f;
        float depthMax = Mathf.Clamp(0.38f * Mathf.Sin(full * 0.9f), 0.10f, 0.40f);
        float depth = depthMax * amt;
        if (Mathf.Abs(theta - biteTh) < 0.006f && Mathf.Abs(depth - biteDepth) < 0.004f) return;
        biteTh = theta; biteDepth = depth;
        biteDef.ApplyBite(shA.ContactDirLocal, theta, depth, seed);
    }

    // Обугливание обеих планет от точки контакта (кинорежим)
    void DriveChar()
    {
        if (contactStartE < 0) return;
        double ct = (elapsed - contactStartE) / (tc * PlanetShatter.TimelineScale);
        double sm = Sm(ct / 0.6);
        float front = (float)(0.12 + (Math.PI + 0.45 - 0.12) * sm);
        float amt = (float)(0.50 + 0.45 * sm);
        SetChar(matA, a, contactDirW, front, amt);
        SetChar(matB, b, -contactDirW, front, amt);
    }

    void SetChar(Material m, CelestialBody body, Vector3d dirW, float front, float amt)
    {
        if (m == null) return;
        m.SetFloat("_CharOn", 1f);
        m.SetFloat("_CharFront", front);
        m.SetFloat("_CharAmt", amt);
        if (phase == PhaseKind.Contact && body.visual != null)       // пока тела в контакте, точка контакта привязана к миру
        {
            Vector3 dl = LocalDir(body, dirW);
            m.SetVector("_ScarDir", new Vector4(dl.x, dl.y, dl.z, 0f));
        }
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
        Vector3d ac = a.position;
        for (int i = 0; i < dn; i++)
        {
            Vector3d q = (ac + dp[i] - camPos) * 0.001;
            float rad = dr[i] * 0.001f;
            posArr[i] = new Vector4((float)q.x, (float)q.y, (float)q.z, dsoft[i] ? -rad : rad);   // отрицательный радиус: только свечение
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
        DetachDeform();
        bool keepCluster = cine && merged && fullBreak && ((shA != null && shA.HasCluster) || (shB != null && shB.HasCluster));
        if (cine && !keepCluster) { shA?.Dispose(); shB?.Dispose(); }   // Classic-ядра остаются на сцене, их не трогаем
        if (merged) { a.radius = keepCluster ? clusterR : rm; a.visualOffset = Vector3d.zero; }
        if (merged && fullBreak && !keepCluster) sim.RemoveBody(a);     // иначе a остаётся невидимым якорем нового шарика            // большая планета целиком превратилась в куски
        if (ghost != null) { UnityEngine.Object.Destroy(ghost.gameObject); ghost = null; }
        if (matB != null && !ownedB) UnityEngine.Object.Destroy(matB);
        if (matA != null && !ownedA) UnityEngine.Object.Destroy(matA);
        matA = matB = null;
        posBuf?.Release(); colBuf?.Release(); posBuf = colBuf = null;
        if (matSphere) UnityEngine.Object.Destroy(matSphere);
        if (matGlow) UnityEngine.Object.Destroy(matGlow);
    }
}