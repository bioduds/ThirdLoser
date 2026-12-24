using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[System.Serializable]
public class WaterPipelineSaveState
{
    public float waterReserve;
    public bool cultivationUnlocked;
    public float energyReserve;
    public int selectedSiteIndex;
    public WaterSurveySiteSaveState[] sites;
}

[System.Serializable]
public class WaterSurveySiteSaveState
{
    public float confidence;
    public bool surveyed;
    public bool drilled;
    public bool hasWater;
    public bool isDry;
}

public class WaterPipelineController : MonoBehaviour
{
    private class WaterSiteVisual
    {
        public Transform markerRoot;
        public Transform ringRoot;
        public Transform core;
        public TextMesh label;
        public Renderer coreRenderer;
        public Renderer[] ringRenderers;
        public LineRenderer beam;
        public Material coreMaterial;
        public Material ringMaterial;
    }

    [Header("Mapa de Água")]
    public float waterCapacity = 100f;
    public float initialWaterReserve = 0f;
    public float cultivationWaterCost = 10f;

    [Header("Tempestade")]
    public float stormInterval = 45f;
    public float stormDuration = 12f;
    public string saveKey = "ThirdLoser_WaterPipeline_v1";

    [SerializeField]
    private WaterSurveySite[] sites =
    {
        new WaterSurveySite
        {
            label = "A // Vale sombreado",
            initialConfidence = 0.60f,
            surveyedConfidence = 0.85f,
            surveyCost = 12f,
            drillCost = 24f,
            intrinsicFailureRisk = 0.15f,
            waterYield = 18f,
            worldOffset = new Vector3(-9f, -0.9f, 0f)
        },
        new WaterSurveySite
        {
            label = "B // Cratera profunda",
            initialConfidence = 0.35f,
            surveyedConfidence = 0.75f,
            surveyCost = 20f,
            drillCost = 32f,
            intrinsicFailureRisk = 0.05f,
            waterYield = 26f,
            worldOffset = new Vector3(9f, -0.9f, 0f)
        }
    };

    private SectorEnergyManager energyManager;
    private MarsHUDController hud;
    private bool initialized;
    private bool pipelineIntroduced;
    private int selectedSiteIndex;
    private float waterReserve;
    private float stormCountdown;
    private float stormRemaining;
    private bool stormActive;
    private bool cultivationUnlocked;
    private WaterSiteVisual[] siteVisuals;
    private GameObject visualRoot;
    private readonly List<Material> visualMaterials = new List<Material>();

    public float WaterReserve => waterReserve;
    public float WaterReserve01 => waterCapacity > 0f ? Mathf.Clamp01(waterReserve / waterCapacity) : 0f;
    public bool IsCultivationUnlocked => cultivationUnlocked;

    void Start()
    {
        if (!initialized)
        {
            energyManager = GetComponent<SectorEnergyManager>();
            hud = FindFirstObjectByType<MarsHUDController>();
            initialized = energyManager != null;
        }

        ResetPipeline();
    }

    public void Initialize(SectorEnergyManager energy, MarsHUDController hudController)
    {
        energyManager = energy;
        hud = hudController;
        initialized = energyManager != null;
        ResetPipeline();
    }

    void ResetPipeline()
    {
        waterReserve = Mathf.Clamp(initialWaterReserve, 0f, waterCapacity);
        selectedSiteIndex = 0;
        stormCountdown = stormInterval;
        stormRemaining = 0f;
        stormActive = false;
        cultivationUnlocked = false;

        if (sites == null) return;
        foreach (var site in sites)
            site?.Reset();

        if (energyManager != null)
            energyManager.ResetReserve();

        CarregarEstado();
        AtualizarHUD();
    }

    public void ResetPersistentState()
    {
        PlayerPrefs.DeleteKey(saveKey);
        PlayerPrefs.Save();
        ResetPipeline();
    }

    void Update()
    {
        if (!initialized || SectorObjective.Instance == null || !SectorObjective.Instance.IsBaseOnline)
            return;

        if (SectorObjective.Instance.IsWaitingForHoverAccessKey)
            return;

        if (!pipelineIntroduced)
            IntroduzirPipeline();

        CriarMarcadoresVisuais();
        AtualizarMarcadoresVisuais();
        AtualizarTempestade();
        AtualizarHUD();

        var kb = Keyboard.current;
        if (kb == null) return;

        if (kb.digit1Key.wasPressedThisFrame)
            SelecionarLocal(0);
        else if (kb.digit2Key.wasPressedThisFrame)
            SelecionarLocal(1);

        if (kb.fKey.wasPressedThisFrame)
            MedirLocalSelecionado();
        else if (kb.gKey.wasPressedThisFrame)
            PerfurarLocalSelecionado();
        else if (kb.hKey.wasPressedThisFrame)
            OperarReservaDeAgua();
    }

    void IntroduzirPipeline()
    {
        pipelineIntroduced = true;
        hud?.SetObjective("ÁGUA // [1/2] ESCOLHER LOCAL  [F] MEDIR  [G] PERFURAR");
        hud?.ShowComm(
            "CIÊNCIA // PIPELINE DE ÁGUA",
            "Radar sugere dois depósitos. Escolha [1] ou [2], mede com [F] ou perfura imediatamente com [G]. Energia e risco são compartilhados.",
            MarsHUDController.CommType.Info,
            9.5f,
            interrupt: true
        );
    }

    void SelecionarLocal(int index)
    {
        if (sites == null || index < 0 || index >= sites.Length) return;

        selectedSiteIndex = index;
        var site = sites[index];
        SalvarEstado();
        hud?.ShowComm(
            "MAPA // LOCAL SELECIONADO",
            $"{site.label}: confiança {Mathf.RoundToInt(site.confidence * 100f)}%. Medir custa {site.surveyCost:0} energia; perfurar custa {site.drillCost:0}.",
            MarsHUDController.CommType.Info,
            6.5f,
            interrupt: true
        );
    }

    void MedirLocalSelecionado()
    {
        var site = LocalSelecionado();
        if (site == null) return;

        if (site.surveyed)
        {
            MostrarAviso("MEDIÇÃO CONCLUÍDA", $"{site.label} já foi medido. Perfure com [G] ou escolha outro local.");
            return;
        }

        if (site.drilled)
        {
            MostrarAviso("LOCAL ENCERRADO", $"{site.label} já foi testado. Escolha o outro candidato.");
            return;
        }

        if (!energyManager.TryConsume(site.surveyCost))
        {
            MostrarAviso("ENERGIA INSUFICIENTE", "A medição foi cancelada. Espere a reserva recarregar ou reduza o consumo.");
            return;
        }

        site.Survey();
        SalvarEstado();
        hud?.ShowComm(
            "RADAR // MEDIÇÃO CONCLUÍDA",
            $"{site.label}: confiança elevada para {Mathf.RoundToInt(site.confidence * 100f)}%. Agora você pode perfurar ou continuar para o outro local.",
            MarsHUDController.CommType.Success,
            7.5f,
            interrupt: true
        );
    }

    void PerfurarLocalSelecionado()
    {
        var site = LocalSelecionado();
        if (site == null) return;

        if (site.drilled)
        {
            MostrarAviso("BROCA JÁ TESTADA", $"{site.label} já foi perfurado. Escolha o outro candidato.");
            return;
        }

        if (!energyManager.TryConsume(site.drillCost))
        {
            MostrarAviso("ENERGIA INSUFICIENTE", "A perfuração foi cancelada. A reserva compartilhada está baixa.");
            return;
        }

        bool encontrouAgua = site.Drill(Random.value);
        if (encontrouAgua)
        {
            waterReserve = Mathf.Min(waterCapacity, waterReserve + site.waterYield);
            hud?.ShowComm(
                "BROCA // ÁGUA CONFIRMADA",
                $"{site.label} produziu {site.waterYield:0} L. Reserva atual: {waterReserve:0}/{waterCapacity:0} L.",
                MarsHUDController.CommType.Success,
                8.5f,
                interrupt: true
            );
        }
        else
        {
            hud?.ShowComm(
                "BROCA // TESTE SECO",
                $"{site.label} não confirmou gelo. A hipótese foi descartada; escolha o outro local [1/2] ou tente uma nova medição.",
                MarsHUDController.CommType.Warning,
                9.0f,
                interrupt: true
            );
        }

        SalvarEstado();
        AtualizarHUD();
    }

    WaterSurveySite LocalSelecionado()
    {
        if (sites == null || selectedSiteIndex < 0 || selectedSiteIndex >= sites.Length)
            return null;

        return sites[selectedSiteIndex];
    }

    void AtualizarTempestade()
    {
        if (stormActive)
        {
            stormRemaining -= Time.deltaTime;
            if (stormRemaining <= 0f)
            {
                stormActive = false;
                stormCountdown = stormInterval;
                energyManager.SetStormActive(false);
                hud?.ShowComm(
                    "TEMPESTADE // ENCERRADA",
                    "Geração solar voltou ao normal. A reserva compartilhada está recarregando.",
                    MarsHUDController.CommType.Success,
                    6.5f,
                    interrupt: true
                );
            }
            return;
        }

        stormCountdown -= Time.deltaTime;
        if (stormCountdown <= 0f)
        {
            stormActive = true;
            stormRemaining = stormDuration;
            energyManager.SetStormActive(true);
            hud?.ShowComm(
                "TEMPESTADE // POEIRA DENSIDADE ALTA",
                "Geração solar reduzida. Priorize a medição ou espere a tempestade passar.",
                MarsHUDController.CommType.Warning,
                7.5f,
                interrupt: true
            );
        }
    }

    void AtualizarHUD()
    {
        if (hud == null || energyManager == null) return;

        hud.SetRobotEnergy(energyManager.Reserve01);
        hud.SetWaterStatus(WaterReserve01);
        hud.SetWaterMap(MontarMapaAgua());

        var site = LocalSelecionado();
        if (site == null) return;

        if (cultivationUnlocked)
        {
            hud.SetObjective("CULTIVO ONLINE // NOVA PERGUNTA: ESTOCAR OU ALIMENTAR A BASE?");
        }
        else if (TemAguaConfirmada())
        {
            hud.SetObjective(
                $"ÁGUA CONFIRMADA // [H] OPERAR TESTE PILOTO ({cultivationWaterCost:0} L)  " +
                $"[1/2] LOCAL  [F] MEDIR  [G] PERFURAR"
            );
        }
        else
        {
            hud.SetObjective(
                $"{site.label} // confiança {Mathf.RoundToInt(site.confidence * 100f)}% " +
                $"[1/2] LOCAL  [F] MEDIR ({site.surveyCost:0})  [G] PERFURAR ({site.drillCost:0})"
            );
        }
    }

    void CriarMarcadoresVisuais()
    {
        if (siteVisuals != null || sites == null || SectorObjective.Instance == null)
            return;

        visualRoot = new GameObject("Water_Survey_Map");
        visualRoot.transform.position = SectorObjective.Instance.BaseWorldPosition;

        siteVisuals = new WaterSiteVisual[sites.Length];
        for (int i = 0; i < sites.Length; i++)
        {
            var site = sites[i];
            var markerRoot = new GameObject($"Water_Site_{i + 1}");
            markerRoot.transform.SetParent(visualRoot.transform, false);
            markerRoot.transform.localPosition = site.worldOffset;

            var core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            core.name = "Confidence_Core";
            core.transform.SetParent(markerRoot.transform, false);
            core.transform.localPosition = Vector3.zero;
            Destroy(core.GetComponent<Collider>());

            var coreMaterial = CriarMaterialVisual();
            var coreRenderer = core.GetComponent<Renderer>();
            coreRenderer.sharedMaterial = coreMaterial;

            var ringRoot = new GameObject("Confidence_Ring");
            ringRoot.transform.SetParent(markerRoot.transform, false);
            ringRoot.transform.localPosition = Vector3.zero;

            var ringMaterial = CriarMaterialVisual();
            var ringRenderers = new Renderer[12];
            for (int ringIndex = 0; ringIndex < ringRenderers.Length; ringIndex++)
            {
                float angle = ringIndex * (360f / ringRenderers.Length) * Mathf.Deg2Rad;
                var ringPart = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ringPart.name = $"Ring_{ringIndex:00}";
                ringPart.transform.SetParent(ringRoot.transform, false);
                ringPart.transform.localPosition = new Vector3(
                    Mathf.Cos(angle) * 1.15f,
                    0f,
                    Mathf.Sin(angle) * 1.15f
                );
                ringPart.transform.localRotation = Quaternion.Euler(0f, -angle * Mathf.Rad2Deg, 0f);
                ringPart.transform.localScale = new Vector3(0.12f, 0.08f, 0.48f);
                Destroy(ringPart.GetComponent<Collider>());

                var renderer = ringPart.GetComponent<Renderer>();
                renderer.sharedMaterial = ringMaterial;
                ringRenderers[ringIndex] = renderer;
            }

            var labelObject = new GameObject("Site_Label");
            labelObject.transform.SetParent(markerRoot.transform, false);
            labelObject.transform.localPosition = new Vector3(0f, 1.45f, 0f);
            var label = labelObject.AddComponent<TextMesh>();
            label.characterSize = 0.12f;
            label.fontSize = 38;
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;

            var beam = markerRoot.AddComponent<LineRenderer>();
            beam.positionCount = 2;
            beam.startWidth = 0.08f;
            beam.endWidth = 0.02f;
            beam.material = new Material(Shader.Find("Sprites/Default"));
            visualMaterials.Add(beam.material);

            siteVisuals[i] = new WaterSiteVisual
            {
                markerRoot = markerRoot.transform,
                ringRoot = ringRoot.transform,
                core = core.transform,
                label = label,
                coreRenderer = coreRenderer,
                ringRenderers = ringRenderers,
                beam = beam,
                coreMaterial = coreMaterial,
                ringMaterial = ringMaterial
            };
        }
    }

    Material CriarMaterialVisual()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var material = new Material(shader);
        visualMaterials.Add(material);
        return material;
    }

    void AtualizarMarcadoresVisuais()
    {
        if (siteVisuals == null || sites == null || SectorObjective.Instance == null)
            return;

        var cameraTransform = Camera.main != null ? Camera.main.transform : null;
        for (int i = 0; i < siteVisuals.Length; i++)
        {
            var site = sites[i];
            var visual = siteVisuals[i];
            bool selected = i == selectedSiteIndex;
            Color stateColor = CorDoEstado(site);
            float confidenceScale = 0.45f + site.confidence * 0.35f;
            float pulse = selected ? (1f + Mathf.Sin(Time.time * 4f) * 0.08f) : 1f;

            visual.core.localScale = Vector3.one * confidenceScale * pulse;
            visual.ringRoot.localScale = Vector3.one * (selected ? 1.15f : 0.92f);
            visual.ringRoot.Rotate(Vector3.up, Time.deltaTime * (selected ? 34f : 12f));

            AplicarCorMaterial(visual.coreMaterial,
                Color.Lerp(stateColor, Color.white, selected ? 0.28f : 0.08f));
            AplicarCorMaterial(visual.ringMaterial, stateColor);
            visual.coreRenderer.sharedMaterial = visual.coreMaterial;
            foreach (var ringRenderer in visual.ringRenderers)
                ringRenderer.sharedMaterial = visual.ringMaterial;

            visual.beam.enabled = selected;
            visual.beam.startColor = stateColor;
            visual.beam.endColor = new Color(stateColor.r, stateColor.g, stateColor.b, 0f);
            visual.beam.SetPosition(0, visual.markerRoot.position);
            visual.beam.SetPosition(1, SectorObjective.Instance.BaseWorldPosition + Vector3.up * 2f);

            string status = site.hasWater
                ? $"ÁGUA +{site.waterYield:0}L"
                : site.isDry
                    ? "SECO"
                    : site.surveyed
                        ? "MEDIDO"
                        : "HIPÓTESE";

            visual.label.text =
                $"{(selected ? ">" : "-")} {i + 1} {site.label}\n" +
                $"{Mathf.RoundToInt(site.confidence * 100f)}% // {status}";
            visual.label.color = stateColor;

            if (cameraTransform != null)
                visual.label.transform.rotation =
                    Quaternion.LookRotation(visual.label.transform.position - cameraTransform.position);
        }
    }

    void AplicarCorMaterial(Material material, Color color)
    {
        material.color = color;
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
    }

    Color CorDoEstado(WaterSurveySite site)
    {
        if (site.hasWater) return new Color(0.2f, 0.95f, 0.55f, 1f);
        if (site.isDry) return new Color(1f, 0.22f, 0.16f, 1f);
        if (site.surveyed) return new Color(0.18f, 0.9f, 1f, 1f);
        return new Color(1f, 0.62f, 0.12f, 1f);
    }

    string MontarMapaAgua()
    {
        if (sites == null || sites.Length == 0)
            return "MAPA DE ÁGUA // SEM LOCAIS";

        var lines = new System.Text.StringBuilder("MAPA DE ÁGUA // [1/2]\n");
        for (int i = 0; i < sites.Length; i++)
        {
            var site = sites[i];
            string marker = i == selectedSiteIndex ? ">" : "-";
            string estado;

            if (site.hasWater)
                estado = $"ÁGUA +{site.waterYield:0}L";
            else if (site.isDry)
                estado = "SECO";
            else if (site.surveyed)
                estado = "MEDIDO";
            else
                estado = "HIPÓTESE";

            lines.Append($"{marker} {i + 1} {site.label} // {Mathf.RoundToInt(site.confidence * 100f)}% // {estado}\n");
        }

        lines.Append(cultivationUnlocked
            ? "CULTIVO ONLINE // TESTE PILOTO"
            : $"ENERGIA {energyManager.CurrentReserve:0}/{energyManager.capacity:0}");
        return lines.ToString();
    }

    void OperarReservaDeAgua()
    {
        if (cultivationUnlocked)
        {
            MostrarAviso("CULTIVO ONLINE", "A reserva já alimenta o teste piloto. Nova pergunta: onde usar a próxima água confirmada?");
            return;
        }

        if (!TemAguaConfirmada())
        {
            MostrarAviso("OPERAÇÃO BLOQUEADA", "Confirme água em um local antes de iniciar o teste piloto.");
            return;
        }

        if (waterReserve < cultivationWaterCost)
        {
            MostrarAviso("RESERVA DE ÁGUA BAIXA", $"O teste piloto requer {cultivationWaterCost:0} L. Perfure outro local ou escolha uma reserva maior.");
            return;
        }

        waterReserve = Mathf.Max(0f, waterReserve - cultivationWaterCost);
        cultivationUnlocked = true;
        SalvarEstado();
        AtualizarHUD();

        hud?.ShowComm(
            "TESTE PILOTO // CULTIVO ONLINE",
            $"Foram usados {cultivationWaterCost:0} L. O cultivo recebeu água tratada. Nova pergunta: a reserva deve alimentar o cultivo ou ser estocada para o retorno?",
            MarsHUDController.CommType.Success,
            10f,
            interrupt: true
        );
    }

    bool TemAguaConfirmada()
    {
        if (sites == null) return false;

        foreach (var site in sites)
            if (site != null && site.hasWater)
                return true;

        return false;
    }

    void MostrarAviso(string titulo, string mensagem)
    {
        hud?.ShowComm(
            titulo,
            mensagem,
            MarsHUDController.CommType.Warning,
            6.5f,
            interrupt: true
        );
    }

    void SalvarEstado()
    {
        if (sites == null || energyManager == null) return;

        var state = new WaterPipelineSaveState
        {
            waterReserve = waterReserve,
            cultivationUnlocked = cultivationUnlocked,
            energyReserve = energyManager.CurrentReserve,
            selectedSiteIndex = selectedSiteIndex,
            sites = new WaterSurveySiteSaveState[sites.Length]
        };

        for (int i = 0; i < sites.Length; i++)
        {
            var site = sites[i];
            state.sites[i] = new WaterSurveySiteSaveState
            {
                confidence = site.confidence,
                surveyed = site.surveyed,
                drilled = site.drilled,
                hasWater = site.hasWater,
                isDry = site.isDry
            };
        }

        PlayerPrefs.SetString(saveKey, JsonUtility.ToJson(state));
        PlayerPrefs.Save();
    }

    bool CarregarEstado()
    {
        if (!PlayerPrefs.HasKey(saveKey) || sites == null || energyManager == null)
            return false;

        var state = JsonUtility.FromJson<WaterPipelineSaveState>(PlayerPrefs.GetString(saveKey));
        if (state == null || state.sites == null || state.sites.Length != sites.Length)
            return false;

        waterReserve = Mathf.Clamp(state.waterReserve, 0f, waterCapacity);
        cultivationUnlocked = state.cultivationUnlocked;
        selectedSiteIndex = Mathf.Clamp(state.selectedSiteIndex, 0, sites.Length - 1);
        energyManager.SetReserve(state.energyReserve);

        for (int i = 0; i < sites.Length; i++)
        {
            var site = sites[i];
            var savedSite = state.sites[i];
            site.confidence = Mathf.Clamp01(savedSite.confidence);
            site.surveyed = savedSite.surveyed;
            site.drilled = savedSite.drilled;
            site.hasWater = savedSite.hasWater;
            site.isDry = savedSite.isDry;
        }

        return true;
    }

    void OnDisable()
    {
        if (energyManager != null)
            energyManager.SetStormActive(false);
    }

    void OnDestroy()
    {
        if (visualRoot != null)
            Destroy(visualRoot);

        foreach (var material in visualMaterials)
            if (material != null)
                Destroy(material);

        visualMaterials.Clear();
    }
}
