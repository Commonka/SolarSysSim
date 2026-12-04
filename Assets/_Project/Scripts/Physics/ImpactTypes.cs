using UnityEngine;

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

public struct ImpactorPreset
{
    public string name;
    public double radiusKm, density, speedKmS;
    public Color color;

    public static readonly ImpactorPreset[] All =
    {
        new ImpactorPreset { name = "Метеорит 50 м",         radiusKm = 0.025,  density = 3000, speedKmS = 18, color = new Color(0.4f,0.4f,0.4f) },
        new ImpactorPreset { name = "Астероид 1 км",          radiusKm = 0.5,    density = 2700, speedKmS = 20, color = new Color(0.45f,0.42f,0.4f) },
        new ImpactorPreset { name = "Чиксулуб (10 км)",       radiusKm = 5,      density = 2600, speedKmS = 20, color = new Color(0.35f,0.33f,0.32f) },
        new ImpactorPreset { name = "Комета 5 км",            radiusKm = 2.5,    density = 600,  speedKmS = 50, color = new Color(0.8f,0.85f,0.9f) },
        new ImpactorPreset { name = "Тело размером с Луну",   radiusKm = 1737.4, density = 3344, speedKmS = 12, color = new Color(0.7f,0.7f,0.7f) },
        new ImpactorPreset { name = "Тейя (размер Марса)",    radiusKm = 3389.5, density = 3934, speedKmS = 4,  color = new Color(0.8f,0.4f,0.25f) },
        new ImpactorPreset { name = "Полу-Земля (R 3200 км)", radiusKm = 3200,  density = 4500, speedKmS = 6, color = new Color(0.55f,0.45f,0.35f) },
        new ImpactorPreset { name = "Земля-близнец (R 6371)", radiusKm = 6371,  density = 5514, speedKmS = 6, color = new Color(0.45f,0.6f,0.45f) },
    };
}