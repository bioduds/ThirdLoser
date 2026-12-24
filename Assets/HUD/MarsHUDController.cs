using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

public class MarsHUDController : MonoBehaviour
{
    public static MarsHUDController Instance { get; private set; }

    public enum CommType { Info, Warning, Success }

    [Header("Identidade do Contrato")]
    public string countryTag = "EUA";
    public string corporationName = "ARES HEAVY IND.";
    public string sectorLabel = "SETOR 01 // SOL 01";
    public string objectiveText = "ESCANEAR SUBSOLO [E] E INSTALAR NÚCLEOS (0/2)";
    public Color countryAccentColor = new Color(0.95f, 0.58f, 0.18f, 1f);

    [Header("Status Inicial (0 a 1)")]
    [Range(0f, 1f)] public float terraformingProgress = 0.0f;
    [Range(0f, 1f)] public float robotEnergy = 1.0f;
    [Range(0f, 1f)] public float robotHull = 1.0f;
    [Range(0f, 1f)] public float waterReserve = 0.0f;

    [Header("Comunicador (Rádio / Próximos Passos)")]
    public float typewriterCharsPerSec = 58f;
    public float defaultCommDuration = 7.5f;

    [Header("Mira Magnética")]
    public bool hideSystemCursor = true;
    public float magneticRangeFallback = 10f;

    // Paleta industrial NASA / Telemetria
    private readonly Color panelBg = new Color(0.05f, 0.06f, 0.08f, 0.72f);
    private readonly Color borderNormal = new Color(0.85f, 0.88f, 0.92f, 0.28f);
    private readonly Color borderIR = new Color(0.20f, 0.85f, 1.0f, 0.85f);
    private readonly Color textPrimary = new Color(0.93f, 0.95f, 0.98f, 0.96f);
    private readonly Color textMuted = new Color(0.68f, 0.74f, 0.80f, 0.85f);
    private readonly Color cyanTech = new Color(0.20f, 0.88f, 1.0f, 1f);
    private readonly Color amberWork = new Color(0.98f, 0.65f, 0.16f, 1f);
    private readonly Color redAlert = new Color(1.0f, 0.28f, 0.22f, 1f);
    private readonly Color greenOk = new Color(0.28f, 0.88f, 0.55f, 1f);

    private GameObject canvasObj;
    private Font uiFont;

    // Referências de UI
    private Text txtObjective;
    private Text txtTerraPercent;
    private RectTransform barTerraFill;
    private RectTransform barEnergyFill;
    private RectTransform barHullFill;
    private RectTransform barWaterFill;
    private Text txtEnergyVal;
    private Text txtHullVal;
    private Text txtWaterVal;
    private Text txtWaterMap;
    private Text txtIRStatus;
    private Text txtMagStatus;
    private Image imgIRDot;
    private Image imgMagDot;
    private GameObject irBannerObj;
    private Text txtIRBanner;
    private Image[] panelBorders;

    // Referências do Comunicador
    private struct CommMessage
    {
        public string sender;
        public string body;
        public CommType type;
        public float duration;
    }

    private CanvasGroup commGroup;
    private Image commAccentBar;
    private Image commTopBorder;
    private Image commTxDot;
    private Text txtCommSender;
    private Text txtCommBody;
    private readonly Queue<CommMessage> commQueue = new Queue<CommMessage>();
    private Coroutine commCoroutine;
    private bool commShowing = false;
    private Color currentCommColor;

    // Retícula do mouse
    private RectTransform reticleRoot;
    private Image[] reticleTicks;
    private Image reticleCenter;
    private float reticleSpread = 16f;

    // Referências de cena
    private Camera mainCam;
    private MagneticPower25D magPower;
    private bool infraredActive = false;
    private bool isDraggingMetal = false;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void Start()
    {
        mainCam = Camera.main;
        magPower = FindFirstObjectByType<MagneticPower25D>();
        uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        ConstruirHUD();

        if (hideSystemCursor)
            Cursor.visible = false;
    }

    void Update()
    {
        AtualizarEntradaEEstados();
        AtualizarMiraMagnetica();
        AtualizarBarrasETextos();
        AtualizarPulsoComunicador();
    }

    // ==========================================
    // API PÚBLICA (OBJETIVOS, STATUS E COMUNICADOR)
    // ==========================================
    public void SetObjective(string novoObjetivo)
    {
        objectiveText = novoObjetivo;
        if (txtObjective != null) txtObjective.text = $"OBJ: {objectiveText}";
    }

    public void SetTerraformingProgress(float valor01)
    {
        terraformingProgress = Mathf.Clamp01(valor01);
    }

    public void SetRobotStatus(float energy01, float hull01)
    {
        robotEnergy = Mathf.Clamp01(energy01);
        robotHull = Mathf.Clamp01(hull01);
    }

    public void SetRobotEnergy(float energy01)
    {
        robotEnergy = Mathf.Clamp01(energy01);
    }

    public void SetWaterStatus(float water01)
    {
        waterReserve = Mathf.Clamp01(water01);
    }

    public void SetWaterMap(string mapStatus)
    {
        if (txtWaterMap == null) return;
        txtWaterMap.text = mapStatus;
    }

    /// <summary>
    /// Envia uma mensagem para o Comunicador do HUD.
    /// Use interrupt = true para alertas imediatos (ex: ação bloqueada por pré-requisito).
    /// </summary>
    public void ShowComm(string sender, string message, CommType type = CommType.Info, float duration = -1f, bool interrupt = false)
    {
        var msg = new CommMessage
        {
            sender = string.IsNullOrEmpty(sender) ? "COMS // CONTROLE ARES" : sender,
            body = message,
            type = type,
            duration = duration > 0f ? duration : defaultCommDuration
        };

        if (interrupt)
        {
            commQueue.Clear();
            if (commCoroutine != null)
            {
                StopCoroutine(commCoroutine);
                commCoroutine = null;
            }
            commShowing = false;
        }

        commQueue.Enqueue(msg);

        if (commCoroutine == null)
            commCoroutine = StartCoroutine(ProcessarFilaComunicador());
    }

    // ==========================================
    // PROCESSAMENTO DO COMUNICADOR (TYPEWRITER + FADE)
    // ==========================================
    IEnumerator ProcessarFilaComunicador()
    {
        while (commQueue.Count > 0)
        {
            CommMessage msg = commQueue.Dequeue();
            commShowing = true;

            Color cor = cyanTech;
            if (msg.type == CommType.Warning) cor = redAlert;
            else if (msg.type == CommType.Success) cor = greenOk;
            currentCommColor = cor;

            if (commAccentBar != null) commAccentBar.color = cor;
            if (commTopBorder != null) commTopBorder.color = new Color(cor.r, cor.g, cor.b, 0.75f);
            if (txtCommSender != null)
            {
                txtCommSender.text = msg.sender.ToUpper();
                txtCommSender.color = cor;
            }
            if (txtCommBody != null) txtCommBody.text = "";

            // Bipe discreto de abertura de transmissão
            if (msg.type == CommType.Warning)
                MarsAudioManager.Instance?.PlayLedTick(0);
            else
                MarsAudioManager.Instance?.PlayLedTick(4);

            // Fade-in rápido
            while (commGroup != null && commGroup.alpha < 0.99f)
            {
                commGroup.alpha = Mathf.MoveTowards(commGroup.alpha, 1f, Time.deltaTime * 6f);
                yield return null;
            }

            // Efeito máquina de escrever
            float charDelay = 1f / Mathf.Max(typewriterCharsPerSec, 10f);
            for (int i = 1; i <= msg.body.Length; i++)
            {
                if (txtCommBody != null)
                    txtCommBody.text = msg.body.Substring(0, i);
                yield return new WaitForSeconds(charDelay);
            }

            // Mantém legível na tela (se chegar outra mensagem na fila, encurta a espera)
            float elapsed = 0f;
            while (elapsed < msg.duration)
            {
                if (commQueue.Count > 0 && elapsed > 2.2f)
                    break;
                elapsed += Time.deltaTime;
                yield return null;
            }

            // Se não houver próxima mensagem, faz fade-out suave
            if (commQueue.Count == 0)
            {
                while (commGroup != null && commGroup.alpha > 0.01f)
                {
                    commGroup.alpha = Mathf.MoveTowards(commGroup.alpha, 0f, Time.deltaTime * 2.5f);
                    yield return null;
                }
                if (commGroup != null) commGroup.alpha = 0f;
            }
        }

        commShowing = false;
        commCoroutine = null;
    }

    void AtualizarPulsoComunicador()
    {
        if (commTxDot == null) return;
        if (commShowing)
        {
            float pulse = 0.45f + 0.55f * Mathf.Sin(Time.time * 7f);
            commTxDot.color = new Color(currentCommColor.r, currentCommColor.g, currentCommColor.b, pulse);
        }
    }

    // ==========================================
    // ATUALIZAÇÃO EM TEMPO REAL
    // ==========================================
    void AtualizarEntradaEEstados()
    {
        var kb = Keyboard.current;
        if (kb != null && kb.eKey.wasPressedThisFrame)
        {
            infraredActive = !infraredActive;
            AplicarTemaInfravermelho();
        }

        if (irBannerObj != null && infraredActive)
        {
            float pulse = 0.55f + 0.45f * Mathf.Sin(Time.time * 5.5f);
            Color c = cyanTech;
            c.a = pulse;
            txtIRBanner.color = c;
        }
    }

    void AplicarTemaInfravermelho()
    {
        if (irBannerObj != null)
            irBannerObj.SetActive(infraredActive);

        Color borda = infraredActive ? borderIR : borderNormal;
        if (panelBorders != null)
        {
            foreach (var img in panelBorders)
                if (img != null) img.color = borda;
        }

        if (txtIRStatus != null)
        {
            txtIRStatus.text = infraredActive ? "[E] VISOR IR  //  ATIVO" : "[E] VISOR IR  //  STANDBY";
            txtIRStatus.color = infraredActive ? cyanTech : textMuted;
        }

        if (imgIRDot != null)
            imgIRDot.color = infraredActive ? cyanTech : new Color(0.35f, 0.40f, 0.45f, 0.7f);
    }

    void AtualizarMiraMagnetica()
    {
        var mouse = Mouse.current;
        if (mouse == null || reticleRoot == null) return;

        Vector2 mousePos = mouse.position.ReadValue();
        reticleRoot.position = new Vector3(mousePos.x, mousePos.y, 0f);

        bool alvoNoAlcance = DetectarMetalSobCursor(mousePos);
        isDraggingMetal = magPower != null && magPower.IsHoldingObject;

        float alvoSpread = isDraggingMetal ? 9f : (alvoNoAlcance ? 12f : 18f);
        reticleSpread = Mathf.Lerp(reticleSpread, alvoSpread, Time.deltaTime * 14f);

        reticleTicks[0].rectTransform.anchoredPosition = new Vector2(0f, reticleSpread);
        reticleTicks[1].rectTransform.anchoredPosition = new Vector2(0f, -reticleSpread);
        reticleTicks[2].rectTransform.anchoredPosition = new Vector2(-reticleSpread, 0f);
        reticleTicks[3].rectTransform.anchoredPosition = new Vector2(reticleSpread, 0f);

        Color corMira = isDraggingMetal ? amberWork : (alvoNoAlcance ? cyanTech : new Color(1f, 1f, 1f, 0.75f));
        foreach (var t in reticleTicks) t.color = corMira;
        reticleCenter.color = corMira;

        if (txtMagStatus != null)
        {
            if (isDraggingMetal)
            {
                string eixo = (magPower != null && magPower.IsEastWestRotation) ? "LESTE-OESTE" : "NORTE-SUL";
                txtMagStatus.text = $"[SCROLL] {eixo}  |  [DIR] TROCAR";
                txtMagStatus.color = amberWork;
                imgMagDot.color = amberWork;
            }
            else if (alvoNoAlcance)
            {
                txtMagStatus.text = "[CLIQUE] TRAVAR CARGA";
                txtMagStatus.color = cyanTech;
                imgMagDot.color = cyanTech;
            }
            else
            {
                txtMagStatus.text = "[MOUSE] PULSO MAG  //  PRONTO";
                txtMagStatus.color = textMuted;
                imgMagDot.color = greenOk;
            }
        }
    }

    bool DetectarMetalSobCursor(Vector2 screenPos)
    {
        if (mainCam == null) mainCam = Camera.main;
        if (mainCam == null) return false;

        float alcance = magPower != null ? magPower.maxRange : magneticRangeFallback;
        Vector3 origem = magPower != null
            ? magPower.transform.position + magPower.emitterOffset
            : Vector3.zero;

        MetallicObject alvo = null;
        Ray ray = mainCam.ScreenPointToRay(screenPos);

        if (Physics.Raycast(ray, out RaycastHit hit, 120f))
            alvo = hit.collider.GetComponentInParent<MetallicObject>();

        if (alvo == null)
        {
            float fixedZ = magPower != null ? magPower.fixedZ : 0f;
            Plane playPlane = new Plane(Vector3.forward, new Vector3(0f, 0f, fixedZ));
            if (playPlane.Raycast(ray, out float enter))
            {
                Vector3 worldPt = ray.GetPoint(enter);
                Collider[] hits = Physics.OverlapSphere(worldPt, 0.9f);
                foreach (var c in hits)
                {
                    alvo = c.GetComponentInParent<MetallicObject>();
                    if (alvo != null) break;
                }
            }
        }

        if (alvo == null) return false;
        if (magPower == null) return true;

        return Vector3.Distance(origem, alvo.transform.position) <= alcance;
    }

    void AtualizarBarrasETextos()
    {
        if (barTerraFill != null)
        {
            barTerraFill.anchorMax = new Vector2(terraformingProgress, 1f);
            txtTerraPercent.text = $"TERRAPLANAGEM DO SETOR   {Mathf.RoundToInt(terraformingProgress * 100f)}%";
        }

        if (barEnergyFill != null)
        {
            barEnergyFill.anchorMax = new Vector2(robotEnergy, 1f);
            txtEnergyVal.text = $"{Mathf.RoundToInt(robotEnergy * 100f)}%";
        }

        if (barHullFill != null)
        {
            barHullFill.anchorMax = new Vector2(robotHull, 1f);
            txtHullVal.text = $"{Mathf.RoundToInt(robotHull * 100f)}%";
        }

        if (barWaterFill != null)
        {
            barWaterFill.anchorMax = new Vector2(waterReserve, 1f);
            txtWaterVal.text = $"{Mathf.RoundToInt(waterReserve * 100f)}%";
        }
    }

    // ==========================================
    // CONSTRUÇÃO PROCEDURAL DO CANVAS HUD
    // ==========================================
    void ConstruirHUD()
    {
        canvasObj = new GameObject("Mars_HUD_Canvas");
        var canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;

        var scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var bordersList = new List<Image>();

        // 1. CANTO SUPERIOR ESQUERDO: CONTRATO & MISSÃO
        var pMission = CriarPainel(canvasObj.transform, "Panel_Mission",
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(28f, -24f), new Vector2(460f, 106f), bordersList);

        CriarImagem(pMission, "CountryAccent",
            new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
            Vector2.zero, new Vector2(6f, 0f), countryAccentColor);

        CriarTexto(pMission, "Txt_Corp", $"{countryTag}  //  {corporationName}",
            15, FontStyle.Bold, countryAccentColor, TextAnchor.UpperLeft,
            new Vector2(18f, -12f), new Vector2(425f, 22f));

        CriarTexto(pMission, "Txt_Sector", sectorLabel,
            13, FontStyle.Normal, textMuted, TextAnchor.UpperLeft,
            new Vector2(18f, -34f), new Vector2(425f, 20f));

        txtObjective = CriarTexto(pMission, "Txt_Objective", $"OBJ: {objectiveText}",
            14, FontStyle.Bold, textPrimary, TextAnchor.UpperLeft,
            new Vector2(18f, -60f), new Vector2(425f, 38f));

        // 2. TOPO CENTRAL: BARRA DE TERRAPLANAGEM
        var pTerra = CriarPainel(canvasObj.transform, "Panel_Terraforming",
            new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -24f), new Vector2(440f, 52f), bordersList);

        txtTerraPercent = CriarTexto(pTerra, "Txt_Terra", "TERRAPLANAGEM DO SETOR   0%",
            13, FontStyle.Bold, textPrimary, TextAnchor.UpperCenter,
            new Vector2(0f, -8f), new Vector2(410f, 20f));

        barTerraFill = CriarBarraProgresso(pTerra, "Bar_Terra",
            new Vector2(20f, -32f), new Vector2(400f, 8f), amberWork);

        irBannerObj = new GameObject("IR_ActiveBanner");
        irBannerObj.transform.SetParent(canvasObj.transform, false);
        var irRt = irBannerObj.AddComponent<RectTransform>();
        irRt.anchorMin = irRt.anchorMax = irRt.pivot = new Vector2(0.5f, 1f);
        irRt.anchoredPosition = new Vector2(0f, -84f);
        irRt.sizeDelta = new Vector2(300f, 26f);

        txtIRBanner = CriarTexto(irRt, "Txt_IRBanner", "●  SCAN TÉRMICO // ATIVO",
            14, FontStyle.Bold, cyanTech, TextAnchor.MiddleCenter,
            Vector2.zero, new Vector2(300f, 26f));
        irBannerObj.SetActive(false);

        // 3. CANTO INFERIOR ESQUERDO: STATUS DO ROBÔ
        var pRobot = CriarPainel(canvasObj.transform, "Panel_RobotStatus",
            new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
            new Vector2(28f, 24f), new Vector2(330f, 128f), bordersList);

        CriarTexto(pRobot, "Lbl_Energy", "ENERGIA", 12, FontStyle.Bold, textMuted,
            TextAnchor.UpperLeft, new Vector2(16f, -14f), new Vector2(100f, 18f));
        txtEnergyVal = CriarTexto(pRobot, "Val_Energy", "100%", 12, FontStyle.Bold, cyanTech,
            TextAnchor.UpperRight, new Vector2(214f, -14f), new Vector2(100f, 18f));
        barEnergyFill = CriarBarraProgresso(pRobot, "Bar_Energy",
            new Vector2(16f, -33f), new Vector2(298f, 8f), cyanTech);

        CriarTexto(pRobot, "Lbl_Hull", "CHASSI", 12, FontStyle.Bold, textMuted,
            TextAnchor.UpperLeft, new Vector2(16f, -52f), new Vector2(100f, 18f));
        txtHullVal = CriarTexto(pRobot, "Val_Hull", "100%", 12, FontStyle.Bold, greenOk,
            TextAnchor.UpperRight, new Vector2(214f, -52f), new Vector2(100f, 18f));
        barHullFill = CriarBarraProgresso(pRobot, "Bar_Hull",
            new Vector2(16f, -71f), new Vector2(298f, 8f), greenOk);

        CriarTexto(pRobot, "Lbl_Water", "ÁGUA", 12, FontStyle.Bold, textMuted,
            TextAnchor.UpperLeft, new Vector2(16f, -90f), new Vector2(100f, 18f));
        txtWaterVal = CriarTexto(pRobot, "Val_Water", "0%", 12, FontStyle.Bold, amberWork,
            TextAnchor.UpperRight, new Vector2(214f, -90f), new Vector2(100f, 18f));
        barWaterFill = CriarBarraProgresso(pRobot, "Bar_Water",
            new Vector2(16f, -109f), new Vector2(298f, 8f), amberWork);

        // 4. CANTO SUPERIOR DIREITO: MAPA DE ÁGUA
        var pWaterMap = CriarPainel(canvasObj.transform, "Panel_WaterMap",
            new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-28f, -24f), new Vector2(360f, 150f), bordersList);

        txtWaterMap = CriarTexto(pWaterMap, "Txt_WaterMap",
            "MAPA DE ÁGUA // AGUARDANDO RADAR",
            12, FontStyle.Bold, textPrimary, TextAnchor.UpperLeft,
            new Vector2(18f, -16f), new Vector2(324f, 118f));
        txtWaterMap.horizontalOverflow = HorizontalWrapMode.Wrap;
        txtWaterMap.verticalOverflow = VerticalWrapMode.Overflow;

        // 5. CANTO INFERIOR DIREITO: MÓDULOS ATIVOS
        var pModules = CriarPainel(canvasObj.transform, "Panel_Modules",
            new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
            new Vector2(-28f, 24f), new Vector2(360f, 82f), bordersList);

        imgIRDot = CriarImagem(pModules, "Dot_IR",
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(16f, -20f), new Vector2(10f, 10f), new Color(0.35f, 0.40f, 0.45f, 0.7f));
        txtIRStatus = CriarTexto(pModules, "Txt_IR", "[E] VISOR IR  //  STANDBY",
            13, FontStyle.Bold, textMuted, TextAnchor.UpperLeft,
            new Vector2(36f, -16f), new Vector2(310f, 22f));

        imgMagDot = CriarImagem(pModules, "Dot_Mag",
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(16f, -50f), new Vector2(10f, 10f), greenOk);
        txtMagStatus = CriarTexto(pModules, "Txt_Mag", "[MOUSE] PULSO MAG  //  PRONTO",
            13, FontStyle.Bold, textMuted, TextAnchor.UpperLeft,
            new Vector2(36f, -46f), new Vector2(310f, 22f));

        panelBorders = bordersList.ToArray();

        // 6. CENTRO INFERIOR: COMUNICADOR DE RÁDIO / PRÓXIMOS PASSOS
        ConstruirComunicador(canvasObj.transform);

        // 7. RETÍCULA MAGNÉTICA DO MOUSE
        CriarReticle(canvasObj.transform);
    }

    void ConstruirComunicador(Transform parent)
    {
        var go = new GameObject("Panel_Communicator");
        go.transform.SetParent(parent, false);
        var rt = go.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0f);
        rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 24f);
        rt.sizeDelta = new Vector2(760f, 108f);

        var bg = go.AddComponent<Image>();
        bg.color = new Color(0.04f, 0.05f, 0.08f, 0.84f);
        bg.raycastTarget = false;

        commGroup = go.AddComponent<CanvasGroup>();
        commGroup.alpha = 0f;
        commGroup.blocksRaycasts = false;

        commAccentBar = CriarImagem(rt, "Comm_Accent",
            new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
            Vector2.zero, new Vector2(6f, 0f), cyanTech);

        commTopBorder = CriarImagem(rt, "Comm_TopBorder",
            new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
            Vector2.zero, new Vector2(0f, 2f), cyanTech);

        commTxDot = CriarImagem(rt, "Comm_TxDot",
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(20f, -17f), new Vector2(9f, 9f), cyanTech);

        txtCommSender = CriarTexto(rt, "Txt_CommSender", "COMS // CONTROLE ORBITAL ARES",
            13, FontStyle.Bold, cyanTech, TextAnchor.UpperLeft,
            new Vector2(38f, -12f), new Vector2(690f, 22f));

        txtCommBody = CriarTexto(rt, "Txt_CommBody", "",
            16, FontStyle.Normal, textPrimary, TextAnchor.UpperLeft,
            new Vector2(20f, -38f), new Vector2(720f, 62f));
        txtCommBody.horizontalOverflow = HorizontalWrapMode.Wrap;
        txtCommBody.verticalOverflow = VerticalWrapMode.Overflow;
    }

    RectTransform CriarPainel(Transform parent, string nome, Vector2 anchorMin, Vector2 anchorMax,
        Vector2 pivot, Vector2 pos, Vector2 size, List<Image> borders)
    {
        var go = new GameObject(nome);
        go.transform.SetParent(parent, false);
        var rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        var bg = go.AddComponent<Image>();
        bg.color = panelBg;
        bg.raycastTarget = false;

        var topLine = CriarImagem(rt, "TopBorder",
            new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
            Vector2.zero, new Vector2(0f, 2f), borderNormal);
        borders.Add(topLine);

        return rt;
    }

    Image CriarImagem(Transform parent, string nome, Vector2 aMin, Vector2 aMax, Vector2 pivot,
        Vector2 pos, Vector2 size, Color cor)
    {
        var go = new GameObject(nome);
        go.transform.SetParent(parent, false);
        var rt = go.AddComponent<RectTransform>();
        rt.anchorMin = aMin;
        rt.anchorMax = aMax;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        var img = go.AddComponent<Image>();
        img.color = cor;
        img.raycastTarget = false;
        return img;
    }

    Text CriarTexto(Transform parent, string nome, string conteudo, int fontSize, FontStyle style,
        Color cor, TextAnchor align, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(nome);
        go.transform.SetParent(parent, false);
        var rt = go.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        var txt = go.AddComponent<Text>();
        txt.font = uiFont;
        txt.text = conteudo;
        txt.fontSize = fontSize;
        txt.fontStyle = style;
        txt.color = cor;
        txt.alignment = align;
        txt.raycastTarget = false;
        return txt;
    }

    RectTransform CriarBarraProgresso(Transform parent, string nome, Vector2 pos, Vector2 size, Color fillColor)
    {
        var bg = CriarImagem(parent, nome + "_BG",
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            pos, size, new Color(1f, 1f, 1f, 0.12f));

        var fillObj = new GameObject(nome + "_Fill");
        fillObj.transform.SetParent(bg.transform, false);
        var rt = fillObj.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        var fillImg = fillObj.AddComponent<Image>();
        fillImg.color = fillColor;
        fillImg.raycastTarget = false;
        return rt;
    }

    void CriarReticle(Transform parent)
    {
        var go = new GameObject("Magnetic_Reticle");
        go.transform.SetParent(parent, false);
        reticleRoot = go.AddComponent<RectTransform>();
        reticleRoot.sizeDelta = new Vector2(40f, 40f);

        reticleCenter = CriarImagem(reticleRoot, "Dot",
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            Vector2.zero, new Vector2(3f, 3f), Color.white);

        reticleTicks = new Image[4];
        reticleTicks[0] = CriarImagem(reticleRoot, "Top",    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(2f, 9f), Color.white);
        reticleTicks[1] = CriarImagem(reticleRoot, "Bottom", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(2f, 9f), Color.white);
        reticleTicks[2] = CriarImagem(reticleRoot, "Left",   new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(9f, 2f), Color.white);
        reticleTicks[3] = CriarImagem(reticleRoot, "Right",  new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(9f, 2f), Color.white);
    }

    void OnDestroy()
    {
        Cursor.visible = true;
        if (canvasObj != null) Destroy(canvasObj);
    }
}
