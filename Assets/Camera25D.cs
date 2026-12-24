using UnityEngine;

public class Camera25D : MonoBehaviour
{
    public Transform target;
    public Vector3 offset = new Vector3(0f, 2.2f, 10f);
    public float smoothSpeed = 6f;
    [Range(0f, 1f)] public float zFollowFactor = 0.35f;

    void LateUpdate()
    {
        if (target == null) return;

        Vector3 baseTarget = new Vector3(target.position.x, target.position.y, target.position.z * zFollowFactor);
        Vector3 desiredPos = baseTarget + offset;
        transform.position = Vector3.Lerp(transform.position, desiredPos, smoothSpeed * Time.deltaTime);
        transform.LookAt(baseTarget + new Vector3(0f, 1.3f, 0f));
    }
}
