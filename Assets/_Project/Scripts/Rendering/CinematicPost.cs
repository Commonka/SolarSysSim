using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Bloom, тонмаппинг, виньетка, хроматическая аберрация, цветокоррекция.
// Свой глобальный Volume с высоким приоритетом: ваш текущий профиль не трогается.
[DefaultExecutionOrder(-50)]
public class CinematicPost : MonoBehaviour
{
    public bool show = true;

    [Header("Bloom")]
    [Range(0f, 3f)] public float bloomIntensity = 0.9f;
    [Range(0f, 3f)] public float bloomThreshold = 1.0f;
    [Range(0f, 1f)] public float bloomScatter = 0.72f;
    public Color bloomTint = new Color(1f, 0.95f, 0.9f);

    [Header("Тон и цвет")]
    public TonemappingMode tonemapping = TonemappingMode.Neutral;
    [Range(-1f, 1f)] public float exposure = 0.0f;
    [Range(-50f, 50f)] public float contrast = 8f;
    [Range(-50f, 50f)] public float saturation = 14f;

    [Header("Линза")]
    [Range(0f, 0.6f)] public float vignette = 0.24f;
    [Range(0f, 0.3f)] public float chromaticAberration = 0.05f;

    [Header("Сглаживание")]
    public bool forceSMAA = true;

    Volume volume;
    VolumeProfile profile;
    Bloom bloom; Tonemapping tonemap; Vignette vig; ChromaticAberration ca; ColorAdjustments color;

    void Start()
    {
        profile = ScriptableObject.CreateInstance<VolumeProfile>();
        bloom = profile.Add<Bloom>(false);
        tonemap = profile.Add<Tonemapping>(false);
        vig = profile.Add<Vignette>(false);
        ca = profile.Add<ChromaticAberration>(false);
        color = profile.Add<ColorAdjustments>(false);

        var go = new GameObject("CinematicPostVolume");
        go.transform.SetParent(transform, false);
        volume = go.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 100;
        volume.sharedProfile = profile;

        var cam = Camera.main;
        if (cam == null) { var sc = FindAnyObjectByType<SpaceCamera>(); if (sc != null) cam = sc.GetComponent<Camera>(); }
        if (cam != null)
        {
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            if (forceSMAA && data.antialiasing == AntialiasingMode.None)
            {
                data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                data.antialiasingQuality = AntialiasingQuality.High;
            }
        }
    }

    void Update()
    {
        if (volume == null) return;
        volume.weight = show ? 1f : 0f;

        bloom.intensity.Override(bloomIntensity);
        bloom.threshold.Override(bloomThreshold);
        bloom.scatter.Override(bloomScatter);
        bloom.tint.Override(bloomTint);
        bloom.highQualityFiltering.Override(true);

        tonemap.mode.Override(tonemapping);

        color.postExposure.Override(exposure);
        color.contrast.Override(contrast);
        color.saturation.Override(saturation);

        vig.intensity.Override(vignette);
        vig.smoothness.Override(0.6f);
        vig.rounded.Override(true);

        ca.intensity.Override(chromaticAberration);
    }

    void OnDestroy()
    {
        if (profile != null) Destroy(profile);
    }
}