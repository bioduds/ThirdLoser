using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class MarsAtmosphere25D : MonoBehaviour
{
    [Header("Atmosfera e Neblina de Longa Distância")]
    public Color horizonFogColor = new Color(0.84f, 0.54f, 0.35f, 1f);
    public float fogStartDistance = 28f;
    public float fogEndDistance = 275f;

    [Header("Iluminação Solar Rasante")]
    public Light sunLight;
    public Color sunColor = new Color(1.0f, 0.80f, 0.60f, 1f);
    public float sunIntensity = 2.1f;

    [Header("Poeira no Vento")]
    public bool enableDustParticles = true;
    public float windSpeed = 3.2f;

    private Material marsSkybox;
    private Material dustMat;
    private Texture2D dustTex;
    private GameObject dustObj;
    private GameObject postObj;

    void Start()
    {
        ConfigurarLuzAmbiente();
        ConfigurarCeuENeblina();
        ConfigurarTonemappingCinema();

        if (enableDustParticles)
            CriarPoeiraNoVento();
    }

    void ConfigurarLuzAmbiente()
    {
        if (sunLight == null)
        {
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l.type == LightType.Directional) { sunLight = l; break; }
            }
        }

        if (sunLight != null)
        {
            sunLight.color = sunColor;
            sunLight.intensity = sunIntensity;
            // Sol lateral rasante para esculpir luz e sombra nas ravinas da cordilheira
            sunLight.transform.rotation = Quaternion.Euler(20f, -52f, 0f);
        }

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.70f, 0.45f, 0.30f, 1f);
        RenderSettings.ambientEquatorColor = new Color(0.55f, 0.32f, 0.20f, 1f);
        RenderSettings.ambientGroundColor = new Color(0.20f, 0.10f, 0.08f, 1f);
    }

    void ConfigurarCeuENeblina()
    {
        Shader skyShader = Shader.Find("ThirdLoser/MarsRealSky");
        if (skyShader != null)
        {
            marsSkybox = new Material(skyShader);
            marsSkybox.SetColor("_HorizonColor", horizonFogColor);
            if (sunLight != null)
            {
                Vector3 sunDir = -sunLight.transform.forward;
                marsSkybox.SetVector("_SunDir", new Vector4(sunDir.x, sunDir.y, sunDir.z, 0f));
            }
            RenderSettings.skybox = marsSkybox;
        }

        // Neblina Linear: preserva a pista nítida e envolve a cordilheira distante em poeira
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = horizonFogColor;
        RenderSettings.fogStartDistance = fogStartDistance;
        RenderSettings.fogEndDistance = fogEndDistance;
    }

    void ConfigurarTonemappingCinema()
    {
        postObj = new GameObject("Mars_CinematicPost");
        postObj.transform.SetParent(transform);

        var vol = postObj.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.priority = 10f;

        var profile = ScriptableObject.CreateInstance<VolumeProfile>();

        var tone = profile.Add<Tonemapping>(true);
        tone.mode.Override(TonemappingMode.ACES);

        var colorAdj = profile.Add<ColorAdjustments>(true);
        colorAdj.contrast.Override(12f);
        colorAdj.saturation.Override(-6f);

        var vig = profile.Add<Vignette>(true);
        vig.intensity.Override(0.16f);
        vig.smoothness.Override(0.5f);

        vol.profile = profile;
    }

    Texture2D GerarTexturaPoeiraSuave(int size = 64)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = ((x + 0.5f) / size) * 2f - 1f;
                float dy = ((y + 0.5f) / size) * 2f - 1f;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha = Mathf.Clamp01(1f - dist);
                alpha *= alpha * alpha;
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    void CriarPoeiraNoVento()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        dustObj = new GameObject("Mars_DustWind");
        dustObj.transform.SetParent(cam.transform, false);
        dustObj.transform.localPosition = new Vector3(0f, 0f, 8f);

        var ps = dustObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 7f);
        main.startSpeed = 0.1f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.16f);
        main.startColor = new Color(0.92f, 0.66f, 0.46f, 0.20f);
        main.maxParticles = 110;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = ps.emission;
        emission.rateOverTime = 18f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(24f, 12f, 10f);

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(windSpeed * 0.6f, windSpeed * 1.1f);
        vel.y = new ParticleSystem.MinMaxCurve(-0.18f, 0.12f);
        vel.z = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.45f;
        noise.frequency = 0.35f;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new GradientColorKey[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new GradientAlphaKey[] {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(1f, 0.2f),
                new GradientAlphaKey(0.8f, 0.8f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        col.color = grad;

        dustTex = GerarTexturaPoeiraSuave(64);
        dustMat = new Material(Shader.Find("Sprites/Default"));
        dustMat.mainTexture = dustTex;

        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.material = dustMat;
    }

    void OnDestroy()
    {
        if (marsSkybox != null) Destroy(marsSkybox);
        if (dustMat != null) Destroy(dustMat);
        if (dustTex != null) Destroy(dustTex);
        if (dustObj != null) Destroy(dustObj);
        if (postObj != null) Destroy(postObj);
    }
}
