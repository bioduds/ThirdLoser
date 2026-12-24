using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class SectorObjective : MonoBehaviour
{
    public static SectorObjective Instance { get; private set; }
    public bool IsBaseOnline => baseFullyOnline;
    public bool HasHoverAccessKey => hasHoverAccessKey;
    public bool IsWaitingForHoverAccessKey => hoverKeyRequested && !hasHoverAccessKey;
    public string HoverAccessKeyCode => hoverAccessKeyCode;
    public Vector3 BasePatrolPosition => basePatrolPosition;
    public Vector3 BaseWorldPosition => baseModule != null
        ? baseModule.transform.position
        : baseInteractionPoint;

    private enum BaseTerminalState
    {
        Idle,
        ConnectedToTerminal,
        RequestingSatellite,
        KeyDownloaded
    }

    [Header("Referências (preenchidas automaticamente se vazio)")]
    public MarsHUDController hud;
    public GameObject baseModule;
    public GameObject solarPanel;

    [Header("Terminal da Base (Solicitação de Chave ao Satélite)")]
    public float baseTerminalRange = 5.5f;
    public string hoverAccessKeyCode = "ARES-HVR-7X9K";

    [Header("Ajuste Fino no Módulo")]
    [Range(0.2f, 0.8f)] public float ledRingHeightRatio = 0.455f;
    public float ledSurfacePadding = 0.02f;
    public Vector3 antennaTipOffset = new Vector3(0f, -0.08f, 0f);

    [Header("Textos da Missão")]
    public string taskPrefix = "INSTALAR NÚCLEOS NA BASE";
    public string completedMessage = "BASE ONLINE // INICIALIZAR HOVER MARCIANO [F]";

    [Header("Cores de Ativação")]
    public Color solarActiveColor = new Color(0.18f, 0.78f, 1.0f, 1f);
    public Color interiorWarmColor = new Color(1.0f, 0.80f, 0.45f, 1f);
    public Color ledRingColor = new Color(0.22f, 0.92f, 1.0f, 1f);
    public Color onlineGreenColor = new Color(0.20f, 0.95f, 0.55f, 1f);
    public Color satelliteBoostColor = new Color(1.0f, 0.86f, 0.28f, 1f);

    private ConstructionSocket[] sockets;
    private Platformer25DController playerController;
    private Renderer baseMeshRenderer;
    private Bounds baseBounds;
    private Vector3 cylinderCenterXZ;
    private float cylinderRadius;
    private Vector3 dishWorldPos;
    private Vector3 baseInteractionPoint;
    private Vector3 basePatrolPosition;

    private int lockedCount = 0;
    private bool activationStarted = false;

    private GameObject activationRig;
    private readonly List<Renderer> ringLedRenderers = new List<Renderer>();
    private Transform antennaYawPivot;
    private Transform antennaPitchPivot;
    private Renderer antennaBeaconRenderer;
    private LineRenderer antennaScanBeam;
    private Light solarLight;
    private Light interiorLight;
    private Light antennaLight;
    private Light beaconLight;

    private bool antennaTrackingActive = false;
    private bool baseFullyOnline = false;
    private float radarPingTimer = 3.5f;

    // Estado da solicitação de chave ao Satélite Gerenciador de Unidades
    private bool hoverKeyRequested = false;
    private bool hasHoverAccessKey = false;
    private BaseTerminalState terminalState = BaseTerminalState.Idle;
    private bool isTerminalBusy = false;
    private bool showingBaseTerminalPrompt = false;
    private bool satelliteUplinkBoost = false;
    private SectorEnergyManager energyManager;
    private WaterPipelineController waterPipeline;

    void Awake()
    {
        Instance = this;
    }

    void Start()
    {
        if (hud == null)
            hud = FindFirstObjectByType<MarsHUDController>();

        if (solarPanel == null)
            solarPanel = GameObject.Find("Painel_Solar_Base");

        playerController = FindFirstObjectByType<Platformer25DController>();
        ConfigurarPipelineAgua();

        sockets = FindObjectsByType<ConstructionSocket>(FindObjectsSortMode.None);
        foreach (var s in sockets)
            s.onSocketLocked.AddListener(OnSocketCompleted);

        baseMeshRenderer = EncontrarMalhaDaBase();
        if (baseMeshRenderer != null)
        {
            baseBounds = baseMeshRenderer.bounds;
            MedirGeometriaRealDoModulo();
            MontarHardwareNoModuloIndustrial();
            baseInteractionPoint = new Vector3(cylinderCenterXZ.x, baseBounds.min.y, cylinderCenterXZ.z);
            basePatrolPosition = new Vector3(cylinderCenterXZ.x, baseBounds.max.y + 2.4f, cylinderCenterXZ.z);
        }
        else if (baseModule != null)
        {
            baseInteractionPoint = baseModule.transform.position;
            basePatrolPosition = baseModule.transform.position + Vector3.up * 7.5f;
        }
        else
        {
            basePatrolPosition = Vector3.up * 7.5f;
        }

        AtualizarHUD();
        StartCoroutine(EnviarBriefingInicial());
    }

    void ConfigurarPipelineAgua()
    {
        if (!TryGetComponent<SectorEnergyManager>(out energyManager))
            energyManager = gameObject.AddComponent<SectorEnergyManager>();

        if (!TryGetComponent<WaterPipelineController>(out waterPipeline))
            waterPipeline = gameObject.AddComponent<WaterPipelineController>();

        waterPipeline.Initialize(energyManager, hud);
    }

    public void NotifyHoverNeedsAccessKey()
    {
        hoverKeyRequested = true;
    }

    IEnumerator EnviarBriefingInicial()
    {
        yield return new WaitForSeconds(0.8f);
        hud?.ShowComm(
            "COMS // CONTROLE ORBITAL ARES",
            "Unidade em solo. Alinhe e instale os 2 núcleos nos pods da base usando [CLIQUE ESQ] para controlar e [SCROLL / DIR] para girar.",
            MarsHUDController.CommType.Info,
            8.5f
        );
    }

    void OnDestroy()
    {
        if (activationRig != null) Destroy(activationRig);
    }

    void Update()
    {
        if (antennaTrackingActive && antennaYawPivot != null && antennaPitchPivot != null)
        {
            float yaw = satelliteUplinkBoost ? 0f : Mathf.Sin(Time.time * 0.55f) * 78f;
            float pitch = satelliteUplinkBoost ? -72f : (-32f + Mathf.Sin(Time.time * 1.15f + 0.7f) * 16f);

            antennaYawPivot.localRotation = Quaternion.Slerp(
                antennaYawPivot.localRotation,
                Quaternion.Euler(0f, yaw, 0f),
                Time.deltaTime * (satelliteUplinkBoost ? 6.0f : 2.8f)
            );
            antennaPitchPivot.localRotation = Quaternion.Slerp(
                antennaPitchPivot.localRotation,
                Quaternion.Euler(pitch, 0f, 0f),
                Time.deltaTime * (satelliteUplinkBoost ? 6.0f : 2.8f)
            );

            if (antennaScanBeam != null && antennaScanBeam.enabled)
            {
                Vector3 inicio = antennaPitchPivot.position;
                Vector3 fim = inicio + antennaPitchPivot.forward * (satelliteUplinkBoost ? 28f : 18f);
                antennaScanBeam.SetPosition(0, inicio);
                antennaScanBeam.SetPosition(1, fim);
            }

            if (antennaLight != null)
                antennaLight.intensity = satelliteUplinkBoost
                    ? 7.5f + Mathf.Sin(Time.time * 18f) * 2.0f
                    : 3.6f + Mathf.Sin(Time.time * 5.0f) * 0.9f;

            radarPingTimer -= Time.deltaTime;
            if (radarPingTimer <= 0f)
            {
                radarPingTimer = 4.2f;
                MarsAudioManager.Instance?.PlayRadarPing();
            }
        }

        if (baseFullyOnline && beaconLight != null)
        {
            beaconLight.intensity = 5.0f + Mathf.Sin(Time.time * 3.5f) * 1.1f;
        }

        AtualizarInteracaoTerminalDaBase();
    }

    // ==========================================
    // TERMINAL DO MÓDULO INDUSTRIAL (CHAVE VIA SATÉLITE)
    // ==========================================
    void AtualizarInteracaoTerminalDaBase()
    {
        if (!baseFullyOnline || !hoverKeyRequested || hasHoverAccessKey) return;
        if (playerController == null || !playerController.enabled) return;

        var kb = Keyboard.current;
        if (kb == null) return;

        Vector3 pPos = playerController.transform.position;
        float distXZ = Vector2.Distance(
            new Vector2(pPos.x, pPos.z),
            new Vector2(baseInteractionPoint.x, baseInteractionPoint.z)
        );

        bool pertoDaBase = distXZ <= baseTerminalRange;

        if (pertoDaBase && !isTerminalBusy)
        {
            if (!showingBaseTerminalPrompt)
            {
                showingBaseTerminalPrompt = true;
                AtualizarPromptTerminalBase();
            }

            if (kb.fKey.wasPressedThisFrame)
            {
                if (terminalState == BaseTerminalState.Idle)
                    StartCoroutine(SequenciaConectarTerminalBase());
                else if (terminalState == BaseTerminalState.ConnectedToTerminal)
                    StartCoroutine(SequenciaSolicitarChaveSatelite());
            }
        }
        else if (!pertoDaBase && showingBaseTerminalPrompt && !isTerminalBusy)
        {
            showingBaseTerminalPrompt = false;
            hud?.SetObjective("IR AO MÓDULO INDUSTRIAL // SOLICITAR CHAVE AO SATÉLITE [F]");
        }
    }

    void AtualizarPromptTerminalBase()
    {
        if (terminalState == BaseTerminalState.Idle)
            hud?.SetObjective("[F] CONECTAR AO TERMINAL DO MÓDULO INDUSTRIAL");
        else if (terminalState == BaseTerminalState.ConnectedToTerminal)
            hud?.SetObjective("[F] SOLICITAR CHAVE AO SATÉLITE GERENCIADOR");
    }

    IEnumerator SequenciaConectarTerminalBase()
    {
        isTerminalBusy = true;
        hud?.SetObjective("CONECTANDO AO TERMINAL DA BASE 01...");
        hud?.ShowComm(
            "TERMINAL // MÓDULO INDUSTRIAL",
            "> Acoplando interface de dados na Base 01... Autenticando acesso ao barramento da antena orbital...",
            MarsHUDController.CommType.Info,
            4.5f,
            interrupt: true
        );

        MarsAudioManager.Instance?.PlayBaseLightsBoot();

        for (int i = 0; i < 3; i++)
        {
            MarsAudioManager.Instance?.PlayLedTick(i + 1);
            yield return new WaitForSeconds(0.18f);
        }

        terminalState = BaseTerminalState.ConnectedToTerminal;
        isTerminalBusy = false;

        AtualizarPromptTerminalBase();
        hud?.ShowComm(
            "TERMINAL // BASE 01 CONECTADA",
            "> Sessão de engenharia aberta! Aperte [F] novamente para enviar requisição de chave ao Satélite Gerenciador de Unidades.",
            MarsHUDController.CommType.Success,
            7.0f,
            interrupt: true
        );
    }

    IEnumerator SequenciaSolicitarChaveSatelite()
    {
        isTerminalBusy = true;
        terminalState = BaseTerminalState.RequestingSatellite;
        satelliteUplinkBoost = true;

        if (antennaScanBeam != null)
        {
            antennaScanBeam.startWidth = 0.16f;
            antennaScanBeam.endWidth = 0.90f;
            antennaScanBeam.startColor = new Color(satelliteBoostColor.r, satelliteBoostColor.g, satelliteBoostColor.b, 0.95f);
            antennaScanBeam.endColor = new Color(satelliteBoostColor.r, satelliteBoostColor.g, satelliteBoostColor.b, 0.0f);
        }
        if (antennaLight != null) antennaLight.color = satelliteBoostColor;

        hud?.SetObjective("UPLINK ORBITAL // SOLICITANDO CHAVE AO SATÉLITE...");
        hud?.ShowComm(
            "UPLINK // SATÉLITE GERENCIADOR DE UNIDADES",
            "> Alinhando parabólica para órbita areoestacionária... Solicitando token criptográfico para unidade HOVER-01...",
            MarsHUDController.CommType.Info,
            5.0f,
            interrupt: true
        );

        MarsAudioManager.Instance?.PlayDishServoBoot();
        yield return new WaitForSeconds(0.95f);

        for (int i = 0; i < 4; i++)
        {
            MarsAudioManager.Instance?.PlayRadarPing();
            yield return new WaitForSeconds(0.32f);
        }

        satelliteUplinkBoost = false;
        if (antennaScanBeam != null)
        {
            antennaScanBeam.startWidth = 0.07f;
            antennaScanBeam.endWidth = 0.40f;
            antennaScanBeam.startColor = new Color(ledRingColor.r, ledRingColor.g, ledRingColor.b, 0.85f);
            antennaScanBeam.endColor = new Color(ledRingColor.r, ledRingColor.g, ledRingColor.b, 0.0f);
        }
        if (antennaLight != null) antennaLight.color = ledRingColor;

        hasHoverAccessKey = true;
        terminalState = BaseTerminalState.KeyDownloaded;
        showingBaseTerminalPrompt = false;
        isTerminalBusy = false;

        MarsAudioManager.Instance?.PlaySolarBoot();
        hud?.SetObjective($"CHAVE [{hoverAccessKeyCode}] OBTIDA // RETORNAR AO HOVER [F]");
        hud?.ShowComm(
            "SATÉLITE GERENCIADOR // CHAVE AUTORIZADA",
            $"> Download concluído: Chave [{hoverAccessKeyCode}] gravada na memória da unidade. Retorne ao Hover Marciano e aperte [F] para autenticar!",
            MarsHUDController.CommType.Success,
            9.0f,
            interrupt: true
        );
    }

    // ==========================================
    // OBJETIVO DOS PODS E ATIVAÇÃO DA BASE
    // ==========================================
    void OnSocketCompleted()
    {
        lockedCount = 0;
        foreach (var s in sockets)
            if (s.IsLocked) lockedCount++;

        AtualizarHUD();

        if (lockedCount < sockets.Length)
        {
            hud?.ShowComm(
                "TELEMETRIA // BASE 01",
                $"Núcleo travado ({lockedCount}/{sockets.Length}). Instale o núcleo restante para iniciar a energização do Módulo Industrial.",
                MarsHUDController.CommType.Info,
                5.5f,
                interrupt: true
            );
        }
        else if (!activationStarted && sockets.Length > 0 && lockedCount >= sockets.Length)
        {
            activationStarted = true;
            StartCoroutine(SequenciaAtivacaoBase());
        }
    }

    void AtualizarHUD()
    {
        if (hud == null || sockets == null || sockets.Length == 0) return;

        float progresso = (float)lockedCount / sockets.Length;
        hud.SetTerraformingProgress(progresso);

        if (lockedCount < sockets.Length)
            hud.SetObjective($"{taskPrefix} ({lockedCount}/{sockets.Length})");
        else if (!baseFullyOnline)
            hud.SetObjective("ENERGIZANDO POSTO AVANÇADO...");
        else
            hud.SetObjective(completedMessage);
    }

    // ==========================================
    // MEDIÇÃO EXATA DO CILINDRO E DO PRATO DA ANTENA
    // ==========================================
    Renderer EncontrarMalhaDaBase()
    {
        if (baseModule == null)
            baseModule = GameObject.Find("Base_Modulo_Industrial");

        if (baseModule == null) return null;

        Renderer[] rends = baseModule.GetComponentsInChildren<Renderer>();
        Renderer melhor = null;
        float maiorVolume = -1f;

        foreach (var r in rends)
        {
            if (r.GetComponentInParent<ConstructionSocket>() != null) continue;
            if (solarPanel != null && r.transform.IsChildOf(solarPanel.transform)) continue;

            if (r.name.Contains("Base_Modulo") || r.name.Contains("Modulo"))
                return r;

            Vector3 s = r.bounds.size;
            float vol = s.x * s.y * s.z;
            if (vol > maiorVolume)
            {
                maiorVolume = vol;
                melhor = r;
            }
        }
        return melhor;
    }

    void MedirGeometriaRealDoModulo()
    {
        cylinderCenterXZ = new Vector3(baseBounds.center.x, 0f, baseBounds.center.z);
        cylinderRadius = Mathf.Min(baseBounds.extents.x, baseBounds.extents.z) * 0.68f;
        dishWorldPos = new Vector3(baseBounds.center.x, baseBounds.max.y, baseBounds.center.z);

        float minY = baseBounds.min.y;
        float altura = baseBounds.size.y;
        float faixaCilindroMin = minY + altura * 0.50f;
        float faixaCilindroMax = minY + altura * 0.68f;
        float faixaAntenaMin = minY + altura * 0.88f;

        var mf = baseMeshRenderer.GetComponent<MeshFilter>();
        if (mf != null && mf.sharedMesh != null && mf.sharedMesh.isReadable)
        {
            Vector3[] verts = mf.sharedMesh.vertices;
            Transform t = baseMeshRenderer.transform;

            var midPts = new List<Vector3>();
            var topPts = new List<Vector3>();

            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 wp = t.TransformPoint(verts[i]);
                if (wp.y >= faixaCilindroMin && wp.y <= faixaCilindroMax)
                    midPts.Add(wp);
                else if (wp.y >= faixaAntenaMin)
                    topPts.Add(wp);
            }

            if (midPts.Count >= 8)
            {
                Vector3 soma = Vector3.zero;
                foreach (var p in midPts) soma += p;
                Vector3 media = soma / midPts.Count;
                cylinderCenterXZ = new Vector3(media.x, 0f, media.z);

                var raios = new List<float>(midPts.Count);
                foreach (var p in midPts)
                    raios.Add(Vector2.Distance(new Vector2(p.x, p.z), new Vector2(media.x, media.z)));
                raios.Sort();
                cylinderRadius = raios[raios.Count / 2];
            }

            if (topPts.Count > 0)
            {
                Vector3 somaTop = Vector3.zero;
                foreach (var p in topPts) somaTop += p;
                dishWorldPos = somaTop / topPts.Count;
            }
            return;
        }

        Collider col = baseMeshRenderer.GetComponent<Collider>();
        if (col == null) return;

        float yProbe = minY + altura * 0.58f;
        float raioBusca = Mathf.Max(baseBounds.extents.x, baseBounds.extents.z) + 2f;
        var hitsCilindro = new List<Vector3>();

        for (int i = 0; i < 16; i++)
        {
            float ang = i * (360f / 16f) * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            Vector3 origem = new Vector3(baseBounds.center.x, yProbe, baseBounds.center.z) + dir * raioBusca;
            if (col.Raycast(new Ray(origem, -dir), out RaycastHit hit, raioBusca * 2f))
                hitsCilindro.Add(hit.point);
        }

        if (hitsCilindro.Count >= 8)
        {
            Vector3 soma = Vector3.zero;
            foreach (var p in hitsCilindro) soma += p;
            Vector3 media = soma / hitsCilindro.Count;
            cylinderCenterXZ = new Vector3(media.x, 0f, media.z);

            var raios = new List<float>(hitsCilindro.Count);
            foreach (var p in hitsCilindro)
                raios.Add(Vector2.Distance(new Vector2(p.x, p.z), new Vector2(media.x, media.z)));
            raios.Sort();
            cylinderRadius = raios[raios.Count / 2];
        }

        var topHits = new List<Vector3>();
        float maxHitY = minY;
        int grid = 14;
        for (int gx = 0; gx <= grid; gx++)
        {
            for (int gz = 0; gz <= grid; gz++)
            {
                float px = Mathf.Lerp(baseBounds.min.x, baseBounds.max.x, gx / (float)grid);
                float pz = Mathf.Lerp(baseBounds.min.z, baseBounds.max.z, gz / (float)grid);
                Vector3 origem = new Vector3(px, baseBounds.max.y + 1.5f, pz);
                if (col.Raycast(new Ray(origem, Vector3.down), out RaycastHit hit, altura + 2f))
                {
                    if (hit.point.y >= faixaAntenaMin)
                    {
                        topHits.Add(hit.point);
                        if (hit.point.y > maxHitY) maxHitY = hit.point.y;
                    }
                }
            }
        }

        if (topHits.Count > 0)
        {
            Vector3 somaTop = Vector3.zero;
            int count = 0;
            foreach (var p in topHits)
            {
                if (p.y >= maxHitY - 0.55f)
                {
                    somaTop += p;
                    count++;
                }
            }
            if (count > 0)
                dishWorldPos = somaTop / count;
        }
    }

    // ==========================================
    // MONTA OS LEDS E O EMISSOR NA ANTENA DO TOPO
    // ==========================================
    void MontarHardwareNoModuloIndustrial()
    {
        activationRig = new GameObject("Base_Activation_Rig");
        activationRig.transform.position = Vector3.zero;
        activationRig.transform.rotation = Quaternion.identity;

        float alturaTotal = baseBounds.size.y;
        float alturaLeds = baseBounds.min.y + alturaTotal * ledRingHeightRatio;
        float raioLed = cylinderRadius + ledSurfacePadding;

        int ledCount = 12;
        for (int i = 0; i < ledCount; i++)
        {
            float ang = i * (360f / ledCount) * Mathf.Deg2Rad;
            var led = GameObject.CreatePrimitive(PrimitiveType.Cube);
            led.name = $"LED_{i:00}";
            Destroy(led.GetComponent<Collider>());
            led.transform.SetParent(activationRig.transform, false);
            led.transform.position = new Vector3(
                cylinderCenterXZ.x + Mathf.Cos(ang) * raioLed,
                alturaLeds,
                cylinderCenterXZ.z + Mathf.Sin(ang) * raioLed
            );
            led.transform.rotation = Quaternion.Euler(0f, -ang * Mathf.Rad2Deg, 0f);
            led.transform.localScale = new Vector3(0.06f, 0.10f, 0.24f);

            var r = led.GetComponent<Renderer>();
            r.material = CriarMaterialPadrao(new Color(0.10f, 0.12f, 0.15f, 1f), Color.black, 0f);
            ringLedRenderers.Add(r);
        }

        Vector3 topoAntena = dishWorldPos + antennaTipOffset;

        var yawObj = new GameObject("Antenna_YawPivot");
        yawObj.transform.SetParent(activationRig.transform, false);
        yawObj.transform.position = topoAntena;
        antennaYawPivot = yawObj.transform;

        var pitchObj = new GameObject("Antenna_PitchPivot");
        pitchObj.transform.SetParent(antennaYawPivot, false);
        pitchObj.transform.localPosition = Vector3.zero;
        pitchObj.transform.localRotation = Quaternion.Euler(-15f, 0f, 0f);
        antennaPitchPivot = pitchObj.transform;

        var beaconTip = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(beaconTip.GetComponent<Collider>());
        beaconTip.transform.SetParent(antennaPitchPivot, false);
        beaconTip.transform.localPosition = Vector3.zero;
        beaconTip.transform.localScale = Vector3.one * 0.18f;
        antennaBeaconRenderer = beaconTip.GetComponent<Renderer>();
        antennaBeaconRenderer.material = CriarMaterialPadrao(new Color(0.14f, 0.16f, 0.20f, 1f), Color.black, 0f);

        antennaScanBeam = pitchObj.AddComponent<LineRenderer>();
        antennaScanBeam.positionCount = 2;
        antennaScanBeam.startWidth = 0.07f;
        antennaScanBeam.endWidth = 0.40f;
        antennaScanBeam.material = new Material(Shader.Find("Sprites/Default"));
        antennaScanBeam.startColor = new Color(ledRingColor.r, ledRingColor.g, ledRingColor.b, 0.85f);
        antennaScanBeam.endColor = new Color(ledRingColor.r, ledRingColor.g, ledRingColor.b, 0.0f);
        antennaScanBeam.enabled = false;
    }

    // ==========================================
    // SEQUÊNCIA COREOGRAFADA DE ATIVAÇÃO (4 ESTÁGIOS)
    // ==========================================
    IEnumerator SequenciaAtivacaoBase()
    {
        hud?.ShowComm(
            "TELEMETRIA // BASE 01",
            "Todos os núcleos conectados. Iniciando sequência de energização do painel solar, habitat e antena orbital...",
            MarsHUDController.CommType.Info,
            4.5f,
            interrupt: true
        );

        yield return new WaitForSeconds(0.45f);

        AtivarPainelSolar();
        MarsAudioManager.Instance?.PlaySolarBoot();
        yield return new WaitForSeconds(0.95f);

        MarsAudioManager.Instance?.PlayBaseLightsBoot();
        AcenderInteriorDaBase();

        for (int i = 0; i < ringLedRenderers.Count; i++)
        {
            AplicarEmissao(ringLedRenderers[i].material, ledRingColor, 4.5f);
            MarsAudioManager.Instance?.PlayLedTick(i);
            yield return new WaitForSeconds(0.065f);
        }
        yield return new WaitForSeconds(0.35f);

        AtivarAntenaDoTopo();
        MarsAudioManager.Instance?.PlayDishServoBoot();
        yield return new WaitForSeconds(1.15f);

        ConcluirAtivacaoBase();
        MarsAudioManager.Instance?.PlaySectorComplete();
    }

    void AtivarPainelSolar()
    {
        if (solarPanel == null) return;

        foreach (var r in solarPanel.GetComponentsInChildren<Renderer>())
        {
            foreach (var mat in r.materials)
            {
                if (mat.name.Contains("Solar"))
                    AplicarEmissao(mat, solarActiveColor, 3.2f);
            }
        }

        var lightObj = new GameObject("Solar_ActiveLight");
        lightObj.transform.SetParent(solarPanel.transform, false);
        lightObj.transform.localPosition = new Vector3(0f, 2.2f, 0f);
        solarLight = lightObj.AddComponent<Light>();
        solarLight.type = LightType.Point;
        solarLight.color = solarActiveColor;
        solarLight.range = 7.5f;
        solarLight.intensity = 3.2f;
    }

    void AcenderInteriorDaBase()
    {
        if (baseMeshRenderer == null || activationRig == null) return;

        foreach (var mat in baseMeshRenderer.materials)
        {
            if (mat.name.Contains("Solar"))
                AplicarEmissao(mat, interiorWarmColor, 4.5f);
        }

        var intLightObj = new GameObject("Base_InteriorGlow");
        intLightObj.transform.SetParent(activationRig.transform, false);
        intLightObj.transform.position = new Vector3(
            cylinderCenterXZ.x,
            baseBounds.min.y + baseBounds.size.y * 0.34f,
            cylinderCenterXZ.z - cylinderRadius - 0.6f
        );
        interiorLight = intLightObj.AddComponent<Light>();
        interiorLight.type = LightType.Point;
        interiorLight.color = interiorWarmColor;
        interiorLight.range = 9.0f;
        interiorLight.intensity = 3.4f;

        var rimLightObj = new GameObject("Base_LED_Glow");
        rimLightObj.transform.SetParent(activationRig.transform, false);
        rimLightObj.transform.position = new Vector3(
            cylinderCenterXZ.x,
            baseBounds.min.y + baseBounds.size.y * ledRingHeightRatio,
            cylinderCenterXZ.z - cylinderRadius - 0.8f
        );
        var rimLight = rimLightObj.AddComponent<Light>();
        rimLight.type = LightType.Point;
        rimLight.color = ledRingColor;
        rimLight.range = 8.5f;
        rimLight.intensity = 2.6f;
    }

    void AtivarAntenaDoTopo()
    {
        antennaTrackingActive = true;

        if (antennaBeaconRenderer != null)
            AplicarEmissao(antennaBeaconRenderer.material, ledRingColor, 5.5f);

        if (antennaScanBeam != null)
            antennaScanBeam.enabled = true;

        if (antennaYawPivot != null)
        {
            var lObj = new GameObject("Antenna_TopLight");
            lObj.transform.SetParent(antennaYawPivot, false);
            lObj.transform.localPosition = new Vector3(0f, 0.18f, 0f);
            antennaLight = lObj.AddComponent<Light>();
            antennaLight.type = LightType.Point;
            antennaLight.color = ledRingColor;
            antennaLight.range = 10f;
            antennaLight.intensity = 3.8f;
        }
    }

    void ConcluirAtivacaoBase()
    {
        baseFullyOnline = true;
        AtualizarHUD();

        hud?.ShowComm(
            "COMS // CONTROLE ORBITAL ARES",
            "Posto Avançado 100% online e rede Wi-Fi liberada! Próximo passo: aproxime-se do Hover Marciano e aperte [F] para iniciar a sequência de boot.",
            MarsHUDController.CommType.Success,
            9.0f,
            interrupt: true
        );

        if (baseMeshRenderer == null || activationRig == null) return;

        foreach (var mat in baseMeshRenderer.materials)
        {
            if (mat.name.Contains("Base_LuzStatus"))
                AplicarEmissao(mat, onlineGreenColor, 5.0f);
        }

        var beacon = new GameObject("Base_OnlineLight");
        beacon.transform.SetParent(activationRig.transform, false);
        beacon.transform.position = new Vector3(cylinderCenterXZ.x, baseBounds.max.y + 0.35f, cylinderCenterXZ.z);
        beaconLight = beacon.AddComponent<Light>();
        beaconLight.type = LightType.Point;
        beaconLight.color = onlineGreenColor;
        beaconLight.range = 16f;
        beaconLight.intensity = 5.0f;
    }

    Material CriarMaterialPadrao(Color baseColor, Color emissionColor, float emissionStrength, float metallic = 0.2f)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var mat = new Material(shader);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);

        if (emissionStrength > 0f)
            AplicarEmissao(mat, emissionColor, emissionStrength);

        return mat;
    }

    void AplicarEmissao(Material mat, Color cor, float strength)
    {
        if (mat == null) return;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", cor);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", cor);
        mat.EnableKeyword("_EMISSION");
        if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", cor * strength);
    }
}
