using System.Collections.Generic;
using UnityEngine;

public enum LookKind { Rocky, Gas }

// Внешний вид планеты: какой шейдер и с какими параметрами
public class PlanetLook
{
    public LookKind kind = LookKind.Rocky;

    // каменные тела
    public float rough = 0.7f, bump = 1.5f, detail = 0.35f;

    // общее
    public Color haze = Color.black;
    public float hazeStrength = 0f;

    // газовые гиганты
    public bool useTexture = true;
    public Color colA = new Color(0.82f, 0.72f, 0.58f), colB = new Color(0.55f, 0.38f, 0.27f);
    public float jetSpeed = 0.012f, jetBands = 7f, flowCycle = 40f, warp = 0.012f, warpScale = 9f, limb = 0.5f, ovals = 0f;
    public bool storm;
    public float shear = 0f, chevron = 0f, cloudDetail = 0f, detailScale = 6f, detailSpeed = 0.02f;
    public float stormLon = 0.3f, stormLatDeg = -22f, stormW = 0.13f, stormH = 0.085f, stormSwirl = 3f;
    public Color stormColor = new Color(0.78f, 0.30f, 0.18f);
    public bool rings;
    public float ringIn = 1.24f, ringOut = 2.27f;
    public Color ringTint = Color.white;
}

public static class PlanetLooks
{
    static readonly PlanetLook fallback = new PlanetLook { rough = 0.6f, bump = 1.2f, detail = 0.3f };

    static readonly Dictionary<string, PlanetLook> table = new Dictionary<string, PlanetLook>(System.StringComparer.OrdinalIgnoreCase)
    {
        ["Mercury"] = new PlanetLook { rough = 0.85f, bump = 2.2f, detail = 0.55f },
        ["Moon"] = new PlanetLook { rough = 0.90f, bump = 2.5f, detail = 0.50f },
        ["Mars"] = new PlanetLook { rough = 0.70f, bump = 1.5f, detail = 0.35f, haze = new Color(0.90f, 0.55f, 0.35f), hazeStrength = 0.25f },

        ["Venus"] = new PlanetLook
        {
            kind = LookKind.Gas,
            jetSpeed = 0.02f,
            jetBands = 2f,
            flowCycle = 30f,
            warp = 0.01f,
            warpScale = 6f,
            limb = 0.3f,
            haze = new Color(0.95f, 0.80f, 0.50f),
            hazeStrength = 0.7f,
            chevron = 0.9f,
            cloudDetail = 0.38f,
            detailScale = 4.5f,
            detailSpeed = 0.035f
        },
        ["Jupiter"] = new PlanetLook
        {
            kind = LookKind.Gas,
            jetSpeed = 0.04f,
            jetBands = 9f,
            flowCycle = 30f,
            warp = 0.035f,
            warpScale = 9f,
            limb = 0.5f,
            haze = new Color(0.80f, 0.70f, 0.55f),
            hazeStrength = 0.25f,
            ovals = 0.5f,
            shear = 0.05f,
            cloudDetail = 0.14f,
            detailScale = 9f,
            detailSpeed = 0.012f,
            storm = true,
            stormLon = 0.30f,
            stormLatDeg = -22f,
            stormW = 0.13f,
            stormH = 0.085f,
            stormSwirl = 3.0f,
            stormColor = new Color(0.78f, 0.30f, 0.18f)
        },
        ["Saturn"] = new PlanetLook
        {
            kind = LookKind.Gas,
            jetSpeed = 0.015f,
            jetBands = 6f,
            flowCycle = 45f,
            warp = 0.008f,
            warpScale = 8f,
            limb = 0.5f,
            haze = new Color(0.85f, 0.78f, 0.60f),
            hazeStrength = 0.3f,
            ovals = 0f,
            shear = 0.02f,
            cloudDetail = 0.08f,
            detailScale = 8f,
            detailSpeed = 0.01f,
            storm = true,
            stormLon = 0.65f,
            stormLatDeg = 38f,
            stormW = 0.10f,
            stormH = 0.06f,
            stormSwirl = 2.2f,
            stormColor = new Color(0.92f, 0.90f, 0.82f),
            rings = true,
            ringIn = 1.24f,
            ringOut = 2.27f,
            ringTint = Color.white
        },
        ["Uranus"] = new PlanetLook
        {
            kind = LookKind.Gas,
            jetSpeed = 0.006f,
            jetBands = 3f,
            flowCycle = 60f,
            warp = 0.004f,
            warpScale = 6f,
            limb = 0.6f,
            haze = new Color(0.55f, 0.85f, 0.90f),
            hazeStrength = 0.5f
        },
        ["Neptune"] = new PlanetLook
        {
            kind = LookKind.Gas,
            jetSpeed = 0.014f,
            jetBands = 5f,
            flowCycle = 35f,
            warp = 0.010f,
            warpScale = 8f,
            limb = 0.6f,
            haze = new Color(0.35f, 0.50f, 0.95f),
            hazeStrength = 0.4f,
            ovals = 0f,
            storm = true,
            stormLon = 0.55f,
            stormLatDeg = -20f,
            stormW = 0.12f,
            stormH = 0.07f,
            stormSwirl = 2.8f,
            stormColor = new Color(0.05f, 0.10f, 0.30f)
        }
    };

    public static PlanetLook Get(string key) => key != null && table.TryGetValue(key, out var l) ? l : fallback;
}

public static class PlanetFX
{
    // Материал планеты по её текстуре и «внешнему виду»
    public static Material BuildMaterial(PlanetSkin s, CelestialBody b, Shader surfaceOverride, out PlanetLook look)
    {
        string key = string.IsNullOrEmpty(b.skin) ? b.name : b.skin;
        look = PlanetLooks.Get(key);

        Shader sh = null;
        bool gas = look.kind == LookKind.Gas;
        if (gas)
        {
            sh = Shader.Find("SolarSys/GasGiant");
            if (sh == null) { Debug.LogWarning("Шейдер SolarSys/GasGiant не найден: используется обычная поверхность."); gas = false; }
        }
        if (!gas) sh = surfaceOverride != null ? surfaceOverride : Shader.Find("SolarSys/PlanetSurface");
        if (sh == null) { Debug.LogWarning("Шейдер SolarSys/PlanetSurface не найден: текстуры тел не применены."); return null; }

        var m = new Material(sh);
        Color tint = (s.tint.r + s.tint.g + s.tint.b) < 0.001f ? Color.white : s.tint;
        m.SetTexture("_MainTex", s.albedo);
        m.SetColor("_Tint", tint);
        m.SetFloat("_LonOffset", s.lonOffset);
        m.SetColor("_HazeColor", look.haze);
        m.SetFloat("_HazeStrength", look.hazeStrength);

        if (gas)
        {
            m.SetFloat("_UseTex", look.useTexture && s.albedo != null ? 1f : 0f);
            m.SetColor("_ColA", look.colA);
            m.SetColor("_ColB", look.colB);
            m.SetFloat("_JetSpeed", look.jetSpeed);
            m.SetFloat("_JetBands", look.jetBands);
            m.SetFloat("_FlowCycle", look.flowCycle);
            m.SetFloat("_Warp", look.warp);
            m.SetFloat("_WarpScale", look.warpScale);
            m.SetFloat("_LimbDark", look.limb);
            m.SetFloat("_Ovals", look.ovals);
            m.SetFloat("_Shear", look.shear);
            m.SetFloat("_Chevron", look.chevron);
            m.SetFloat("_CloudDetail", look.cloudDetail);
            m.SetFloat("_DetailScale", look.detailScale);
            m.SetFloat("_DetailSpeed", look.detailSpeed);
            m.SetFloat("_StormOn", look.storm ? 1f : 0f);
            m.SetFloat("_StormLon", look.stormLon);
            m.SetFloat("_StormLat", look.stormLatDeg * Mathf.Deg2Rad);
            m.SetVector("_StormSize", new Vector4(look.stormW, look.stormH, 0f, 0f));
            m.SetFloat("_StormSwirl", look.stormSwirl);
            m.SetColor("_StormColor", look.stormColor);
            m.SetFloat("_RingOn", look.rings ? 1f : 0f);
            m.SetFloat("_RingIn", look.ringIn);
            m.SetFloat("_RingOut", look.ringOut);
        }
        else
        {
            m.SetFloat("_Rough", look.rough);
            m.SetFloat("_BumpStrength", look.bump);
            m.SetFloat("_DetailStrength", look.detail);
        }
        return m;
    }

    // Плоское кольцо в экваториальной плоскости, единица длины = диаметр планеты (радиус планеты = 0.5)
    public static Mesh BuildRingMesh(float rIn, float rOut, int seg = 360)
    {
        var v = new Vector3[(seg + 1) * 2];
        var n = new Vector3[v.Length];
        var tris = new int[seg * 6];
        for (int i = 0; i <= seg; i++)
        {
            float a = i * 2f * Mathf.PI / seg;
            var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            v[i * 2] = d * (0.5f * rIn);
            v[i * 2 + 1] = d * (0.5f * rOut);
            n[i * 2] = n[i * 2 + 1] = Vector3.up;
        }
        for (int i = 0; i < seg; i++)
        {
            int a = i * 2, b = a + 1, c = a + 2, d = a + 3;
            int t = i * 6;
            tris[t] = a; tris[t + 1] = b; tris[t + 2] = c;
            tris[t + 3] = c; tris[t + 4] = b; tris[t + 5] = d;
        }
        var m = new Mesh { name = "PlanetRing" };
        m.SetVertices(v);
        m.SetNormals(n);
        m.SetTriangles(tris, 0);
        m.RecalculateBounds();
        return m;
    }

    public static void AttachRings(Transform vis, PlanetLook look)
    {
        var sh = Shader.Find("SolarSys/PlanetRing");
        if (sh == null) { Debug.LogWarning("Шейдер SolarSys/PlanetRing не найден: кольца не созданы."); return; }
        var go = new GameObject("Rings");
        go.transform.SetParent(vis, false);
        go.AddComponent<MeshFilter>().sharedMesh = BuildRingMesh(look.ringIn, look.ringOut);
        var r = go.AddComponent<MeshRenderer>();
        var m = new Material(sh);
        m.SetColor("_Tint", look.ringTint);
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
    }
}