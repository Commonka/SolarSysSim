using System;
using UnityEngine;
public enum BodyKind { Star, Planet, Moon, Impactor }

[Serializable]
public class CelestialBody
{
    [NonSerialized] public bool shattered;
    public string name;
    public double mass;        // кг
    public double radius;      // км
    public Vector3d position;  // км
    public Vector3d velocity;  // км/с
    public string skin;   // ключ текстуры; если пусто, берётся имя тела

    public double rotationPeriod;
    public double axialTilt;
    public double rotationPhaseDeg;
    public double temperature = 280; // K

    [NonSerialized] public bool isStar;    // светится и освещает остальные тела
    [NonSerialized] public bool isUser;    // создано пользователем
    [NonSerialized] public bool recolor;   // перекрашивать звезду по температуре
    [NonSerialized] public Transform visual;
    [NonSerialized] public Material material;
    [NonSerialized] public float flatten;           // сплюснутость визуала (0..1), задаётся PlanetVisuals
    [NonSerialized] public Vector3d visualOffset;   // сдвиг только визуала (плавное слияние без скачка)
    [NonSerialized] public Color color = Color.white;
    public BodyKind kind = BodyKind.Planet;
    [NonSerialized] public bool alive = true;

    public double Density => mass / (4.0 / 3.0 * Math.PI * Math.Pow(radius * 1000.0, 3));
    public bool IsSolid => Density > 2500.0;

    public CelestialBody(string name, double mass, double radius, Vector3d position, Vector3d velocity)
    {
        this.name = name;
        this.mass = mass;
        this.radius = radius;
        this.position = position;
        this.velocity = velocity;
    }
}