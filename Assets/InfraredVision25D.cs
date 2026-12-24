using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class InfraredVision25D : MonoBehaviour
{
    [Header("Visão Infravermelha / UV")]
    public float transitionSpeed = 5f;
    public Color uvWorldTint = new Color(0.28f, 0.18f, 0.85f, 1f);
    public float lensCurvature = -0.18f;

    private bool visionActive = false;
    private float currentWeight = 0f;
    private Volume visionVolume;
    private Shader xrayShader;

    void Start()
    {
        xrayShader = Shader.Find("ThirdLoser/ThermalXRay");
        CriarVolumeUltravioleta();
    }

    void CriarVolumeUltravioleta()
    {
        GameObject volObj = new GameObject("Infrared_UVVolume");
        volObj.transform.SetParent(transform);

        visionVolume = volObj.AddComponent<Volume>();
        visionVolume.isGlobal = true;
        visionVolume.priority = 100f;
        visionVolume.weight = 0f;

        VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();

        ColorAdjustments colorAdj = profile.Add<ColorAdjustments>(true);
        colorAdj.colorFilter.Override(uvWorldTint);
        colorAdj.hueShift.Override(-15f);
        colorAdj.saturation.Override(25f);
        colorAdj.contrast.Override(35f);
        colorAdj.postExposure.Override(-0.35f);

        Bloom bloom = profile.Add<Bloom>(true);
        bloom.threshold.Override(0.9f);
        bloom.intensity.Override(0.85f);
        bloom.scatter.Override(0.65f);

        FilmGrain grain = profile.Add<FilmGrain>(true);
        grain.type.Override(FilmGrainLookup.Thin1);
        grain.intensity.Override(0.22f);

        LensDistortion lens = profile.Add<LensDistortion>(true);
        lens.intensity.Override(lensCurvature);
        lens.scale.Override(1.02f);

        ChromaticAberration chroma = profile.Add<ChromaticAberration>(true);
        chroma.intensity.Override(0.32f);

        Vignette vignette = profile.Add<Vignette>(true);
        vignette.intensity.Override(0.42f);
        vignette.smoothness.Override(0.45f);
        vignette.color.Override(new Color(0.04f, 0.02f, 0.18f, 1f));

        visionVolume.profile = profile;
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null && kb.eKey.wasPressedThisFrame)
        {
            visionActive = !visionActive;
            AtualizarAlvos();
        }

        float alvoPeso = visionActive ? 1f : 0f;
        currentWeight = Mathf.MoveTowards(currentWeight, alvoPeso, transitionSpeed * Time.deltaTime);

        if (visionVolume != null)
            visionVolume.weight = currentWeight;
    }

    void AtualizarAlvos()
    {
        if (xrayShader == null)
            xrayShader = Shader.Find("ThirdLoser/ThermalXRay");

        var alvos = FindObjectsByType<InfraredTarget>(FindObjectsSortMode.None);
        foreach (var alvo in alvos)
        {
            alvo.SetInfraredMode(visionActive, xrayShader);
        }
    }
}
