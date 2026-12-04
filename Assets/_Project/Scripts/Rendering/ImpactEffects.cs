using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(120)]
public class ImpactEffects : MonoBehaviour
{
    public SimulationManager sim;
    public int maxScars = 24;

    class Scar { public CelestialBody body; public Transform shell; public Material mat; public float t0; public double simT0; }
    readonly List<Scar> scars = new List<Scar>();
    Shader shellShader;
    Material particleMat;

    void Start()
    {
        shellShader = Shader.Find("SolarSys/ImpactShell");
        particleMat = new Material(Shader.Find("SolarSys/ImpactParticle"));
        sim.OnImpact += OnImpact;
    }

    void OnDestroy() { if (sim != null) sim.OnImpact -= OnImpact; }

    void OnImpact(ImpactEvent ev)
    {
        var body = ev.target;
        if (body.visual == null) return;

        float R = (float)body.radius;
        float craterAng = Mathf.Clamp((float)(ev.craterKm * 0.5 / R), 0.012f, 0.3f);
        float fireAng = Mathf.Clamp((float)(ev.fireballKm / R), 0.04f, 0.5f);
        Vector3 nLocal = body.visual.InverseTransformDirection(ev.normal.ToVector3()).normalized;

        // Оболочка: вспышка, ударная волна, шрам, расплав
        var go = new GameObject(body.name + "ImpactShell");
        go.transform.SetParent(body.visual, false);
        go.transform.localScale = Vector3.one * 1.004f;
        go.AddComponent<MeshFilter>().sharedMesh = SimulationManager.GetUnitSphereMesh();
        var mr = go.AddComponent<MeshRenderer>();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        var mat = new Material(shellShader);
        mat.SetVector("_Dir", new Vector4(nLocal.x, nLocal.y, nLocal.z, 0));
        mat.SetFloat("_Crater", craterAng);
        mat.SetFloat("_Fire", fireAng);
        mat.SetFloat("_Seed", Random.value * 100f);
        mr.sharedMaterial = mat;
        scars.Add(new Scar { body = body, shell = go.transform, mat = mat, t0 = Time.unscaledTime, simT0 = sim.SimTime });

        while (scars.Count > maxScars)
        {
            if (scars[0].shell != null) Destroy(scars[0].shell.gameObject);
            Destroy(scars[0].mat);
            scars.RemoveAt(0);
        }

        SpawnEjecta(body, nLocal, craterAng, fireAng);
    }

    // Размеры в ЛОКАЛЬНЫХ единицах тела: диаметр = 1, радиус = 0.5
    void SpawnEjecta(CelestialBody body, Vector3 nLocal, float craterAng, float fireAng)
    {
        var go = new GameObject("Ejecta");
        go.transform.SetParent(body.visual, false);
        go.transform.localPosition = nLocal * 0.5f;
        go.transform.localRotation = Quaternion.LookRotation(nLocal);

        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        float reach = 0.5f * fireAng * 2.5f;
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = 1f;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.maxParticles = 600;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2f, 6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(reach / 8f, reach / 3f);
        float size = Mathf.Max(0.004f, 0.25f * craterAng);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size * 1.5f);

        var em = ps.emission;
        em.rateOverTime = 0;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, 300) });

        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Cone;
        sh.angle = 30f;
        sh.radius = Mathf.Max(0.002f, 0.5f * craterAng);

        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.8f, 0.4f), 0f), new GradientColorKey(new Color(0.8f, 0.2f, 0.05f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.6f, 0.4f), new GradientAlphaKey(0f, 1f) });
        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = new ParticleSystem.MinMaxGradient(grad);

        var szOver = ps.sizeOverLifetime;
        szOver.enabled = true;
        szOver.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.6f));

        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = particleMat;
        pr.renderMode = ParticleSystemRenderMode.Billboard;

        ps.Play();
        Destroy(go, 10f);
    }

    void Update()
    {
        for (int i = scars.Count - 1; i >= 0; i--)
        {
            var s = scars[i];
            if (s.shell == null) { Destroy(s.mat); scars.RemoveAt(i); continue; }
            s.mat.SetFloat("_Age", Time.unscaledTime - s.t0);
            s.mat.SetFloat("_SimDays", (float)((sim.SimTime - s.simT0) / Constants.Day));
        }
    }
}