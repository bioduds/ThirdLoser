using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

public class MagneticPower25D : MonoBehaviour
{
    [Header("Alcance e Força")]
    public float maxRange = 10f;
    public float dragStrength = 14f;
    public float maxDragSpeed = 16f;

    [Header("Rotação 3D (Scroll + Botão Direito)")]
    public float scrollRotateStep = 15f; // 6 passos = 90° exatos
    public float rotationSmoothSpeed = 16f;

    [Header("Faixa 2.5D e Assistente de Profundidade")]
    public float minZ = -3.5f;
    public float maxZ = 2.5f;
    public float socketAssistRadius = 2.2f;

    [Header("Visual de Partículas e Animação dos Braços")]
    public Vector3 emitterOffset = new Vector3(0f, 1.25f, 0f);
    public Color beamColor = new Color(0.20f, 0.88f, 1.0f, 1f);
    public Color rotateHighlightColor = new Color(1.0f, 0.68f, 0.18f, 1f);
    public float particleStreamSpeed = 14f;
    public float armBlendSpeed = 12f;

    // Propriedades lidas pelo Platformer25DController, MarsHUDController e MarsAudioManager
    public float fixedZ => transform.position.z;
    public bool IsHoldingObject => grabbedObj != null;
    public bool IsEastWestRotation => rotateEastWest;
    public Vector3 GrabbedObjectPosition => grabbedObj != null ? grabbedObj.transform.position : transform.position + transform.forward;

    private Camera mainCam;
    private Animator animator;
    private Transform bodyRoot;
    private MetallicObject grabbedObj;
    private ConstructionSocket[] sockets;

    // Ossos do rig Humanoid
    private Transform rightUpperArm, rightLowerArm, rightHand;
    private Transform leftUpperArm, leftLowerArm, leftHand;

    // Sistema de Partículas (3 camadas)
    private ParticleSystem beamParticles;
    private ParticleSystem palmParticles;
    private ParticleSystem targetParticles;
    private Light palmLight;
    private Material particleMat;
    private Texture2D softGlowTex;

    private bool rotateEastWest = false; // false = Norte-Sul, true = Leste-Oeste
    private Quaternion targetObjRotation;

    private float rightArmWeight = 0f;
    private float leftArmWeight = 0f;
    private float rotGestureTimer = 0f;
    private float rotGestureAngle = 0f;
    private Vector3 lastTargetPos;

    void Start()
    {
        mainCam = Camera.main;
        animator = GetComponent<Animator>() ?? GetComponentInChildren<Animator>();
        sockets = FindObjectsByType<ConstructionSocket>(FindObjectsSortMode.None);

        var cc = GetComponentInParent<CharacterController>();
        bodyRoot = cc != null ? cc.transform : transform;

        if (animator != null && animator.isHuman)
        {
            rightUpperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            rightLowerArm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            rightHand     = animator.GetBoneTransform(HumanBodyBones.RightHand);

            leftUpperArm  = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            leftLowerArm  = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            leftHand      = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        }

        lastTargetPos = transform.position + transform.forward * 2f + Vector3.up * 1.3f;
        CriarSistemasDeParticulas();
    }

    void OnDestroy()
    {
        if (particleMat != null) Destroy(particleMat);
        if (softGlowTex != null) Destroy(softGlowTex);
    }

    // ==========================================
    // CRIAÇÃO PROCEDURAL DAS PARTÍCULAS (URP)
    // ==========================================
    void CriarSistemasDeParticulas()
    {
        softGlowTex = CriarTexturaBrilhoSuave(64);
        particleMat = CriarMaterialParticulaAditivo(softGlowTex);

        // 1. FLUXO PRINCIPAL (Palma -> Objeto)
        var beamObj = new GameObject("MagBeam_Particles");
        beamObj.transform.SetParent(transform, false);
        beamParticles = beamObj.AddComponent<ParticleSystem>();
        beamParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var bMain = beamParticles.main;
        bMain.playOnAwake = false;
        bMain.loop = true;
        bMain.simulationSpace = ParticleSystemSimulationSpace.World;
        bMain.startSpeed = particleStreamSpeed;
        bMain.startLifetime = 0.4f;
        bMain.startSize = new ParticleSystem.MinMaxCurve(0.09f, 0.20f);
        bMain.startColor = new ParticleSystem.MinMaxGradient(beamColor, Color.white);
        bMain.maxParticles = 260;

        var bEm = beamParticles.emission;
        bEm.rateOverTime = 95f;

        var bShape = beamParticles.shape;
        bShape.shapeType = ParticleSystemShapeType.Cone;
        bShape.angle = 3.5f;
        bShape.radius = 0.04f;

        var bCol = beamParticles.colorOverLifetime;
        bCol.enabled = true;
        Gradient gradBeam = new Gradient();
        gradBeam.SetKeys(
            new[] {
                new GradientColorKey(Color.white, 0.0f),
                new GradientColorKey(beamColor, 0.35f),
                new GradientColorKey(beamColor, 1.0f)
            },
            new[] {
                new GradientAlphaKey(0.0f, 0.0f),
                new GradientAlphaKey(1.0f, 0.12f),
                new GradientAlphaKey(0.85f, 0.80f),
                new GradientAlphaKey(0.0f, 1.0f)
            }
        );
        bCol.color = gradBeam;

        var bSize = beamParticles.sizeOverLifetime;
        bSize.enabled = true;
        bSize.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.55f),
            new Keyframe(0.25f, 1.0f),
            new Keyframe(1f, 0.25f)
        ));

        var bNoise = beamParticles.noise;
        bNoise.enabled = true;
        bNoise.strength = 0.55f;
        bNoise.frequency = 2.4f;
        bNoise.scrollSpeed = 3.5f;
        bNoise.quality = ParticleSystemNoiseQuality.Medium;

        var bRend = beamObj.GetComponent<ParticleSystemRenderer>();
        bRend.material = particleMat;
        bRend.renderMode = ParticleSystemRenderMode.Stretch;
        bRend.lengthScale = 2.2f;
        bRend.velocityScale = 0.06f;

        // 2. NÚCLEO REPULSOR NA PALMA DA MÃO DIREITA
        var palmObj = new GameObject("MagPalm_Particles");
        palmObj.transform.SetParent(transform, false);
        palmParticles = palmObj.AddComponent<ParticleSystem>();
        palmParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var pMain = palmParticles.main;
        pMain.playOnAwake = false;
        pMain.loop = true;
        pMain.simulationSpace = ParticleSystemSimulationSpace.Local;
        pMain.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.6f);
        pMain.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.24f);
        pMain.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
        pMain.startColor = new ParticleSystem.MinMaxGradient(Color.white, beamColor);
        pMain.maxParticles = 40;

        var pEm = palmParticles.emission;
        pEm.rateOverTime = 35f;

        var pShape = palmParticles.shape;
        pShape.shapeType = ParticleSystemShapeType.Sphere;
        pShape.radius = 0.05f;

        var pRend = palmObj.GetComponent<ParticleSystemRenderer>();
        pRend.material = particleMat;
        pRend.renderMode = ParticleSystemRenderMode.Billboard;

        palmLight = palmObj.AddComponent<Light>();
        palmLight.type = LightType.Point;
        palmLight.color = beamColor;
        palmLight.range = 3.2f;
        palmLight.intensity = 0f;

        // 3. HALO DE CONTENÇÃO AO REDOR DO OBJETO CONTROLADO
        var targetObj = new GameObject("MagTarget_Particles");
        targetObj.transform.SetParent(transform, false);
        targetParticles = targetObj.AddComponent<ParticleSystem>();
        targetParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var tMain = targetParticles.main;
        tMain.playOnAwake = false;
        tMain.loop = true;
        tMain.simulationSpace = ParticleSystemSimulationSpace.Local;
        tMain.startSpeed = 0.2f;
        tMain.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.75f);
        tMain.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.22f);
        tMain.startColor = beamColor;
        tMain.maxParticles = 90;

        var tEm = targetParticles.emission;
        tEm.rateOverTime = 45f;

        var tShape = targetParticles.shape;
        tShape.shapeType = ParticleSystemShapeType.Sphere;
        tShape.radius = 0.72f;
        tShape.radiusThickness = 0.25f;

        var tVel = targetParticles.velocityOverLifetime;
        tVel.enabled = true;
        tVel.x = 0f;
        tVel.y = 0f;
        tVel.z = 0f;
        tVel.orbitalX = 0f;
        tVel.orbitalY = 3.2f;
        tVel.orbitalZ = 0f;
        tVel.radial = -0.35f;

        var tCol = targetParticles.colorOverLifetime;
        tCol.enabled = true;
        Gradient gradTarget = new Gradient();
        gradTarget.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.95f, 0.25f), new GradientAlphaKey(0f, 1f) }
        );
        tCol.color = gradTarget;

        var tRend = targetObj.GetComponent<ParticleSystemRenderer>();
        tRend.material = particleMat;
        tRend.renderMode = ParticleSystemRenderMode.Billboard;
    }

    Texture2D CriarTexturaBrilhoSuave(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        float half = (size - 1) * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha = Mathf.Clamp01(1f - dist);
                alpha = alpha * alpha * alpha; // Núcleo brilhante com borda suave
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        tex.Apply();
        return tex;
    }

    Material CriarMaterialParticulaAditivo(Texture2D tex)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader != null)
        {
            var mat = new Material(shader);
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Surface", 1f); // Transparent
            mat.SetFloat("_Blend", 2f);   // Additive
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.One);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = 3000;
            return mat;
        }

        // Fallback seguro
        var fallback = new Material(Shader.Find("Sprites/Default"));
        fallback.mainTexture = tex;
        return fallback;
    }

    // ==========================================
    // INPUT E CONTROLE MAGNÉTICO
    // ==========================================
    void Update()
    {
        if (grabbedObj != null && (!grabbedObj.enabled || grabbedObj.rb == null))
            grabbedObj = null;

        var mouse = Mouse.current;
        if (mouse == null || mainCam == null) return;

        // Botão Esquerdo (Toggle): 1 toque ativa controle, novo toque solta
        if (mouse.leftButton.wasPressedThisFrame)
        {
            if (grabbedObj == null)
                TentarAgarrar(mouse.position.ReadValue());
            else
                SoltarObjeto();
        }

        // Botão Direito: troca eixo de rotação (Norte-Sul <-> Leste-Oeste)
        if (mouse.rightButton.wasPressedThisFrame)
        {
            rotateEastWest = !rotateEastWest;
            if (grabbedObj != null)
                rotGestureTimer = 0.40f;
        }

        // Rodinha do Mouse: gira o objeto e anima o braço esquerdo
        if (grabbedObj != null)
        {
            lastTargetPos = grabbedObj.transform.position;

            float scrollY = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scrollY) > 0.01f)
            {
                Vector3 eixo;
                if (!rotateEastWest)
                {
                    Vector3 camRight = mainCam.transform.right;
                    camRight.y = 0f;
                    eixo = camRight.sqrMagnitude > 0.001f ? camRight.normalized : Vector3.right;
                }
                else
                {
                    eixo = Vector3.up;
                }

                float direcao = Mathf.Sign(scrollY);
                targetObjRotation = Quaternion.AngleAxis(direcao * scrollRotateStep, eixo) * targetObjRotation;

                rotGestureAngle += direcao * 0.85f;
                rotGestureTimer = 0.55f;
            }
        }

        if (rotGestureTimer > 0f)
            rotGestureTimer -= Time.deltaTime;

        rightArmWeight = Mathf.MoveTowards(rightArmWeight, grabbedObj != null ? 1f : 0f, Time.deltaTime * armBlendSpeed);
        bool animarEsquerda = grabbedObj != null && rotGestureTimer > 0f;
        leftArmWeight = Mathf.MoveTowards(leftArmWeight, animarEsquerda ? 1f : 0f, Time.deltaTime * armBlendSpeed);
    }

    void LateUpdate()
    {
        // Garante que o corpo fica virado para o objeto antes de posicionar os braços
        if (grabbedObj != null && bodyRoot != null)
        {
            Vector3 toObj = grabbedObj.transform.position - bodyRoot.position;
            toObj.y = 0f;
            if (toObj.sqrMagnitude > 0.001f)
            {
                Quaternion lookRot = Quaternion.LookRotation(toObj.normalized, Vector3.up);
                bodyRoot.rotation = Quaternion.Slerp(bodyRoot.rotation, lookRot, Time.deltaTime * 20f);
            }
        }

        // 1. Estende o BRAÇO DIREITO reto na direção do objeto controlado
        if (rightArmWeight > 0.001f)
            EstenderBracoParaAlvo(rightUpperArm, rightLowerArm, rightHand, lastTargetPos, rightArmWeight);

        // 2. Estende e anima o BRAÇO ESQUERDO acompanhando a rotação 3D
        if (leftArmWeight > 0.001f && leftUpperArm != null)
        {
            Vector3 dirParaAlvo = (lastTargetPos - leftUpperArm.position).normalized;
            Vector3 ladoEsq = Vector3.Cross(Vector3.up, dirParaAlvo).normalized;
            if (ladoEsq.sqrMagnitude < 0.001f) ladoEsq = -bodyRoot.right;

            Vector3 offsetGesto = rotateEastWest
                ? ladoEsq * (0.45f + Mathf.Sin(rotGestureAngle) * 0.55f) + Vector3.up * (Mathf.Cos(rotGestureAngle) * 0.12f)
                : ladoEsq * 0.35f + Vector3.up * (Mathf.Sin(rotGestureAngle) * 0.65f);

            Vector3 alvoMaoEsquerda = leftUpperArm.position + dirParaAlvo * 2.0f + offsetGesto;
            EstenderBracoParaAlvo(leftUpperArm, leftLowerArm, leftHand, alvoMaoEsquerda, leftArmWeight);
        }

        // 3. Atualiza as 3 camadas de partículas saindo da palma da mão direita
        AtualizarParticulasMagneticas();
    }

    void AtualizarParticulasMagneticas()
    {
        if (beamParticles == null) return;

        if (grabbedObj != null)
        {
            Vector3 destino = grabbedObj.transform.position;
            Vector3 origem = rightHand != null
                ? rightHand.position + (destino - rightHand.position).normalized * 0.14f
                : transform.position + emitterOffset;

            Vector3 delta = destino - origem;
            float dist = delta.magnitude;

            // Posiciona e mira o jato de partículas da palma até o objeto
            beamParticles.transform.position = origem;
            if (dist > 0.05f)
                beamParticles.transform.rotation = Quaternion.LookRotation(delta / dist, Vector3.up);

            var bMain = beamParticles.main;
            bMain.startSpeed = particleStreamSpeed;
            bMain.startLifetime = Mathf.Clamp(dist / Mathf.Max(particleStreamSpeed, 1f), 0.08f, 1.5f);

            // Brilho na palma
            palmParticles.transform.position = origem;
            palmLight.intensity = Mathf.Lerp(palmLight.intensity, 2.4f + Mathf.Sin(Time.time * 18f) * 0.35f, Time.deltaTime * 14f);

            // Halo orbitando o objeto (muda para âmbar enquanto gira no scroll)
            targetParticles.transform.position = destino;
            var tMain = targetParticles.main;
            Color corAlvo = rotGestureTimer > 0f ? rotateHighlightColor : beamColor;
            tMain.startColor = corAlvo;
            palmLight.color = Color.Lerp(palmLight.color, corAlvo, Time.deltaTime * 10f);

            if (!beamParticles.isEmitting) beamParticles.Play();
            if (!palmParticles.isEmitting) palmParticles.Play();
            if (!targetParticles.isEmitting) targetParticles.Play();
        }
        else
        {
            if (beamParticles.isEmitting) beamParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (palmParticles.isEmitting) palmParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (targetParticles.isEmitting) targetParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);

            if (palmLight != null)
                palmLight.intensity = Mathf.MoveTowards(palmLight.intensity, 0f, Time.deltaTime * 12f);
        }
    }

    void EstenderBracoParaAlvo(Transform upper, Transform lower, Transform hand, Vector3 alvoMundo, float peso)
    {
        if (upper == null || lower == null || hand == null) return;

        Vector3 dirAtualUpper = (lower.position - upper.position).normalized;
        Vector3 dirDesejadaUpper = (alvoMundo - upper.position).normalized;
        if (dirAtualUpper.sqrMagnitude > 0.0001f && dirDesejadaUpper.sqrMagnitude > 0.0001f)
        {
            Quaternion rotUpper = Quaternion.FromToRotation(dirAtualUpper, dirDesejadaUpper) * upper.rotation;
            upper.rotation = Quaternion.Slerp(upper.rotation, rotUpper, peso);
        }

        Vector3 dirAtualLower = (hand.position - lower.position).normalized;
        Vector3 dirDesejadaLower = (alvoMundo - lower.position).normalized;
        if (dirAtualLower.sqrMagnitude > 0.0001f && dirDesejadaLower.sqrMagnitude > 0.0001f)
        {
            Quaternion rotLower = Quaternion.FromToRotation(dirAtualLower, dirDesejadaLower) * lower.rotation;
            lower.rotation = Quaternion.Slerp(lower.rotation, rotLower, peso);
        }
    }

    void FixedUpdate()
    {
        if (grabbedObj == null || Mouse.current == null || mainCam == null) return;

        float targetZ = Mathf.Clamp(transform.position.z, minZ, maxZ);
        Vector3 mouseWorld = GetMouseOnPlaneZ(Mouse.current.position.ReadValue(), targetZ);

        targetZ = AplicarAssistenteDeSoquete(mouseWorld, targetZ);
        mouseWorld.z = Mathf.Clamp(targetZ, minZ, maxZ);

        Vector3 origin = transform.position + emitterOffset;
        Vector3 toMouse = mouseWorld - origin;
        if (toMouse.magnitude > maxRange)
            mouseWorld = origin + toMouse.normalized * maxRange;

        Vector3 dir = mouseWorld - grabbedObj.transform.position;
        Vector3 desiredVel = dir * dragStrength;
        if (desiredVel.magnitude > maxDragSpeed)
            desiredVel = desiredVel.normalized * maxDragSpeed;

        grabbedObj.rb.linearVelocity = desiredVel;
        grabbedObj.rb.angularVelocity = Vector3.zero;
        grabbedObj.rb.MoveRotation(Quaternion.Slerp(grabbedObj.rb.rotation, targetObjRotation, Time.fixedDeltaTime * rotationSmoothSpeed));
    }

    float AplicarAssistenteDeSoquete(Vector3 cursorWorld, float currentTargetZ)
    {
        float melhorDist = socketAssistRadius;
        float zEscolhido = currentTargetZ;

        if (sockets == null) return zEscolhido;

        foreach (var s in sockets)
        {
            if (s.IsLocked) continue;
            if (grabbedObj != null && s.requiredShape != grabbedObj.shape) continue;

            Vector3 sp = s.transform.position + s.snapOffset;
            float distXY = Vector2.Distance(new Vector2(cursorWorld.x, cursorWorld.y), new Vector2(sp.x, sp.y));
            if (distXY < melhorDist)
            {
                melhorDist = distXY;
                zEscolhido = sp.z;
            }
        }
        return zEscolhido;
    }

    Vector3 GetMouseOnPlaneZ(Vector2 screenPos, float planeZ)
    {
        Plane playPlane = new Plane(Vector3.forward, new Vector3(0f, 0f, planeZ));
        Ray ray = mainCam.ScreenPointToRay(screenPos);
        return playPlane.Raycast(ray, out float enter) ? ray.GetPoint(enter) : transform.position;
    }

    void TentarAgarrar(Vector2 screenPos)
    {
        MetallicObject alvo = null;
        Ray ray = mainCam.ScreenPointToRay(screenPos);

        if (Physics.Raycast(ray, out RaycastHit hit, 120f))
            alvo = hit.collider.GetComponentInParent<MetallicObject>();

        if (alvo == null)
        {
            Vector3 mouseWorld = GetMouseOnPlaneZ(screenPos, transform.position.z);
            Collider[] hits = Physics.OverlapSphere(mouseWorld, 1.1f);
            foreach (var c in hits)
            {
                alvo = c.GetComponentInParent<MetallicObject>();
                if (alvo != null) break;
            }
        }

        if (alvo != null && Vector3.Distance(transform.position + emitterOffset, alvo.transform.position) <= maxRange)
        {
            grabbedObj = alvo;
            grabbedObj.rb.constraints = RigidbodyConstraints.None;
            grabbedObj.rb.useGravity = false;
            grabbedObj.rb.angularVelocity = Vector3.zero;
            targetObjRotation = grabbedObj.transform.rotation;
            lastTargetPos = grabbedObj.transform.position;
        }
    }

    void SoltarObjeto()
    {
        if (grabbedObj == null) return;
        grabbedObj.rb.useGravity = true;
        grabbedObj = null;
        rotGestureTimer = 0f;
    }
}
