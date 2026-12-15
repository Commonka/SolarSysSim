using System;
using System.Collections.Generic;
using UnityEngine;

// Температура планет зависит от звезды (физически): T ∝ (L / d²)^(1/4), L ∝ R² · T⁴.
// Базовые температуры планет заданы для нынешнего Солнца (5772 К, 695 700 км) на их реальных орбитах,
// поэтому в начальном состоянии всё остаётся как в реальности: Земля 288 К, Венера 737 К и т. д.
// Меняете температуру или радиус Солнца (или несколько звёзд) - планеты нагреваются/остывают.
// Если вы вручную поменяли температуру планеты в карточке тела, ваша поправка сохраняется как множитель.
// Не учтены: внутренний нагрев газовых гигантов и изменение парникового эффекта.
// Создаётся автоматически (см. EffectsBootstrap).
[DefaultExecutionOrder(95)]
public class PlanetThermal : MonoBehaviour
{
    public SimulationManager sim;
    public bool active = true;                         // тумблер из HUD
    [Range(0f, 2f)] public float strength = 1f;        // 1 = физичная зависимость, 0 = температуры не меняются

    struct Ref { public double tBase, au; }

    // Средняя температура поверхности (у газовых гигантов уровень 1 бар) и номинальная большая полуось
    static readonly Dictionary<string, Ref> table = new Dictionary<string, Ref>(StringComparer.OrdinalIgnoreCase)
    {
        ["Mercury"] = new Ref { tBase = 440, au = 0.387 },
        ["Venus"] = new Ref { tBase = 737, au = 0.723 },
        ["Earth"] = new Ref { tBase = 288, au = 1.000 },
        ["Moon"] = new Ref { tBase = 250, au = 1.000 },
        ["Mars"] = new Ref { tBase = 210, au = 1.524 },
        ["Jupiter"] = new Ref { tBase = 165, au = 5.203 },
        ["Saturn"] = new Ref { tBase = 134, au = 9.537 },
        ["Uranus"] = new Ref { tBase = 76, au = 19.19 },
        ["Neptune"] = new Ref { tBase = 72, au = 30.07 },
    };

    class State
    {
        public double lastSet, lastModel, userScale = 1, glowT;
        public bool glowOn;
    }

    const double SunRadiusKm = 695700.0, SunTempK = 5772.0;
    readonly Dictionary<CelestialBody, State> states = new Dictionary<CelestialBody, State>();
    readonly List<CelestialBody> stars = new List<CelestialBody>();
    int lastVersion = -1;
    float timer;

    void Update()
    {
        if (sim == null || sim.Bodies == null || !active) return;
        timer -= Time.unscaledDeltaTime;
        if (timer > 0f) return;
        timer = 0.1f;

        if (lastVersion != sim.Version) { lastVersion = sim.Version; Prune(); }

        stars.Clear();
        foreach (var b in sim.Bodies)
            if (b != null && b.alive && (b.kind == BodyKind.Star || b.isStar)) stars.Add(b);
        if (stars.Count == 0) return;

        foreach (var b in sim.Bodies)
        {
            if (b == null || !b.alive || b.kind == BodyKind.Star || b.isStar) continue;
            if (!table.TryGetValue(b.name, out var r)) continue;     // только тела Солнечной системы

            // относительный поток излучения: 1 = как от настоящего Солнца на номинальной орбите
            double flux = 0;
            foreach (var s in stars)
            {
                double dAU = Math.Max((b.position - s.position).Magnitude / Constants.AU, 1e-6);
                double rr = s.radius / SunRadiusKm, tt = s.temperature / SunTempK;
                flux += rr * rr * tt * tt * tt * tt / (dAU * dAU);
            }
            double ratio = flux * r.au * r.au;
            double model = Math.Max(3.0, r.tBase * Math.Pow(Math.Max(ratio, 1e-30), 0.25 * strength));

            if (!states.TryGetValue(b, out var st))
            {
                st = new State { lastModel = model, lastSet = model };
                states[b] = st;
                b.temperature = model;
                UpdateGlow(b, st, model);
                continue;
            }

            // температуру изменили вручную: запоминаем поправку как множитель к модели
            if (Math.Abs(b.temperature - st.lastSet) > 0.003 * st.lastSet + 0.01)
                st.userScale = b.temperature / Math.Max(st.lastModel, 1e-6);

            double t = Math.Max(3.0, model * st.userScale);
            st.lastModel = model;
            st.lastSet = t;
            b.temperature = t;
            UpdateGlow(b, st, t);
        }
    }

    void Prune()
    {
        var alive = new HashSet<CelestialBody>(sim.Bodies);
        var dead = new List<CelestialBody>();
        foreach (var k in states.Keys) if (!alive.Contains(k)) dead.Add(k);
        foreach (var k in dead) states.Remove(k);
    }

    // Раскалённые планеты светятся: Земля через _HeatGlow, остальные через _EmissionColor (sim.ApplyThermal)
    void UpdateGlow(CelestialBody b, State st, double t)
    {
        if (b.visual == null) return;
        float k = Mathf.Clamp01((float)(t - 700.0) / 1800f);
        bool on = k > 0f;
        if (!on && !st.glowOn) return;
        if (on && st.glowOn && Math.Abs(t - st.glowT) < 0.02 * t) return;

        var rend = b.visual.GetComponent<MeshRenderer>();
        if (rend == null) return;
        var m = rend.material;
        if (m.HasProperty("_HeatGlow"))
            m.SetColor("_HeatGlow", Blackbody.FromKelvin((float)t) * (k * k * 3f));
        else
            sim.ApplyThermal(b);

        st.glowOn = on;
        st.glowT = t;
    }
}