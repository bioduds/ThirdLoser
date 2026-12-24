using UnityEngine;
using UnityEngine.InputSystem;

public class MarsAudioManager : MonoBehaviour
{
    public static MarsAudioManager Instance { get; private set; }

    [Header("Volumes Gerais")]
    [Range(0f, 1f)] public float masterVolume = 0.85f;
    [Range(0f, 1f)] public float windVolume = 0.32f;
    [Range(0f, 1f)] public float beamVolume = 0.30f;
    [Range(0f, 1f)] public float sfxVolume = 0.85f;

    [Header("Clipes Opcionais (se vazio, gera som procedural)")]
    public AudioClip customWindLoop;
    public AudioClip customBeamLoop;
    public AudioClip customFootstep;
    public AudioClip customJump;
    public AudioClip customLand;
    public AudioClip customMetalImpact;
    public AudioClip customSocketLock;
    public AudioClip customSectorComplete;

    private AudioSource windSource;
    private AudioSource beamSource;
    private AudioSource sfxSource;

    // Clipes gerados proceduralmente
    private AudioClip clipWind;
    private AudioClip clipBeam;
    private AudioClip clipFootstep;
    private AudioClip clipJump;
    private AudioClip clipLand;
    private AudioClip clipMetalImpact;
    private AudioClip clipGrab;
    private AudioClip clipRelease;
    private AudioClip clipRotateTick;
    private AudioClip clipAxisSwitch;
    private AudioClip clipSocketLock;
    private AudioClip clipSectorComplete;
    private AudioClip clipInfraredOn;
    private AudioClip clipInfraredOff;

    // Clipes da sequência de ativação da Base
    private AudioClip clipSolarBoot;
    private AudioClip clipBaseLightsBoot;
    private AudioClip clipDishServoBoot;
    private AudioClip clipRadarPing;

    private MagneticPower25D magPower;
    private ConstructionSocket[] sockets;
    private bool wasHolding = false;
    private bool wasEastWest = false;
    private bool infraredActive = false;
    private float lastTickTime = -1f;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        CriarFontesDeAudio();
        GerarClipesProcedurais();
    }

    void Start()
    {
        magPower = FindFirstObjectByType<MagneticPower25D>();
        if (magPower != null)
            wasEastWest = magPower.IsEastWestRotation;

        sockets = FindObjectsByType<ConstructionSocket>(FindObjectsSortMode.None);
        foreach (var s in sockets)
        {
            if (s.onSocketLocked != null)
                s.onSocketLocked.AddListener(OnSocketLockedCallback);
        }

        windSource.clip = customWindLoop != null ? customWindLoop : clipWind;
        windSource.volume = windVolume * masterVolume;
        windSource.Play();

        beamSource.clip = customBeamLoop != null ? customBeamLoop : clipBeam;
        beamSource.volume = 0f;
    }

    void Update()
    {
        windSource.volume = windVolume * masterVolume;
        MonitorarPoderMagnetico();
        MonitorarInfravermelho();
    }

    void CriarFontesDeAudio()
    {
        windSource = gameObject.AddComponent<AudioSource>();
        windSource.loop = true;
        windSource.playOnAwake = false;
        windSource.spatialBlend = 0f;

        beamSource = gameObject.AddComponent<AudioSource>();
        beamSource.loop = true;
        beamSource.playOnAwake = false;
        beamSource.spatialBlend = 0f;

        sfxSource = gameObject.AddComponent<AudioSource>();
        sfxSource.loop = false;
        sfxSource.playOnAwake = false;
        sfxSource.spatialBlend = 0f;
    }

    // ==========================================
    // MONITORAMENTO AUTOMÁTICO
    // ==========================================
    void MonitorarPoderMagnetico()
    {
        if (magPower == null) return;

        bool isHolding = magPower.IsHoldingObject;

        if (isHolding && !wasHolding)
        {
            PlaySFX(clipGrab, 0.55f, 1.0f);
            if (!beamSource.isPlaying) beamSource.Play();
        }
        else if (!isHolding && wasHolding)
        {
            PlaySFX(clipRelease, 0.50f, 1.0f);
        }
        wasHolding = isHolding;

        float targetBeamVol = isHolding ? beamVolume * masterVolume : 0f;
        beamSource.volume = Mathf.MoveTowards(beamSource.volume, targetBeamVol, Time.deltaTime * 2.5f);
        if (!isHolding && beamSource.volume <= 0.001f && beamSource.isPlaying)
            beamSource.Stop();

        bool eastWest = magPower.IsEastWestRotation;
        if (eastWest != wasEastWest)
        {
            wasEastWest = eastWest;
            PlaySFX(clipAxisSwitch, 0.45f, eastWest ? 1.15f : 0.92f);
        }

        if (isHolding && Mouse.current != null)
        {
            float scrollY = Mouse.current.scroll.ReadValue().y;
            if (Mathf.Abs(scrollY) > 0.01f && Time.time - lastTickTime > 0.055f)
            {
                lastTickTime = Time.time;
                float pitch = eastWest ? 1.15f : 0.92f;
                pitch += scrollY > 0 ? 0.05f : -0.05f;
                PlaySFX(clipRotateTick, 0.40f, pitch);
            }
        }
    }

    void MonitorarInfravermelho()
    {
        if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
        {
            infraredActive = !infraredActive;
            PlaySFX(infraredActive ? clipInfraredOn : clipInfraredOff, 0.50f, 1.0f);
        }
    }

    void OnSocketLockedCallback()
    {
        PlaySFX(customSocketLock != null ? customSocketLock : clipSocketLock, 0.80f, 1.0f);
    }

    // ==========================================
    // API PÚBLICA (MOVIMENTO, QUEDAS E ATIVAÇÃO DA BASE)
    // ==========================================
    public void PlayFootstep()
    {
        var clip = customFootstep != null ? customFootstep : clipFootstep;
        PlaySFX(clip, Random.Range(0.28f, 0.38f), Random.Range(0.86f, 1.14f));
    }

    public void PlayJump()
    {
        var clip = customJump != null ? customJump : clipJump;
        PlaySFX(clip, 0.42f, Random.Range(0.95f, 1.06f));
    }

    public void PlayLand()
    {
        var clip = customLand != null ? customLand : clipLand;
        PlaySFX(clip, 0.52f, Random.Range(0.90f, 1.05f));
    }

    public void PlayMetalImpact(float impactSpeed)
    {
        if (impactSpeed < 1.1f) return;
        float intensity = Mathf.Clamp01((impactSpeed - 1.0f) / 9.0f);
        var clip = customMetalImpact != null ? customMetalImpact : clipMetalImpact;
        float pitch = Mathf.Lerp(0.82f, 1.18f, intensity) * Random.Range(0.94f, 1.06f);
        PlaySFX(clip, Mathf.Lerp(0.18f, 0.78f, intensity), pitch);
    }

    public void PlaySolarBoot()
    {
        PlaySFX(clipSolarBoot, 0.72f, 1.0f);
    }

    public void PlayBaseLightsBoot()
    {
        PlaySFX(clipBaseLightsBoot, 0.82f, 1.0f);
    }

    public void PlayLedTick(int index)
    {
        float pitch = 0.85f + index * 0.045f;
        PlaySFX(clipRotateTick, 0.32f, pitch);
    }

    public void PlayDishServoBoot()
    {
        PlaySFX(clipDishServoBoot, 0.75f, 1.0f);
    }

    public void PlayRadarPing()
    {
        PlaySFX(clipRadarPing, 0.24f, Random.Range(0.97f, 1.04f));
    }

    public void PlaySectorComplete()
    {
        PlaySFX(customSectorComplete != null ? customSectorComplete : clipSectorComplete, 0.85f, 1.0f);
    }

    void PlaySFX(AudioClip clip, float vol, float pitch)
    {
        if (clip == null || sfxSource == null) return;
        sfxSource.pitch = pitch;
        sfxSource.PlayOneShot(clip, vol * sfxVolume * masterVolume);
    }

    // ==========================================
    // SÍNTESE PROCEDURAL DE ÁUDIO (DSP)
    // ==========================================
    void GerarClipesProcedurais()
    {
        clipWind = CriarVentoMarte(8.0f);
        clipBeam = CriarLoopRaioMagnetico(2.0f);
        clipFootstep = CriarPassoAreia(0.15f);
        clipJump = CriarPulo(0.18f);
        clipLand = CriarAterrissagem(0.22f);
        clipMetalImpact = CriarImpactoMetal(0.45f);
        clipGrab = CriarVarredura(0.20f, 210f, 520f, 0.45f);
        clipRelease = CriarVarredura(0.18f, 440f, 150f, 0.40f);
        clipRotateTick = CriarCliqueMecanico(0.055f);
        clipAxisSwitch = CriarTrocaEixo(0.13f);
        clipSocketLock = CriarEncaixePod(0.65f);
        clipSectorComplete = CriarBaseOnline(2.2f);
        clipInfraredOn = CriarVarredura(0.26f, 280f, 920f, 0.32f);
        clipInfraredOff = CriarVarredura(0.22f, 760f, 240f, 0.28f);

        clipSolarBoot = CriarAtivacaoPainelSolar(0.95f);
        clipBaseLightsBoot = CriarAtivacaoLuzesBase(1.15f);
        clipDishServoBoot = CriarAtivacaoAntena(1.25f);
        clipRadarPing = CriarPingRadar(0.42f);
    }

    AudioClip CriarAtivacaoPainelSolar(float dur)
    {
        int sr = 44100;
        int n = Mathf.RoundToInt(sr * dur);
        float[] data = new float[n];
        float phase = 0f;

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float u = i / (float)n;

            // Subida limpa de carga elétrica (capacitor) + brilho agudo no final
            float freq = Mathf.Lerp(110f, 660f, u * u);
            phase += 2f * Mathf.PI * freq / sr;
            float env = Mathf.Sin(Mathf.PI * u);
            float charge = (Mathf.Sin(phase) * 0.45f + Mathf.Sin(phase * 2f) * 0.18f) * env;

            float chime = 0f;
            if (t > 0.55f)
            {
                float t1 = t - 0.55f;
                chime = Mathf.Sin(2f * Mathf.PI * 880f * t1) * Mathf.Exp(-t1 * 8f) * 0.32f;
            }
            data[i] = Mathf.Clamp(charge + chime, -0.9f, 0.9f);
        }
        return MontarClip("Proc_SolarBoot", data, sr);
    }

    AudioClip CriarAtivacaoLuzesBase(float dur)
    {
        int sr = 44100;
        int n = Mathf.RoundToInt(sr * dur);
        float[] data = new float[n];
        var rng = new System.Random(808);
        float phase = 0f;

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float u = i / (float)n;

            // Tranco pesado de disjuntor industrial no início
            float breaker = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(130f, 42f, Mathf.Clamp01(t / 0.12f)) * t) * Mathf.Exp(-t * 20f) * 0.85f;
            breaker += ((float)(rng.NextDouble() * 2.0 - 1.0)) * Mathf.Exp(-t * 48f) * 0.35f;

            // Zumbido de reator/gerador ganhando rotação
            float humFreq = Mathf.Lerp(55f, 145f, Mathf.Clamp01(u * 1.15f));
            phase += 2f * Mathf.PI * humFreq / sr;
            float humEnv = Mathf.Clamp01(t / 0.25f) * Mathf.Exp(-Mathf.Max(0f, t - 0.55f) * 3.5f);
            float hum = (Mathf.Sin(phase) * 0.45f + Mathf.Sin(phase * 3f) * 0.15f) * humEnv;

            data[i] = Mathf.Clamp(breaker + hum, -0.9f, 0.9f);
        }
        return MontarClip("Proc_BaseLightsBoot", data, sr);
    }

    AudioClip CriarAtivacaoAntena(float dur)
    {
        int sr = 44100;
        int n = Mathf.RoundToInt(sr * dur);
        float[] data = new float[n];
        var rng = new System.Random(909);
        float phase = 0f;

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float u = i / (float)n;

            // Motor servo girando o prato parabólico
            float servoFreq = 190f + 95f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(u / 0.72f));
            phase += 2f * Mathf.PI * servoFreq / sr;
            float servoEnv = Mathf.Sin(Mathf.PI * Mathf.Clamp01(u / 0.78f)) * (u < 0.78f ? 1f : 0f);
            float gear = ((float)(rng.NextDouble() * 2.0 - 1.0)) * 0.08f * servoEnv;
            float servo = (Mathf.Sin(phase) * 0.28f + Mathf.Sin(phase * 2.5f) * 0.14f + gear) * servoEnv;

            // Bipe duplo de uplink orbital quando trava o rastreamento
            float uplink = 0f;
            if (t > 0.78f)
            {
                float t1 = t - 0.78f;
                uplink += Mathf.Sin(2f * Mathf.PI * 1046.5f * t1) * Mathf.Exp(-t1 * 18f) * 0.35f;
            }
            if (t > 0.94f)
            {
                float t2 = t - 0.94f;
                uplink += Mathf.Sin(2f * Mathf.PI * 1318.5f * t2) * Mathf.Exp(-t2 * 14f) * 0.40f;
            }

            data[i] = Mathf.Clamp(servo + uplink, -0.9f, 0.9f);
        }
        return MontarClip("Proc_DishServoBoot", data, sr);
    }

    AudioClip CriarPingRadar(float dur)
    {
        int sr = 44100;
        int n = Mathf.RoundToInt(sr * dur);
        float[] data = new float[n];

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float env = Mathf.Exp(-t * 9.5f);
            float sig = Mathf.Sin(2f * Mathf.PI * 1174.66f * t) * 0.45f
                      + Mathf.Sin(2f * Mathf.PI * 2349.32f * t) * 0.12f;
            data[i] = Mathf.Clamp(sig * env, -0.9f, 0.9f);
        }
        return MontarClip("Proc_RadarPing", data, sr);
    }

    AudioClip CriarVentoMarte(float dur)
    {
        int sr = 44100;
        int n = Mathf.RoundToInt(sr * dur);
        float[] data = new float[n];
        var rng = new System.Random(101);

        float lp1 = 0f, lp2 = 0f, bp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            float gust = 0.55f + 0.30f * Mathf.Sin(2f * Mathf.PI * t / dur)
                               + 0.15f * Mathf.Sin(4f * Mathf.PI * t / dur + 1.2f);

            lp1 += (white - lp1) * (0.015f + 0.018f * gust);
            lp2 += (lp1 - lp2) * 0.035f;
            bp += (white - bp) * 0.12f;
            float whistle = (bp - lp1) * 0.14f * gust;

            data[i] = Mathf.Clamp((lp2 * 2.6f * gust + whistle), -0.9f, 0.9f);
        }

        int fade = Mathf.RoundToInt(sr * 0.4f);
        for (int i = 0; i < fade; i++)
        {
            float w = i / (float)fade;
            data[i] = data[i] * w + data[n - fade + i] * (1f - w);
        }
        return MontarClip("Proc_MarsWind", data, sr);
    }

    AudioClip CriarLoopRaioMagnetico(float dur)
    {
        int sr = 44100;
        int n = Mathf.RoundToInt(sr * dur);
        float[] data = new float[n];
        var rng = new System.Random(202);

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float pulse = 0.78f + 0.22f * Mathf.Sin(2f * Mathf.PI * 5f * t);
            float hum = Mathf.Sin(2f * Mathf.PI * 92f * t) * 0.45f
                      + Mathf.Sin(2f * Mathf.PI * 184f * t) * 0.25f
                      + Mathf.Sin(2f * Mathf.PI * 276f * t) * 0.12f;
            float crackle = ((float)(rng.NextDouble() * 2.0 - 1.0)) * 0.05f * pulse;
            data[i] = Mathf.Clamp((hum * pulse + crackle) * 0.6f, -0.9f, 0.9f);
        }
        return MontarClip("Proc_MagBeam", data, sr);
    }

    AudioClip CriarPassoAreia(float dur)
    {
        int sr = 44100;
        int n = Mathf.RoundToInt(sr * dur);
        float[] data = new float[n];
        var rng = new System.Random(303);
        float lp = 0f;

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / dur));
            float thud = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(105f, 42f, t / dur) * t) * Mathf.Exp(-t * 28f);
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (white - lp) * 0.22f;
            float crunch = (white - lp) * 0.55f * Mathf.Exp(-t * 18f);
            data[i] = Mathf.Clamp((thud * 0.65f + crunch) * env, -0.9f, 0.9f);
        }
        return MontarClip("Proc_Footstep", data, sr);
    }

    AudioClip CriarPulo(float dur)
    {
        int sr = 44100;
        int n = Mathf.RoundToInt(sr * dur);
        float[] data = new float[n];
        var rng = new System.Random(404);
        float phase = 0f;

        for (int i = 0; i < n; i++)
        {
            float u = i / (float)n;
            float freq = Mathf.Lerp(150f, 380f, u);
            phase += 2f * Mathf.PI * freq / sr;
            float env = Mathf.Sin(Mathf.PI * u) * (1f - u * 0.3f);
            float air = ((float)(rng.NextDouble() * 2.0 - 1.0)) * 0.18f;
            data[i] = Mathf.Clamp((Mathf.Sin(phase) * 0.45f + air) * env, -0.9f, 0.9f);
        }
        return MontarClip("Proc_Jump", data, sr);
    }

    AudioClip CriarAterrissagem(float dur)
    {
        int sr = 44100;
        int n = Mathf.RoundToInt(sr * dur);
        float[] data = new float[n];
        var rng = new System.Random(505);
        float lp = 0f;

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float thud = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(95f, 32f, t / dur) * t) * Mathf.Exp(-t * 16f);
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (white - lp) * 0.16f;
            float grit = (white - lp) * 0.45f * Mathf.Exp(-t * 14f);
            data[i] = Mathf.Clamp(thud * 0.85f + grit, -0.9f, 0.9f);
        }
        return MontarClip("Proc_Land", data, sr);
    }

    AudioClip CriarImpactoMetal(float dur)
    {
        int sr = 44100;
        int n = Mathf.RoundToInt(sr * dur);
        float[] data = new float[n];
        var rng = new System.Random(606);
        float[] freqs = { 185f, 317f, 542f, 871f, 1290f };

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float body = 0f;
            for (int f = 0; f < freqs.Length; f++)
            {
                float decay = Mathf.Exp(-t * (7f + f * 4.5f));
                body += Mathf.Sin(2f * Mathf.PI * freqs[f] * t) * decay * (0.35f / (f + 1));
            }
            float hit = ((float)(rng.NextDouble() * 2.0 - 1.0)) * Mathf.Exp(-t * 55f) * 0.65f;
            data[i] = Mathf.Clamp((body + hit) * 0.95f, -0.9f, 0.9f);
        }
        return MontarClip("Proc_MetalImpact", data, sr);
    }

    AudioClip CriarVarredura(float dur, float fStart, float fEnd, float amp)
    {
        int sr = 44100;
        int n = Mathf.RoundToInt(sr * dur);
        float[] data = new float[n];
        float phase = 0f;

        for (int i = 0; i < n; i++)
        {
            float u = i / (float)n;
            float freq = Mathf.Lerp(fStart, fEnd, u);
            phase += 2f * Mathf.PI * freq / sr;
            float env = Mathf.Sin(Mathf.PI * u);
            data[i] = Mathf.Clamp(Mathf.Sin(phase) * env * amp, -0.9f, 0.9f);
        }
        return MontarClip("Proc_Sweep", data, sr);
    }

    AudioClip CriarCliqueMecanico(float dur)
    {
        int sr = 44100;
        int n = Mathf.RoundToInt(sr * dur);
        float[] data = new float[n];

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float env = Mathf.Exp(-t * 65f);
            float sig = Mathf.Sin(2f * Mathf.PI * 980f * t) * 0.5f
                      + Mathf.Sin(2f * Mathf.PI * 1640f * t) * 0.35f;
            data[i] = Mathf.Clamp(sig * env, -0.9f, 0.9f);
        }
        return MontarClip("Proc_RotTick", data, sr);
    }

    AudioClip CriarTrocaEixo(float dur)
    {
        int sr = 44100;
        int n = Mathf.RoundToInt(sr * dur);
        float[] data = new float[n];

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float u = i / (float)n;
            float freq = u < 0.45f ? 580f : 860f;
            float env = Mathf.Sin(Mathf.PI * u);
            data[i] = Mathf.Clamp(Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.45f, -0.9f, 0.9f);
        }
        return MontarClip("Proc_AxisSwitch", data, sr);
    }

    AudioClip CriarEncaixePod(float dur)
    {
        int sr = 44100;
        int n = Mathf.RoundToInt(sr * dur);
        float[] data = new float[n];
        var rng = new System.Random(707);

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float clunk = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(140f, 48f, Mathf.Clamp01(t / 0.12f)) * t) * Mathf.Exp(-t * 24f) * 0.75f;
            clunk += ((float)(rng.NextDouble() * 2.0 - 1.0)) * Mathf.Exp(-t * 50f) * 0.35f;

            float chime = 0f;
            if (t > 0.08f)
            {
                float t1 = t - 0.08f;
                chime += Mathf.Sin(2f * Mathf.PI * 523.25f * t1) * Mathf.Exp(-t1 * 7f) * 0.32f;
            }
            if (t > 0.20f)
            {
                float t2 = t - 0.20f;
                chime += Mathf.Sin(2f * Mathf.PI * 783.99f * t2) * Mathf.Exp(-t2 * 6f) * 0.38f;
            }
            data[i] = Mathf.Clamp(clunk + chime, -0.9f, 0.9f);
        }
        return MontarClip("Proc_SocketLock", data, sr);
    }

    AudioClip CriarBaseOnline(float dur)
    {
        int sr = 44100;
        int n = Mathf.RoundToInt(sr * dur);
        float[] data = new float[n];
        float[] chord = { 130.81f, 261.63f, 392.00f, 523.25f, 659.25f };

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float attack = Mathf.Clamp01(t / 0.35f);
            float release = Mathf.Exp(-Mathf.Max(0f, t - 0.4f) * 1.45f);
            float env = attack * release;

            float sig = 0f;
            for (int c = 0; c < chord.Length; c++)
                sig += Mathf.Sin(2f * Mathf.PI * chord[c] * t) * (0.24f / (1f + c * 0.25f));

            data[i] = Mathf.Clamp(sig * env, -0.9f, 0.9f);
        }
        return MontarClip("Proc_SectorComplete", data, sr);
    }

    AudioClip MontarClip(string nome, float[] samples, int sampleRate)
    {
        var clip = AudioClip.Create(nome, samples.Length, 1, sampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }
}
