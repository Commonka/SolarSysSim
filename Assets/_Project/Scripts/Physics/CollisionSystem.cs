using System;

public struct ImpactEvent
{
    public CelestialBody target, projectile;
    public Vector3d point;       // км, точка удара на поверхности цели
    public Vector3d normal;      // единичная нормаль (от центра цели)
    public double speed;         // км/с, относительная
    public double angleDeg;      // к горизонту, 90 = отвесно
    public double energyJ;
    public double tntMegatons;
    public double craterKm;      // конечный диаметр, 0 если поверхности нет
    public double fireballKm;    // радиус огненного шара (оценка)
    public double bindingRatio;  // E / U_связи цели
    public string regime;
}

public static class CollisionSystem
{
    const double SafetyFraction = 0.05;  // доля от динамического времени / r/v
    const double MinStep = 0.5;          // с
    const double CrustDensity = 2700.0;  // кг/м³ для кратерного скейлинга

    // Время (с) до касания сфер при прямолинейном движении; +inf, если не встретятся.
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
        return c / (-bb + Math.Sqrt(disc));   // устойчивая форма корня
    }

    // Выбирает безопасный шаг и, если контакт случится внутри шага, укорачивает шаг до касания.
    public static double PlanStep(CelestialBody[] b, double dtWanted, out int ci, out int cj)
    {
        int n = b.Length;
        double dt = dtWanted;

        // 1) ограничение шага вблизи ударников
        for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
            {
                if (b[i].kind != BodyKind.Impactor && b[j].kind != BodyKind.Impactor) continue;
                double r = (b[j].position - b[i].position).Magnitude;
                double v = (b[j].velocity - b[i].velocity).Magnitude;
                double tDyn = Math.Sqrt(r * r * r / (Constants.G * (b[i].mass + b[j].mass)));
                double lim = SafetyFraction * Math.Min(tDyn, r / Math.Max(v, 1e-9));
                dt = Math.Min(dt, Math.Max(lim, MinStep));
            }

        // 2) ближайший контакт внутри этого шага
        ci = cj = -1;
        double best = dt;
        for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
            {
                double tc = ContactTime(b[i], b[j]);
                if (tc <= best) { best = tc; ci = i; cj = j; }
            }
        return ci >= 0 ? best : dt;
    }

    // Для автозамедления и HUD: время до ближайшего удара с участием ударника.
    public static double TimeToNextImpact(CelestialBody[] b)
    {
        double best = double.PositiveInfinity;
        for (int i = 0; i < b.Length; i++)
            for (int j = i + 1; j < b.Length; j++)
            {
                if (b[i].kind != BodyKind.Impactor && b[j].kind != BodyKind.Impactor) continue;
                best = Math.Min(best, ContactTime(b[i], b[j]));
            }
        return best;
    }

    // Применяет результат столкновения (пока всегда слияние). Проигравшее тело помечается alive = false.
    public static ImpactEvent Resolve(CelestialBody a, CelestialBody b)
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

        // Кратер (Collins et al. 2005): переходный диаметр -> конечный
        double craterKm = 0;
        if (t.IsSolid && E > 0)
        {
            double g = Constants.GSI * t.mass / (Rm * Rm);
            double L = 2.0 * p.radius * 1e3;
            double Dtc = 1.161 * Math.Pow(p.Density / CrustDensity, 1.0 / 3.0)
                       * Math.Pow(L, 0.78) * Math.Pow(v, 0.44) * Math.Pow(g, -0.22)
                       * Math.Pow(sinTheta, 1.0 / 3.0);
            double Dc = 3200.0 * 9.81 / g;   // переход простой -> сложный кратер
            double Df = 1.25 * Dtc < Dc ? 1.25 * Dtc : 1.17 * Math.Pow(Dtc, 1.13) / Math.Pow(Dc, 0.13);
            craterKm = Math.Min(Df, 1.8 * Rm) / 1e3;
        }

        double tntMt = E / 4.184e15;
        double fireKm = 0.05 * Math.Pow(tntMt * 1000.0, 0.4);   // ~50 м * (кт)^0.4

        string regime;
        if (E > U) regime = "Катастрофическое разрушение (пока упрощено до слияния)";
        else if (p.mass / t.mass > 0.01) regime = "Гигантский удар (пока упрощено до слияния)";
        else if (t.IsSolid) regime = "Кратерообразование";
        else regime = "Поглощение газовым телом / звездой";

        var ev = new ImpactEvent
        {
            target = t, projectile = p,
            point = t.position + n * t.radius, normal = n,
            speed = speed, angleDeg = Math.Asin(sinTheta) * 180.0 / Math.PI,
            energyJ = E, tntMegatons = tntMt,
            craterKm = craterKm, fireballKm = fireKm,
            bindingRatio = E / U, regime = regime
        };

        // Идеально неупругое слияние: импульс, масса и объём сохраняются
        double M = t.mass + p.mass;
        t.velocity = (t.velocity * t.mass + p.velocity * p.mass) / M;
        t.position = (t.position * t.mass + p.position * p.mass) / M;
        t.radius = Math.Pow(t.radius * t.radius * t.radius + p.radius * p.radius * p.radius, 1.0 / 3.0);
        t.mass = M;
        p.alive = false;
        return ev;
    }
}