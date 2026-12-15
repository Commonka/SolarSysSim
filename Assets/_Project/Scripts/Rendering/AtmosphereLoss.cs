using UnityEngine;

// Гигантский удар сдувает атмосферу Земли: исчезают голубое свечение лимба, облака и полярные сияния.
// Потеря растёт постепенно (в реальном времени) до целевого значения, которое зависит от энергии удара
// относительно энергии связи Земли (E/U). Тейя и тело размером с Луну сдувают её полностью,
// Чиксулуб и астероиды ничего не меняют.
[DefaultExecutionOrder(96)]
public class AtmosphereLoss : MonoBehaviour
{
    public SimulationManager sim;
    public string bodyName = "Earth";
    public bool enabledLoss = true;

    [Tooltip("За сколько секунд (реального времени) атмосфера полностью исчезает")]
    public float stripSeconds = 20f;
    [Tooltip("lg(E/U): ниже этого ничего не происходит")]
    public float lgNone = -3.5f;
    [Tooltip("lg(E/U): выше этого атмосфера срывается целиком")]
    public float lgAll = -1.5f;

    public float Loss { get; private set; }   // 0..1

    float target;
    CelestialBody body;
    object lastKey;
    float nextFind;
    Material mat;
    AtmosphereShell shell;
    bool applied;
    float baseCloudThr, baseAtmo, baseAurora;
    bool hasBase;

    void Start()
    {
        // Удар, который уже был до запуска компонента, не считаем
        if (sim != null && sim.HasImpact) lastKey = Key(sim.LastImpact);
    }

    static object Key(ImpactEvent e) => (e.target, e.projectile, e.energyJ);

    void Update()
    {
        if (sim == null || sim.Bodies == null) return;

        if (body == null || !body.alive)
        {
            body = null;
            foreach (var b in sim.Bodies) if (b != null && b.name == bodyName) { body = b; break; }
            if (body == null) return;
        }

        if (enabledLoss && sim.HasImpact)
        {
            var ev = sim.LastImpact;
            var key = Key(ev);
            if (!key.Equals(lastKey))
            {
                lastKey = key;
                if (ev.target == body) target = Mathf.Max(target, Target(ev));
            }
        }

        if (Loss < target) Loss = Mathf.Min(target, Loss + Time.unscaledDeltaTime / Mathf.Max(stripSeconds, 0.1f));

        Apply();
    }

    float Target(ImpactEvent ev)
    {
        double ratio = ev.bindingRatio;
        if (ratio <= 0 && ev.energyJ > 0)
        {
            const double G = 6.674e-11;
            double M = ev.target.mass, R = ev.target.radius * 1000.0;
            ratio = ev.energyJ / (0.6 * G * M * M / R);
        }
        if (ratio <= 0) return 0f;
        float lg = (float)System.Math.Log10(ratio);
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(lgNone, lgAll, lg));
    }

    void Apply()
    {
        if (Loss <= 0f && !applied) return;

        // Оболочка Рэлея/Ми
        if (shell == null || shell.bodyName != bodyName)
        {
            shell = null;
            foreach (var s in FindObjectsByType<AtmosphereShell>(FindObjectsSortMode.None))
                if (s.bodyName == bodyName) { shell = s; break; }
        }
        float keep = 1f - Loss;
        if (shell != null) shell.density = keep;

        // Материал Земли: облака, ободок, сияния
        if (mat == null || Time.unscaledTime > nextFind)
        {
            nextFind = Time.unscaledTime + 0.25f;
            Material m = null;
            if (body != null && body.visual != null)
            {
                var r = body.visual.GetComponent<MeshRenderer>();
                if (r != null && r.material.HasProperty("_CloudThreshold")) m = r.material;
            }
            if (m != mat) { mat = m; hasBase = false; }
        }
        if (mat != null)
        {
            if (!hasBase && !applied)
            {
                baseCloudThr = mat.GetFloat("_CloudThreshold");
                baseAtmo = mat.HasProperty("_AtmoIntensity") ? mat.GetFloat("_AtmoIntensity") : 0f;
                baseAurora = mat.HasProperty("_AuroraStrength") ? mat.GetFloat("_AuroraStrength") : 0f;
                hasBase = true;
            }
            if (hasBase)
            {
                // порог 1 = облаков нет вообще
                mat.SetFloat("_CloudThreshold", Mathf.Lerp(baseCloudThr, 1f, Mathf.Clamp01(Loss * 1.15f)));
                if (mat.HasProperty("_AtmoIntensity")) mat.SetFloat("_AtmoIntensity", baseAtmo * keep);
                if (mat.HasProperty("_AuroraStrength")) mat.SetFloat("_AuroraStrength", baseAurora * keep);
            }
        }
        applied = Loss > 0f;
    }
}