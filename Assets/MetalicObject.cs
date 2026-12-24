using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class MetallicObject : MonoBehaviour
{
    public enum CoreShape { Caixa, Esfera }

    [Header("Tipo de Núcleo")]
    public CoreShape shape = CoreShape.Caixa;

    [HideInInspector] public Rigidbody rb;
    private float lastImpactTime = -1f;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.constraints = RigidbodyConstraints.None;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.angularDamping = 4f;
    }

    void OnCollisionEnter(Collision collision)
    {
        if (Time.time - lastImpactTime < 0.12f) return;
        lastImpactTime = Time.time;
        MarsAudioManager.Instance?.PlayMetalImpact(collision.relativeVelocity.magnitude);
    }
}
