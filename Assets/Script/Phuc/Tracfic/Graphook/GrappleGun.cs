using System;
using UnityEngine;
using UnityEngine.InputSystem;

public enum GrappleRopePhase
{
    Idle,
    Flying,
    Taut,
    Retracting
}

/// <summary>
/// Súng bắn móc. Gắn lên object súng (có thể nằm dưới Player hoặc test độc lập trong Scene).
/// Tìm CharacterController qua Player Layer ngay khi mới vào game nếu chưa có sẵn ở object cha.
/// Chỉ móc được vào collider thuộc layer Grapple, không có vật cản giữa nòng súng và điểm móc.
/// Trong lúc kéo và lướt theo quán tính, script này tạm thay IronStormMovement điều khiển
/// CharacterController, sau đó trả lại vận tốc cho IronStormMovement.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(GrappleFeedback))]
[DefaultExecutionOrder(100)]
public class GrappleGun : MonoBehaviour
{
    private enum BodyMode
    {
        Free,
        Pulled,
        Coasting
    }

    [Header("1. Điều kiện bắn")]
    [Tooltip("Chỉ collider thuộc layer này mới móc được. Chọn từ dropdown. Mặc định tự chọn layer 'Grapple' nếu đã tạo. Đừng để layer Default, vì mọi bề mặt sẽ móc được.")]
    [SingleLayer]
    [SerializeField] private int grappleLayer;

    [Tooltip("Layer của Player để tự tìm CharacterController khi mới vào game (mặc định tự chọn layer 'Player' nếu có).")]
    [SingleLayer]
    [SerializeField] private int playerLayer;

    [Tooltip("Những layer bị coi là vật cản nằm giữa nòng súng và điểm móc. Mặc định Everything. Collider của chính Player luôn được bỏ qua.")]
    [SerializeField] private LayerMask obstacleMask = ~0;

    [Tooltip("Tầm bắn tối đa (mét). Xa hơn thì không bắn được.")]
    [Min(1f)]
    [SerializeField] private float maxRange = 30f;

    [Tooltip("BẬT: giữ phím để kéo, nhả phím là dừng. TẮT: bấm một lần để bắn, bấm lần nữa để dừng giữa chừng.")]
    [SerializeField] private bool holdToPull = true;

    [Tooltip("Action bắn móc (tùy chọn). Để trống thì script tự tạo phím T.")]
    [SerializeField] private InputActionReference grappleAction;

    [Header("2. Dây móc & lực kéo")]
    [Tooltip("Tốc độ đầu móc bay tới mục tiêu (m/s). Cao = móc trúng gần như tức thì. Thấp = thấy dây phóng ra từ từ, nhưng trễ.")]
    [Min(1f)]
    [SerializeField] private float hookSpeed = 90f;

    [Tooltip("Tốc độ kéo Player (m/s). Script tự tăng thêm khi cần để không vượt quá thời gian kéo tối đa.")]
    [Min(1f)]
    [SerializeField] private float pullSpeed = 24f;

    [Tooltip("Gia tốc kéo (m/s²). Cao = bị giật mạnh ngay từ đầu. Thấp = nhấc đi chậm, mượt nhưng lề mề.")]
    [Min(1f)]
    [SerializeField] private float pullAcceleration = 70f;

    [Tooltip("Thời gian kéo tối đa (giây). Quá thời gian này sẽ tự dừng kéo.")]
    [Min(0.2f)]
    [SerializeField] private float maxPullDuration = 3f;

    [Tooltip("Dừng khi tâm Player cách điểm móc bấy nhiêu mét. Nên >= (chiều cao Player / 2 + 0.3) để đầu không đập vào trần. Quá nhỏ = va vào bề mặt. Quá lớn = dừng sớm, xa điểm móc.")]
    [Min(0.5f)]
    [SerializeField] private float arriveDistance = 1.6f;

    [Tooltip("Thời gian thu dây về nòng súng (giây). Chỉ bắn tiếp được sau khi thu xong.")]
    [Min(0.05f)]
    [SerializeField] private float retractTime = 0.35f;

    [Tooltip("Chu kỳ kiểm tra vật cản chắn dây khi đang kéo (giây). Nhỏ = nhạy hơn nhưng tốn CPU hơn.")]
    [Min(0.02f)]
    [SerializeField] private float obstructionCheckInterval = 0.05f;

    [Header("3. Đà & quán tính sau khi dừng kéo")]
    [Tooltip("Tỉ lệ vận tốc được giữ lại khi dừng kéo (1 = giữ nguyên, 0 = dừng hẳn).")]
    [Range(0f, 1.2f)]
    [SerializeField] private float exitSpeedFactor = 0.85f;

    [Tooltip("Thời gian tối đa script giữ quyền điều khiển để Player bay theo đà (giây). Hết thời gian này trao lại cho IronStormMovement. Dài = bay xa hơn, nhưng lâu mới điều khiển lại được.")]
    [Min(0f)]
    [SerializeField] private float coastDuration = 0.8f;

    [Tooltip("Lực cản ngang khi bay theo đà (1/giây). Cao = đà tắt nhanh. Thấp = trôi xa.")]
    [Min(0f)]
    [SerializeField] private float coastDrag = 0.6f;

    [Tooltip("Gia tốc trọng lực khi bay theo đà. Nên khớp 'Gravity' trong IronStormMovement (mặc định -9.81).")]
    [SerializeField] private float coastGravity = -9.81f;

    [Tooltip("BẬT: khi dừng sát bề mặt thì bỏ phần vận tốc đâm vào bề mặt (trượt dọc theo bề mặt thay vì dội lại).")]
    [SerializeField] private bool removeIntoSurfaceVelocity = true;

    [Header("4. Xoay súng theo điểm móc")]
    [Tooltip("Góc xoay ngang tối đa sang trái/phải so với tư thế mặc định của súng (độ). Điểm móc ngoài giới hạn thì súng chỉ xoay tới giới hạn.")]
    [Range(0f, 180f)]
    [SerializeField] private float maxYaw = 55f;

    [Tooltip("Góc ngước lên tối đa (độ).")]
    [Range(0f, 89f)]
    [SerializeField] private float maxPitchUp = 35f;

    [Tooltip("Góc cúi xuống tối đa (độ).")]
    [Range(0f, 89f)]
    [SerializeField] private float maxPitchDown = 40f;

    [Tooltip("Độ mượt khi xoay về phía điểm móc. Cao = bám nhanh. Thấp = xoay chậm, trễ.")]
    [Min(0.1f)]
    [SerializeField] private float rotationSmoothness = 10f;

    [Tooltip("Độ mượt khi xoay về tư thế mặc định sau khi thu dây.")]
    [Min(0.1f)]
    [SerializeField] private float returnSmoothness = 6f;

    [Tooltip("Tốc độ xoay tối đa (độ/giây). 0 = không giới hạn. Dùng để súng không bị quay giật khi điểm móc đổi hướng đột ngột.")]
    [Min(0f)]
    [SerializeField] private float maxRotationSpeed = 360f;

    [Header("5. Tham chiếu (để trống sẽ tự tìm)")]
    [Tooltip("Đầu nòng súng, nơi dây xuất phát. Để trống = dùng chính object này.")]
    [SerializeField] private Transform muzzle;

    [Tooltip("Transform dùng để ngắm (thường là camera). Để trống = tự tìm IronStormCamera của Player.")]
    [SerializeField] private Transform aimOrigin;

    [Header("6. Gizmos (chỉ Scene view, ẩn khi Play)")]
    [SerializeField] private bool showGizmos = true;

    private const float BlockedSeconds = 0.2f;
    private static readonly RaycastHit[] s_hits = new RaycastHit[32];

    private CharacterController controller;
    private Transform playerRoot;
    private IronStormMovement movement;
    private IronStormSlide slide;
    private HealthSystem playerHealth;
    private InputAction grappleInput;
    private bool ownsInput;

    private GrappleRopePhase ropePhase = GrappleRopePhase.Idle;
    private BodyMode bodyMode = BodyMode.Free;
    private bool disabledMovement;
    private bool hasTarget;

    private Vector3 hookPoint;
    private Vector3 hookNormal;
    private Vector3 fireOrigin;
    private Vector3 ropeTip;
    private Vector3 retractFrom;
    private float flightDuration;
    private float phaseTime;

    private Vector3 bodyVelocity;
    private float pullTime;
    private float coastTimer;
    private float blockedTimer;
    private float nextObstructionCheck;

    private Quaternion defaultLocalRotation;

    public event Action Fired;
    public event Action Hooked;
    public event Action<bool> PullEnded;
    public event Action Retracted;

    public GrappleRopePhase Phase => ropePhase;
    public bool IsPulling => bodyMode == BodyMode.Pulled;
    public Vector3 RopeStart => Muzzle.position;
    public Vector3 RopeEnd => ropeTip;

    public float PullSpeed01 =>
        bodyMode == BodyMode.Pulled ? Mathf.Clamp01(bodyVelocity.magnitude / Mathf.Max(0.01f, pullSpeed)) : 0f;

    private Transform Muzzle => muzzle != null ? muzzle : transform;

    private void Reset()
    {
        int grapple = LayerMask.NameToLayer("Grapple");
        grappleLayer = grapple >= 0 ? grapple : 0;

        int player = LayerMask.NameToLayer("Player");
        playerLayer = player >= 0 ? player : 0;
    }

    private void OnValidate()
    {
        grappleLayer = Mathf.Clamp(grappleLayer, 0, 31);
        playerLayer = Mathf.Clamp(playerLayer, 0, 31);
    }

    private CharacterController ResolvePlayerCharacterController()
    {
        CharacterController found = GetComponentInParent<CharacterController>();
        if (found != null)
        {
            return found;
        }

        if (playerLayer >= 0 && playerLayer < 32)
        {
            CharacterController[] allControllers = FindObjectsByType<CharacterController>(FindObjectsSortMode.None);
            float bestDistSqr = float.MaxValue;

            for (int i = 0; i < allControllers.Length; i++)
            {
                CharacterController cc = allControllers[i];
                if (cc == null) continue;

                bool matchesPlayerLayer = cc.gameObject.layer == playerLayer ||
                                         cc.transform.root.gameObject.layer == playerLayer;
                if (!matchesPlayerLayer) continue;

                float distSqr = (cc.transform.position - transform.position).sqrMagnitude;
                if (distSqr < bestDistSqr)
                {
                    bestDistSqr = distSqr;
                    found = cc;
                }
            }
        }

        if (found == null)
        {
            found = FindFirstObjectByType<CharacterController>();
        }

        return found;
    }

    private void Awake()
    {
        controller = ResolvePlayerCharacterController();
        if (controller == null)
        {
            enabled = false;
            return;
        }

        playerRoot = controller.transform;
        movement = playerRoot.GetComponent<IronStormMovement>();
        slide = playerRoot.GetComponent<IronStormSlide>();
        playerHealth = playerRoot.GetComponent<HealthSystem>();

        if (aimOrigin == null)
        {
            IronStormCamera cam = playerRoot.GetComponentInChildren<IronStormCamera>(true);
            if (cam != null)
            {
                aimOrigin = cam.transform;
            }
            else if (Camera.main != null)
            {
                aimOrigin = Camera.main.transform;
            }
        }

        defaultLocalRotation = transform.localRotation;

        if (grappleAction != null && grappleAction.action != null)
        {
            grappleInput = grappleAction.action;
        }
        else
        {
            grappleInput = new InputAction("Grapple", InputActionType.Button, "<Keyboard>/t");
            ownsInput = true;
        }
    }

    private void OnEnable()
    {
        grappleInput?.Enable();
    }

    private void OnDisable()
    {
        grappleInput?.Disable();

        if (disabledMovement && movement != null)
        {
            movement.enabled = true;
        }

        disabledMovement = false;
        bodyMode = BodyMode.Free;
        bodyVelocity = Vector3.zero;
        ropePhase = GrappleRopePhase.Idle;
        hasTarget = false;
    }

    private void OnDestroy()
    {
        if (ownsInput && grappleInput != null)
        {
            grappleInput.Dispose();
        }
    }

    private void Update()
    {
        if (playerHealth != null && playerHealth.DaChet)
        {
            disabledMovement = false;
            bodyMode = BodyMode.Free;
            ropePhase = GrappleRopePhase.Idle;
            hasTarget = false;
            enabled = false;
            return;
        }

        float dt = Mathf.Min(Time.deltaTime, 0.05f);

        HandleInput();
        TickRope(dt);
        TickBody(dt);
    }

    private void LateUpdate()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);

        Quaternion target = defaultLocalRotation;
        float rate = returnSmoothness;

        if (hasTarget)
        {
            target = ComputeAimLocalRotation();
            rate = rotationSmoothness;
        }

        Quaternion current = transform.localRotation;
        Quaternion smoothed = Quaternion.Slerp(current, target, 1f - Mathf.Exp(-rate * dt));
        if (maxRotationSpeed > 0f)
        {
            smoothed = Quaternion.RotateTowards(current, smoothed, maxRotationSpeed * dt);
        }
        transform.localRotation = smoothed;
    }

    // ───────────────────────── Input & bắn ─────────────────────────

    private void HandleInput()
    {
        bool pressed = grappleInput.WasPressedThisFrame();
        bool held = grappleInput.IsPressed();

        switch (ropePhase)
        {
            case GrappleRopePhase.Idle:
                if (pressed)
                {
                    TryFire();
                }
                break;

            case GrappleRopePhase.Flying:
            case GrappleRopePhase.Taut:
                bool stop = holdToPull ? !held : pressed;
                if (stop)
                {
                    CancelGrapple();
                }
                break;
        }
    }

    private bool TryFire()
    {
        if (!controller.enabled || (movement != null && movement.IsDashing))
        {
            return false;
        }

        if (!TryFindTarget(out RaycastHit hit))
        {
            return false;
        }

        hookPoint = hit.point;
        hookNormal = hit.normal;
        fireOrigin = Muzzle.position;
        ropeTip = fireOrigin;
        flightDuration = Mathf.Max(0.02f, Vector3.Distance(fireOrigin, hookPoint) / Mathf.Max(1f, hookSpeed));
        phaseTime = 0f;
        hasTarget = true;
        ropePhase = GrappleRopePhase.Flying;

        Fired?.Invoke();
        return true;
    }

    private bool TryFindTarget(out RaycastHit best)
    {
        best = default;

        Transform origin = aimOrigin != null ? aimOrigin : Muzzle;
        int count = Physics.RaycastNonAlloc(origin.position, origin.forward, s_hits, maxRange, ~0, QueryTriggerInteraction.Ignore);

        float bestDistance = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            RaycastHit h = s_hits[i];
            if (IsOwn(h.collider) || h.distance >= bestDistance)
            {
                continue;
            }
            bestDistance = h.distance;
            best = h;
            found = true;
        }

        // Vật đầu tiên ngắm trúng phải thuộc layer Grapple, nếu không thì coi như bị cản.
        if (!found || best.collider.gameObject.layer != grappleLayer)
        {
            return false;
        }

        if (Vector3.Distance(Muzzle.position, best.point) > maxRange)
        {
            return false;
        }

        return !HasObstruction(Muzzle.position, best.point + best.normal * 0.1f);
    }

    private bool HasObstruction(Vector3 from, Vector3 to)
    {
        Vector3 d = to - from;
        float length = d.magnitude;
        if (length < 0.01f)
        {
            return false;
        }

        int count = Physics.RaycastNonAlloc(from, d / length, s_hits, length, obstacleMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (!IsOwn(s_hits[i].collider))
            {
                return true;
            }
        }
        return false;
    }

    private bool IsOwn(Collider c)
    {
        return c.transform.IsChildOf(playerRoot);
    }

    private void CancelGrapple()
    {
        if (ropePhase == GrappleRopePhase.Flying)
        {
            StartRetract();
        }
        else if (ropePhase == GrappleRopePhase.Taut)
        {
            EndPull(false);
        }
    }

    // ───────────────────────── Dây ─────────────────────────

    private void TickRope(float dt)
    {
        switch (ropePhase)
        {
            case GrappleRopePhase.Flying:
                {
                    phaseTime += dt;
                    ropeTip = Vector3.Lerp(fireOrigin, hookPoint, Mathf.Clamp01(phaseTime / flightDuration));
                    if (phaseTime >= flightDuration)
                    {
                        BeginPull();
                    }
                    break;
                }

            case GrappleRopePhase.Taut:
                ropeTip = hookPoint;
                break;

            case GrappleRopePhase.Retracting:
                {
                    phaseTime += dt;
                    float t = Mathf.Clamp01(phaseTime / retractTime);
                    ropeTip = Vector3.Lerp(retractFrom, Muzzle.position, Mathf.SmoothStep(0f, 1f, t));
                    if (t >= 1f)
                    {
                        ropePhase = GrappleRopePhase.Idle;
                        hasTarget = false;
                        Retracted?.Invoke();
                    }
                    break;
                }
        }
    }

    private void StartRetract()
    {
        retractFrom = ropeTip;
        phaseTime = 0f;
        ropePhase = GrappleRopePhase.Retracting;
    }

    // ───────────────────────── Thân Player ─────────────────────────

    private void BeginPull()
    {
        ropePhase = GrappleRopePhase.Taut;
        ropeTip = hookPoint;

        pullTime = 0f;
        blockedTimer = 0f;
        nextObstructionCheck = Time.time + obstructionCheckInterval;
        bodyMode = BodyMode.Pulled;

        if (slide != null)
        {
            slide.CancelSlide();
        }

        if (movement != null && movement.enabled)
        {
            movement.enabled = false;
            disabledMovement = true;
        }

        Hooked?.Invoke();
    }

    private void TickBody(float dt)
    {
        switch (bodyMode)
        {
            case BodyMode.Pulled:
                TickPulled(dt);
                break;
            case BodyMode.Coasting:
                TickCoasting(dt);
                break;
        }
    }

    private void TickPulled(float dt)
    {
        pullTime += dt;

        Vector3 toHook = hookPoint - controller.bounds.center;
        float dist = toHook.magnitude;

        if (dist <= arriveDistance)
        {
            EndPull(true);
            return;
        }

        if (blockedTimer >= BlockedSeconds)
        {
            EndPull(true);
            return;
        }

        if (pullTime >= maxPullDuration)
        {
            EndPull(false);
            return;
        }

        if (Time.time >= nextObstructionCheck)
        {
            nextObstructionCheck = Time.time + obstructionCheckInterval;
            if (HasObstruction(Muzzle.position, hookPoint + hookNormal * 0.1f))
            {
                EndPull(false);
                return;
            }
        }

        float remainingTime = Mathf.Max(0.2f, maxPullDuration - pullTime);
        float requiredSpeed = (dist - arriveDistance) / (remainingTime * 0.9f);
        float targetSpeed = Mathf.Max(pullSpeed, requiredSpeed);

        bodyVelocity = Vector3.MoveTowards(bodyVelocity, toHook / dist * targetSpeed, pullAcceleration * dt);

        Vector3 intended = bodyVelocity;
        CollisionFlags flags = controller.Move(intended * dt);

        float actual = controller.velocity.magnitude;
        bool blocked = intended.sqrMagnitude > 4f && actual < intended.magnitude * 0.25f;
        blockedTimer = blocked ? blockedTimer + dt : 0f;

        if (flags != CollisionFlags.None)
        {
            bodyVelocity = controller.velocity;
        }
    }

    private void EndPull(bool reachedSurface)
    {
        Vector3 v = bodyVelocity * exitSpeedFactor;

        if (reachedSurface && removeIntoSurfaceVelocity)
        {
            float into = Vector3.Dot(v, hookNormal);
            if (into < 0f)
            {
                v -= hookNormal * into;
            }
        }

        bodyVelocity = v;
        coastTimer = 0f;
        bodyMode = BodyMode.Coasting;

        StartRetract();
        PullEnded?.Invoke(reachedSurface);
    }

    private void TickCoasting(float dt)
    {
        coastTimer += dt;

        float drag = Mathf.Exp(-coastDrag * dt);
        bodyVelocity = new Vector3(
            bodyVelocity.x * drag,
            bodyVelocity.y + coastGravity * dt,
            bodyVelocity.z * drag);

        CollisionFlags flags = controller.Move(bodyVelocity * dt);

        if ((flags & CollisionFlags.Above) != 0 && bodyVelocity.y > 0f)
        {
            bodyVelocity.y = 0f;
        }

        if ((flags & CollisionFlags.Sides) != 0)
        {
            Vector3 actual = controller.velocity;
            bodyVelocity.x = actual.x;
            bodyVelocity.z = actual.z;
        }

        if (coastTimer >= coastDuration || (controller.isGrounded && bodyVelocity.y <= 0f))
        {
            ReleaseBody();
        }
    }

    private void ReleaseBody()
    {
        Vector3 v = bodyVelocity;
        bodyVelocity = Vector3.zero;
        bodyMode = BodyMode.Free;

        if (!disabledMovement || movement == null)
        {
            return;
        }

        disabledMovement = false;
        movement.OverrideHorizontalVelocityFromSlide(new Vector3(v.x, 0f, v.z));
        movement.SetVerticalVelocity(v.y);
        movement.enabled = true;
    }

    // ───────────────────────── Xoay súng ─────────────────────────

    private Quaternion ComputeAimLocalRotation()
    {
        Vector3 dirWorld = hookPoint - transform.position;
        if (dirWorld.sqrMagnitude < 0.0001f)
        {
            return transform.localRotation;
        }

        Transform parent = transform.parent;
        Vector3 dirParent = parent != null ? parent.InverseTransformDirection(dirWorld) : dirWorld;
        Vector3 dir = Quaternion.Inverse(defaultLocalRotation) * dirParent.normalized;

        float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
        float pitch = -Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg;

        yaw = Mathf.Clamp(yaw, -maxYaw, maxYaw);
        pitch = Mathf.Clamp(pitch, -maxPitchUp, maxPitchDown);

        return defaultLocalRotation * Quaternion.Euler(pitch, yaw, 0f);
    }

    // ───────────────────────── Gizmos ─────────────────────────

    private void OnDrawGizmos()
    {
        if (!showGizmos || Application.isPlaying)
        {
            return;
        }

        Transform m = muzzle != null ? muzzle : transform;
        Gizmos.color = new Color(1f, 0.9f, 0.1f, 0.9f);
        Gizmos.DrawLine(m.position, m.position + transform.forward * maxRange);

        Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.9f);
        Vector3 p = transform.position;
        float len = Mathf.Min(maxRange, 4f);
        Quaternion r = transform.rotation;
        Gizmos.DrawLine(p, p + r * Quaternion.Euler(0f, maxYaw, 0f) * Vector3.forward * len);
        Gizmos.DrawLine(p, p + r * Quaternion.Euler(0f, -maxYaw, 0f) * Vector3.forward * len);
        Gizmos.DrawLine(p, p + r * Quaternion.Euler(-maxPitchUp, 0f, 0f) * Vector3.forward * len);
        Gizmos.DrawLine(p, p + r * Quaternion.Euler(maxPitchDown, 0f, 0f) * Vector3.forward * len);

        CharacterController cc = GetComponentInParent<CharacterController>();
        if (cc != null)
        {
            Gizmos.color = new Color(0.2f, 0.9f, 1f, 0.8f);
            Gizmos.DrawWireSphere(cc.transform.TransformPoint(cc.center), arriveDistance);
        }
    }
}