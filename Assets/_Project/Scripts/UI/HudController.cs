using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

// ---------------------------------------------------------------------------------------------
// Ползунок без зависимости от темы UI Toolkit
// ---------------------------------------------------------------------------------------------
public class HSlider : VisualElement
{
    public float Value;
    public bool Dragging;
    public int Steps;                    // >0: дискретные положения
    public Action<float> Changed;
    readonly VisualElement fill, knob;

    public HSlider()
    {
        style.height = 24; style.flexGrow = 1; style.justifyContent = Justify.Center;
        var track = new VisualElement { pickingMode = PickingMode.Ignore };
        track.style.height = 4;
        track.style.backgroundColor = new Color(1, 1, 1, 0.14f);
        track.style.borderTopLeftRadius = track.style.borderTopRightRadius =
            track.style.borderBottomLeftRadius = track.style.borderBottomRightRadius = 2;
        fill = new VisualElement { pickingMode = PickingMode.Ignore };
        fill.style.position = Position.Absolute;
        fill.style.left = 0; fill.style.top = 0; fill.style.bottom = 0;
        fill.style.backgroundColor = new Color(0.38f, 0.74f, 1f);
        fill.style.borderTopLeftRadius = fill.style.borderBottomLeftRadius = 2;
        knob = new VisualElement { pickingMode = PickingMode.Ignore };
        knob.style.position = Position.Absolute;
        knob.style.top = -5; knob.style.width = 14; knob.style.height = 14;
        knob.style.borderTopLeftRadius = knob.style.borderTopRightRadius =
            knob.style.borderBottomLeftRadius = knob.style.borderBottomRightRadius = 7;
        knob.style.backgroundColor = Color.white;
        knob.style.translate = new Translate(Length.Percent(-50), 0);
        track.Add(fill); track.Add(knob); Add(track);

        RegisterCallback<PointerDownEvent>(e => { Dragging = true; this.CapturePointer(e.pointerId); Apply(e.localPosition.x); e.StopPropagation(); });
        RegisterCallback<PointerMoveEvent>(e => { if (Dragging) Apply(e.localPosition.x); });
        RegisterCallback<PointerUpEvent>(e => { if (Dragging) { Dragging = false; this.ReleasePointer(e.pointerId); } });
        RegisterCallback<PointerCaptureOutEvent>(e => Dragging = false);
    }

    void Apply(float x) => Set(Mathf.Clamp01(x / Mathf.Max(resolvedStyle.width, 1f)), true);

    public void Set(float v, bool notify)
    {
        if (Steps > 0) v = Mathf.Round(v * Steps) / Steps;
        Value = v;
        fill.style.width = Length.Percent(v * 100f);
        knob.style.left = Length.Percent(v * 100f);
        if (notify) Changed?.Invoke(v);
    }
}

// ---------------------------------------------------------------------------------------------
// Векторные иконки (рисуются кодом, никаких картинок в проект добавлять не нужно)
// ---------------------------------------------------------------------------------------------
public enum Ico
{
    Add, Bodies, Impact, View, Graphics, Sim, Play, Pause, Reset, Camera, Orbit, Overview,
    Close, Info, Motion, Rocky, Gas, Asteroid, Star, Trash, Target, Eye
}

public class IconView : VisualElement
{
    Ico ico;
    Color col;

    public Ico Icon { get => ico; set { if (ico != value) { ico = value; MarkDirtyRepaint(); } } }
    public Color Tint { get => col; set { if (col != value) { col = value; MarkDirtyRepaint(); } } }

    public IconView(Ico icon, float size, Color color)
    {
        pickingMode = PickingMode.Ignore;
        style.width = size; style.height = size; style.flexShrink = 0;
        ico = icon; col = color;
        generateVisualContent += Draw;
    }

    void Draw(MeshGenerationContext mgc)
    {
        var p = mgc.painter2D;
        Rect r = contentRect;
        float s = Mathf.Min(r.width, r.height) / 24f;
        if (s <= 0f) return;
        Vector2 o = r.position;

        Vector2 P(float x, float y) => o + new Vector2(x, y) * s;

        p.lineWidth = 1.8f * s;
        p.lineCap = LineCap.Round;
        p.lineJoin = LineJoin.Round;
        p.strokeColor = col;
        p.fillColor = col;

        void Line(float x1, float y1, float x2, float y2)
        {
            p.BeginPath(); p.MoveTo(P(x1, y1)); p.LineTo(P(x2, y2)); p.Stroke();
        }
        void Circle(float cx, float cy, float rad, bool fill = false)
        {
            p.BeginPath();
            p.Arc(P(cx, cy), rad * s, Angle.Degrees(0f), Angle.Degrees(360f));
            p.ClosePath();
            if (fill) p.Fill(); else p.Stroke();
        }
        void Poly(bool close, bool fill, params float[] xy)
        {
            p.BeginPath();
            p.MoveTo(P(xy[0], xy[1]));
            for (int i = 2; i < xy.Length; i += 2) p.LineTo(P(xy[i], xy[i + 1]));
            if (close) p.ClosePath();
            if (fill) p.Fill(); else p.Stroke();
        }
        void Ellipse(float cx, float cy, float rx, float ry, float rotDeg)
        {
            float cr = Mathf.Cos(rotDeg * Mathf.Deg2Rad), sr = Mathf.Sin(rotDeg * Mathf.Deg2Rad);
            p.BeginPath();
            const int N = 40;
            for (int i = 0; i <= N; i++)
            {
                float t = i / (float)N * Mathf.PI * 2f;
                float ex = rx * Mathf.Cos(t), ey = ry * Mathf.Sin(t);
                var q = P(cx + ex * cr - ey * sr, cy + ex * sr + ey * cr);
                if (i == 0) p.MoveTo(q); else p.LineTo(q);
            }
            p.ClosePath();
            p.Stroke();
        }

        switch (ico)
        {
            case Ico.Add:
                Circle(12, 12, 9);
                Line(12, 7.5f, 12, 16.5f); Line(7.5f, 12, 16.5f, 12);
                break;
            case Ico.Bodies:
                Circle(12, 12, 5.2f);
                Ellipse(12, 12, 10.5f, 3.6f, -22f);
                break;
            case Ico.Impact:
                Circle(16, 8, 4.2f, true);
                Line(12.5f, 11.5f, 4, 20); Line(10.5f, 7.5f, 5, 9); Line(16.5f, 13.5f, 15, 19);
                break;
            case Ico.View:
            case Ico.Eye:
                p.BeginPath();
                p.MoveTo(P(2, 12));
                p.BezierCurveTo(P(6, 5.5f), P(18, 5.5f), P(22, 12));
                p.BezierCurveTo(P(18, 18.5f), P(6, 18.5f), P(2, 12));
                p.ClosePath(); p.Stroke();
                Circle(12, 12, 3f);
                break;
            case Ico.Graphics:
                Poly(true, false, 12, 3, 14, 10, 21, 12, 14, 14, 12, 21, 10, 14, 3, 12, 10, 10);
                break;
            case Ico.Sim:
                Line(4, 7, 20, 7); Line(4, 12, 20, 12); Line(4, 17, 20, 17);
                Circle(9, 7, 2.2f, true); Circle(15, 12, 2.2f, true); Circle(8, 17, 2.2f, true);
                break;
            case Ico.Play:
                Poly(true, true, 8, 5, 19, 12, 8, 19);
                break;
            case Ico.Pause:
                p.lineWidth = 3.2f * s;
                Line(9, 6, 9, 18); Line(15, 6, 15, 18);
                break;
            case Ico.Reset:
                {
                    p.BeginPath();
                    p.Arc(P(12, 12), 7.5f * s, Angle.Degrees(-40f), Angle.Degrees(250f));
                    p.Stroke();
                    // наконечник стрелки в начале дуги (угол -40°)
                    Vector2 tip = new Vector2(12 + 7.5f * Mathf.Cos(-40f * Mathf.Deg2Rad), 12 + 7.5f * Mathf.Sin(-40f * Mathf.Deg2Rad));
                    Line(tip.x, tip.y, tip.x + 4.2f, tip.y - 0.6f);
                    Line(tip.x, tip.y, tip.x + 0.4f, tip.y - 4.4f);
                    break;
                }
            case Ico.Camera:
                Poly(true, false, 3, 8, 8, 8, 9.5f, 5.5f, 14.5f, 5.5f, 16, 8, 21, 8, 21, 19, 3, 19);
                Circle(12, 13, 3.6f);
                break;
            case Ico.Orbit:
                Ellipse(12, 12, 10.5f, 4.6f, -25f);
                Circle(12, 12, 2.4f, true);
                Circle(19.2f, 8.6f, 1.5f, true);
                break;
            case Ico.Overview:
                Circle(12, 12, 9);
                Ellipse(12, 12, 4f, 9f, 0f);
                Line(3, 12, 21, 12);
                break;
            case Ico.Close:
                Line(6, 6, 18, 18); Line(18, 6, 6, 18);
                break;
            case Ico.Info:
                Circle(12, 12, 9);
                Line(12, 11, 12, 17);
                Circle(12, 7.6f, 1.1f, true);
                break;
            case Ico.Motion:
                Line(4, 18, 19, 6);
                Line(19, 6, 13.5f, 6.8f); Line(19, 6, 18.2f, 11.6f);
                Line(4, 12, 9, 12); Line(4, 7, 7, 7);
                break;
            case Ico.Rocky:
                Circle(12, 12, 8.6f);
                Circle(9, 10, 1.5f); Circle(15, 14.2f, 2f); Circle(13.4f, 8.2f, 1.1f);
                break;
            case Ico.Gas:
                Circle(12, 12, 8.6f);
                Line(4.1f, 9, 19.9f, 9); Line(3.6f, 13, 20.4f, 13); Line(4.8f, 16.5f, 19.2f, 16.5f);
                break;
            case Ico.Asteroid:
                Poly(true, false, 6, 8, 11, 4, 17, 6, 20, 11, 18, 17, 12, 20, 6, 17, 4, 12);
                break;
            case Ico.Star:
                Circle(12, 12, 4f, true);
                for (int k = 0; k < 8; k++)
                {
                    float a = k * Mathf.PI / 4f;
                    Line(12 + 7f * Mathf.Cos(a), 12 + 7f * Mathf.Sin(a), 12 + 10f * Mathf.Cos(a), 12 + 10f * Mathf.Sin(a));
                }
                break;
            case Ico.Trash:
                Line(5, 7, 19, 7);
                Poly(false, false, 10, 7, 10, 4.5f, 14, 4.5f, 14, 7);
                Poly(false, false, 7, 7, 8, 20, 16, 20, 17, 7);
                break;
            case Ico.Target:
                Circle(12, 12, 7);
                Circle(12, 12, 2.2f, true);
                Line(12, 2.5f, 12, 5); Line(12, 19, 12, 21.5f); Line(2.5f, 12, 5, 12); Line(19, 12, 21.5f, 12);
                break;
        }
    }
}

// ---------------------------------------------------------------------------------------------
// Интерфейс в стиле «космической песочницы»: нижняя док-панель, выезжающие панели,
// карточка выбранного тела справа. Весь UI строится кодом (UI Toolkit), ассеты не нужны.
// ---------------------------------------------------------------------------------------------
[DefaultExecutionOrder(-100)]
public class HudController : MonoBehaviour
{
    public static bool PointerOverUI;

    public SimulationManager sim;
    public OrbitRenderer orbits;
    public AsteroidBelt belt;
    public AtmosphereShell atmosphere;
    public SunGlare sunGlare;
    public SunLensFlare sunLensFlare;
    public SkySetup sky;
    public CinematicPost post;               // bloom/тонмаппинг (создаётся EffectsBootstrap)
    public PlanetAtmospheres planetAtmo;     // атмосферы остальных планет
    public BodyInspector inspector;          // выбор тел кликом и создание новых
    public PlanetThermal thermal;            // температура планет от звезды
    public GravityGrid grid;                 // гравитационная сетка (G)
    public BodyHand hand;                    // «рука-пинок»
    public StellarEvolution evolution;       // эволюция Солнца
    public EclipseSystem eclipses;           // затмения
    public MarsWeather marsWeather;          // шапки и бури Марса
    public AtmosphericMeteors meteors;       // метеоры в атмосфере

    [Tooltip("Panel Settings с назначенной темой. Перетащи сюда Assets/HudPanel.asset")]
    public PanelSettings panelSettings;

    // ---- палитра ----
    static readonly Color PanelBg = new Color(0.050f, 0.062f, 0.082f, 0.88f);
    static readonly Color Edge = new Color(1, 1, 1, 0.09f);
    static readonly Color Txt = new Color(0.94f, 0.96f, 0.99f, 1f);
    static readonly Color Dim = new Color(0.62f, 0.68f, 0.76f, 1f);
    static readonly Color Accent = new Color(0.38f, 0.74f, 1f, 1f);
    static readonly Color AccentBg = new Color(0.38f, 0.74f, 1f, 0.16f);
    static readonly Color Hover = new Color(1, 1, 1, 0.07f);
    static readonly Color Danger = new Color(1f, 0.45f, 0.45f, 1f);
    static readonly DateTime Epoch = new DateTime(2000, 1, 1, 12, 0, 0);

    const float DockBottom = 14f, DockHeight = 66f;

    UIDocument doc;
    VisualElement root;
    VisualElement topLeft, timeCard, rightCluster, dock, drawer, inspCard, selectHint;
    VisualElement pagesHost;
    Label timeLabel, subLabel, speedLabel, driftLabel, impactLabel, resetHint, drawerTitle;
    IconView pauseIcon, resetIcon, drawerIcon;
    HSlider speedSlider;

    readonly Dictionary<string, VisualElement> pages = new();
    readonly List<Action> syncs = new();       // обновление состояний (чипы, слайдеры)
    readonly List<Action> inspSyncs = new();   // то же для карточки тела (только когда тело выбрано)
    readonly List<Action> bodySyncs = new();   // чипы списка тел (перестраиваются при смене состава)

    VisualElement bodyList;
    string openTab;
    bool paused, objectsBuilt, stars = true;
    double speed = 60;
    float infoTimer, resetArm;

    // ---- карточка тела ----
    Label inspName, inspSub, densLabel, motionInfo, motionNone;
    VisualElement inspDot, tempBar, earthGroup, motionGroup;
    readonly Dictionary<string, VisualElement> inspPages = new();
    string inspTab = "basic";
    CelestialBody lastSel, localSel;

    CelestialBody earth;
    Material earthMat;
    int builtVersion = -1;

    // параметры запуска ударника
    int impPreset = 2;
    float impSpeed = 20f, impAngle = 45f, impDist = 12f;

    CelestialBody Sel => inspector != null ? inspector.Selected : localSel;
    void Select(CelestialBody b) { if (inspector != null) inspector.Select(b); else localSel = b; }

    // Закрыть карточку тела (крестик или Esc): снять выделение и отвязать камеру, она становится свободной
    void CloseInspector()
    {
        Select(null);
        if (sim != null) sim.SetFollow(-1);
    }

    void Awake()
    {
        if (!sim) sim = FindAnyObjectByType<SimulationManager>();
        if (!orbits) orbits = FindAnyObjectByType<OrbitRenderer>();
        if (!belt) belt = FindAnyObjectByType<AsteroidBelt>();
        if (!atmosphere) atmosphere = FindAnyObjectByType<AtmosphereShell>();
        if (!sunGlare) sunGlare = FindAnyObjectByType<SunGlare>();
        if (!sunLensFlare) sunLensFlare = FindAnyObjectByType<SunLensFlare>();
        if (!sky) sky = FindAnyObjectByType<SkySetup>();
        if (!post) post = FindAnyObjectByType<CinematicPost>();
        if (!planetAtmo) planetAtmo = FindAnyObjectByType<PlanetAtmospheres>();
        if (!inspector) inspector = FindAnyObjectByType<BodyInspector>();
        if (!thermal) thermal = FindAnyObjectByType<PlanetThermal>();

        if (!panelSettings)
        {
            Debug.LogError("HudController: не назначен Panel Settings. " +
                           "Перетащи Assets/HudPanel.asset в поле Panel Settings в инспекторе.", this);
            enabled = false;
            return;
        }

        doc = GetComponent<UIDocument>();
        if (!doc) doc = gameObject.AddComponent<UIDocument>();
        doc.panelSettings = panelSettings;
    }

    void Start()
    {
        // EffectsBootstrap создаёт объекты после Awake, поэтому ищем их ещё раз перед построением интерфейса
        if (!post) post = FindAnyObjectByType<CinematicPost>();
        if (!planetAtmo) planetAtmo = FindAnyObjectByType<PlanetAtmospheres>();
        if (!thermal) thermal = FindAnyObjectByType<PlanetThermal>();
        if (!grid) grid = FindAnyObjectByType<GravityGrid>();
        if (!hand) hand = FindAnyObjectByType<BodyHand>();
        if (!evolution) evolution = FindAnyObjectByType<StellarEvolution>();
        if (!eclipses) eclipses = FindAnyObjectByType<EclipseSystem>();
        if (!marsWeather) marsWeather = FindAnyObjectByType<MarsWeather>();
        if (!meteors) meteors = FindAnyObjectByType<AtmosphericMeteors>();
        Build();
    }

    // =========================================================================================
    // Стили и мелкие помощники
    // =========================================================================================
    static void Round(IStyle s, float r)
    {
        s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = r;
    }

    static void Border(IStyle s, float w, Color c)
    {
        s.borderTopWidth = s.borderBottomWidth = s.borderLeftWidth = s.borderRightWidth = w;
        s.borderTopColor = s.borderBottomColor = s.borderLeftColor = s.borderRightColor = c;
    }

    static void Pad(IStyle s, float v, float h)
    {
        s.paddingTop = s.paddingBottom = v;
        s.paddingLeft = s.paddingRight = h;
    }

    static VisualElement Row(VisualElement parent = null)
    {
        var e = new VisualElement();
        e.style.flexDirection = FlexDirection.Row;
        e.style.alignItems = Align.Center;
        parent?.Add(e);
        return e;
    }

    static VisualElement Spacer(VisualElement parent)
    {
        var e = new VisualElement(); e.style.flexGrow = 1; parent.Add(e); return e;
    }

    VisualElement MakeCard(float radius)
    {
        var e = new VisualElement();
        e.style.backgroundColor = PanelBg;
        Round(e.style, radius);
        Border(e.style, 1, Edge);
        return e;
    }

    Label L(string text, float size, Color c, bool bold = false)
    {
        var l = new Label(text) { pickingMode = PickingMode.Ignore };
        l.style.fontSize = size; l.style.color = c;
        l.style.whiteSpace = WhiteSpace.NoWrap;
        if (bold) l.style.unityFontStyleAndWeight = FontStyle.Bold;
        return l;
    }

    // Плавное появление/скрытие (opacity + сдвиг). Состояние хранится в userData.
    void PrepAnimated(VisualElement e)
    {
        e.userData = false;
        e.style.display = DisplayStyle.None;
        e.style.opacity = 0f;
        e.style.transitionProperty = new List<StylePropertyName> { new StylePropertyName("opacity"), new StylePropertyName("translate") };
        e.style.transitionDuration = new List<TimeValue> { new TimeValue(0.18f, TimeUnit.Second) };
    }

    void SetShown(VisualElement e, bool show, Vector2 hiddenOffset)
    {
        bool cur = e.userData is bool b && b;
        if (cur == show) return;
        e.userData = show;
        if (show)
        {
            e.style.translate = new Translate(hiddenOffset.x, hiddenOffset.y);
            e.style.display = DisplayStyle.Flex;
            e.schedule.Execute(() =>
            {
                if (e.userData is bool s && s) { e.style.opacity = 1f; e.style.translate = new Translate(0, 0); }
            }).ExecuteLater(30);
        }
        else
        {
            e.style.opacity = 0f;
            e.style.translate = new Translate(hiddenOffset.x, hiddenOffset.y);
            e.schedule.Execute(() =>
            {
                if (!(e.userData is bool s && s)) e.style.display = DisplayStyle.None;
            }).ExecuteLater(220);
        }
    }

    // Кнопка: подсветка при наведении, активное состояние, необязательная иконка
    VisualElement Btn(VisualElement parent, string text, Action<int> click, Func<bool> active = null,
                      Ico? icon = null, bool primary = false, bool danger = false)
    {
        var b = new VisualElement();
        b.style.flexDirection = FlexDirection.Row;
        b.style.alignItems = Align.Center; b.style.justifyContent = Justify.Center;
        Pad(b.style, 8, 14);
        b.style.marginRight = 8; b.style.marginBottom = 8;
        Round(b.style, 10);
        Border(b.style, 1, Color.clear);

        IconView ic = null;
        if (icon.HasValue) { ic = new IconView(icon.Value, 16, Txt); ic.style.marginRight = 7; b.Add(ic); }
        var lb = L(text, 13.5f, Txt);
        b.Add(lb);

        bool hover = false;
        Action paint = () =>
        {
            bool act = active != null && active();
            Color bg, fg, bd = Color.clear;
            if (primary) { bg = hover ? new Color(0.58f, 0.83f, 1f) : Accent; fg = new Color(0.03f, 0.07f, 0.11f); }
            else if (act) { bg = AccentBg; fg = Accent; bd = new Color(Accent.r, Accent.g, Accent.b, 0.45f); }
            else { bg = hover ? new Color(1, 1, 1, 0.12f) : new Color(1, 1, 1, 0.06f); fg = danger ? Danger : Txt; }
            b.style.backgroundColor = bg;
            lb.style.color = fg;
            if (ic != null) ic.Tint = fg;
            b.style.borderTopColor = b.style.borderBottomColor = b.style.borderLeftColor = b.style.borderRightColor = bd;
        };
        b.RegisterCallback<PointerEnterEvent>(_ => { hover = true; paint(); });
        b.RegisterCallback<PointerLeaveEvent>(_ => { hover = false; paint(); });
        b.RegisterCallback<ClickEvent>(e => click(e.clickCount));
        paint();
        if (active != null) syncs.Add(paint);
        parent.Add(b);
        return b;
    }

    // Круглая кнопка только с иконкой
    VisualElement IconBtn(VisualElement parent, Ico icon, float size, Action click, out IconView iconView, float iconSize = 20)
    {
        var b = new VisualElement();
        b.style.width = size; b.style.height = size; b.style.flexShrink = 0;
        b.style.alignItems = Align.Center; b.style.justifyContent = Justify.Center;
        Round(b.style, size / 2f);
        var ic = new IconView(icon, iconSize, Txt);
        b.Add(ic);
        b.RegisterCallback<PointerEnterEvent>(_ => b.style.backgroundColor = new Color(1, 1, 1, 0.12f));
        b.RegisterCallback<PointerLeaveEvent>(_ => b.style.backgroundColor = Color.clear);
        b.RegisterCallback<ClickEvent>(_ => click());
        parent?.Add(b);
        iconView = ic;
        return b;
    }

    VisualElement ChipRow(VisualElement parent)
    {
        var chips = new VisualElement(); chips.style.flexDirection = FlexDirection.Row; chips.style.flexWrap = Wrap.Wrap;
        chips.style.width = Length.Percent(100); chips.style.marginBottom = 4;
        parent.Add(chips);
        return chips;
    }

    VisualElement PresetCard(VisualElement parent, Ico icon, string text, Func<bool> active, Action click)
    {
        var c = new VisualElement();
        c.style.width = 104; c.style.height = 92;
        c.style.alignItems = Align.Center; c.style.justifyContent = Justify.Center;
        c.style.marginRight = 10; c.style.marginBottom = 10;
        Round(c.style, 14); Border(c.style, 1, Color.clear);
        var ic = new IconView(icon, 34, Dim);
        var lb = L(text, 12.5f, Dim); lb.style.marginTop = 8;
        lb.style.whiteSpace = WhiteSpace.Normal; lb.style.unityTextAlign = TextAnchor.MiddleCenter;
        c.Add(ic); c.Add(lb);
        bool hover = false;
        Action paint = () =>
        {
            bool a = active();
            c.style.backgroundColor = a ? AccentBg : (hover ? new Color(1, 1, 1, 0.09f) : new Color(1, 1, 1, 0.045f));
            Color bd = a ? new Color(Accent.r, Accent.g, Accent.b, 0.6f) : Color.clear;
            c.style.borderTopColor = c.style.borderBottomColor = c.style.borderLeftColor = c.style.borderRightColor = bd;
            ic.Tint = a ? Accent : (hover ? Txt : Dim);
            lb.style.color = a ? Accent : (hover ? Txt : Dim);
        };
        c.RegisterCallback<PointerEnterEvent>(_ => { hover = true; paint(); });
        c.RegisterCallback<PointerLeaveEvent>(_ => { hover = false; paint(); });
        c.RegisterCallback<ClickEvent>(_ => click());
        paint();
        syncs.Add(paint);
        parent.Add(c);
        return c;
    }

    // Слайдер с подписью и значением. width <= 0: на всю ширину контейнера.
    VisualElement AddSlider(VisualElement parent, string title, float lo, float hi, Func<float> get,
                            Action<float> set, Func<float, string> fmt, bool log = false, int steps = 0,
                            Func<bool> when = null, List<Action> list = null, float width = 290f)
    {
        float Map(float t) => log ? lo * Mathf.Pow(hi / lo, t) : Mathf.Lerp(lo, hi, t);
        float Inv(float v) => log ? Mathf.Log(Mathf.Clamp(v, lo, hi) / lo) / Mathf.Log(hi / lo)
                                  : Mathf.InverseLerp(lo, hi, v);

        var cell = new VisualElement();
        if (width > 0f) { cell.style.width = width; cell.style.marginRight = 26; }
        else cell.style.width = Length.Percent(100);
        cell.style.marginBottom = 10;
        var head = new VisualElement(); head.style.flexDirection = FlexDirection.Row;
        head.style.justifyContent = Justify.SpaceBetween;
        var name = L(title, 13, Dim);
        var val = L("", 13, Txt);
        head.Add(name); head.Add(val);
        var s = new HSlider { Steps = steps };
        s.Changed = t => { float v = Map(t); set(v); val.text = fmt(v); };
        cell.Add(head); cell.Add(s); parent.Add(cell);

        (list ?? syncs).Add(() =>
        {
            if (s.Dragging) return;
            if (when != null && !when()) return;   // не синкать скрытые/неприменимые слайдеры
            float v = get();
            s.Set(Inv(v), false);
            val.text = fmt(v);
        });
        return cell;
    }

    static string FmtSpeed(double s)
    {
        if (s < 60) return $"{s:F0} s/s";
        if (s < 3600) return $"{s / 60:F1} min/s";
        if (s < 86400) return $"{s / 3600:F1} h/s";
        if (s < 31557600) return $"{s / 86400:F1} d/s";
        return $"{s / 31557600:F2} yr/s";
    }

    void ApplySpeed() { if (sim) sim.timeScale = paused ? 0 : speed; }

    void ApplyStars()
    {
        var cam = sim && sim.spaceCamera ? sim.spaceCamera.GetComponent<Camera>() : null;
        if (stars && sky && sky.skyMaterial)
        {
            RenderSettings.skybox = sky.skyMaterial;
            if (cam) cam.clearFlags = CameraClearFlags.Skybox;
        }
        else
        {
            RenderSettings.skybox = null;
            if (cam) cam.clearFlags = CameraClearFlags.SolidColor;
        }
    }

    // ---------- земной материал (только SolarSys/Earth) ----------
    Material EarthMat()
    {
        if (earthMat != null) return earthMat;
        if (earth == null && sim != null && sim.Bodies != null)
            earth = Array.Find(sim.Bodies, b => b.name == "Earth");
        if (earth == null || earth.visual == null) return null;
        var r = earth.visual.GetComponent<MeshRenderer>();
        if (r == null) return null;
        earthMat = r.material;
        return earthMat;
    }

    float GetEarthFloat(string prop, float fallback)
    {
        var m = EarthMat();
        return m != null && m.HasProperty(prop) ? m.GetFloat(prop) : fallback;
    }

    void SetEarthFloat(string prop, float value)
    {
        var m = EarthMat();
        if (m != null && m.HasProperty(prop)) m.SetFloat(prop, value);
    }

    bool EarthSelected() => earth != null && Sel == earth;

    // =========================================================================================
    // Построение интерфейса
    // =========================================================================================
    void Build()
    {
        root = doc.rootVisualElement;
        root.pickingMode = PickingMode.Ignore;
        root.style.position = Position.Absolute;
        root.style.left = 0; root.style.top = 0;
        root.style.right = 0; root.style.bottom = 0;
        root.style.color = Txt; root.style.fontSize = 14;

        BuildTopLeft();
        BuildTimeCard();
        BuildRightCluster();
        BuildDrawer();
        BuildInspectorCard();
        BuildSelectHint();
        BuildDock();       // последним: всегда поверх остальных
        ShowPage();
    }

    // ---- слева сверху: орбиты и обзор ----
    void BuildTopLeft()
    {
        topLeft = MakeCard(18);
        topLeft.style.flexDirection = FlexDirection.Row; topLeft.style.alignItems = Align.Center;
        topLeft.style.position = Position.Absolute; topLeft.style.left = 14; topLeft.style.top = 14;
        Pad(topLeft.style, 6, 8);
        root.Add(topLeft);
        if (orbits != null)
        {
            Btn(topLeft, "Orbits (O)", _ => orbits.showOrbits = !orbits.showOrbits, () => orbits.showOrbits, Ico.Orbit);
            var ov = Btn(topLeft, "System overview", _ => orbits.Overview(), null, Ico.Overview);
            ov.style.marginRight = 0;
            foreach (var c in topLeft.Children()) c.style.marginBottom = 0;
        }
        else topLeft.style.display = DisplayStyle.None;
    }

    // ---- слева снизу: время ----
    void BuildTimeCard()
    {
        timeCard = MakeCard(18);
        timeCard.style.position = Position.Absolute;
        timeCard.style.left = 14; timeCard.style.bottom = DockBottom;
        timeCard.style.height = DockHeight;
        timeCard.style.flexDirection = FlexDirection.Row; timeCard.style.alignItems = Align.Center;
        Pad(timeCard.style, 0, 12);
        root.Add(timeCard);

        var pauseBtn = IconBtn(timeCard, Ico.Pause, 46, () => { paused = !paused; ApplySpeed(); }, out pauseIcon, 24);
        pauseBtn.style.backgroundColor = new Color(1, 1, 1, 0.07f);

        var resetBtn = IconBtn(timeCard, Ico.Reset, 38, OnResetClick, out resetIcon, 20);
        resetBtn.style.marginLeft = 4;
        resetHint = L("Click again", 12, Danger);
        resetHint.style.display = DisplayStyle.None; resetHint.style.marginLeft = 2;
        timeCard.Add(resetHint);

        var tcol = new VisualElement(); tcol.style.marginLeft = 12; tcol.style.width = 150;
        timeLabel = L("", 17, Txt, true); subLabel = L("", 12, Dim);
        tcol.Add(timeLabel); tcol.Add(subLabel); timeCard.Add(tcol);

        var scol = new VisualElement(); scol.style.marginLeft = 8; scol.style.width = 190;
        speedLabel = L("", 13, Txt);
        speedSlider = new HSlider();
        speedSlider.Changed = t =>
        {
            speed = Math.Pow(10, t * 8.0);           // 1 с/с .. ~3 года/с
            speedLabel.text = FmtSpeed(speed);
            ApplySpeed();
        };
        scol.Add(speedLabel); scol.Add(speedSlider); timeCard.Add(scol);

        speed = sim && sim.timeScale > 0 ? sim.timeScale : 60;
        speedSlider.Set(Mathf.Clamp01(Mathf.Log10((float)speed) / 8f), false);
        speedLabel.text = FmtSpeed(speed);
    }

    void OnResetClick()
    {
        if (resetArm > 0f) { resetArm = 0f; ApplyResetVisual(false); sim.ResetSimulation(); return; }
        resetArm = 2.5f;
        ApplyResetVisual(true);
    }

    void ApplyResetVisual(bool armed)
    {
        resetIcon.Tint = armed ? Danger : Txt;
        resetHint.style.display = armed ? DisplayStyle.Flex : DisplayStyle.None;
    }

    // ---- справа снизу: скриншот ----
    void BuildRightCluster()
    {
        rightCluster = MakeCard(18);
        rightCluster.style.position = Position.Absolute;
        rightCluster.style.right = 14; rightCluster.style.bottom = DockBottom;
        rightCluster.style.height = DockHeight;
        rightCluster.style.flexDirection = FlexDirection.Row; rightCluster.style.alignItems = Align.Center;
        Pad(rightCluster.style, 0, 10);
        root.Add(rightCluster);

        var b = Btn(rightCluster, "Screenshot", _ => StartCoroutine(Photo()), null, Ico.Camera);
        b.style.marginRight = 0; b.style.marginBottom = 0;

        var hint = L("H hide · P pause · F5 reset · N new body · Del delete", 12, new Color(1, 1, 1, 0.38f));
        hint.style.position = Position.Absolute;
        hint.style.right = 18; hint.style.bottom = DockBottom + DockHeight + 8;
        root.Add(hint);
    }

    // ---- нижняя док-панель ----
    void BuildDock()
    {
        var host = Row(root);
        host.pickingMode = PickingMode.Ignore;
        host.style.position = Position.Absolute;
        host.style.left = 0; host.style.right = 0; host.style.bottom = DockBottom;
        host.style.justifyContent = Justify.Center;

        dock = MakeCard(20);
        dock.style.flexDirection = FlexDirection.Row;
        dock.style.height = DockHeight; dock.style.alignItems = Align.Center;
        Pad(dock.style, 0, 6);
        host.Add(dock);

        if (inspector != null) DockButton("add", Ico.Add, "Add");
        DockButton("bodies", Ico.Bodies, "Bodies");
        DockButton("impact", Ico.Impact, "Impact");
        DockButton("view", Ico.View, "View");
        DockButton("graphics", Ico.Graphics, "Graphics");
        DockButton("sim", Ico.Sim, "Simulation");
    }

    void DockButton(string key, Ico icon, string text)
    {
        var b = new VisualElement();
        b.style.width = 84; b.style.height = 54;
        b.style.alignItems = Align.Center; b.style.justifyContent = Justify.Center;
        b.style.marginLeft = b.style.marginRight = 2;
        Round(b.style, 14);
        var ic = new IconView(icon, 26, Dim);
        var lb = L(text, 12.5f, Dim); lb.style.marginTop = 3;
        b.Add(ic); b.Add(lb);

        bool hover = false;
        Action paint = () =>
        {
            bool a = openTab == key;
            b.style.backgroundColor = a ? AccentBg : (hover ? Hover : Color.clear);
            Color c = a ? Accent : (hover ? Txt : Dim);
            ic.Tint = c; lb.style.color = c;
        };
        b.RegisterCallback<PointerEnterEvent>(_ => { hover = true; paint(); });
        b.RegisterCallback<PointerLeaveEvent>(_ => { hover = false; paint(); });
        b.RegisterCallback<ClickEvent>(_ => { openTab = openTab == key ? null : key; ShowPage(); });
        paint();
        syncs.Add(paint);
        dock.Add(b);
    }

    // ---- выезжающая панель над доком ----
    void BuildDrawer()
    {
        var host = Row(root);
        host.pickingMode = PickingMode.Ignore;
        host.style.position = Position.Absolute;
        host.style.left = 0; host.style.right = 0; host.style.bottom = DockBottom + DockHeight + 12;
        host.style.justifyContent = Justify.Center;

        drawer = MakeCard(20);
        drawer.style.width = Length.Percent(92);
        drawer.style.maxWidth = 1240;
        Pad(drawer.style, 16, 22);
        PrepAnimated(drawer);
        host.Add(drawer);

        var head = Row(drawer);
        head.style.marginBottom = 12;
        drawerIcon = new IconView(Ico.Add, 20, Accent); drawerIcon.style.marginRight = 10;
        head.Add(drawerIcon);
        drawerTitle = L("", 16, Txt, true);
        head.Add(drawerTitle);
        Spacer(head);
        IconBtn(head, Ico.Close, 34, () => { openTab = null; ShowPage(); }, out _, 16);

        pagesHost = new VisualElement();
        drawer.Add(pagesHost);

        if (inspector != null) BuildAddPage();
        BuildObjectsPage();
        BuildImpactPage();
        BuildViewPage();
        BuildGraphicsPage();
        BuildSimPage();
    }

    VisualElement NewPage(string key)
    {
        var p = new VisualElement();
        p.style.flexDirection = FlexDirection.Row; p.style.flexWrap = Wrap.Wrap;
        p.style.display = DisplayStyle.None;
        pagesHost.Add(p); pages[key] = p;
        return p;
    }

    static string TabTitle(string key)
    {
        switch (key)
        {
            case "add": return "Add body";
            case "bodies": return "Bodies";
            case "impact": return "Impact";
            case "view": return "View";
            case "graphics": return "Graphics";
            case "sim": return "Simulation";
            default: return "";
        }
    }

    static Ico TabIcon(string key)
    {
        switch (key)
        {
            case "add": return Ico.Add;
            case "bodies": return Ico.Bodies;
            case "impact": return Ico.Impact;
            case "view": return Ico.View;
            case "graphics": return Ico.Graphics;
            default: return Ico.Sim;
        }
    }

    void ShowPage()
    {
        foreach (var kv in pages) kv.Value.style.display = kv.Key == openTab ? DisplayStyle.Flex : DisplayStyle.None;
        if (openTab != null) { drawerTitle.text = TabTitle(openTab); drawerIcon.Icon = TabIcon(openTab); }
        SetShown(drawer, openTab != null, new Vector2(0, 14));
    }

    // ---- вкладка «Добавить» ----
    void BuildAddPage()
    {
        var p = NewPage("add");
        var cards = ChipRow(p);
        Ico[] icons = { Ico.Rocky, Ico.Gas, Ico.Asteroid, Ico.Star };
        for (int i = 0; i < BodyInspector.PresetCount; i++)
        {
            int idx = i;
            PresetCard(cards, icons[Mathf.Min(i, icons.Length - 1)], BodyInspector.PresetNames[i],
                       () => inspector.presetIndex == idx, () => inspector.presetIndex = idx);
        }

        AddSlider(p, "Distance in front of camera", 3f, 9.5f, () => inspector.spawnLog, v => inspector.spawnLog = v,
                  v => $"{Math.Pow(10, v):N0} km");

        var modes = ChipRow(p);
        Btn(modes, "Orbit around primary", _ => inspector.throwMode = false, () => !inspector.throwMode);
        Btn(modes, "Throw along view", _ => inspector.throwMode = true, () => inspector.throwMode);

        var orbitCell = AddSlider(p, "Speed (× circular)", 0f, 1.6f, () => inspector.orbitFactor,
                                  v => inspector.orbitFactor = v, v => $"{v:F2}");
        var throwCell = AddSlider(p, "Throw speed", 1f, 100f, () => inspector.throwSpeed,
                                  v => inspector.throwSpeed = v, v => $"{v:F1} km/s");
        syncs.Add(() =>
        {
            orbitCell.style.display = inspector.throwMode ? DisplayStyle.None : DisplayStyle.Flex;
            throwCell.style.display = inspector.throwMode ? DisplayStyle.Flex : DisplayStyle.None;
        });

        var row = ChipRow(p);
        Btn(row, "Create (N)", _ => inspector.SpawnNow(), null, Ico.Add, primary: true);
    }

    // ---- вкладка «Тела» ----
    void BuildObjectsPage()
    {
        var p = NewPage("bodies");
        bodyList = new VisualElement();
        bodyList.style.flexDirection = FlexDirection.Row; bodyList.style.flexWrap = Wrap.Wrap;
        bodyList.style.width = Length.Percent(100); bodyList.style.marginBottom = 4;
        p.Add(bodyList);
        var hint = L("Click: fly to the body and follow it · click a body in the scene: open its properties", 12.5f, Dim);
        p.Add(hint);
    }

    // Список тел перестраивается при любом изменении состава (sim.Version)
    void RebuildBodies()
    {
        bodySyncs.Clear();
        bodyList.Clear();

        foreach (var body in sim.Bodies)
        {
            var b = body;
            var chip = new VisualElement();
            chip.style.flexDirection = FlexDirection.Row; chip.style.alignItems = Align.Center;
            Pad(chip.style, 8, 14);
            chip.style.marginRight = 8; chip.style.marginBottom = 8;
            Round(chip.style, 10); Border(chip.style, 1, Color.clear);

            var dot = new VisualElement { pickingMode = PickingMode.Ignore };
            dot.style.width = 12; dot.style.height = 12; Round(dot.style, 6);
            dot.style.marginRight = 8;
            Color c = b.color; c.a = 1f;
            dot.style.backgroundColor = c;
            var lb = L(b.name, 13.5f, Txt);
            chip.Add(dot); chip.Add(lb);

            bool hover = false;
            Action paint = () =>
            {
                bool a = Sel == b;
                chip.style.backgroundColor = a ? AccentBg : (hover ? new Color(1, 1, 1, 0.12f) : new Color(1, 1, 1, 0.06f));
                Color bd = a ? new Color(Accent.r, Accent.g, Accent.b, 0.45f) : Color.clear;
                chip.style.borderTopColor = chip.style.borderBottomColor = chip.style.borderLeftColor = chip.style.borderRightColor = bd;
                lb.style.color = a ? Accent : Txt;
            };
            chip.RegisterCallback<PointerEnterEvent>(_ => { hover = true; paint(); });
            chip.RegisterCallback<PointerLeaveEvent>(_ => { hover = false; paint(); });
            chip.RegisterCallback<ClickEvent>(_ => { Select(b); sim.GoToBody(b); });   // один клик: выбрать и сразу лететь
            paint();
            bodySyncs.Add(paint);
            bodyList.Add(chip);
        }

        earth = Array.Find(sim.Bodies, b => b.name == "Earth");
        builtVersion = sim.Version;
        objectsBuilt = true;
    }

    // ---- вкладка «Удар» ----
    void BuildImpactPage()
    {
        var p = NewPage("impact");
        var presets = ChipRow(p);
        for (int i = 0; i < ImpactorPreset.All.Length; i++)
        {
            int idx = i;
            Btn(presets, ImpactorPreset.All[i].name, _ => impPreset = idx, () => impPreset == idx);
        }

        AddSlider(p, "Speed at infinity", 3f, 72f, () => impSpeed, v => impSpeed = v, v => $"{v:F0} km/s");
        AddSlider(p, "Angle to horizon", 5f, 90f, () => impAngle, v => impAngle = v, v => $"{v:F0}°");
        AddSlider(p, "Start distance (target radii)", 4f, 40f, () => impDist, v => impDist = v, v => $"{v:F0}");

        var row = ChipRow(p);
        Btn(row, "Launch impactor", _ =>
        {
            paused = false;
            sim.LaunchImpactor(impPreset, impSpeed, impAngle, impDist);
            ApplyStars();
        }, null, Ico.Impact, primary: true);
        Btn(row, "Finish merge", _ => sim.FinishGiant());
        Btn(row, "Slow-mo before impact", _ => sim.autoSlowMo = !sim.autoSlowMo, () => sim.autoSlowMo);
        Btn(row, "Planet shattering", _ => PlanetShatter.Enabled = !PlanetShatter.Enabled, () => PlanetShatter.Enabled);
        Btn(row, "Realistic impact", _ => ContactSim.Realistic = !ContactSim.Realistic, () => ContactSim.Realistic);
        Btn(row, "Cinematic impact", _ => ContactSim.Cinematic = !ContactSim.Cinematic, () => ContactSim.Cinematic);

        impactLabel = L("", 13, Dim);
        impactLabel.style.whiteSpace = WhiteSpace.Normal;
        impactLabel.style.width = Length.Percent(100);
        p.Add(impactLabel);
    }

    // ---- вкладка «Вид» ----
    void BuildViewPage()
    {
        var p = NewPage("view");
        var chips = ChipRow(p);
        if (orbits != null) Btn(chips, "Orbits", _ => orbits.showOrbits = !orbits.showOrbits, () => orbits.showOrbits, Ico.Orbit);
        if (belt != null) Btn(chips, "Asteroid belt", _ => belt.show = !belt.show, () => belt.show, Ico.Asteroid);
        if (orbits != null) Btn(chips, "System overview", _ => orbits.Overview(), null, Ico.Overview);
        if (grid) Btn(chips, "Gravity grid (G)", _ => grid.show = !grid.show, () => grid.show);
        if (hand) Btn(chips, "Flick hand", _ => hand.handEnabled = !hand.handEnabled, () => hand.handEnabled);
        if (hand)
        {
            var hh = L("Flick hand: hold a body with the left mouse button, drag and release to give it an impulse. Shift: finer, Ctrl: stronger, Esc: cancel.", 12, Dim);
            hh.style.width = Length.Percent(100); hh.style.whiteSpace = WhiteSpace.Normal; hh.style.marginBottom = 8;
            p.Add(hh);
        }
        if (grid) AddSlider(p, "Grid depth", 0.1f, 3f, () => grid.depth, v => grid.depth = v, v => $"×{v:F1}");

        AddSlider(p, "Field of view", 20f, 100f, () => sim.spaceCamera.GetComponent<Camera>().fieldOfView,
                  v => sim.spaceCamera.GetComponent<Camera>().fieldOfView = v, v => $"{v:F0}°");
        AddSlider(p, "Camera speed", 0.001f, 1000f, () => (float)sim.spaceCamera.speedMultiplier,
                  v => sim.spaceCamera.speedMultiplier = v, v => $"×{v:G3}", true);
    }

    // ---- вкладка «Графика» ----
    void BuildGraphicsPage()
    {
        var p = NewPage("graphics");
        var chips = ChipRow(p);
        if (sunGlare) Btn(chips, "Sun glare", _ => sunGlare.show = !sunGlare.show, () => sunGlare.show);
        if (sunLensFlare) Btn(chips, "Lens flares", _ => sunLensFlare.show = !sunLensFlare.show, () => sunLensFlare.show);
        if (sunGlare) Btn(chips, "Distance-based glare", _ =>
        {
            bool v = !sunGlare.distanceFade;
            sunGlare.distanceFade = v;
            if (sunLensFlare) sunLensFlare.distanceFade = v;
        }, () => sunGlare.distanceFade);
        if (atmosphere) Btn(chips, "Earth atmosphere", _ => atmosphere.show = !atmosphere.show, () => atmosphere.show);
        if (planetAtmo) Btn(chips, "Planet atmospheres", _ => planetAtmo.show = !planetAtmo.show, () => planetAtmo.show);
        if (eclipses) Btn(chips, "Eclipses", _ => eclipses.show = !eclipses.show, () => eclipses.show);
        if (marsWeather) Btn(chips, "Mars weather", _ => marsWeather.show = !marsWeather.show, () => marsWeather.show);
        if (meteors) Btn(chips, "Meteors", _ => meteors.show = !meteors.show, () => meteors.show);
        if (post) Btn(chips, "Bloom & color", _ => post.show = !post.show, () => post.show);
        if (sky) Btn(chips, "Starry sky", _ => { stars = !stars; ApplyStars(); }, () => stars);

        if (sunGlare)
        {
            AddSlider(p, "Glare brightness", 0f, 20f, () => sunGlare.intensity, v => sunGlare.intensity = v, v => $"{v:F1}");
            AddSlider(p, "Distance influence", 0f, 2f, () => sunGlare.distanceExponent,
                      v => { sunGlare.distanceExponent = v; if (sunLensFlare) sunLensFlare.distanceExponent = v; }, v => $"{v:F2}");
            AddSlider(p, "Glow size", 0.2f, 2f, () => sunGlare.sizeScale, v => sunGlare.sizeScale = v, v => $"×{v:F2}");
        }
        if (sunLensFlare)
            AddSlider(p, "Flare brightness", 0f, 5f, () => sunLensFlare.intensity, v => sunLensFlare.intensity = v, v => $"{v:F2}");
        if (atmosphere)
            AddSlider(p, "Atmosphere glow", 0f, 20f, () => atmosphere.sunIntensity, v => atmosphere.sunIntensity = v, v => $"{v:F1}");
        if (post)
        {
            AddSlider(p, "Bloom strength", 0f, 3f, () => post.bloomIntensity, v => post.bloomIntensity = v, v => $"{v:F2}");
            AddSlider(p, "Bloom threshold", 0.3f, 3f, () => post.bloomThreshold, v => post.bloomThreshold = v, v => $"{v:F2}");
            AddSlider(p, "Saturation", -50f, 50f, () => post.saturation, v => post.saturation = v, v => $"{v:F0}");
            AddSlider(p, "Vignette", 0f, 0.6f, () => post.vignette, v => post.vignette = v, v => $"{v:F2}");
        }
        if (orbits) AddSlider(p, "Orbit opacity", 0.1f, 3f, () => orbits.opacityMul, v => orbits.opacityMul = v, v => $"×{v:F1}");
        if (belt)
        {
            AddSlider(p, "Belt brightness", 0.2f, 6f, () => belt.brightness, v => belt.brightness = v, v => $"{v:F1}");
            AddSlider(p, "Asteroid size", 1f, 500f, () => belt.sizeExaggeration, v => belt.sizeExaggeration = v, v => $"×{v:F0}", true);
            AddSlider(p, "Min dot size", 1f, 6f, () => belt.minPixels, v => belt.minPixels = v, v => $"{v:F1} px");
            AddSlider(p, "Dust fineness", 0.3f, 1.5f, () => belt.fineness, v => belt.fineness = v, v => $"×{v:F2}");
            AddSlider(p, "Brightness spread", 0f, 1f, () => belt.sparkle, v => belt.sparkle = v, v => $"{v:F2}");
            AddSlider(p, "Belt color", 0f, 1f, () => 1f - belt.neutral, v => belt.neutral = 1f - v, v => $"{v:F2}");
        }
    }

    // ---- вкладка «Расчёт» ----
    void BuildSimPage()
    {
        var p = NewPage("sim");
        AddSlider(p, "Integrator", 0f, 2f, () => (int)sim.integratorType,
                  v => sim.integratorType = (SimulationManager.IntegratorType)Mathf.RoundToInt(v),
                  v => ((SimulationManager.IntegratorType)Mathf.RoundToInt(v)).ToString(), false, 2);
        AddSlider(p, "Max step", 60f, 7200f, () => (float)sim.maxStepSeconds, v => sim.maxStepSeconds = v,
                  v => $"{v:F0} s", true);
        if (thermal)
        {
            var row = ChipRow(p);
            Btn(row, "Star heating of planets", _ => thermal.active = !thermal.active, () => thermal.active);
            AddSlider(p, "Star influence on temperature", 0f, 2f, () => thermal.strength, v => thermal.strength = v, v => $"{v:F2}");
        }
        if (evolution)
        {
            var title = L("Sun evolution", 14, Txt, true);
            title.style.width = Length.Percent(100); title.style.marginTop = 6; title.style.marginBottom = 4;
            p.Add(title);
            var erow = ChipRow(p);
            Btn(erow, "Enable", _ => evolution.Toggle(), () => evolution.active);
            Btn(erow, "Auto-play", _ => { evolution.autoPlay = !evolution.autoPlay; if (evolution.autoPlay) evolution.active = true; }, () => evolution.autoPlay);
            Btn(erow, "Today", _ => evolution.GoToday());
            AddSlider(p, "Sun age", 0f, 1f, () => evolution.progress, v => evolution.SetProgress(v), v => evolution.Describe(v));
            AddSlider(p, "Auto-play speed", 0.2f, 5f, () => evolution.autoSpeed, v => evolution.autoSpeed = v, v => $"×{v:F1}", true);
            var evoLabel = L("", 12.5f, Dim);
            evoLabel.style.width = Length.Percent(100); evoLabel.style.whiteSpace = WhiteSpace.Normal; evoLabel.style.marginBottom = 6;
            p.Add(evoLabel);
            syncs.Add(() => evoLabel.text = evolution.Status);
        }
        driftLabel = L("", 13, Dim);
        driftLabel.style.marginTop = 6; driftLabel.style.width = Length.Percent(100);
        p.Add(driftLabel);
    }

    // ---- справа: карточка выбранного тела ----
    void BuildInspectorCard()
    {
        inspCard = MakeCard(20);
        inspCard.style.position = Position.Absolute;
        inspCard.style.right = 14; inspCard.style.top = 14;
        inspCard.style.width = 384;
        PrepAnimated(inspCard);
        root.Add(inspCard);

        // шапка
        var head = Row(inspCard);
        Pad(head.style, 16, 18);
        inspDot = new VisualElement { pickingMode = PickingMode.Ignore };
        inspDot.style.width = 42; inspDot.style.height = 42; Round(inspDot.style, 21);
        Border(inspDot.style, 2, new Color(1, 1, 1, 0.25f));
        inspDot.style.marginRight = 14; inspDot.style.flexShrink = 0;
        head.Add(inspDot);
        var col = new VisualElement();
        inspName = L("", 21, Txt, true); inspSub = L("", 12.5f, Dim);
        col.Add(inspName); col.Add(inspSub); head.Add(col);
        Spacer(head);
        IconBtn(head, Ico.Close, 34, CloseInspector, out _, 16);

        // вкладки
        var tabs = Row(inspCard);
        tabs.style.borderTopWidth = 1; tabs.style.borderTopColor = Edge;
        tabs.style.borderBottomWidth = 1; tabs.style.borderBottomColor = Edge;
        InspTab(tabs, "basic", Ico.Info, "Basic");
        InspTab(tabs, "motion", Ico.Motion, "Motion");
        InspTab(tabs, "spin", Ico.Reset, "Rotation");

        // страницы
        var body = new VisualElement(); Pad(body.style, 14, 18);
        inspCard.Add(body);
        VisualElement NewInspPage(string key)
        {
            var pg = new VisualElement(); pg.style.display = DisplayStyle.None;
            body.Add(pg); inspPages[key] = pg; return pg;
        }

        CelestialBody S() => Sel;

        // --- Основное ---
        var basic = NewInspPage("basic");
        AddSlider(basic, "Radius", 1f, 3.16e6f, () => (float)S().radius,
                  v => { var b = S(); b.radius = v; sim.ApplyScale(b); sim.NotifyChanged(); },
                  v => $"{v:N0} km", true, 0, null, inspSyncs, 0);
        AddSlider(basic, "Mass", 1e15f, 1e33f, () => (float)S().mass,
                  v => { S().mass = v; sim.NotifyChanged(); },
                  v => BodyInspector.FormatMass(v), true, 0, null, inspSyncs, 0);
        var mrow = ChipRow(basic);
        foreach (var k in new[] { 0.1, 0.5, 2.0, 10.0 })
        {
            double kk = k;
            var bm = Btn(mrow, "×" + k.ToString("G", System.Globalization.CultureInfo.InvariantCulture), _ => { S().mass *= kk; sim.NotifyChanged(); });
            bm.style.paddingLeft = bm.style.paddingRight = 11; bm.style.paddingTop = bm.style.paddingBottom = 6;
        }
        AddSlider(basic, "Temperature", 3.16f, 39810f, () => (float)S().temperature,
                  v => { var b = S(); b.temperature = v; if (b.isStar) b.recolor = true; sim.ApplyThermal(b); },
                  v => $"{v:N0} K", true, 0, null, inspSyncs, 0);
        tempBar = new VisualElement(); tempBar.style.height = 6; Round(tempBar.style, 3); tempBar.style.marginBottom = 10;
        basic.Add(tempBar);
        inspSyncs.Add(() => tempBar.style.backgroundColor = Blackbody.FromKelvin((float)S().temperature));
        var trow = ChipRow(basic);
        Btn(trow, "Heat to 2500 K", _ => { var b = S(); b.temperature = 2500; if (b.isStar) b.recolor = true; sim.ApplyThermal(b); });
        Btn(trow, "Cool to 100 K", _ => { var b = S(); b.temperature = 100; if (b.isStar) b.recolor = true; sim.ApplyThermal(b); });
        densLabel = L("", 12.5f, Dim); densLabel.style.whiteSpace = WhiteSpace.Normal;
        basic.Add(densLabel);

        earthGroup = new VisualElement();
        earthGroup.style.marginTop = 12; earthGroup.style.paddingTop = 12;
        earthGroup.style.borderTopWidth = 1; earthGroup.style.borderTopColor = Edge;
        earthGroup.Add(L("Earth", 13, Txt, true));
        earthGroup.style.display = DisplayStyle.None;
        basic.Add(earthGroup);
        ((Label)earthGroup[0]).style.marginBottom = 8;
        AddSlider(earthGroup, "Relief", 0f, 3f, () => GetEarthFloat("_BumpStrength", 1f), v => SetEarthFloat("_BumpStrength", v),
                  v => $"{v:F2}", false, 0, EarthSelected, inspSyncs, 0);
        AddSlider(earthGroup, "Clouds", 0f, 2f, () => GetEarthFloat("_CloudBrightness", 1f), v => SetEarthFloat("_CloudBrightness", v),
                  v => $"{v:F2}", false, 0, EarthSelected, inspSyncs, 0);
        AddSlider(earthGroup, "Auroras", 0f, 3f, () => GetEarthFloat("_AuroraStrength", 0.8f), v => SetEarthFloat("_AuroraStrength", v),
                  v => $"{v:F2}", false, 0, EarthSelected, inspSyncs, 0);

        // --- Движение ---
        var motion = NewInspPage("motion");
        motionNone = L("Center body of the system: it does not orbit another body.", 13, Dim);
        motionNone.style.whiteSpace = WhiteSpace.Normal;
        motion.Add(motionNone);
        motionGroup = new VisualElement(); motion.Add(motionGroup);
        motionInfo = L("", 13, Txt); motionInfo.style.whiteSpace = WhiteSpace.Normal; motionInfo.style.marginBottom = 12;
        motionGroup.Add(motionInfo);

        bool Orb(out CelestialBody pr, out Vector3d rel, out Vector3d vr, out double vc)
        {
            var b = S(); pr = sim.FindPrimary(b);
            rel = default; vr = default; vc = 0;
            if (pr == null) return false;
            rel = b.position - pr.position; vr = b.velocity - pr.velocity;
            vc = Math.Sqrt(Constants.G * (pr.mass + b.mass) / Math.Max(rel.Magnitude, 1e-9));
            return true;
        }
        AddSlider(motionGroup, "× circular speed", 0f, 2.5f,
                  () => Orb(out _, out _, out var vr, out var vc) && vc > 0 ? (float)(vr.Magnitude / vc) : 0f,
                  v =>
                  {
                      if (Orb(out var pr, out _, out var vr, out var vc) && vr.SqrMagnitude > 0)
                      { S().velocity = pr.velocity + vr.Normalized * (v * vc); sim.NotifyChanged(); }
                  },
                  v => $"{v:F2}", false, 0, null, inspSyncs, 0);
        var mv = ChipRow(motionGroup);
        Btn(mv, "Circular orbit", _ =>
        {
            if (!Orb(out var pr, out var rel, out var vr, out var vc)) return;
            Vector3d h = Vector3d.Cross(rel, vr);
            if (h.SqrMagnitude < 1e-12) h = new Vector3d(0, 1, 0);
            Vector3d t = Vector3d.Cross(h.Normalized, rel).Normalized;   // направление движения
            S().velocity = pr.velocity + t * vc;
            sim.NotifyChanged();
        });
        Btn(mv, "Stop", _ =>
        {
            var pr = sim.FindPrimary(S());
            if (pr != null) { S().velocity = pr.velocity; sim.NotifyChanged(); }
        });

        // --- Вращение ---
        var spin = NewInspPage("spin");
        AddSlider(spin, "Axial tilt", 0f, 180f, () => (float)S().axialTilt, v => S().axialTilt = v, v => $"{v:F1}°",
                  false, 0, null, inspSyncs, 0);
        AddSlider(spin, "Rotation period", 0.5f, 8000f, () => (float)(Math.Abs(S().rotationPeriod) / 3600.0),
                  v => { var b = S(); b.rotationPeriod = (b.rotationPeriod < 0 ? -1.0 : 1.0) * v * 3600.0; },
                  v => $"{v:F1} h", true, 0, null, inspSyncs, 0);

        // подвал
        var foot = Row(inspCard);
        foot.style.borderTopWidth = 1; foot.style.borderTopColor = Edge;
        Pad(foot.style, 12, 14);
        var go = Btn(foot, "Go to", _ => { var b = Sel; if (b != null) sim.GoToBody(b); }, null, Ico.Target);
        var fl = Btn(foot, "Follow", _ => { var b = Sel; if (b != null) sim.Follow(b); }, null, Ico.Eye);
        Spacer(foot);
        var del = Btn(foot, "Delete", _ => { if (inspector != null) inspector.DeleteSelectedBody(); }, null, Ico.Trash, false, true);
        del.style.marginRight = 0;
        go.style.marginBottom = fl.style.marginBottom = del.style.marginBottom = 0;
        inspSyncs.Add(() => del.style.display = (sim.Bodies.Length > 0 && Sel == sim.Bodies[0]) ? DisplayStyle.None : DisplayStyle.Flex);

        ShowInspTab();
    }

    void InspTab(VisualElement row, string key, Ico icon, string text)
    {
        var t = new VisualElement();
        t.style.flexGrow = 1; t.style.flexBasis = 0;
        t.style.flexDirection = FlexDirection.Row;
        t.style.alignItems = Align.Center; t.style.justifyContent = Justify.Center;
        t.style.paddingTop = t.style.paddingBottom = 11;
        t.style.borderBottomWidth = 2; t.style.borderBottomColor = Color.clear;
        var ic = new IconView(icon, 16, Dim); ic.style.marginRight = 6;
        var lb = L(text, 13, Dim);
        t.Add(ic); t.Add(lb);
        bool hover = false;
        Action paint = () =>
        {
            bool a = inspTab == key;
            Color c = a ? Accent : (hover ? Txt : Dim);
            ic.Tint = c; lb.style.color = c;
            t.style.borderBottomColor = a ? Accent : Color.clear;
            t.style.backgroundColor = hover && !a ? Hover : Color.clear;
        };
        t.RegisterCallback<PointerEnterEvent>(_ => { hover = true; paint(); });
        t.RegisterCallback<PointerLeaveEvent>(_ => { hover = false; paint(); });
        t.RegisterCallback<ClickEvent>(_ => { inspTab = key; ShowInspTab(); });
        paint();
        syncs.Add(paint);
        row.Add(t);
    }

    void ShowInspTab()
    {
        foreach (var kv in inspPages) kv.Value.style.display = kv.Key == inspTab ? DisplayStyle.Flex : DisplayStyle.None;
    }

    // подсказка справа сверху, пока ничего не выбрано
    void BuildSelectHint()
    {
        selectHint = L("Click a body in the scene to open its properties", 13, new Color(1, 1, 1, 0.5f));
        selectHint.style.position = Position.Absolute;
        selectHint.style.right = 22; selectHint.style.top = 20;
        PrepAnimated(selectHint);
        root.Add(selectHint);
        SetShown(selectHint, true, new Vector2(0, -6));
    }

    IEnumerator Photo()
    {
        root.style.display = DisplayStyle.None;
        yield return null; yield return null;
        string path = System.IO.Path.Combine(Application.persistentDataPath, $"SolarSys_{DateTime.Now:yyyyMMdd_HHmmss}.png");
        ScreenCapture.CaptureScreenshot(path);
        yield return null; yield return null;
        root.style.display = DisplayStyle.Flex;
        Debug.Log("Скриншот: " + path);
    }

    // =========================================================================================
    // Обновление
    // =========================================================================================
    bool Over(VisualElement e, Vector2 pp)
    {
        if (e == null || e.resolvedStyle.display == DisplayStyle.None) return false;
        if (e.userData is bool shown && !shown) return false;
        return e.worldBound.Contains(pp);
    }

    bool ComputePointerOver()
    {
        if (root == null || root.panel == null || root.resolvedStyle.display == DisplayStyle.None) return false;
        var mouse = Mouse.current;
        if (mouse == null) return false;
        Vector2 sp = mouse.position.ReadValue();
        Vector2 pp = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(sp.x, Screen.height - sp.y));
        return Over(topLeft, pp) || Over(timeCard, pp) || Over(rightCluster, pp) || Over(dock, pp)
            || Over(drawer, pp) || Over(inspCard, pp);
    }

    void UpdateInspectorTexts()
    {
        var b = Sel;
        if (b == null) return;
        var pr = sim.FindPrimary(b);

        string kind = b.kind == BodyKind.Star || b.isStar ? "Star"
                    : b.kind == BodyKind.Moon ? "Moon"
                    : b.kind == BodyKind.Impactor ? "Impactor" : "Planet";
        inspSub.text = pr == null ? $"{kind} · system center" : $"{kind} · orbiting {pr.name}";

        double vol = 4.0 / 3.0 * Math.PI * b.radius * b.radius * b.radius;   // км³
        double rho = b.mass / (vol * 1e9);                                  // кг/м³
        densLabel.text = $"Volume: {vol:E2} km³ ({vol / 1.0832e12:G3} Earth volumes)\nDensity: {rho:N0} kg/m³";

        if (pr != null)
        {
            Vector3d rel = b.position - pr.position;
            Vector3d vr = b.velocity - pr.velocity;
            double vc = Math.Sqrt(Constants.G * (pr.mass + b.mass) / Math.Max(rel.Magnitude, 1e-9));
            string dist = rel.Magnitude > 0.05 * Constants.AU ? $"{rel.Magnitude / Constants.AU:F3} AU" : $"{rel.Magnitude:N0} km";
            motionInfo.text = $"Distance to {pr.name}: {dist}\nSpeed: {vr.Magnitude:F2} km/s\n" +
                              $"Circular: {vc:F2} km/s · escape: {vc * 1.4142:F2} km/s";
            motionGroup.style.display = DisplayStyle.Flex; motionNone.style.display = DisplayStyle.None;
        }
        else
        {
            motionGroup.style.display = DisplayStyle.None; motionNone.style.display = DisplayStyle.Flex;
        }
    }

    void Update()
    {
        if (root == null || sim == null || sim.Bodies == null) { PointerOverUI = false; return; }
        if (!objectsBuilt || builtVersion != sim.Version) RebuildBodies();

        PointerOverUI = ComputePointerOver();

        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.hKey.wasPressedThisFrame)
                root.style.display = root.style.display == DisplayStyle.None ? DisplayStyle.Flex : DisplayStyle.None;
            if (kb.pKey.wasPressedThisFrame) { paused = !paused; ApplySpeed(); }
            if (kb.f5Key.wasPressedThisFrame) sim.ResetSimulation();
            if (kb.escapeKey.wasPressedThisFrame)
            {
                if (openTab != null) { openTab = null; ShowPage(); }
                else if (Sel != null) CloseInspector();
            }
        }
        if (resetArm > 0f)
        {
            resetArm -= Time.unscaledDeltaTime;
            if (resetArm <= 0f) { resetArm = 0f; ApplyResetVisual(false); }
        }

        // timeScale мог измениться кодом (запуск ударника): подтягиваем слайдер
        if (!paused && Math.Abs(sim.timeScale - speed) > speed * 1e-6 + 1e-9 && sim.timeScale > 0)
        {
            speed = sim.timeScale;
            speedSlider.Set(Mathf.Clamp01(Mathf.Log10((float)Math.Max(speed, 1.0)) / 8f), false);
            speedLabel.text = FmtSpeed(speed);
        }

        double days = sim.SimTime / Constants.Day;
        timeLabel.text = Epoch.AddDays(Math.Min(days, 2.9e6)).ToString("yyyy-MM-dd HH:mm");
        subLabel.text = $"T+ {days:F1} d";
        pauseIcon.Icon = paused ? Ico.Play : Ico.Pause;

        // карточка тела: показываем, когда что-то выбрано
        var sel = Sel;
        if (sel != lastSel)
        {
            lastSel = sel;
            SetShown(inspCard, sel != null, new Vector2(26, 0));
            SetShown(selectHint, sel == null, new Vector2(0, -6));
            if (sel != null)
            {
                inspName.text = sel.name;
                Color c = sel.color; c.a = 1f;
                inspDot.style.backgroundColor = c;
                earthGroup.style.display = sel == earth ? DisplayStyle.Flex : DisplayStyle.None;
                infoTimer = 0f;
            }
        }

        foreach (var s in syncs) s();
        foreach (var s in bodySyncs) s();
        if (sel != null) foreach (var s in inspSyncs) s();

        infoTimer -= Time.unscaledDeltaTime;
        if (infoTimer <= 0f)
        {
            infoTimer = 0.25f;
            driftLabel.text = $"Energy drift: {sim.EnergyDrift:E2}";
            impactLabel.text = sim.ImpactStatus();
            UpdateInspectorTexts();
        }
    }
}