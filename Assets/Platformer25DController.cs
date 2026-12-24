using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public class Platformer25DController : MonoBehaviour
{
    [Header("Movimento")]
    public float walkSpeed = 4.5f;
    public float runSpeed = 7.5f;
    public float zSpeedMultiplier = 0.78f;
    public float rotationSpeed = 16f;

    [Header("Pulo e Gravidade")]
    public float jumpHeight = 2.2f;
    public float gravity = -24f;
    public float fallMultiplier = 1.4f;
    public float coyoteTime = 0.12f;
    public float fallTimeout = 0.15f;

    [Header("Faixa de Profundidade 2.5D (Eixo Z)")]
    public float minZ = -3.5f;
    public float maxZ = 2.5f;

    private CharacterController controller;
    private Animator animator;
    private Camera mainCam;
    private MagneticPower25D magPower;

    private float verticalVelocity;
    private float coyoteCounter;
    private float fallTimeoutDelta;
    private float targetYaw = 90f;

    private int animSpeed;
    private int animGrounded;
    private int animJump;
    private int animFreeFall;
    private int animMotionSpeed;

    void Start()
    {
        controller = GetComponent<CharacterController>();
        animator = GetComponent<Animator>() ?? GetComponentInChildren<Animator>();
        magPower = GetComponent<MagneticPower25D>()
                ?? GetComponentInChildren<MagneticPower25D>()
                ?? GetComponentInParent<MagneticPower25D>()
                ?? FindFirstObjectByType<MagneticPower25D>();
        mainCam = Camera.main;

        if (animator != null)
            animator.applyRootMotion = false;

        animSpeed = Animator.StringToHash("Speed");
        animGrounded = Animator.StringToHash("Grounded");
        animJump = Animator.StringToHash("Jump");
        animFreeFall = Animator.StringToHash("FreeFall");
        animMotionSpeed = Animator.StringToHash("MotionSpeed");
        fallTimeoutDelta = fallTimeout;
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null) return;
        if (mainCam == null) mainCam = Camera.main;
        if (magPower == null) magPower = FindFirstObjectByType<MagneticPower25D>();

        // 1. Leitura lateral (A/D) e profundidade (W/S)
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

        Vector3 moveDir = camRight * inputX + camForward * (inputZ * zSpeedMultiplier);
        float inputMag = Mathf.Clamp01(moveDir.magnitude);
        if (moveDir.sqrMagnitude > 0.001f)
            moveDir.Normalize();

        bool holdingObj = magPower != null && magPower.IsHoldingObject;
        bool isRunning = !holdingObj && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed);
        float currentSpeed = inputMag > 0.01f ? (isRunning ? runSpeed : walkSpeed) * inputMag : 0f;

        // 2. Rotação: travado de frente para o objeto enquanto o raio estiver ativo
        if (holdingObj)
        {
            Vector3 toObj = magPower.GrabbedObjectPosition - transform.position;
            toObj.y = 0f;
            if (toObj.sqrMagnitude > 0.001f)
                targetYaw = Mathf.Atan2(toObj.x, toObj.z) * Mathf.Rad2Deg;
        }
        else if (inputMag > 0.05f)
        {
            targetYaw = Mathf.Atan2(moveDir.x, moveDir.z) * Mathf.Rad2Deg;
        }

        Quaternion targetRot = Quaternion.Euler(0f, targetYaw, 0f);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, rotationSpeed * Time.deltaTime);

        // 3. Pulo (barra de Espaço) + Som de Pulo
        bool jumpPressed = kb.spaceKey.wasPressedThisFrame;
        bool jumpedThisFrame = false;

        if (jumpPressed && coyoteCounter > 0f)
        {
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            coyoteCounter = 0f;
            jumpedThisFrame = true;
            MarsAudioManager.Instance?.PlayJump();
        }

        // 4. Gravidade e limite suave da faixa Z
        float appliedGravity = verticalVelocity < 0f ? gravity * fallMultiplier : gravity;
        verticalVelocity += appliedGravity * Time.deltaTime;

        Vector3 horizontalMove = moveDir * currentSpeed;

        float predictedZ = transform.position.z + horizontalMove.z * Time.deltaTime;
        if (predictedZ < minZ && horizontalMove.z < 0f) horizontalMove.z = 0f;
        if (predictedZ > maxZ && horizontalMove.z > 0f) horizontalMove.z = 0f;

        if (transform.position.z < minZ) horizontalMove.z = (minZ - transform.position.z) * 8f;
        else if (transform.position.z > maxZ) horizontalMove.z = (maxZ - transform.position.z) * 8f;

        Vector3 finalMove = new Vector3(horizontalMove.x, verticalVelocity, horizontalMove.z);
        controller.Move(finalMove * Time.deltaTime);

        // 5. Checagem de chão APÓS o Move
        bool isGrounded = controller.isGrounded;
        if (isGrounded)
        {
            coyoteCounter = coyoteTime;
            fallTimeoutDelta = fallTimeout;
            if (verticalVelocity < 0f) verticalVelocity = -2f;
        }
        else
        {
            coyoteCounter -= Time.deltaTime;
            if (fallTimeoutDelta >= 0f) fallTimeoutDelta -= Time.deltaTime;
        }

        // 6. Atualizar Animator (inverte as pernas se estiver andando de costas segurando objeto)
        if (animator != null)
        {
            float motionDir = 1f;
            if (holdingObj && inputMag > 0.05f)
            {
                float dot = Vector3.Dot(moveDir, transform.forward);
                if (dot < -0.25f) motionDir = -0.85f;
            }

            animator.SetFloat(animSpeed, currentSpeed, 0.08f, Time.deltaTime);
            animator.SetFloat(animMotionSpeed, motionDir);
            animator.SetBool(animGrounded, isGrounded || coyoteCounter > 0f);
            animator.SetBool(animJump, jumpedThisFrame);
            animator.SetBool(animFreeFall, !isGrounded && fallTimeoutDelta <= 0f);
        }
    }

    private void OnFootstep(AnimationEvent animationEvent)
    {
        MarsAudioManager.Instance?.PlayFootstep();
    }

    private void OnLand(AnimationEvent animationEvent)
    {
        MarsAudioManager.Instance?.PlayLand();
    }
}
