using System;


public static class CollisionSystem
{
    const double SafetyFraction = 0.05;
    const double MinStep = 0.5;
    const double CrustDensity = 2700.0;

    // Пара тел в активном контакте: для неё не ищем «касание» и ограничиваем шаг
    public static CelestialBody IgnoreA, IgnoreB;
    public static double DtCap = double.PositiveInfinity;

    public static void SetContact(CelestialBody x, CelestialBody y, double dtCap) { IgnoreA = x; IgnoreB = y; DtCap = dtCap; }
    public static void ClearContact() { IgnoreA = IgnoreB = null; DtCap = double.PositiveInfinity; }

    static bool Ignored(CelestialBody x, CelestialBody y) =>
        IgnoreA != null && ((x == IgnoreA && y == IgnoreB) || (x == IgnoreB && y == IgnoreA));

    static bool IsProjectile(CelestialBody b) => b.kind == BodyKind.Impactor || b.isUser;

    public static double ContactTime(CelestialBody bi, CelestialBody bj)
    {
        Vector3d d = bj.position - bi.position;
        Vector3d w = bj.velocity - bi.velocity;
        double R = bi.radius + bj.radius;
        double c = d.SqrMagnitude - R * R;
        if (c <= 0) return 0;
        double bb = Vector3d.Dot(d, w);
        if (bb >= 0) return double.PositiveInfinity;
        double a = w.SqrMagnitude;
        double disc = bb * bb - a * c;
        if (disc < 0) return double.PositiveInfinity;
        return c / (-bb + Math.Sqrt(disc));
    }

    public static double PlanStep(CelestialBody[] b, double dtWanted, out int ci, out int cj)
    {
        int n = b.Length;
        double dt = Math.Min(dtWanted, DtCap);

        for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
            {
                if (!IsProjectile(b[i]) && !IsProjectile(b[j])) continue;
                if (Ignored(b[i], b[j])) continue;
                double r = (b[j].position - b[i].position).Magnitude;
                double v = (b[j].velocity - b[i].velocity).Magnitude;
                double tDyn = Math.Sqrt(r * r * r / (Constants.G * (b[i].mass + b[j].mass)));
                double lim = SafetyFraction * Math.Min(tDyn, r / Math.Max(v, 1e-9));
                dt = Math.Min(dt, Math.Max(lim, MinStep));
            }

        ci = cj = -1;
        double best = dt;
        for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
            {
                if (Ignored(b[i], b[j])) continue;
                double tc = ContactTime(b[i], b[j]);
                if (tc <= best) { best = tc; ci = i; cj = j; }
            }
        return ci >= 0 ? best : dt;
    }

    public static double TimeToNextImpact(CelestialBody[] b)
    {
        double best = double.PositiveInfinity;
        for (int i = 0; i < b.Length; i++)
            for (int j = i + 1; j < b.Length; j++)
            {
                if (!IsProjectile(b[i]) && !IsProjectile(b[j])) continue;
                if (Ignored(b[i], b[j])) continue;
                best = Math.Min(best, ContactTime(b[i], b[j]));
            }
        return best;
    }

    // Описание удара без изменения тел
    public static ImpactEvent Describe(CelestialBody a, CelestialBody b)
    {
        CelestialBody t = a.mass >= b.mass ? a : b;
        CelestialBody p = ReferenceEquals(t, a) ? b : a;

        Vector3d d = p.position - t.position;
        Vector3d n = d.SqrMagnitude > 0 ? d.Normalized : new Vector3d(0, 1, 0);
        Vector3d vrel = p.velocity - t.velocity;
        double speed = vrel.Magnitude;
        double sinTheta = speed > 0 ? Math.Min(1.0, Math.Abs(Vector3d.Dot(vrel / speed, n))) : 1.0;

        double Rm = t.radius * 1e3;
        double mu = t.mass * p.mass / (t.mass + p.mass);
        double v = speed * 1e3;
        double E = 0.5 * mu * v * v;
        double U = 0.6 * Constants.GSI * t.mass * t.mass / Rm;

        double craterKm = 0;
        if (t.IsSolid && E > 0)
        {
            double g = Constants.GSI * t.mass / (Rm * Rm);
            double L = 2.0 * p.radius * 1e3;
            double Dtc = 1.161 * Math.Pow(p.Density / CrustDensity, 1.0 / 3.0)
                       * Math.Pow(L, 0.78) * Math.Pow(v, 0.44) * Math.Pow(g, -0.22)
                       * Math.Pow(sinTheta, 1.0 / 3.0);
            double Dc = 3200.0 * 9.81 / g;
            double Df = 1.25 * Dtc < Dc ? 1.25 * Dtc : 1.17 * Math.Pow(Dtc, 1.13) / Math.Pow(Dc, 0.13);
            craterKm = Math.Min(Df, 1.8 * Rm) / 1e3;
        }

        double tntMt = E / 4.184e15;
        double fireKm = 0.05 * Math.Pow(tntMt * 1000.0, 0.4);

        string regime;
        if (E > U) regime = "Катастрофическое разрушение (упрощено до слияния)";
        else if (p.mass / t.mass > 0.01) regime = "Гигантский удар (упрощено до слияния)";
        else if (t.IsSolid) regime = "Кратерообразование";
        else regime = "Поглощение газовым телом / звездой";

        return new ImpactEvent
        {
            target = t,
            projectile = p,
            point = t.position + n * t.radius,
            normal = n,
            speed = speed,
            angleDeg = Math.Asin(sinTheta) * 180.0 / Math.PI,
            energyJ = E,
            tntMegatons = tntMt,
            craterKm = craterKm,
            fireballKm = fireKm,
            bindingRatio = E / U,
            regime = regime
        };
    }

    public static ImpactEvent Resolve(CelestialBody a, CelestialBody b)
    {
        var ev = Describe(a, b);
        Merge(ev.target, ev.projectile);
        return ev;
    }

    // Слияние: сохраняются импульс, масса, объём и момент импульса (из него считается новое вращение)
    public static void Merge(CelestialBody t, CelestialBody p)
    {
        double M = t.mass + p.mass;
        Vector3d com = (t.position * t.mass + p.position * p.mass) / M;
        Vector3d vcom = (t.velocity * t.mass + p.velocity * p.mass) / M;

        Vector3d L = Vector3d.Cross(t.position - com, t.velocity - vcom) * t.mass
                   + Vector3d.Cross(p.position - com, p.velocity - vcom) * p.mass
                   + SpinL(t) + SpinL(p);

        double Rm = Math.Pow(t.radius * t.radius * t.radius + p.radius * p.radius * p.radius, 1.0 / 3.0);
        t.mass = M; t.position = com; t.velocity = vcom; t.radius = Rm;

        double Lm = L.Magnitude;
        double w = Lm / (0.4 * M * Rm * Rm);
        double wMax = 0.9 * Math.Sqrt(Constants.G * M / (Rm * Rm * Rm));   // не быстрее предела разрыва
        w = Math.Min(w, wMax);
        if (w > 1e-9)
        {
            t.rotationPeriod = 2.0 * Math.PI / w;
            t.axialTilt = Math.Acos(Math.Clamp(-L.y / Lm, -1.0, 1.0)) * 180.0 / Math.PI;
        }
        else t.rotationPeriod = 0;
        p.alive = false;
    }

    // Момент импульса собственного вращения в тех же осях, что у орбитального (см. BodyRotation в SimulationManager)
    static Vector3d SpinL(CelestialBody b)
    {
        if (b.rotationPeriod == 0) return Vector3d.zero;
        double w = 2.0 * Math.PI / b.rotationPeriod;
        double tilt = b.axialTilt * Math.PI / 180.0;
        double I = 0.4 * b.mass * b.radius * b.radius;
        return new Vector3d(Math.Sin(tilt), Math.Cos(tilt), 0) * (-I * w);
    }
}