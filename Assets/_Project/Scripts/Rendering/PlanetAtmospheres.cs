using System.Collections.Generic;
using UnityEngine;

// Свечение лимба для всех планет. Использует ваш AtmosphereShell + SolarSys/Atmosphere.
// Высоты шкал преувеличены, плотность подгоняется автоматически под яркость Земли.
[DefaultExecutionOrder(90)]
public class PlanetAtmospheres : MonoBehaviour
{
    public SimulationManager sim;
    public bool show = true;
    [Range(0f, 3f)] public float globalStrength = 1f;

    [System.Serializable]
    public class Preset
    {
        public string body;
        public float scaleHeight;      // шкала высоты Рэлея, ед. (1 ед. = 1000 км); оболочка = 7 шкал
        public Vector3 betaR;          // цвет рассеяния (у Земли 5.5/13/22.4)
        public Color mieColor = Color.white;
        public float mieScale = 0.4f;
        [Range(0f, 0.99f)] public float mieG = 0.76f;
        public float strength = 1f;    // яркость лимба относительно Земли
        public float sunIntensity = 5f;
        [Range(0f, 1f)] public float extinction = 0.8f;
    }

    public Preset[] presets =
    {
        new Preset { body = "Venus",   scaleHeight = 0.050f, betaR = new Vector3(14f, 11f, 7f),  mieColor = new Color(1.00f, 0.90f, 0.60f), mieScale = 1.2f, mieG = 0.60f, strength = 1.6f,  sunIntensity = 6f, extinction = 0.95f },
        new Preset { body = "Mars",    scaleHeight = 0.020f, betaR = new Vector3(7f, 11f, 17f),  mieColor = new Color(1.00f, 0.72f, 0.50f), mieScale = 0.6f, mieG = 0.70f, strength = 0.2f,  sunIntensity = 5f, extinction = 0.3f },
        new Preset { body = "Jupiter", scaleHeight = 0.350f, betaR = new Vector3(10f, 14f, 20f), mieColor = new Color(0.95f, 0.82f, 0.65f), mieScale = 0.6f, mieG = 0.70f, strength = 0.9f,  sunIntensity = 5f, extinction = 0.8f },
        new Preset { body = "Saturn",  scaleHeight = 0.300f, betaR = new Vector3(9f, 12f, 17f),  mieColor = new Color(0.95f, 0.85f, 0.60f), mieScale = 0.6f, mieG = 0.70f, strength = 0.7f,  sunIntensity = 5f, extinction = 0.75f },
        new Preset { body = "Uranus",  scaleHeight = 0.150f, betaR = new Vector3(5f, 17f, 22f),  mieColor = new Color(0.70f, 0.95f, 1.00f), mieScale = 0.3f, mieG = 0.60f, strength = 1.4f,  sunIntensity = 5f, extinction = 0.85f },
        new Preset { body = "Neptune", scaleHeight = 0.150f, betaR = new Vector3(3f, 9f, 28f),   mieColor = new Color(0.60f, 0.75f, 1.00f), mieScale = 0.3f, mieG = 0.60f, strength = 1.5f,  sunIntensity = 5f, extinction = 0.85f },
    };

    const float EarthRefColumn = 0.2524f;   // sqrt(6.371 * 0.010)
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