using UnityEngine;

public class SurveillanceDrone : MonoBehaviour
{
    [Header("Voo e Patrulha")]
    public float climbHeight = 5.5f;
    public float climbSpeed = 5.5f;
    public float cruiseSpeed = 10.5f;
    public float orbitRadiusX = 5.8f;
    public float orbitRadiusZ = 3.6f;
    public float orbitSpeed = 0.65f;

    [Header("Visual de Vigilância")]
    public Color scanColor = new Color(0.18f, 0.92f, 1.0f, 1f);

    private Vector3 patrolCenter;
    private float targetAltitude;
    private float phaseOffset;
    private float currentYaw = 0f;
    private bool inPatrol = false;
    private bool initialized = false;

    private Quaternion modelRestOffset = Quaternion.identity;
    private Light scanLight;
    private LineRenderer scanBeam;
    private float pingTimer;

    public void Launch(Vector3 launchOrigin, int droneIndex, Vector3? customPatrolTarget = null)
    {
        transform.position = launchOrigin;

        float dotUp = Vector3.Dot(transform.forward, Vector3.up);
        modelRestOffset = Mathf.Abs(dotUp) > 0.7f
            ? Quaternion.Euler(dotUp > 0f ? -90f : 90f, 0f, 0f)
            : Quaternion.identity;

        if (customPatrolTarget.HasValue)
        {
            patrolCenter = customPatrolTarget.Value;
            targetAltitude = Mathf.Max(launchOrigin.y + climbHeight, customPatrolTarget.Value.y);
            orbitRadiusX = 5.2f;
            orbitRadiusZ = 3.8f;
        }
        else
        {
            patrolCenter = new Vector3(launchOrigin.x + (droneIndex - 1) * 5.0f, launchOrigin.y, launchOrigin.z);
            targetAltitude = launchOrigin.y + climbHeight + (droneIndex % 2) * 1.1f;
        }

        phaseOffset = droneIndex * 2.1f;
        pingTimer = 2.0f + droneIndex * 1.3f;
        initialized = true;

        CriarVisualDeVarredura();
    }

    void CriarVisualDeVarredura()
    {
        var lightObj = new GameObject("Drone_ScanLight");
        scanLight = lightObj.AddComponent<Light>();
        scanLight.type = LightType.Spot;
        scanLight.color = scanColor;
        scanLight.spotAngle = 42f;
        scanLight.range = 18f;
        scanLight.intensity = 6.8f;

        scanBeam = gameObject.AddComponent<LineRenderer>();
        scanBeam.positionCount = 2;
        scanBeam.startWidth = 0.04f;
        scanBeam.endWidth = 0.45f;
        scanBeam.material = new Material(Shader.Find("Sprites/Default"));
        scanBeam.startColor = new Color(scanColor.r, scanColor.g, scanColor.b, 0.65f);
        scanBeam.endColor = new Color(scanColor.r, scanColor.g, scanColor.b, 0.0f);
    }

    void OnDestroy()
    {
        if (scanLight != null) Destroy(scanLight.gameObject);
    }

    void Update()
    {
        if (!initialized) return;

        if (!inPatrol)
        {
            // Subida vertical saindo da baia do Hover
            Vector3 alvoSubida = new Vector3(transform.position.x, targetAltitude, transform.position.z);
            transform.position = Vector3.MoveTowards(transform.position, alvoSubida, climbSpeed * Time.deltaTime);

            currentYaw += 150f * Time.deltaTime;
            transform.rotation = Quaternion.Euler(0f, currentYaw, 0f) * modelRestOffset;

            if (Mathf.Abs(transform.position.y - targetAltitude) < 0.15f)
                inPatrol = true;
        }
        else
        {
            // Translado suave até o Módulo Industrial e órbita aérea contínua
            float t = Time.time * orbitSpeed + phaseOffset;
            Vector3 destino = new Vector3(
                patrolCenter.x + Mathf.Cos(t) * orbitRadiusX,
                targetAltitude + Mathf.Sin(t * 2.1f) * 0.45f,
                patrolCenter.z + Mathf.Sin(t) * orbitRadiusZ
            );

            Vector3 dir = destino - transform.position;
            float dist = dir.magnitude;
            float velAtual = dist > 2.5f ? cruiseSpeed : Mathf.Lerp(3.5f, cruiseSpeed, dist / 2.5f);
            transform.position = Vector3.MoveTowards(transform.position, destino, velAtual * Time.deltaTime);

            Vector3 flatDir = new Vector3(dir.x, 0f, dir.z);
            if (flatDir.sqrMagnitude > 0.001f)
            {
                float targetYaw = Mathf.Atan2(flatDir.x, flatDir.z) * Mathf.Rad2Deg;
                currentYaw = Mathf.LerpAngle(currentYaw, targetYaw, Time.deltaTime * 4.5f);
            }

            float tilt = Mathf.Clamp(dist * 1.4f, 3f, 12f);
            Quaternion targetRot = Quaternion.Euler(0f, currentYaw, 0f) * Quaternion.Euler(tilt, 0f, 0f) * modelRestOffset;
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * 5f);

            pingTimer -= Time.deltaTime;
            if (pingTimer <= 0f)
            {
                pingTimer = 5.5f;
                MarsAudioManager.Instance?.PlayRadarPing();
            }
        }

        AtualizarFeixeDeVarredura();
    }

    void AtualizarFeixeDeVarredura()
    {
        if (scanLight != null)
        {
            scanLight.transform.position = transform.position + Vector3.down * 0.16f;
            scanLight.transform.rotation = Quaternion.Euler(82f, currentYaw, 0f);
        }

        if (scanBeam == null) return;

        Vector3 origem = transform.position + Vector3.down * 0.14f;
        float sweepX = Mathf.Sin(Time.time * 2.4f + phaseOffset) * 1.6f;
        Vector3 fim = origem + new Vector3(sweepX, -9.5f, 0f);

        if (Physics.Raycast(origem, (fim - origem).normalized, out RaycastHit hit, 18f))
            fim = hit.point;

        scanBeam.SetPosition(0, origem);
        scanBeam.SetPosition(1, fim);
    }
}
