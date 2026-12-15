using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
[System.Serializable]
public class PlanetSkin
{
    public string key;                          // "Moon", "Mercury", "Saturn" или имя любого тела
    public Texture2D albedo;
    public Color tint = Color.white;
    [Range(-0.5f, 0.5f)] public float lonOffset;   // повернуть карту по долготе, если нужно
}

public class SimulationManager : MonoBehaviour
{
    readonly List<PlanetShatter> shatters = new List<PlanetShatter>();
    public void RegisterShatter(PlanetShatter s) { shatters.Add(s); }
    public enum IntegratorType { Euler, Leapfrog, RK4 }
    [Header("Текстуры тел (ключ = имя тела или CelestialBody.skin)")]
    public PlanetSkin[] skins;
    public Shader surfaceShader;      // SolarSys/PlanetSurface; если пусто, ищется по имени
    bool skinWarned;

    [Header("Визуализация")]
    public SpaceCamera spaceCamera;
    public Light sunLight;
    public Material sunMaterial;
    public Material planetMaterial;
    public Material earthMaterial;
    public bool useTestGrid = true;
    [Tooltip("Минимальный размер тела на экране в пикселях (чтобы издалека планеты и Солнце не исчезали). 0 = выключено")]
    public float minBodyPixels = 3f;

    [Header("Время")]
    public IntegratorType integratorType = IntegratorType.Leapfrog;
    public double timeScale = 60.0;
    public double maxStepSeconds = 3600.0;
    public int maxStepsPerFrame = 2000;

    [Header("Столкновения")]
    public bool autoSlowMo = true;
    public double slowMoFloor = 30.0;
    public double slowMoWindow = 4.0;
    public bool useContactSim = true;    // гигантские удары с вдавливанием, трещинами и осколками

    const double UnitsPerKm = 0.001;

    public CelestialBody[] Bodies { get; private set; }
    public int Version { get; private set; }
    public double SimTime => simTime;
    public int FollowIndex => followIndex;
    public double EnergyDrift
    {
        get
        {
            if (Bodies == null || initialEnergy == 0) return 0;
            return (Gravity.TotalEnergy(Bodies) - initialEnergy) / Math.Abs(initialEnergy);
        }
    }

    public double TimeToImpact { get; private set; } = double.PositiveInfinity;
    public double EffectiveTimeScale { get; private set; }
    public ImpactEvent LastImpact { get; private set; }
    public bool HasImpact { get; private set; }
    public event Action<ImpactEvent> OnImpact;
    bool resetting;

    Camera cam;
    IIntegrator integrator;
    ContactSim contact;
    double simTime, initialEnergy;
    int followIndex = -1;
    int impactorCount;
    Vector3d lastFollowPos;
    PlanetSkin FindSkin(CelestialBody b)
    {
        if (skins == null) return null;
        string key = string.IsNullOrEmpty(b.skin) ? b.name : b.skin;
        foreach (var s in skins)
            if (s != null && s.albedo != null && string.Equals(s.key, key, StringComparison.OrdinalIgnoreCase)) return s;
        return null;
    }



    // ===================== Старт =====================

    void Start()
    {
        Bodies = SolarSystemLoader.BuildCircular();
        RemoveDrift();
        SetIntegrator(integratorType);
        CreateVisuals();
        initialEnergy = Gravity.TotalEnergy(Bodies);

        cam = spaceCamera.GetComponent<Camera>();
        cam.farClipPlane = 1e7f;

        int earthIdx = Array.FindIndex(Bodies, b => b.name == "Earth");
        if (earthIdx < 0) earthIdx = Bodies.Length > 1 ? 1 : 0;
        var earth = Bodies[earthIdx];
        spaceCamera.position = earth.position + new Vector3d(-25000, 8000, 0);
        spaceCamera.LookAt(earth.position);
        SetFollow(earthIdx);
        PlanetShatter.Warmup();
    }
    // Текстуры для кусков распавшейся планеты: Земля берёт свои карты, остальные тела свой skin
    public void GetShardSource(CelestialBody b, out Texture day, out Texture night, out Color tint, out float lon)
    {
        day = null; night = null; tint = Color.white; lon = 0f;
        if (b.name == "Earth" && earthMaterial != null)
        {
            if (earthMaterial.HasProperty("_DayMap")) day = earthMaterial.GetTexture("_DayMap");
            if (earthMaterial.HasProperty("_NightMap")) night = earthMaterial.GetTexture("_NightMap");
            if (earthMaterial.HasProperty("_LonOffset")) lon = earthMaterial.GetFloat("_LonOffset");
            return;
        }
        var skin = FindSkin(b);
        if (skin != null)
        {
            day = skin.albedo;
            tint = (skin.tint.r + skin.tint.g + skin.tint.b) < 0.001f ? Color.white : skin.tint;
            lon = skin.lonOffset;
            return;
        }
        tint = b.color;
    }

    void OnDestroy()
    {
        contact?.Dispose();
        CollisionSystem.ClearContact();
    }
    // Полный сброс: перезагрузка сцены (без перекомпиляции). Статические данные чистим вручную.
    public void ResetSimulation()
    {
        if (resetting) return;
        resetting = true;
        contact?.Dispose();
        contact = null;
        CollisionSystem.ClearContact();
        OrbitRenderer.Highlight = null;
        HudController.PointerOverUI = false;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    void RemoveDrift()
    {
        Vector3d p = Vector3d.zero; double mTotal = 0;
        foreach (var b in Bodies) { p += b.velocity * b.mass; mTotal += b.mass; }
        Vector3d vCm = p / mTotal;
        foreach (var b in Bodies) b.velocity -= vCm;
    }

    void SetIntegrator(IntegratorType t)
    {
        integratorType = t;
        integrator = t switch
        {
            IntegratorType.Euler => new EulerIntegrator(),
            IntegratorType.RK4 => new RK4Integrator(),
            _ => new LeapfrogIntegrator()
        };
    }

    // ===================== Камера =====================
    public void SetFollow(int i)
    {
        followIndex = i;
        if (i >= 0 && i < Bodies.Length) lastFollowPos = Bodies[i].position; else followIndex = -1;
    }

    public void Follow(CelestialBody b) => SetFollow(Array.IndexOf(Bodies, b));

    public void GoTo(int i)
    {
        if (i < 0 || i >= Bodies.Length) return;
        var b = Bodies[i];
        spaceCamera.position = b.position + new Vector3d(-b.radius * 4, b.radius * 1.5, 0);
        spaceCamera.LookAt(b.position);
        SetFollow(i);
    }

    public void GoToBody(CelestialBody b) => GoTo(Array.IndexOf(Bodies, b));

    // ===================== Список тел =====================
    public void AddBody(CelestialBody b)
    {
        var list = new List<CelestialBody>(Bodies) { b };
        Bodies = list.ToArray();
        CreateVisual(b, false);
        if (b.isUser) ApplyThermal(b);
        initialEnergy = Gravity.TotalEnergy(Bodies);
        Version++;
    }

    public void RemoveBody(CelestialBody b)
    {
        if (b == null || b == Bodies[0]) return;
        var followed = followIndex >= 0 ? Bodies[followIndex] : null;
        b.alive = false;
        if (b.visual != null) Destroy(b.visual.gameObject);
        var list = new List<CelestialBody>(Bodies);
        list.Remove(b);
        Bodies = list.ToArray();
        followIndex = followed == null || followed == b ? -1 : Array.IndexOf(Bodies, followed);
        if (followIndex >= 0) lastFollowPos = Bodies[followIndex].position;
        initialEnergy = Gravity.TotalEnergy(Bodies);
        Version++;
    }

    public void NotifyChanged() { initialEnergy = Gravity.TotalEnergy(Bodies); }

    public void ApplyScale(CelestialBody b)
    {
        float sc = (float)(2 * b.radius * UnitsPerKm);
        if (b.visual != null) b.visual.localScale = new Vector3(sc, sc * (1f - b.flatten), sc);
    }

    public void ApplyThermal(CelestialBody b)
    {
        if (b.visual == null) return;
        var r = b.visual.GetComponent<MeshRenderer>();
        if (r == null) return;
        var m = r.material;
        Color c = Blackbody.FromKelvin((float)b.temperature);

        if (b.isStar)
        {
            if (b.recolor)
            {
                if (m.HasProperty("_HotColor")) m.SetColor("_HotColor", Color.Lerp(c, Color.white, 0.5f));
                if (m.HasProperty("_MidColor")) m.SetColor("_MidColor", c);
                if (m.HasProperty("_CoolColor")) m.SetColor("_CoolColor", c * 0.35f);
                b.recolor = false;
            }
        }
        else if (m.HasProperty("_EmissionColor"))
        {
            float k = Mathf.Clamp01((float)(b.temperature - 700.0) / 1800f);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * (k * k * 3f));
        }
    }

    public CelestialBody FindPrimary(CelestialBody b) => b == Bodies[0] ? null : FindPrimary(b.position, b.mass, b);

    public CelestialBody FindPrimary(Vector3d pos, double mass, CelestialBody exclude)
    {
        var root = Bodies[0];
        CelestialBody best = root;
        double bestH = double.MaxValue;
        for (int i = 1; i < Bodies.Length; i++)
        {
            var j = Bodies[i];
            if (j == exclude || j.mass <= mass || j.kind == BodyKind.Impactor) continue;
            double rH = (j.position - root.position).Magnitude * Math.Pow(j.mass / (3 * root.mass), 1.0 / 3.0);
            double d = (pos - j.position).Magnitude;
            if (d < rH && rH < bestH) { bestH = rH; best = j; }
        }
        return best;
    }

    // ===================== Визуалы =====================
    void CreateVisuals()
    {
        for (int i = 0; i < Bodies.Length; i++) CreateVisual(Bodies[i], i == 0);
    }

    void CreateVisual(CelestialBody b, bool isRootSun)
    {
        var go = new GameObject(b.name + "Visual");
        go.AddComponent<MeshFilter>().sharedMesh = GetUnitSphereMesh();
        var r = go.AddComponent<MeshRenderer>();
        go.transform.localScale = Vector3.one * (float)(2 * b.radius * UnitsPerKm);

        Material skinMat = null;
        PlanetLook look = null;
        if (!(isRootSun || b.isStar) && !(b.name == "Earth" && earthMaterial != null))
        {
            var skin = FindSkin(b);
            if (skin != null) skinMat = PlanetFX.BuildMaterial(skin, b, surfaceShader, out look);
        }

        if (isRootSun || b.isStar)
        {
            r.sharedMaterial = isRootSun ? sunMaterial : new Material(sunMaterial);
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
        else if (b.name == "Earth" && earthMaterial != null)
        {
            r.material = new Material(earthMaterial);
        }
        else if (skinMat != null)
        {
            r.material = skinMat;
        }
        else if (b.kind == BodyKind.Impactor || b.isUser)
        {
            var m = new Material(planetMaterial);
            m.SetColor("_BaseColor", b.color);
            r.material = m;
        }
        else
        {
            var m = new Material(planetMaterial);
            if (useTestGrid)
            {
                m.SetColor("_BaseColor", Color.white);
                m.SetTexture("_BaseMap", MakeGridTexture(b.color));
            }
            else m.SetColor("_BaseColor", b.color);
            r.material = m;
        }
        b.visual = go.transform;

        if (look != null && look.rings) PlanetFX.AttachRings(go.transform, look);
    }

    static Mesh unitSphereMesh;

    public static Mesh GetUnitSphereMesh(int widthSeg = 96, int heightSeg = 48)
    {
        if (unitSphereMesh != null) return unitSphereMesh;

        int vCount = (widthSeg + 1) * (heightSeg + 1);
        var verts = new Vector3[vCount];
        var norms = new Vector3[vCount];
        var uvs = new Vector2[vCount];
        int k = 0;
        for (int y = 0; y <= heightSeg; y++)
        {
            float v = (float)y / heightSeg;
            float pitch = v * Mathf.PI;
            for (int x = 0; x <= widthSeg; x++, k++)
            {
                float u = (float)x / widthSeg;
                float yaw = u * Mathf.PI * 2f;
                var n = new Vector3(Mathf.Sin(pitch) * Mathf.Cos(yaw), Mathf.Cos(pitch), Mathf.Sin(pitch) * Mathf.Sin(yaw));
                verts[k] = n * 0.5f; norms[k] = n; uvs[k] = new Vector2(u, v);
            }
        }

        var tris = new int[widthSeg * heightSeg * 6];
        k = 0;
        for (int y = 0; y < heightSeg; y++)
            for (int x = 0; x < widthSeg; x++)
            {
                int i = y * (widthSeg + 1) + x;
                tris[k++] = i; tris[k++] = i + 1; tris[k++] = i + widthSeg + 1;
                tris[k++] = i + 1; tris[k++] = i + widthSeg + 2; tris[k++] = i + widthSeg + 1;
            }

        if (Vector3.Dot(Vector3.Cross(verts[tris[1]] - verts[tris[0]], verts[tris[2]] - verts[tris[0]]), verts[tris[0]]) < 0f)
            for (int t = 0; t < tris.Length; t += 3) { int tmp = tris[t + 1]; tris[t + 1] = tris[t + 2]; tris[t + 2] = tmp; }

        var mesh = new Mesh { name = "UnitSphereHighPoly" };
        mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs);
        mesh.SetIndices(tris, MeshTopology.Triangles, 0);
        mesh.RecalculateBounds();
        unitSphereMesh = mesh;
        return mesh;
    }

    static Texture2D MakeGridTexture(Color baseCol)
    {
        const int W = 576, H = 288;
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, true);
        var px = new Color[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                Color c = baseCol;
                if (((x / 48) + (y / 48)) % 2 == 0) c *= 0.75f;
                if (x % 48 < 2 || y % 48 < 2) c = baseCol * 0.2f;
                if (Mathf.Abs(y - 144) < 3) c = Color.green;
                if (x < 4) c = Color.red;
                if (y >= H - 14) c = Color.white;
                if (y < 14) c = new Color(0.1f, 0.1f, 0.1f);
                c.a = 1f;
                px[y * W + x] = c;
            }
        tex.SetPixels(px);
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.Apply(true);
        return tex;
    }

    Quaternion BodyRotation(CelestialBody b)
    {
        if (b.rotationPeriod == 0) return Quaternion.identity;
        double turns = simTime / b.rotationPeriod;
        double frac = turns - Math.Floor(turns);
        float angle = (float)(b.rotationPhaseDeg - frac * 360.0);
        Quaternion tilt = Quaternion.AngleAxis((float)-b.axialTilt, Vector3.forward);
        return tilt * Quaternion.AngleAxis(angle, Vector3.up);
    }

    // ===================== Цикл =====================
    void Update()
    {
        if (integrator == null || Bodies == null) return;
        if (integrator.Name != integratorType.ToString()) SetIntegrator(integratorType);

        TimeToImpact = CollisionSystem.TimeToNextImpact(Bodies);
        EffectiveTimeScale = timeScale;
        if (autoSlowMo && !double.IsInfinity(TimeToImpact))
            EffectiveTimeScale = Math.Min(timeScale, Math.Max(slowMoFloor, TimeToImpact / slowMoWindow));
        if (contact != null && contact.NeedsSlow)
            EffectiveTimeScale = Math.Min(EffectiveTimeScale, contact.RecommendedTimeScale);

        double remaining = EffectiveTimeScale * Time.deltaTime;
        int guard = 0;
        while (remaining > 1e-6 && guard++ < maxStepsPerFrame)
        {
            double dt = Math.Min(remaining, maxStepSeconds);
            dt = CollisionSystem.PlanStep(Bodies, dt, out int ci, out int cj);
            integrator.Step(Bodies, dt);
            simTime += dt;
            foreach (var sh in shatters) sh.Advance(dt);
            remaining -= dt;

            if (contact != null)
            {
                var res = contact.Advance(dt);
                if (res == ContactSim.Result.Merge) MergeContact();
                else if (res == ContactSim.Result.Separated)
                {
                    contact.OnSeparated();
                    CollisionSystem.ClearContact();
                }
                if (contact != null && contact.Finished) EndContact();
            }
            if (ci >= 0) HandleCollision(ci, cj);
        }

        if (followIndex >= 0 && followIndex < Bodies.Length)
        {
            Vector3d p = Bodies[followIndex].position;
            spaceCamera.position += p - lastFollowPos;
            lastFollowPos = p;
        }
        spaceCamera.Tick(Bodies);
        UpdateVisuals();
        contact?.Present(spaceCamera.position);
        foreach (var sh in shatters) sh.Present(spaceCamera.position);
    }

    void HandleCollision(int i, int j)
    {
        var A = Bodies[i]; var B = Bodies[j];
        var tg = A.mass >= B.mass ? A : B;
        var pg = ReferenceEquals(tg, A) ? B : A;

        bool useContact = contact == null && useContactSim && ContactSim.ShouldUse(tg, pg);
        Debug.Log($"Столкновение {tg.name} + {pg.name}: solid {tg.IsSolid}/{pg.IsSolid}, " +
                  $"отношение радиусов {pg.radius / tg.radius:F2}, путь = {(useContact ? "вдавливание и осколки" : "простое слияние")}");
        if (useContact) { StartContact(tg, pg); return; }

        var followed = followIndex >= 0 ? Bodies[followIndex] : null;
        var ev = CollisionSystem.Resolve(Bodies[i], Bodies[j]);
        RemoveBody(ev.projectile);

        if (followed == ev.projectile) SetFollow(Array.IndexOf(Bodies, ev.target));
        else if (followIndex >= 0) lastFollowPos = Bodies[followIndex].position;

        LastImpact = ev; HasImpact = true;
        OnImpact?.Invoke(ev);
    }

    void StartContact(CelestialBody t, CelestialBody p)
    {
        var ev = CollisionSystem.Describe(t, p);
        ev.regime = "Giant impact: indentation, cracks, debris";
        LastImpact = ev; HasImpact = true;
        contact = new ContactSim(this, t, p);
        SetFollow(Array.IndexOf(Bodies, t));
    }

    void MergeContact()
    {
        var a = contact.a; var b = contact.b;
        var followed = followIndex >= 0 ? Bodies[followIndex] : null;
        contact.BeforeMerge();
        CollisionSystem.Merge(a, b);
        contact.AfterMerge();
        CollisionSystem.ClearContact();
        RemoveBody(b);
        if (followed == b) SetFollow(Array.IndexOf(Bodies, a));
        else if (followIndex >= 0) lastFollowPos = Bodies[followIndex].position;
    }

    void EndContact()
    {
        contact.Dispose();
        contact = null;
        CollisionSystem.ClearContact();
        NotifyChanged();
        Version++;
    }

    // Кнопка HUD «Завершить слияние»
    public void FinishGiant() { contact?.ForceEnd(); }

    // Floating origin: камера в нуле, всё считается относительно неё в double
    void UpdateVisuals()
    {
        double minSurf = double.MaxValue, maxDist = 0;
        foreach (var b in Bodies)
        {
            double dc = (b.position - spaceCamera.position).Magnitude;
            double d = (dc - b.radius) * UnitsPerKm;
            if (d < minSurf) minSurf = d;
            double far = (dc + b.radius) * UnitsPerKm;
            if (far > maxDist) maxDist = far;
        }
        cam.nearClipPlane = (float)Math.Clamp(minSurf * 0.05, 0.01, 1000.0);
        // Дальняя плоскость подстраивается под самое далёкое тело: иначе, отлетев дальше ~67 а.е., всё пропадает
        cam.farClipPlane = (float)Math.Clamp(maxDist * 1.5, 1e7, 1e11);

        // Размер пикселя на единичном расстоянии (для минимального экранного размера тел)
        float pxWorld = 2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(cam.pixelHeight, 1);

        for (int i = 0; i < Bodies.Length; i++)
        {
            var b = Bodies[i];
            if (b.visual == null) continue;
            Vector3d rel = (b.position + b.visualOffset - spaceCamera.position) * UnitsPerKm;
            b.visual.position = rel.ToVector3();
            b.visual.rotation = BodyRotation(b);
            float sc = (float)(2 * b.radius * UnitsPerKm);
            // издалека тела не должны становиться меньше пикселя и пропадать
            if (minBodyPixels > 0f) sc = Mathf.Max(sc, rel.ToVector3().magnitude * pxWorld * minBodyPixels);
            b.visual.localScale = new Vector3(sc, sc * (1f - b.flatten), sc);
        }
        spaceCamera.transform.position = Vector3.zero;

        if (sunLight != null)
        {
            int nearest = -1; double best = double.MaxValue;
            for (int i = 1; i < Bodies.Length; i++)
            {
                if (Bodies[i].kind == BodyKind.Impactor) continue;
                double d = (Bodies[i].position - spaceCamera.position).SqrMagnitude;
                if (d < best) { best = d; nearest = i; }
            }
            if (nearest > 0)
            {
                Vector3d dir = (Bodies[nearest].position - Bodies[0].position).Normalized;
                if (dir.SqrMagnitude > 0) sunLight.transform.rotation = Quaternion.LookRotation(dir.ToVector3());
            }
        }

        Vector3d sunRel = (Bodies[0].position - spaceCamera.position) * UnitsPerKm;
        Shader.SetGlobalVector("_SunPositionWS", sunRel.ToVector3());
    }

    // ===================== Ударники =====================
    CelestialBody SpawnImpactor(ImpactorPreset p, string name, Vector3d pos, Vector3d vel)
    {
        double mass = p.density * 4.0 / 3.0 * Math.PI * Math.Pow(p.radiusKm * 1000.0, 3);
        var b = new CelestialBody(name, mass, p.radiusKm, pos, vel) { kind = BodyKind.Impactor, color = p.color };
        AddBody(b);
        return b;
    }

    public void LaunchImpactor(int presetIdx, double vInf, double angleDeg, double startDistR)
    {
        var pr = ImpactorPreset.All[Mathf.Clamp(presetIdx, 0, ImpactorPreset.All.Length - 1)];
        int t = (followIndex >= 0 && Bodies[followIndex].kind != BodyKind.Impactor)
            ? followIndex : Array.FindIndex(Bodies, x => x.name == "Earth");
        if (t < 0) return;
        var tb = Bodies[t];
        double R = tb.radius, G = Constants.G;
        double D = startDistR * R;

        Vector3d toSun = Bodies[0].position - tb.position;
        double az = (toSun.SqrMagnitude > 0 ? Math.Atan2(toSun.z, toSun.x) : 0.0) + 70.0 * Math.PI / 180.0;
        Vector3d a = new Vector3d(Math.Cos(az), 0.3, Math.Sin(az)).Normalized;
        Vector3d lat = Vector3d.Cross(a, new Vector3d(0, 1, 0)).Normalized;

        double vImp = Math.Sqrt(vInf * vInf + 2 * G * tb.mass / R);
        double v0 = Math.Sqrt(vInf * vInf + 2 * G * tb.mass / D);
        double b0 = R * vImp * Math.Cos(angleDeg * Math.PI / 180.0) / v0;

        Vector3d pos = tb.position + a * D + lat * b0;
        Vector3d vel = tb.velocity - a * v0;
        SpawnImpactor(pr, $"Impactor {++impactorCount}", pos, vel);

        timeScale = Math.Max(60.0, D / v0 / 8.0);
        SetFollow(Array.IndexOf(Bodies, tb));
        spaceCamera.position = tb.position + a * (R * 2.6) + lat * (R * 3.0);
        spaceCamera.LookAt(tb.position + a * (R * 0.9));
    }

    public string ImpactStatus()
    {
        var sb = new System.Text.StringBuilder();
        if (contact != null)
            sb.AppendLine($"Merge: {contact.PhaseText}, debris {contact.DebrisCount}");
        if (!double.IsInfinity(TimeToImpact))
            sb.AppendLine($"Time to impact: {TimeToImpact:N0} s (rate ×{EffectiveTimeScale:N0})");
        if (HasImpact)
        {
            var e = LastImpact;
            sb.AppendLine($"Last impact: {e.projectile.name} → {e.target.name}");
            sb.AppendLine($"v = {e.speed:F1} km/s, angle {e.angleDeg:F0}°");
            sb.AppendLine($"E = {e.energyJ:E2} J (≈{e.tntMegatons:E2} Mt TNT)");
            sb.AppendLine($"Crater: {(e.craterKm > 0 ? e.craterKm.ToString("F1") + " km" : "—")}");
            sb.AppendLine($"E / binding energy U = {e.bindingRatio:E2}");
            sb.Append(e.regime);
        }
        else if (sb.Length == 0)
            sb.Append("Select a body (the camera follows it), pick a preset and press \"Launch impactor\".");
        return sb.ToString();
    }

    void OnGUI()
    {
        if (resetting) return;
        if (Bodies == null || cam == null) return;
        float s = Mathf.Max(0.5f, Screen.height / 1080f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
        foreach (var b in Bodies)
        {
            if (b.kind != BodyKind.Impactor || b.visual == null) continue;
            Vector3 sp = cam.WorldToScreenPoint(b.visual.position);
            if (sp.z <= 0) continue;
            float x = sp.x / s, y = (Screen.height - sp.y) / s;
            double dcam = (b.position - spaceCamera.position).Magnitude;
            GUI.Box(new Rect(x - 7, y - 7, 14, 14), GUIContent.none);
            GUI.Label(new Rect(x + 12, y - 10, 320, 22), $"{b.name}  {dcam:N0} km");
        }
    }
}