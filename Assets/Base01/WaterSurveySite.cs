using System;
using UnityEngine;

[Serializable]
public class WaterSurveySite
{
    public string label = "Local candidato";
    [Range(0f, 1f)] public float initialConfidence = 0.5f;
    [Range(0f, 1f)] public float surveyedConfidence = 0.8f;
    public float surveyCost = 12f;
    public float drillCost = 24f;
    [Range(0f, 1f)] public float intrinsicFailureRisk = 0.15f;
    public float waterYield = 18f;
    public Vector3 worldOffset = new Vector3(-9f, -0.9f, 0f);

    [HideInInspector] public float confidence;
    [HideInInspector] public bool surveyed;
    [HideInInspector] public bool drilled;
    [HideInInspector] public bool hasWater;
    [HideInInspector] public bool isDry;

    public float SuccessChance =>
        Mathf.Clamp01(confidence * (1f - intrinsicFailureRisk));

    public void Reset()
    {
        confidence = Mathf.Clamp01(initialConfidence);
        surveyed = false;
        drilled = false;
        hasWater = false;
        isDry = false;
    }

    public bool Survey()
    {
        if (surveyed || drilled) return false;

        surveyed = true;
        confidence = Mathf.Clamp01(surveyedConfidence);
        return true;
    }

    public bool Drill(float randomSample)
    {
        if (drilled) return false;

        drilled = true;
        hasWater = Mathf.Clamp01(randomSample) < SuccessChance;
        isDry = !hasWater;
        return hasWater;
    }
}
