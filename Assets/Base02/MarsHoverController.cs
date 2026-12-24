using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

public class MarsHoverController : MonoBehaviour
{
    private enum BootStage
    {
        Offline,           // Desligado no chão
        PowerOn,           // Etapa 1: energia ligada
        AwaitingAccessKey, // Etapa 2: Wi-Fi pareado, aguardando chave do Satélite via Base 01
        Ready              // Etapa 3: chave validada e turbinas ligadas (pilotagem libera após deploy do drone)
    }

    [Header("Pré-requisito de Missão")]
    public bool requireBaseOnline = true;

    [Header("Lançador de Drones da Corporação")]
    public GameObject surveillanceDronePrefab;
    public int dronesRequired = 3;
    public float launchBayHeight = 1.25f;
    public float launchCooldown = 1.0f;

    [Header("Conexão & Alcance")]
    public float interactionRange = 5.2f;

    [Header("Pilotagem Hover 2.5D")]
    public float moveSpeed = 9.5f;
    public float boostSpeed = 13.5f;
    public float zSpeedMultiplier = 0.75f;
    public float hoverHeight = 0.85f;
    public float hoverBobAmplitude = 0.09f;
    public float hoverBobSpeed = 2.6f;
    public float minZ = -3.5f;
    public float maxZ = 2.5f;

    [Header("Cores de Status")]
    public Color offlineColor = new Color(0.25f, 0.12f, 0.06f, 1f);
    public Color powerAmberColor = new Color(1.0f, 0.62f, 0.12f, 1f);
    public Color lockedRedColor = new Color(1.0f, 0.22f, 0.16f, 1f);
    public Color wifiCyanColor = new Color(0.18f, 0.90f, 1.0f, 1f);
    public Color droneArmedGreen = new Color(0.22f, 0.96f, 0.52f, 1f);

    private Platformer25DController playerController;
    private MagneticPower25D playerMag;
    private Camera25D cam25D;
    private Camera mainCam;
    private MarsHUDController hud;

    private BootStage bootStage = BootStage.Offline;
    private bool isBusySequence = false;
    private bool isPiloting = false;
    private bool isFlightUnlocked = false;
    private bool isDroneArmed = false;
    private bool showingNearbyPrompt = false;

    private int dronesLaunched = 0;
    private float nextLaunchTime = 0f;
    private float lastFlightLockWarningTime = -10f;
    private float currentYaw = 90f;
    private float recoilOffset = 0f;
    private Vector3 currentVelocity;

    private Quaternion modelRestOffset = Quaternion.identity;

    private Renderer[] hoverRenderers;
    private Light thrusterLight;
    private Light bayLight;
    private Rigidbody hoverBody;

    void Start()
    {
        playerController = FindFirstObjectByType<Platformer25DController>();
        playerMag = FindFirstObjectByType<MagneticPower25D>();
        cam25D = FindFirstObjectByType<Camera25D>();
        hud = FindFirstObjectByType<MarsHUDController>();
        mainCam = Camera.main;

        ConfigurarCorpoCinematico();
        DetectarOrientacaoHorizontalDoModelo();

        hoverRenderers = GetComponentsInChildren<Renderer>();
        CriarLuzesDoHover();
        AplicarCorLuzes(offlineColor, 0.25f);
    }

    void ConfigurarCorpoCinematico()
    {
        if (!TryGetComponent<Rigidbody>(out hoverBody))
            hoverBody = gameObject.AddComponent<Rigidbody>();

        hoverBody.isKinematic = true;
        hoverBody.useGravity = false;
        hoverBody.interpolation = RigidbodyInterpolation.Interpolate;
        hoverBody.constraints = RigidbodyConstraints.FreezeRotation;

        if (TryGetComponent<MeshCollider>(out var meshCollider))
            meshCollider.convex = true;
    }

    void DetectarOrientacaoHorizontalDoModelo()
    {
        float dotUp = Vector3.Dot(transform.forward, Vector3.up);
        if (Mathf.Abs(dotUp) > 0.7f)
        {
            modelRestOffset = Quaternion.Euler(dotUp > 0f ? -90f : 90f, 0f, 0f);
            Vector3 noseDir = -transform.up;
            noseDir.y = 0f;
            if (noseDir.sqrMagnitude > 0.001f)
                currentYaw = Mathf.Atan2(noseDir.x, noseDir.z) * Mathf.Rad2Deg;
        }
        else
        {
            modelRestOffset = Quaternion.identity;
            Vector3 noseDir = transform.forward;
            noseDir.y = 0f;
            if (noseDir.sqrMagnitude > 0.001f)
                currentYaw = Mathf.Atan2(noseDir.x, noseDir.z) * Mathf.Rad2Deg;
        }
    }

    void CriarLuzesDoHover()
    {
        var tObj = new GameObject("Hover_ThrusterLight");
        thrusterLight = tObj.AddComponent<Light>();
        thrusterLight.type = LightType.Point;
        thrusterLight.color = wifiCyanColor;
        thrusterLight.range = 6.5f;
        thrusterLight.intensity = 0f;

        var bObj = new GameObject("Hover_BayLight");
        bayLight = bObj.AddComponent<Light>();
        bayLight.type = LightType.Point;
        bayLight.color = offlineColor;
        bayLight.range = 4.2f;
        bayLight.intensity = 0f;
    }

    void OnDestroy()
    {
        if (thrusterLight != null) Destroy(thrusterLight.gameObject);
        if (bayLight != null) Destroy(bayLight.gameObject);
    }

    bool BaseEstaOnline()
    {
        if (!requireBaseOnline) return true;
        if (SectorObjective.Instance == null) return true;
        return SectorObjective.Instance.IsBaseOnline;
    }

    bool PossuiChaveDeAcesso()
    {
        if (SectorObjective.Instance == null) return true;
        return SectorObjective.Instance.HasHoverAccessKey;
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null || playerController == null) return;
        if (mainCam == null) mainCam = Camera.main;
        if (hud == null) hud = MarsHUDController.Instance;

        float distPlayer = Vector3.Distance(playerController.transform.position, transform.position);

        // ==========================================
        // TECLA [F] — RITUAL SEQUENCIAL / CONECTAR / SAIR
        // ==========================================
        if (kb.fKey.wasPressedThisFrame && !isBusySequence)
        {
            if (isPiloting)
            {
                DesconectarControleRemoto();
            }
            else if (distPlayer <= interactionRange)
            {
                if (!BaseEstaOnline())
                {
                    hud?.ShowComm(
                        "ALERTA DE SISTEMA // SEM TELEMETRIA",
                        "Acesso negado: energize primeiro o Módulo Industrial (encaixe os 2 núcleos nos pods) para ativar a antena da base.",
                        MarsHUDController.CommType.Warning,
                        6.5f,
                        interrupt: true
                    );
                }
                else
                {
                    AvancarEtapaEngenharia();
                }
            }
        }

        // Aviso de proximidade quando fora do Hover
        if (!isPiloting && !isBusySequence)
        {
            if (distPlayer <= interactionRange && !showingNearbyPrompt)
            {
                showingNearbyPrompt = true;
                MostrarPromptDeProximidade();
            }
            else if (distPlayer > interactionRange + 0.7f && showingNearbyPrompt)
            {
                showingNearbyPrompt = false;
                if (BaseEstaOnline())
                    AtualizarObjetivoForaDoHover();
            }
        }

        // ==========================================
        // CONSOLE DO HOVER ATIVO (DEPLOY OBRIGATÓRIO ANTES DE PILOTAR)
        // ==========================================
        if (isPiloting)
        {
            if (isFlightUnlocked)
            {
                PilotarHover(kb);
            }
            else
            {
                // Mantém o Hover flutuando estável no lugar até o deploy do Drone de Vigilância
                AplicarAlturaHover(0f);
                VirarRoboParaHover();
                VerificarTentativaDeVooBloqueado(kb);
            }

            // [R] Arma e calibra o próximo Drone na baia dorsal
            if (kb.rKey.wasPressedThisFrame && !isBusySequence)
            {
                if (dronesLaunched >= dronesRequired)
                {
                    hud?.ShowComm(
                        "BAIA DE DRONES // COMPARTIMENTO VAZIO",
                        "Todos os Drones de Vigilância já foram lançados no setor. Aperte [F] para desconectar.",
                        MarsHUDController.CommType.Info,
                        4.5f,
                        interrupt: true
                    );
                }
                else if (isDroneArmed)
                {
                    hud?.ShowComm(
                        "BAIA DE DRONES // PRONTO PARA DEPLOY",
                        $"Drone {dronesLaunched + 1}/{dronesRequired} já está calibrado e armado. Aperte [ESPAÇO] para lançar!",
                        MarsHUDController.CommType.Success,
                        4.0f,
                        interrupt: true
                    );
                }
                else
                {
                    StartCoroutine(SequenciaArmarDrone());
                }
            }

            // [ESPAÇO] Faz o deploy do Drone (exige ter armado com [R] antes)
            if (kb.spaceKey.wasPressedThisFrame && !isBusySequence && Time.time >= nextLaunchTime)
            {
                if (dronesLaunched >= dronesRequired)
                {
                    hud?.ShowComm(
                        "BAIA DE DRONES // COMPARTIMENTO VAZIO",
                        "Rede de vigilância completa. Você pode continuar pilotando o Hover ou apertar [F] para sair.",
                        MarsHUDController.CommType.Info,
                        4.5f,
                        interrupt: true
                    );
                }
                else if (!isDroneArmed)
                {
                    MarsAudioManager.Instance?.PlayLedTick(0);
                    hud?.ShowComm(
                        "TRAVA DE SEGURANÇA // DRONE EM STANDBY",
                        $"Drone {dronesLaunched + 1}/{dronesRequired} ainda não foi inicializado. Aperte [R] primeiro para calibrar rotores e óptica.",
                        MarsHUDController.CommType.Warning,
                        5.5f,
                        interrupt: true
                    );
                }
                else
                {
                    LancarDroneDeVigilancia();
                }
            }
        }
        else if (bootStage == BootStage.Ready)
        {
            AplicarAlturaHover(0f);
        }

        AtualizarPosicaoLuzes();
    }

    void VerificarTentativaDeVooBloqueado(Keyboard kb)
    {
        bool tentouMover =
            kb.wKey.isPressed || kb.sKey.isPressed || kb.aKey.isPressed || kb.dKey.isPressed ||
            kb.upArrowKey.isPressed || kb.downArrowKey.isPressed || kb.leftArrowKey.isPressed || kb.rightArrowKey.isPressed;

        if (tentouMover && Time.time - lastFlightLockWarningTime > 3.5f)
        {
            lastFlightLockWarningTime = Time.time;
            MarsAudioManager.Instance?.PlayLedTick(0);

            string instrucao = isDroneArmed
                ? "Drone de Vigilância armado! Aperte [ESPAÇO] para fazer o deploy sobre o Módulo Industrial e liberar o Hover."
                : "Protocolo de segurança: antes de pilotar, faça o deploy do Drone de Vigilância ([R] para armar → [ESPAÇO] para lançar) para proteger o Módulo Industrial.";

            hud?.ShowComm(
                "VOO BLOQUEADO // PERÍMETRO SEM VIGILÂNCIA",
                instrucao,
                MarsHUDController.CommType.Warning,
                6.0f,
                interrupt: true
            );
        }
    }

    // ==========================================
    // ETAPAS SEQUENCIAIS DE ENGENHARIA / HACKING
    // ==========================================
    void AvancarEtapaEngenharia()
    {
        switch (bootStage)
        {
            case BootStage.Offline:
                StartCoroutine(Etapa1_ColdBootEnergia());
                break;

            case BootStage.PowerOn:
                StartCoroutine(Etapa2_HandshakeESolicitarChave());
                break;

            case BootStage.AwaitingAccessKey:
                if (!PossuiChaveDeAcesso())
                {
                    MarsAudioManager.Instance?.PlayLedTick(0);
                    AplicarCorLuzes(lockedRedColor, 3.2f);
                    bayLight.color = lockedRedColor;
                    bayLight.intensity = 3.0f;

                    hud?.ShowComm(
                        "ACESSO BLOQUEADO // CHAVE AUSENTE",
                        "> Firmware travado. Vá ao Módulo Industrial, conecte-se ao terminal [F] e solicite a Chave de Acesso ao Satélite Gerenciador de Unidades.",
                        MarsHUDController.CommType.Warning,
                        7.5f,
                        interrupt: true
                    );
                }
                else
                {
                    StartCoroutine(Etapa3_ValidarChaveECalibrarTurbinas());
                }
                break;

            case BootStage.Ready:
                ConectarControleRemoto();
                break;
        }
    }

    IEnumerator Etapa1_ColdBootEnergia()
    {
        isBusySequence = true;
        showingNearbyPrompt = false;
        VirarRoboParaHover();

        hud?.SetObjective("ETAPA 1/3 // INJETANDO ENERGIA NO HOVER...");
        hud?.ShowComm(
            "TERMINAL // COLD BOOT [1/3]",
            "> Destravando barramento auxiliar... Injetando carga nos capacitores do Hover Marciano...",
            MarsHUDController.CommType.Info,
            4.0f,
            interrupt: true
        );

        MarsAudioManager.Instance?.PlayBaseLightsBoot();
        yield return new WaitForSeconds(0.55f);

        for (int i = 0; i < 3; i++)
        {
            AplicarCorLuzes(powerAmberColor, 1.5f + i * 0.9f);
            MarsAudioManager.Instance?.PlayLedTick(i);
            yield return new WaitForSeconds(0.18f);
        }

        bayLight.color = powerAmberColor;
        bayLight.intensity = 2.0f;

        bootStage = BootStage.PowerOn;
        isBusySequence = false;

        hud?.SetObjective("[F] ETAPA 2/3 // SINCRONIZAR WI-FI COM BASE 01");
        hud?.ShowComm(
            "TERMINAL // ENERGIA NOMINAL [1/3 OK]",
            "> Barramento 48V online. Próximo passo: aperte [F] para iniciar o handshake Wi-Fi com a rede da Base 01.",
            MarsHUDController.CommType.Success,
            7.5f,
            interrupt: true
        );
    }

    IEnumerator Etapa2_HandshakeESolicitarChave()
    {
        isBusySequence = true;
        showingNearbyPrompt = false;
        VirarRoboParaHover();

        hud?.SetObjective("ETAPA 2/3 // EXECUTANDO HANDSHAKE WI-FI...");
        hud?.ShowComm(
            "TERMINAL // UPLINK WI-FI [2/3]",
            "> Buscando portadora da Base_01_Antena... Negociando protocolo de controle remoto...",
            MarsHUDController.CommType.Info,
            4.2f,
            interrupt: true
        );

        MarsAudioManager.Instance?.PlaySolarBoot();

        for (int i = 0; i < 4; i++)
        {
            AplicarCorLuzes(wifiCyanColor, 3.8f);
            bayLight.color = wifiCyanColor;
            bayLight.intensity = 3.2f;
            MarsAudioManager.Instance?.PlayLedTick(i + 2);
            yield return new WaitForSeconds(0.14f);

            AplicarCorLuzes(powerAmberColor, 1.0f);
            bayLight.intensity = 1.0f;
            yield return new WaitForSeconds(0.10f);
        }

        AplicarCorLuzes(lockedRedColor, 3.2f);
        bayLight.color = lockedRedColor;
        bayLight.intensity = 2.8f;
        MarsAudioManager.Instance?.PlayLedTick(0);

        bootStage = BootStage.AwaitingAccessKey;
        SectorObjective.Instance?.NotifyHoverNeedsAccessKey();
        isBusySequence = false;

        hud?.SetObjective("IR AO MÓDULO INDUSTRIAL // SOLICITAR CHAVE AO SATÉLITE [F]");
        hud?.ShowComm(
            "FIREWALL HOVER // CHAVE DE ACESSO EXIGIDA",
            "> Handshake Wi-Fi OK, mas o controle exige Chave de Acesso! Vá ao Módulo Industrial, conecte-se [F] e solicite a chave ao Satélite Gerenciador de Unidades.",
            MarsHUDController.CommType.Warning,
            9.5f,
            interrupt: true
        );
    }

    IEnumerator Etapa3_ValidarChaveECalibrarTurbinas()
    {
        isBusySequence = true;
        showingNearbyPrompt = false;
        VirarRoboParaHover();

        string chave = SectorObjective.Instance != null ? SectorObjective.Instance.HoverAccessKeyCode : "ARES-HVR-7X9K";

        hud?.SetObjective($"ETAPA 3/3 // AUTENTICANDO CHAVE [{chave}]...");
        hud?.ShowComm(
            "TERMINAL // INJETANDO CHAVE DE ACESSO [3/3]",
            $"> Transmitindo token [{chave}] do Satélite Gerenciador... Assinatura validada! Destravando firmware e calibrando as 4 turbinas...",
            MarsHUDController.CommType.Info,
            4.5f,
            interrupt: true
        );

        for (int i = 0; i < 3; i++)
        {
            AplicarCorLuzes(droneArmedGreen, 4.2f);
            bayLight.color = droneArmedGreen;
            bayLight.intensity = 3.8f;
            MarsAudioManager.Instance?.PlayLedTick(i * 2 + 2);
            yield return new WaitForSeconds(0.15f);
        }

        MarsAudioManager.Instance?.PlayDishServoBoot();
        AplicarCorLuzes(wifiCyanColor, 4.6f);
        bayLight.color = wifiCyanColor;
        bayLight.intensity = 2.6f;

        float dur = 0.85f;
        float t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            AplicarAlturaHover(0.5f);
            thrusterLight.intensity = Mathf.Lerp(0.5f, 4.2f, t / dur);
            yield return null;
        }

        bootStage = BootStage.Ready;
        isBusySequence = false;
        ConectarControleRemoto();

        hud?.ShowComm(
            "HOVER MARCIANO // PROTOCOLO DE VIGILÂNCIA",
            "Turbinas estáveis! Antes de liberar a pilotagem, faça o deploy do Drone de Vigilância para patrulhar o Módulo Industrial: aperte [R] para armar e [ESPAÇO] para lançar.",
            MarsHUDController.CommType.Info,
            9.5f,
            interrupt: true
        );
    }

    IEnumerator SequenciaArmarDrone()
    {
        isBusySequence = true;
        int num = dronesLaunched + 1;
        bool primeiroDrone = dronesLaunched == 0;

        hud?.SetObjective(primeiroDrone
            ? "CALIBRANDO DRONE DE VIGILÂNCIA DA BASE..."
            : $"CALIBRANDO DRONE {num}/{dronesRequired} NA BAIA...");

        hud?.ShowComm(
            $"BAIA DE DRONES // INICIALIZANDO UNIDADE 0{num}",
            primeiroDrone
                ? "> Destravando escotilha dorsal... Carregando coordenadas aéreas do Módulo Industrial e calibrando rotores..."
                : "> Destravando escotilha dorsal... Calibrando 4 rotores, giroscópio e scanner óptico do drone...",
            MarsHUDController.CommType.Info,
            3.5f,
            interrupt: true
        );

        for (int i = 0; i < 4; i++)
        {
            bayLight.color = droneArmedGreen;
            bayLight.intensity = 4.5f;
            MarsAudioManager.Instance?.PlayLedTick(i * 2 + 1);
            yield return new WaitForSeconds(0.16f);
            bayLight.intensity = 1.2f;
            yield return new WaitForSeconds(0.08f);
        }

        bayLight.color = droneArmedGreen;
        bayLight.intensity = 4.2f;
        MarsAudioManager.Instance?.PlayRadarPing();

        isDroneArmed = true;
        isBusySequence = false;

        AtualizarObjetivoNoHover();
        hud?.ShowComm(
            $"DRONE 0{num} // ARMADO & PRONTO",
            primeiroDrone
                ? "Rota aérea para o Módulo Industrial travada! Aperte [ESPAÇO] para fazer o deploy e liberar a pilotagem do Hover."
                : $"Telemetria confirmada! Posicione o Hover no ponto desejado e aperte [ESPAÇO] para lançar o Drone {num}/{dronesRequired}.",
            MarsHUDController.CommType.Success,
            6.5f,
            interrupt: true
        );
    }

    // ==========================================
    // CONEXÃO / DESCONEXÃO E PILOTAGEM HORIZONTAL
    // ==========================================
    void ConectarControleRemoto()
    {
        isPiloting = true;
        showingNearbyPrompt = false;

        if (playerController != null) playerController.enabled = false;
        if (playerMag != null) playerMag.enabled = false;
        if (cam25D != null) cam25D.target = transform;
        if (thrusterLight != null) thrusterLight.intensity = 4.2f;

        AtualizarObjetivoNoHover();
    }

    void DesconectarControleRemoto()
    {
        isPiloting = false;
        currentVelocity = Vector3.zero;

        if (playerController != null) playerController.enabled = true;
        if (playerMag != null) playerMag.enabled = true;
        if (cam25D != null && playerController != null) cam25D.target = playerController.transform;
        if (thrusterLight != null) thrusterLight.intensity = 1.6f;

        MarsAudioManager.Instance?.PlayLedTick(0);
        AtualizarObjetivoForaDoHover();
    }

    void PilotarHover(Keyboard kb)
    {
        float inputX = 0f;
        if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) inputX += 1f;
        if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) inputX -= 1f;

        float inputZ = 0f;
        if (kb.wKey.isPressed || kb.upArrowKey.isPressed) inputZ += 1f;
        if (kb.sKey.isPressed || kb.downArrowKey.isPressed) inputZ -= 1f;

        Vector3 camRight = mainCam != null ? mainCam.transform.right : Vector3.right;
        Vector3 camForward = mainCam != null ? mainCam.transform.forward : Vector3.forward;
        camRight.y = 0f;
        camForward.y = 0f;
        camRight.Normalize();
        camForward.Normalize();

        Vector3 dir = camRight * inputX + camForward * (inputZ * zSpeedMultiplier);
        if (dir.sqrMagnitude > 1f) dir.Normalize();

        float velMax = (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed) ? boostSpeed : moveSpeed;
        Vector3 targetVel = dir * velMax;
        currentVelocity = Vector3.Lerp(currentVelocity, targetVel, Time.deltaTime * 5.5f);

        Vector3 nextPos = transform.position + currentVelocity * Time.deltaTime;
        nextPos.z = Mathf.Clamp(nextPos.z, minZ, maxZ);
        MoverHoverComSweep(nextPos);

        if (dir.sqrMagnitude > 0.02f)
            currentYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;

        float speedFactor = Mathf.Clamp01(currentVelocity.magnitude / moveSpeed);
        float pitchTilt = speedFactor * 6.5f;
        Quaternion horizontalOrient = Quaternion.Euler(0f, currentYaw, 0f) * Quaternion.Euler(pitchTilt, 0f, 0f);
        Quaternion targetRot = horizontalOrient * modelRestOffset;
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * 7f);

        AplicarAlturaHover(speedFactor);
        VirarRoboParaHover();
    }

    void AplicarAlturaHover(float speedFactor)
    {
        recoilOffset = Mathf.Lerp(recoilOffset, 0f, Time.deltaTime * 7f);

        float groundY = transform.position.y - hoverHeight;
        Vector3 rayOrigin = new Vector3(transform.position.x, transform.position.y + 3.0f, transform.position.z);

        RaycastHit[] hits = Physics.RaycastAll(rayOrigin, Vector3.down, 12f);
        float melhorY = float.MinValue;
        foreach (var h in hits)
        {
            if (h.collider.transform.IsChildOf(transform)) continue;
            if (playerController != null && h.collider.transform.IsChildOf(playerController.transform)) continue;
            if (h.point.y > melhorY) melhorY = h.point.y;
        }
        if (melhorY > float.MinValue) groundY = melhorY;

        float bob = Mathf.Sin(Time.time * hoverBobSpeed) * hoverBobAmplitude;
        float desiredY = groundY + hoverHeight + bob - recoilOffset;

        Vector3 p = transform.position;
        p.y = Mathf.Lerp(p.y, desiredY, Time.deltaTime * 8f);
        MoverHoverComSweep(p);

        if (!isPiloting || !isFlightUnlocked)
        {
            Quaternion flatRot = Quaternion.Euler(0f, currentYaw, 0f) * modelRestOffset;
            transform.rotation = Quaternion.Slerp(transform.rotation, flatRot, Time.deltaTime * 6f);
        }

        if (thrusterLight != null && isPiloting)
            thrusterLight.intensity = 3.8f + speedFactor * 1.8f + Mathf.Sin(Time.time * 16f) * 0.35f;
    }

    void LancarDroneDeVigilancia()
    {
        if (surveillanceDronePrefab == null)
        {
            hud?.ShowComm(
                "ERRO DE HARDWARE // BAIA DE DRONES",
                "Nenhum Prefab de Drone conectado no Inspector do Hover (Surveillance Drone Prefab).",
                MarsHUDController.CommType.Warning,
                6.0f,
                interrupt: true
            );
            return;
        }

        isDroneArmed = false;
        nextLaunchTime = Time.time + launchCooldown;
        recoilOffset = 0.26f;

        Vector3 spawnPos = transform.position + Vector3.up * launchBayHeight;
        GameObject droneObj = Instantiate(surveillanceDronePrefab, spawnPos, surveillanceDronePrefab.transform.rotation);

        if (!droneObj.TryGetComponent<SurveillanceDrone>(out var drone))
            drone = droneObj.AddComponent<SurveillanceDrone>();

        bool primeiroDrone = dronesLaunched == 0;
        if (primeiroDrone && SectorObjective.Instance != null)
            drone.Launch(spawnPos, dronesLaunched, SectorObjective.Instance.BasePatrolPosition);
        else
            drone.Launch(spawnPos, dronesLaunched);

        dronesLaunched++;
        bayLight.color = wifiCyanColor;
        bayLight.intensity = 2.4f;

        MarsAudioManager.Instance?.PlayJump();
        MarsAudioManager.Instance?.PlayRadarPing();

        if (primeiroDrone)
        {
            isFlightUnlocked = true;
            MarsAudioManager.Instance?.PlaySectorComplete();
            hud?.ShowComm(
                "VIGILÂNCIA ATIVA // HOVER LIBERADO",
                $"Drone 01 em rota aérea patrulhando o Módulo Industrial! Controles de voo liberados: pilote o Hover com [W/A/S/D] (+Shift turbo). Drones restantes: {dronesRequired - dronesLaunched}.",
                MarsHUDController.CommType.Success,
                9.0f,
                interrupt: true
            );
        }
        else if (dronesLaunched >= dronesRequired)
        {
            MarsAudioManager.Instance?.PlaySectorComplete();
            hud?.ShowComm(
                "COMS // CONTROLE ORBITAL ARES",
                $"Rede de vigilância completa ({dronesLaunched}/{dronesRequired})! Todos os drones em patrulha no Setor 01. Aperte [F] para desconectar quando quiser.",
                MarsHUDController.CommType.Success,
                8.5f,
                interrupt: true
            );
        }
        else
        {
            hud?.ShowComm(
                "LANÇADOR DE DRONES // DECOLAGEM OK",
                $"Drone {dronesLaunched}/{dronesRequired} em patrulha! Pilote o Hover para outra área e aperte [R] para inicializar o próximo drone.",
                MarsHUDController.CommType.Info,
                6.5f,
                interrupt: true
            );
        }

        AtualizarObjetivoNoHover();
    }

    void MoverHoverComSweep(Vector3 destino)
    {
        if (hoverBody == null) return;

        Vector3 deslocamento = destino - hoverBody.position;
        float distancia = deslocamento.magnitude;
        if (distancia <= Mathf.Epsilon) return;

        Vector3 direcao = deslocamento / distancia;
        if (hoverBody.SweepTest(direcao, out RaycastHit hit, distancia, QueryTriggerInteraction.Ignore))
        {
            float distanciaSegura = Mathf.Max(0f, hit.distance - 0.02f);
            hoverBody.MovePosition(hoverBody.position + direcao * distanciaSegura);
        }
        else
        {
            hoverBody.MovePosition(destino);
        }
    }

    void VirarRoboParaHover()
    {
        if (playerController == null) return;
        Vector3 toHover = transform.position - playerController.transform.position;
        toHover.y = 0f;
        if (toHover.sqrMagnitude > 0.01f)
        {
            Quaternion rotRobo = Quaternion.LookRotation(toHover.normalized, Vector3.up);
            playerController.transform.rotation = Quaternion.Slerp(playerController.transform.rotation, rotRobo, Time.deltaTime * 8f);
        }
    }

    void AtualizarPosicaoLuzes()
    {
        if (thrusterLight != null)
            thrusterLight.transform.position = transform.position + Vector3.down * 0.25f;

        if (bayLight != null)
            bayLight.transform.position = transform.position + Vector3.up * 1.15f;
    }

    void MostrarPromptDeProximidade()
    {
        if (!BaseEstaOnline())
        {
            hud?.ShowComm(
                "HOVER MARCIANO // STANDBY",
                "Veículo sem link de telemetria. Ative a Base Industrial antes de tentar inicializar o Hover [F].",
                MarsHUDController.CommType.Warning,
                5.5f
            );
            return;
        }

        switch (bootStage)
        {
            case BootStage.Offline:
                hud?.SetObjective("[F] ETAPA 1/3 // INICIALIZAR ENERGIA DO HOVER");
                break;

            case BootStage.PowerOn:
                hud?.SetObjective("[F] ETAPA 2/3 // SINCRONIZAR WI-FI COM BASE 01");
                break;

            case BootStage.AwaitingAccessKey:
                if (PossuiChaveDeAcesso())
                    hud?.SetObjective("[F] ETAPA 3/3 // INJETAR CHAVE & CALIBRAR TURBINAS");
                else
                    hud?.SetObjective("ACESSO BLOQUEADO // BUSCAR CHAVE NO MÓDULO INDUSTRIAL");
                break;

            case BootStage.Ready:
                hud?.SetObjective(isFlightUnlocked
                    ? "[F] RECONECTAR CONTROLE REMOTO DO HOVER"
                    : "[F] ACESSAR HOVER // FAZER DEPLOY DO DRONE DA BASE");
                break;
        }
    }

    void AtualizarObjetivoNoHover()
    {
        if (hud == null) return;

        if (!isFlightUnlocked)
        {
            hud.SetObjective(isDroneArmed
                ? "DRONE ARMADO // [ESPAÇO] DEPLOY SOBRE A BASE  |  [F] SAIR"
                : "VOO TRAVADO // [R] ARMAR DRONE DE VIGILÂNCIA  |  [F] SAIR");
            return;
        }

        if (dronesLaunched >= dronesRequired)
            hud.SetObjective($"HOVER LIVRE // VIGILÂNCIA ATIVA ({dronesLaunched}/{dronesRequired})  |  [F] SAIR");
        else if (isDroneArmed)
            hud.SetObjective($"HOVER LIVRE // [ESPAÇO] LANÇAR DRONE ({dronesLaunched}/{dronesRequired})  |  [F] SAIR");
        else
            hud.SetObjective($"HOVER LIVRE [W/A/S/D] // [R] DRONE ({dronesLaunched}/{dronesRequired})  |  [F] SAIR");
    }

    void AtualizarObjetivoForaDoHover()
    {
        if (hud == null) return;
        if (dronesLaunched >= dronesRequired)
            hud.SetObjective("SETOR 01 PROTEGIDO // DRONES DE VIGILÂNCIA EM PATRULHA");
        else if (bootStage == BootStage.Ready)
            hud.SetObjective(isFlightUnlocked
                ? $"HOVER DISPONÍVEL // DRONES LANÇADOS ({dronesLaunched}/{dronesRequired})"
                : "HOVER ATIVO // FAZER DEPLOY DO DRONE DE VIGILÂNCIA [F]");
        else if (bootStage == BootStage.AwaitingAccessKey)
        {
            hud.SetObjective(PossuiChaveDeAcesso()
                ? "CHAVE OBTIDA // RETORNAR AO HOVER [F]"
                : "IR AO MÓDULO INDUSTRIAL // SOLICITAR CHAVE AO SATÉLITE [F]");
        }
        else
            hud.SetObjective("BASE ONLINE // INICIALIZAR HOVER MARCIANO [F]");
    }

    void AplicarCorLuzes(Color cor, float emissao)
    {
        if (hoverRenderers == null) return;
        foreach (var r in hoverRenderers)
        {
            foreach (var mat in r.materials)
            {
                if (mat.name.Contains("LuzStatus"))
                {
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", cor);
                    if (mat.HasProperty("_Color")) mat.SetColor("_Color", cor);
                    mat.EnableKeyword("_EMISSION");
                    if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", cor * emissao);
                }
            }
        }
    }
}
