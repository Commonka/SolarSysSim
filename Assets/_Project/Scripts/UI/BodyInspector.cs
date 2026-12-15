using UnityEngine;
using UnityEngine.InputSystem;

public class BodyInspector : MonoBehaviour
{
    public SimulationManager sim;
    public CelestialBody Selected { get; private set; }

    struct Preset { public string label; public double mass, radius, temp; public Color color; public bool star; public string skin; }
    static readonly Preset[] presets =
    {
        new Preset { label = "Rocky planet", mass = Constants.EarthMass, radius = 6371,   temp = 288,  color = new Color(0.45f, 0.75f, 0.55f),skin = "Mercury" },
        new Preset { label = "Gas giant",   mass = 1.898e27,            radius = 69911,  temp = 165,  color = new Color(0.85f, 0.65f, 0.45f),skin = "Saturn" },
        new Preset { label = "Asteroid",         mass = 1.5e20,              radius = 250,    temp = 170,  color = new Color(0.60f, 0.58f, 0.55f),skin = "Moon" },
        new Preset { label = "Star",           mass = Constants.SunMass * 0.8, radius = 600000, temp = 4500, color = Color.white, star = true },
    };
    static readonly string[] presetNames = { "Rocky planet", "Gas giant", "Asteroid", "Star" };

    // Параметры создания тела: теперь ими управляет HudController (вкладка «Добавить»)
    public int presetIndex;
    public bool throwMode;
    public float spawnLog = 5f, orbitFactor = 1f, throwSpeed = 15f;
    int counter = 1;

    public bool showSelectionRing = false;   // голубое кольцо и подпись вокруг выбранного тела (выключено)

    public static string[] PresetNames => presetNames;
    public static int PresetCount => presets.Length;

    Texture2D ring;
    GUIStyle centered;
    Camera cam;

    void Start()
    {
        if (sim == null) sim = GetComponent<SimulationManager>();
        ring = MakeRing();
    }

    static float Scale() => Mathf.Max(0.5f, Screen.height / 1080f);

    // ===================== Ввод =====================
    void Update()
    {
        if (sim == null || sim.Bodies == null) return;
        if (cam == null) cam = sim.spaceCamera.GetComponent<Camera>();

        if (Selected != null && System.Array.IndexOf(sim.Bodies, Selected) < 0) Selected = null;
        OrbitRenderer.Highlight = Selected;

        var mouse = Mouse.current; var kb = Keyboard.current;
        if (mouse == null || kb == null) return;

        Vector2 mp = mouse.position.ReadValue();
        if (mouse.leftButton.wasPressedThisFrame && !HudController.PointerOverUI) Pick(mp);
        if (kb.nKey.wasPressedThisFrame) Spawn();
        if (kb.deleteKey.wasPressedThisFrame) DeleteSelected();
    }

    float ScreenRadiusPx(CelestialBody b)
    {
        float dist = Mathf.Max(b.visual.position.magnitude, 1e-4f);
        float rUnits = (float)(b.radius * 0.001);
        float k = Screen.height * 0.5f / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        return rUnits / dist * k;
    }

    void Pick(Vector2 mouse)
    {
        CelestialBody best = null; float bestZ = float.MaxValue;
        foreach (var b in sim.Bodies)
        {
            if (b.visual == null) continue;
            Vector3 sp = cam.WorldToScreenPoint(b.visual.position);
            if (sp.z <= 0f) continue;
            float tol = Mathf.Max(ScreenRadiusPx(b), 16f);
            if (Vector2.Distance(mouse, sp) <= tol && sp.z < bestZ) { bestZ = sp.z; best = b; }
        }
        Selected = best;   // клик в пустоту снимает выделение
    }

    // ===================== API для HudController =====================
    public void Select(CelestialBody b) { Selected = b; }
    public void SpawnNow() { Spawn(); }
    public void DeleteSelectedBody() { DeleteSelected(); }

    // ===================== Создание / удаление =====================
    void Spawn()
    {
        var p = presets[presetIndex];
        Vector3 f = sim.spaceCamera.transform.forward;
        Vector3d fwd = new Vector3d(f.x, f.y, f.z);
        double dist = System.Math.Pow(10, spawnLog);
        Vector3d pos = sim.spaceCamera.position + fwd * dist;

        var b = new CelestialBody($"{p.label} {counter++}", p.mass, p.radius, pos, Vector3d.zero)
        {
            skin = p.skin,
            color = Color.Lerp(p.color, Color.HSVToRGB(Random.value, 0.5f, 0.9f), p.star ? 0f : 0.35f),
            temperature = p.temp,
            isStar = p.star,
            isUser = true,
            recolor = p.star,
            kind = p.star ? BodyKind.Star : BodyKind.Planet,
            rotationPeriod = 10 * 3600.0,
            axialTilt = Random.Range(0f, 30f)
        };

        if (throwMode)
        {
            Vector3d baseV = sim.FollowIndex >= 0 ? sim.Bodies[sim.FollowIndex].velocity : Vector3d.zero;
            b.velocity = baseV + fwd * throwSpeed;
        }
        else
        {
            var pr = sim.FindPrimary(pos, p.mass, null);
            Vector3d rel = pos - pr.position;
            Vector3d tang = Vector3d.Cross(rel, new Vector3d(0, 1, 0)).Normalized;   // против часовой, как у планет
            if (tang.SqrMagnitude < 0.5) tang = new Vector3d(1, 0, 0);
            double vc = System.Math.Sqrt(Constants.G * (pr.mass + p.mass) / rel.Magnitude);
            b.velocity = pr.velocity + tang * (vc * orbitFactor);
        }

        sim.AddBody(b);
        Selected = b;
    }

    void DeleteSelected()
    {
        if (Selected == null || Selected == sim.Bodies[0]) return;
        sim.RemoveBody(Selected);
        Selected = null;
    }

    // ===================== GUI: только кольцо выделения (панели теперь в HudController) =====================
    void OnGUI()
    {
        if (sim == null || sim.Bodies == null || cam == null) return;
        float s = Scale();
        GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
        if (showSelectionRing) DrawSelectionRing(s);
    }

    public static string FormatMass(double m)
    {
        if (m >= 0.1 * Constants.SunMass) return $"{m / Constants.SunMass:G3} solar masses";
        if (m >= 0.01 * Constants.EarthMass) return $"{m / Constants.EarthMass:G3} Earth masses";
        return $"{m:E2} kg";
    }

    void DrawSelectionRing(float s)
    {
        if (Selected == null || Selected.visual == null || Event.current.type != EventType.Repaint) return;
        Vector3 sp = cam.WorldToScreenPoint(Selected.visual.position);
        if (sp.z <= 0f) return;

        if (centered == null) centered = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter };
        float R = Mathf.Min(Mathf.Max(ScreenRadiusPx(Selected), 12f) + 10f, Screen.height);
        float gx = sp.x / s, gy = (Screen.height - sp.y) / s, rv = R / s;

        var old = GUI.color;
        GUI.color = new Color(0.3f, 0.9f, 1f, 0.9f);
        GUI.DrawTexture(new Rect(gx - rv, gy - rv, rv * 2, rv * 2), ring);
        GUI.color = old;
        GUI.Label(new Rect(gx - 80, gy + rv + 2, 160, 22), Selected.name, centered);
    }

    static Texture2D MakeRing()
    {
        const int N = 128;
        var t = new Texture2D(N, N, TextureFormat.RGBA32, false);
        var px = new Color[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                px[y * N + x] = new Color(1, 1, 1, Mathf.Clamp01(1f - Mathf.Abs(r - 0.94f) / 0.03f));
            }
        t.SetPixels(px);
        t.filterMode = FilterMode.Bilinear;
        t.Apply();
        return t;
    }
}