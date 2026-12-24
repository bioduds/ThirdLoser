using UnityEngine;
using UnityEngine.Events;

public class ConstructionSocket : MonoBehaviour
{
    [Header("Formato e Alinhamento Exigidos")]
    public MetallicObject.CoreShape requiredShape = MetallicObject.CoreShape.Caixa;
    public bool requireAlignment = true;
    [Range(5f, 45f)] public float maxAlignmentAngle = 22f;

    [Header("Encaixe")]
    public Vector3 snapOffset = new Vector3(0f, 0.72f, 0f);
    public float snapSpeed = 12f;
    public float triggerRadius = 1.8f;

    [Header("Cores de Status")]
    public Color idleColor = new Color(1.0f, 0.52f, 0.08f, 1f);
    public Color misalignedColor = new Color(1.0f, 0.18f, 0.14f, 1f);
    public Color readyColor = new Color(0.20f, 0.88f, 1.0f, 1f);
    public Color lockedColor = new Color(0.20f, 0.95f, 0.45f, 1f);

    public bool IsLocked { get; private set; } = false;
    public UnityEvent onSocketLocked;

    private MetallicObject lockedObj;
    private Quaternion lockedTargetRot;
    private Light socketLight;
    private Renderer[] renderers;
    private int currentVisualState = 0;

    void Start()
    {
        var lightObj = new GameObject("Socket_Light");
        lightObj.transform.SetParent(transform, false);
        lightObj.transform.localPosition = snapOffset + Vector3.up * 0.35f;
        socketLight = lightObj.AddComponent<Light>();
        socketLight.type = LightType.Point;
        socketLight.range = 5.5f;
        socketLight.intensity = 3.0f;

        renderers = GetComponentsInChildren<Renderer>();
        AplicarEstadoVisual(0);
    }

    void Update()
    {
        if (IsLocked)
        {
            if (lockedObj != null)
            {
                Vector3 destino = transform.position + snapOffset;
                lockedObj.transform.position = Vector3.Lerp(lockedObj.transform.position, destino, Time.deltaTime * snapSpeed);
                lockedObj.transform.rotation = Quaternion.Slerp(lockedObj.transform.rotation, lockedTargetRot, Time.deltaTime * snapSpeed);
            }
            return;
        }

        Vector3 centro = transform.position + snapOffset;
        Collider[] hits = Physics.OverlapSphere(centro, triggerRadius);

        MetallicObject metalProximo = null;
        foreach (var col in hits)
        {
            var m = col.GetComponentInParent<MetallicObject>() ?? col.GetComponentInChildren<MetallicObject>();
            if (m != null && m.shape == requiredShape && m.rb != null)
            {
                metalProximo = m;
                break;
            }
        }

        if (metalProximo != null)
        {
            bool formatoCerto = metalProximo.shape == requiredShape;
            bool alinhado = formatoCerto && (!requireAlignment || EstaAlinhado(metalProximo.transform));

            if (!metalProximo.rb.useGravity)
                AplicarEstadoVisual(alinhado ? 2 : 1);
            else if (alinhado)
                TravarObjeto(metalProximo);
            else
                AplicarEstadoVisual(1);
        }
        else
        {
            AplicarEstadoVisual(0);
        }
    }

    bool EstaAlinhado(Transform obj)
    {
        float cosLim = Mathf.Cos(maxAlignmentAngle * Mathf.Deg2Rad);

        float dotUp = Mathf.Abs(Vector3.Dot(obj.up, transform.up));
        if (dotUp < cosLim) return false;

        float dotRight = Mathf.Abs(Vector3.Dot(obj.right, transform.right));
        float dotForward = Mathf.Abs(Vector3.Dot(obj.right, transform.forward));
        return Mathf.Max(dotRight, dotForward) >= cosLim;
    }

    Quaternion CalcularRotacaoEncaixeExata(Transform obj)
    {
        Quaternion localRot = Quaternion.Inverse(transform.rotation) * obj.rotation;
        Vector3 e = localRot.eulerAngles;
        float snapX = Mathf.Round(e.x / 180f) * 180f;
        float snapY = Mathf.Round(e.y / 90f) * 90f;
        float snapZ = Mathf.Round(e.z / 180f) * 180f;
        return transform.rotation * Quaternion.Euler(snapX, snapY, snapZ);
    }

    void TravarObjeto(MetallicObject metal)
    {
        IsLocked = true;
        lockedObj = metal;
        lockedTargetRot = CalcularRotacaoEncaixeExata(metal.transform);

        metal.rb.linearVelocity = Vector3.zero;
        metal.rb.angularVelocity = Vector3.zero;
        metal.rb.isKinematic = true;

        metal.enabled = false;
        Destroy(metal);

        AplicarEstadoVisual(3);
        Debug.Log($"[ConstructionSocket] {name} TRAVADO com alinhamento perfeito!");
        onSocketLocked?.Invoke();
    }

    void AplicarEstadoVisual(int estado)
    {
        if (currentVisualState == estado && estado != 0) return;
        currentVisualState = estado;

        Color cor = idleColor;
        float emissao = 3.0f;

        if (estado == 1) { cor = misalignedColor; emissao = 4.2f; }
        else if (estado == 2) { cor = readyColor; emissao = 4.5f; }
        else if (estado == 3) { cor = lockedColor; emissao = 5.0f; }

        if (socketLight != null) socketLight.color = cor;
        if (renderers == null) return;

        foreach (var r in renderers)
        {
            foreach (var mat in r.materials)
            {
                if (mat.name.Contains("Soquete_Luz") || mat.name.Contains("Luz"))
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
