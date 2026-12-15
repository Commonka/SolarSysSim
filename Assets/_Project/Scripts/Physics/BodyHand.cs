using UnityEngine;
using UnityEngine.InputSystem;

// «Рука-пинок»: зажмите левую кнопку на теле, потяните в нужную сторону и отпустите.
// Телу добавится импульс в направлении движения мыши. Длина оттяжки задаёт силу:
// 220 пикселей = 100% местной круговой скорости. Shift: точнее (×0.1), Ctrl: сильнее (×4).
// Пока тянете, рисуется предсказанная траектория (с учётом гравитации всех тел). Esc или правая кнопка: отмена.
[DefaultExecutionOrder(150)]
public class BodyHand : MonoBehaviour
{
    public SimulationManager sim;
    public bool handEnabled = true;
    public float pixelsPerCircular = 220f;
    public float minDragPx = 14f;
    public int previewSteps = 700;
    public float horizonOrbits = 1.2f;       // на сколько круговых периодов предсказывать

    const double UnitsPerKm = 0.001;

    CelestialBody grabbed, primary;
    Vector2 startMouse, curMouse;
    bool sling;
    Vector3d dv;
    double vRef;
    string hudText = "";

    LineRenderer pathLr, arrowLr;
    Material mat;
    Vector3d[] pathKm = new Vector3d[0];
    int pathCount;
    bool willCollide;
    string hitName;
    double hitTime;
    Camera cam;

    public bool Dragging => sling;

    void Start()
    {
        if (sim == null) sim = FindAnyObjectByType<SimulationManager>();
        mat = new Material(Shader.Find("SolarSys/OrbitLine"));
        pathLr = MakeLine("HandPath");
        arrowLr = MakeLine("HandArrow");
    }

    LineRenderer MakeLine(string n)
    {
        var go = new GameObject(n);
        go.transform.SetParent(transform, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.alignment = LineAlignment.View;
        lr.numCapVertices = 3;
        lr.sharedMaterial = mat;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.enabled = false;
        return lr;
    }

    void Update()
    {
        if (sim == null || sim.Bodies == null) return;
        if (cam == null && sim.spaceCamera != null) cam = sim.spaceCamera.GetComponent<Camera>();
        if (cam == null) return;
        var mouse = Mouse.current; var kb = Keyboard.current;
        if (mouse == null || kb == null) return;

        if (grabbed != null && (!grabbed.alive || System.Array.IndexOf(sim.Bodies, grabbed) < 0)) Cancel();

        curMouse = mouse.position.ReadValue();

        if (grabbed == null)
        {
            if (handEnabled && mouse.leftButton.wasPressedThisFrame && !HudController.PointerOverUI)
            {
                var b = PickBody(curMouse);
                if (b != null && b != sim.Bodies[0]) { grabbed = b; startMouse = curMouse; sling = false; }
            }
            return;
        }

        if (kb.escapeKey.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame) { Cancel(); return; }

        if (mouse.leftButton.isPressed)
        {
            Vector2 d = curMouse - startMouse;
            sling = d.magnitude >= minDragPx;
            if (sling) Recompute(d, kb);
        }
        else
        {
            if (sling && dv.SqrMagnitude > 0)
            {
                grabbed.velocity += dv;
                sim.NotifyChanged();
            }
            Cancel();
        }
    }

    void Cancel()
    {
        grabbed = null; sling = false;
        if (pathLr) pathLr.enabled = false;
        if (arrowLr) arrowLr.enabled = false;
    }

    CelestialBody PickBody(Vector2 mouse)
    {
        CelestialBody best = null; float bestZ = float.MaxValue;
        foreach (var b in sim.Bodies)
        {
            if (b.visual == null) continue;
            Vector3 sp = cam.WorldToScreenPoint(b.visual.position);
            if (sp.z <= 0f) continue;
            float dist = Mathf.Max(b.visual.position.magnitude, 1e-4f);
            float k = Screen.height * 0.5f / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float tol = Mathf.Max((float)(b.radius * UnitsPerKm) / dist * k, 16f);
            if (Vector2.Distance(mouse, sp) <= tol && sp.z < bestZ) { bestZ = sp.z; best = b; }
        }
        return best;
    }

    // ---------------- импульс и предсказание ----------------
    void Recompute(Vector2 d, Keyboard kb)
    {
        primary = sim.FindPrimary(grabbed);
        double muP = primary != null ? Constants.G * (primary.mass + grabbed.mass) : 0;
        double r = primary != null ? (grabbed.position - primary.position).Magnitude : 1;
        vRef = primary != null ? System.Math.Sqrt(muP / System.Math.Max(r, 1)) : 30.0;
        vRef = System.Math.Max(vRef, 0.02);

        float fine = kb.leftShiftKey.isPressed ? 0.1f : (kb.leftCtrlKey.isPressed ? 4f : 1f);
        double frac = System.Math.Min(d.magnitude / pixelsPerCircular, 20.0) * fine;

        Transform ct = cam.transform;
        Vector3 dir = (ct.right * d.x + ct.up * d.y).normalized;
        dv = new Vector3d(dir.x, dir.y, dir.z) * (vRef * frac);

        // Горизонт предсказания: чуть больше круговой период вокруг главного тела
        double T = primary != null ? 2 * System.Math.PI * System.Math.Sqrt(r * r * r / muP) : 3e7;
        double horizon = System.Math.Clamp(T * horizonOrbits, 60.0, 5e10);
        Predict(horizon);

        hudText = $"Δv = {dv.Magnitude:F2} км/с  ({frac * 100:F0}% круговой)";
        if (willCollide) hudText += $"\nСтолкновение с {hitName} через {FmtTime(hitTime)}";
    }

    void Predict(double horizon)
    {
        var B = sim.Bodies;
        int n = B.Length, gi = System.Array.IndexOf(B, grabbed), pi = primary != null ? System.Array.IndexOf(B, primary) : -1;
        if (gi < 0) return;
        var pos = new Vector3d[n]; var vel = new Vector3d[n]; var m = new double[n]; var acc = new Vector3d[n];
        for (int i = 0; i < n; i++) { pos[i] = B[i].position; vel[i] = B[i].velocity; m[i] = B[i].mass; }
        vel[gi] += dv;

        int steps = Mathf.Max(60, previewSteps);
        double dt = horizon / steps;
        if (pathKm.Length < steps + 1) pathKm = new Vector3d[steps + 1];
        pathCount = 0; willCollide = false;
        Vector3d anchor = pi >= 0 ? B[pi].position : Vector3d.zero;

        Gravity.ComputeAccelerations(pos, m, acc);
        pathKm[pathCount++] = pos[gi] - (pi >= 0 ? pos[pi] : Vector3d.zero) + anchor;

        for (int s = 0; s < steps; s++)
        {
            for (int i = 0; i < n; i++) { vel[i] += acc[i] * (0.5 * dt); pos[i] += vel[i] * dt; }
            Gravity.ComputeAccelerations(pos, m, acc);
            for (int i = 0; i < n; i++) vel[i] += acc[i] * (0.5 * dt);

            pathKm[pathCount++] = pos[gi] - (pi >= 0 ? pos[pi] : Vector3d.zero) + anchor;

            for (int i = 0; i < n; i++)
            {
                if (i == gi) continue;
                if ((pos[i] - pos[gi]).Magnitude < B[i].radius + grabbed.radius)
                {
                    willCollide = true; hitName = B[i].name; hitTime = (s + 1) * dt;
                    break;
                }
            }
            if (willCollide) break;
        }
    }

    static string FmtTime(double s)
    {
        if (s < 3600) return $"{s / 60:F0} мин";
        if (s < 86400) return $"{s / 3600:F1} ч";
        if (s < 86400 * 365) return $"{s / 86400:F1} сут";
        return $"{s / (86400 * 365.25):F2} лет";
    }

    // ---------------- отрисовка ----------------
    void LateUpdate()
    {
        if (grabbed == null || !sling || cam == null) return;

        Vector3d camPos = sim.spaceCamera.position;
        pathLr.enabled = true;
        pathLr.positionCount = pathCount;
        for (int i = 0; i < pathCount; i++)
            pathLr.SetPosition(i, ((pathKm[i] - camPos) * UnitsPerKm).ToVector3());

        float dist = Mathf.Max(grabbed.visual != null ? grabbed.visual.position.magnitude : 1f, 1e-3f);
        float pxWorld = 2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Screen.height;
        pathLr.widthMultiplier = Mathf.Max(0.02f, dist * pxWorld * 2.2f);
        Color c0 = new Color(0.35f, 0.9f, 1f, 0.95f);
        Color c1 = willCollide ? new Color(1f, 0.35f, 0.25f, 0.95f) : new Color(0.35f, 0.9f, 1f, 0.15f);
        pathLr.startColor = c0; pathLr.endColor = c1;

        // Стрелка оттяжки: от тела до точки под курсором в плоскости, перпендикулярной взгляду
        if (grabbed.visual != null)
        {
            Vector3 bodyRel = grabbed.visual.position;
            Ray ray = cam.ScreenPointToRay(curMouse);
            Vector3 n = cam.transform.forward;
            float den = Vector3.Dot(ray.direction, n);
            if (Mathf.Abs(den) > 1e-4f)
            {
                float t = Vector3.Dot(bodyRel - ray.origin, n) / den;
                Vector3 P = ray.origin + ray.direction * t;
                arrowLr.enabled = true;
                arrowLr.positionCount = 2;
                arrowLr.SetPosition(0, bodyRel); arrowLr.SetPosition(1, P);
                arrowLr.widthMultiplier = Mathf.Max(0.02f, dist * pxWorld * 3f);
                arrowLr.startColor = new Color(1f, 0.85f, 0.35f, 0.2f);
                arrowLr.endColor = new Color(1f, 0.85f, 0.35f, 0.95f);
            }
        }
    }

    void OnGUI()
    {
        if (grabbed == null || !sling) return;
        var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(15 * Mathf.Max(0.8f, Screen.height / 1080f)), fontStyle = FontStyle.Bold };
        style.normal.textColor = willCollide ? new Color(1f, 0.55f, 0.45f) : new Color(0.85f, 0.95f, 1f);
        var rect = new Rect(curMouse.x + 18, Screen.height - curMouse.y + 10, 420, 60);
        var shadow = new Rect(rect.x + 1, rect.y + 1, rect.width, rect.height);
        var s2 = new GUIStyle(style); s2.normal.textColor = new Color(0, 0, 0, 0.8f);
        GUI.Label(shadow, hudText, s2);
        GUI.Label(rect, hudText, style);
    }
}