using System.Collections.Generic;
using UnityEngine;

public class InfraredTarget : MonoBehaviour
{
    public enum SignatureType { CalorInimigo, MetalMagnetico, SegredoCircuito }

    [Header("Assinatura Térmica")]
    public SignatureType tipo = SignatureType.MetalMagnetico;

    private Renderer[] renderers;
    private readonly List<Material[]> materiaisOriginais = new List<Material[]>();
    private Material thermalMatInstance;

    void Awake()
    {
        renderers = GetComponentsInChildren<Renderer>();
        foreach (var r in renderers)
        {
            materiaisOriginais.Add(r.sharedMaterials);
        }
    }

    public void SetInfraredMode(bool ativo, Shader xrayShader)
    {
        if (renderers == null || xrayShader == null) return;

        if (ativo)
        {
            if (thermalMatInstance == null)
            {
                thermalMatInstance = new Material(xrayShader);
                AplicarCoresPorTipo(thermalMatInstance);
            }

            foreach (var r in renderers)
            {
                Material[] mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = thermalMatInstance;
                r.sharedMaterials = mats;
            }
        }
        else
        {
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null && i < materiaisOriginais.Count)
                    renderers[i].sharedMaterials = materiaisOriginais[i];
            }
        }
    }

    void AplicarCoresPorTipo(Material mat)
    {
        switch (tipo)
        {
            case SignatureType.CalorInimigo:
                mat.SetColor("_CoreColor", new Color(1.4f, 0.12f, 0.02f, 1f));
                mat.SetColor("_RimColor", new Color(2.8f, 1.9f, 0.2f, 1f));
                break;
            case SignatureType.MetalMagnetico:
                mat.SetColor("_CoreColor", new Color(0.05f, 0.45f, 1.3f, 1f));
                mat.SetColor("_RimColor", new Color(0.4f, 2.4f, 2.8f, 1f));
                break;
            case SignatureType.SegredoCircuito:
                mat.SetColor("_CoreColor", new Color(1.2f, 0.7f, 0.05f, 1f));
                mat.SetColor("_RimColor", new Color(2.6f, 2.4f, 0.5f, 1f));
                break;
        }
    }

    void OnDestroy()
    {
        if (thermalMatInstance != null) Destroy(thermalMatInstance);
    }
}
