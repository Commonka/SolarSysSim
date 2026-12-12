using UnityEngine;

public class PlanetVisuals : MonoBehaviour
{
    [System.Serializable]
    public class Entry
    {
        public string bodyName;
        public Material material;
        public int segments = 96;
        public float axialTilt = 0f;
        public float oblateness = 0f;
        public bool ring = false;
        public float ringInner = 1.2f, ringOuter = 2.3f;
        public Material ringMaterial;

        // Текстуры: назначаются в материал в рантайме, .mat трогать не нужно
        public Texture2D mainMap;
        public Texture2D normalMap;
        [Range(0f, 3f)] public float bumpStrength = 1f;
        public Color tintColor = Color.white;
        [Range(-0.5f, 0.5f)] public float lonOffset = 0f;
        [Range(0f, 2f)] public float rimIntensity = 0f;
        public Color rimColor = new Color(0.4f, 0.6f, 1f, 1f);

        [Header("Живая атмосфера (газовые гиганты: Юпитер, Сатурн, Уран, Нептун, Венера)")]
        public bool livelyAtmosphere = true;      // течение поясов, вихри, шторм (шейдер SolarSys/GasGiant)
        public bool proceduralStorm = true;       // выключите, если шторм уже нарисован на текстуре
        [Range(0f, 6f)] public float flowSpeed = 1f;   // множитель скорости течения (0 = как 1)
        public bool ringShadowOnPlanet = true;         // тень колец на планете (Сатурн)
        [Range(0f, 1f)] public float ringShadowStrength = 0.6f;
    }

    public SimulationManager sim;
    public Entry[] entries;
    bool built;

    void Update()
    {
        if (built || sim == null || sim.Bodies == null) return;
        if (sim.Bodies[0].visual == null) return;

        foreach (var b in sim.Bodies)
        {
            // Trim() чинит 'Neptune ' с пробелом в сцене без её правки
            var e = System.Array.Find(entries, x => x != null && x.bodyName != null && x.bodyName.Trim() == b.name);
            if (e == null || b.visual == null) continue;

            var mf = b.visual.GetComponent<MeshFilter>();
            int seg = e.segments > 0 ? e.segments : 96;
            if (mf != null) mf.sharedMesh = PlanetMesh.Sphere(seg);

            var r = b.visual.GetComponent<MeshRenderer>();
            if (r != null && e.material != null)
            {
                // instance, чтобы не мутировать .mat-ассет в Play Mode
                var inst = new Material(e.material);

                if (e.mainMap != null) inst.SetTexture("_MainMap", e.mainMap);
                if (e.normalMap != null) inst.SetTexture("_NormalMap", e.normalMap);
                inst.SetFloat("_BumpStrength", e.bumpStrength);
                inst.SetColor("_Tint", e.tintColor);
                inst.SetFloat("_LonOffset", e.lonOffset);
                inst.SetFloat("_RimIntensity", e.rimIntensity);
                inst.SetColor("_RimColor", e.rimColor);

                var gas = e.livelyAtmosphere ? BuildGas(b, e, inst) : null;
                if (gas != null) { r.sharedMaterial = gas; Destroy(inst); }
                else r.sharedMaterial = inst;
            }

            // Сплюснутость хранится в теле: SimulationManager применяет её каждый кадр вместе с масштабом
            b.flatten = Mathf.Clamp01(e.oblateness);
            b.visual.localRotation = Quaternion.Euler(e.axialTilt, 0, 0);

            if (e.ring && e.ringMaterial != null)
            {
                // SimulationManager мог уже повесить своё кольцо (PlanetFX): оставляем только кольцо из этой записи
                var mine = b.visual.Find("Rings");
                if (mine != null) Destroy(mine.gameObject);

                var ring = new GameObject(b.name + "Ring");
                ring.transform.SetParent(b.visual, false);
                ring.transform.localScale = Vector3.one * 0.5f;
                ring.AddComponent<MeshFilter>().sharedMesh = PlanetMesh.Ring(e.ringInner, e.ringOuter);
                ring.AddComponent<MeshRenderer>().sharedMaterial = e.ringMaterial;
            }
        }
        built = true;
    }

    // Материал газового гиганта: тот же рисунок, но с течением поясов, вихрями и штормом.
    // Возвращает null, если тело не газовый гигант или нет шейдера (тогда остаётся материал из записи).
    Material BuildGas(CelestialBody b, Entry e, Material source)
    {
        var look = PlanetLooks.Get(b.name);
        if (look.kind != LookKind.Gas) return null;

        Texture2D tex = e.mainMap;
        if (tex == null && source.HasProperty("_MainMap")) tex = source.GetTexture("_MainMap") as Texture2D;

        var skin = new PlanetSkin { key = b.name, albedo = tex, tint = e.tintColor, lonOffset = e.lonOffset };
        var gm = PlanetFX.BuildMaterial(skin, b, null, out var lk);
        if (gm == null || gm.shader == null || gm.shader.name != "SolarSys/GasGiant") return null;

        float flow = e.flowSpeed > 0.001f ? e.flowSpeed : 1f;
        gm.SetFloat("_JetSpeed", lk.jetSpeed * flow);
        gm.SetFloat("_Warp", lk.warp * flow);
        gm.SetFloat("_StormOn", (lk.storm && e.proceduralStorm) ? 1f : 0f);
        gm.SetFloat("_RingOn", (e.ring && e.ringShadowOnPlanet) ? 1f : 0f);   // тень колец на планете (кольца рисует Ring.shader)
        gm.SetFloat("_RingShadow", e.ringShadowStrength > 0.001f ? e.ringShadowStrength : 0.6f);
        gm.SetFloat("_RingIn", e.ringInner);
        gm.SetFloat("_RingOut", e.ringOuter);
        Debug.Log($"PlanetVisuals: {b.name} -> SolarSys/GasGiant (шторм: {(lk.storm && e.proceduralStorm)})");
        return gm;
    }
}