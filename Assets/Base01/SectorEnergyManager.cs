using System;
using UnityEngine;

public class SectorEnergyManager : MonoBehaviour
{
    [Header("Reserva Compartilhada")]
    public float capacity = 100f;
    public float initialReserve = 70f;

    [Header("Geração")]
    public float generationPerSecond = 2f;
    public float stormGenerationMultiplier = 0.2f;

    public float CurrentReserve { get; private set; }
    public float Reserve01 => capacity > 0f ? Mathf.Clamp01(CurrentReserve / capacity) : 0f;
    public bool IsStormActive { get; private set; }

    public event Action OnEnergyChanged;

    void Awake()
    {
        ResetReserve();
    }

    void Update()
    {
        Tick(Time.deltaTime);
    }

    public void ResetReserve()
    {
        CurrentReserve = Mathf.Clamp(initialReserve, 0f, capacity);
        OnEnergyChanged?.Invoke();
    }

    public void SetReserve(float reserve)
    {
        CurrentReserve = Mathf.Clamp(reserve, 0f, capacity);
        OnEnergyChanged?.Invoke();
    }

    public void Tick(float deltaTime)
    {
        if (deltaTime <= 0f || CurrentReserve >= capacity) return;

        float multiplier = IsStormActive ? stormGenerationMultiplier : 1f;
        float previousReserve = CurrentReserve;
        CurrentReserve = Mathf.Min(capacity, CurrentReserve + generationPerSecond * multiplier * deltaTime);

        if (!Mathf.Approximately(previousReserve, CurrentReserve))
            OnEnergyChanged?.Invoke();
    }

    public bool TryConsume(float amount)
    {
        if (amount <= 0f) return true;
        if (amount > CurrentReserve) return false;

        CurrentReserve = Mathf.Max(0f, CurrentReserve - amount);
        OnEnergyChanged?.Invoke();
        return true;
    }

    public void SetStormActive(bool active)
    {
        if (IsStormActive == active) return;
        IsStormActive = active;
        OnEnergyChanged?.Invoke();
    }
}
