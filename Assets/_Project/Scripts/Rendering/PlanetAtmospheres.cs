using System.Collections.Generic;
using UnityEngine;

// Рэлеевское/Ми-свечение лимба для всех планет, не только для Земли.
// Использует ваш AtmosphereShell + шейдер SolarSys/Atmosphere, у каждой планеты свой цвет и толщина.
// Высоты шкал здесь ПРЕУВЕЛИЧЕНЫ (иначе у газовых гигантов атмосфера была бы тоньше пикселя),
// а плотность подгоняется автоматически, чтобы яркость лимба была сопоставима с Землёй.
[DefaultExecutionOrder(90)]
public class PlanetAtmospheres : MonoBehaviour
{
    public SimulationManager sim;
    public bool show = true;                          // тумблер из HUD
    [Range(0f, 3f)] public float globalStrength = 1f; // общий множитель яркости

    [System.Serializable]
    public class Preset
    {
        public string body;
        [Tooltip("Шкала высоты Рэлея, ед. (1 ед. = 1000 км). Толщина оболочки = 7 шкал")]
        public float scaleHeight;
        [Tooltip("Цвет рассеяния Рэлея (коэффициенты R,G,B; у Земли 5.5/13/22.4). Чем больше канал, тем сильнее он рассеивается")]
        public Vector3 betaR;
        [Tooltip("Цвет дымки Ми (пыль/облака)")]
        public Color mieColor = Color.white;
        public float mieScale = 0.4f;
        [Range(0f, 0.99f)] public float mieG = 0.76f;
        [Tooltip("Яркость лимба относительно Земли")]
        public float strength = 1f;
        public float sunIntensity = 5f;
        [Range(0f, 1f)] public float extinction = 0.8f;
    }

    public Preset[] presets =
    {
        // Венера: плотная жёлтовато-белая сернокислотная дымка
        new Preset { body = "Venus",   scaleHeight = 0.030f, betaR = new Vector3(14f, 11f, 7f),  mieColor = new Color(1.00f, 0.90f, 0.60f), mieScale = 0.5f, mieG = 0.60f, strength = 0.45f, sunIntensity = 4f, extinction = 0.6f },
        // Марс: тонкая, пыльная, холодная голубая кромка + песочная дымка
        new Preset { body = "Mars",    scaleHeight = 0.020f, betaR = new Vector3(7f, 11f, 17f),  mieColor = new Color(1.00f, 0.72f, 0.50f), mieScale = 0.6f, mieG = 0.70f, strength = 0.15f, sunIntensity = 4f, extinction = 0.25f },
        // Газовые и ледяные гиганты
        new Preset { body = "Jupiter", scaleHeight = 0.350f, betaR = new Vector3(10f, 14f, 20f), mieColor = new Color(0.95f, 0.82f, 0.65f), mieScale = 0.4f, mieG = 0.70f, strength = 0.35f, sunIntensity = 4f, extinction = 0.5f },
        new Preset { body = "Saturn",  scaleHeight = 0.300f, betaR = new Vector3(9f, 12f, 17f),  mieColor = new Color(0.95f, 0.85f, 0.60f), mieScale = 0.4f, mieG = 0.70f, strength = 0.3f, sunIntensity = 4f, extinction = 0.5f },
        new Preset { body = "Uranus",  scaleHeight = 0.150f, betaR = new Vector3(5f, 17f, 22f),  mieColor = new Color(0.70f, 0.95f, 1.00f), mieScale = 0.2f, mieG = 0.60f, strength = 0.5f, sunIntensity = 4f, extinction = 0.5f },
        new Preset { body = "Neptune", scaleHeight = 0.150f, betaR = new Vector3(3f, 9f, 28f),   mieColor = new Color(0.60f, 0.75f, 1.00f), mieScale = 0.2f, mieG = 0.60f, strength = 0.5f, sunIntensity = 4f, extinction = 0.5f },
    };

    // Эталон: Земля, sqrt(R * H) = sqrt(6.371 * 0.010)
    const float EarthRefColumn = 0.2524f;
    const double UnitsPerKm = 0.001;

    readonly List<AtmosphereShell> shells = new List<AtmosphereShell>();
    bool built;

    void Update()
    {
        if (!built)
        {
            if (sim == null || sim.Bodies == null) return;
            Build();
            built = true;
        }
        foreach (var s in shells) if (s != null) s.show = show;
    }

    void Build()
    {
        foreach (var p in presets)
        {
            CelestialBody target = null;
            foreach (var b in sim.Bodies) if (b != null && b.name == p.body) { target = b; break; }
            if (target == null) continue;

            float rp = (float)(target.radius * UnitsPerKm);
            // Плотность подгоняется так, чтобы оптическая толща вдоль лимба была как у Земли
            float k = EarthRefColumn / Mathf.Sqrt(rp * p.scaleHeight) * p.strength * globalStrength;

            var go = new GameObject(p.body + "AtmosphereFX");
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AtmosphereShell>();
            s.sim = sim;
            s.bodyName = p.body;
            s.heightKm = p.scaleHeight * 7000f;
            s.heightR = p.scaleHeight;
            s.heightM = p.scaleHeight * 0.25f;
            s.rayleighScale = k;
            s.mieScale = p.mieScale * k;
            s.mieG = p.mieG;
            s.sunIntensity = p.sunIntensity;
            s.extinction = p.extinction;
            s.betaR = p.betaR;
            s.mieColor = p.mieColor;
            shells.Add(s);
        }
    }
}