using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(EnemyAIBase))]
[RequireComponent(typeof(Rigidbody))]
public class EnemyJumpMover : MonoBehaviour
{
    public enum JumpPhase
    {
        None,
        Crouching,
        Jumping
    }

    [Header("Tham Chiếu Model Cúi Người (Code Animation)")]
    [Tooltip("Có thể để chính GameObject quái hoặc object con chứa mesh. Để trống sẽ tự lấy chính GameObject này.")]
    [SerializeField] private Transform bodyVisualPivot;

    [Tooltip("Độ hạ thấp trục Y khi cúi (chỉ áp dụng khi bodyVisualPivot là object con riêng).")]
    [SerializeField] private float crouchDropDistance = 0.2f;

    [Tooltip("Góc cúi người về phía trước khi chuẩn bị nhảy (độ, chỉ áp dụng khi bodyVisualPivot là object con riêng).")]
    [SerializeField] private float crouchPitchAngle = 14f;

    [Tooltip("Hệ số thu chiều cao trục Y khi cúi nếu bodyVisualPivot là chính root GameObject.")]
    [Range(0.5f, 1f)]
    [SerializeField] private float rootCrouchScaleY = 0.86f;

    [Tooltip("Tốc độ nội suy tư thế cúi / đứng thẳng lại bằng code.")]
    [SerializeField] private float poseLerpSpeed = 16f;

    [Tooltip("Thời gian cúi người chuẩn bị trước khi bật vận tốc nhảy (giây).")]
    [SerializeField] private float crouchWindupDuration = 0.12f;

    [Header("Nhảy Bậc Thềm Qua NavMesh")]
    [Tooltip("Khoảng cách dò bậc thềm phía trước khi truy đuổi (mét).")]
    [SerializeField] private float stepCheckDistance = 1.45f;

    [Tooltip("Chiều cao tối thiểu để coi là bậc thềm có thể nhảy lên (mét).")]
    [SerializeField] private float minStepHeight = 0.4f;

    [Tooltip("Chiều cao tối đa của bậc thềm cho phép nhảy lên. Cao hơn mức này quái sẽ đi đường vòng trên NavMesh.")]
    [SerializeField] private float maxStepHeight = 1.35f;

    [Tooltip("Độ dốc tối thiểu của mặt bậc thềm (normal.y) để coi là bề mặt đứng được.")]
    [Range(0.2f, 0.95f)]
    [SerializeField] private float minWalkableNormalY = 0.55f;

    [Header("Lực Nhảy Bậc Thềm & Hồi Chiêu")]
    [Tooltip("Vận tốc nhảy thẳng đứng tối thiểu khi lên bậc thềm (m/s).")]
    [SerializeField] private float stepJumpSpeed = 7.4f;

    [Tooltip("Vận tốc lao ngang tới bậc thềm khi nhảy (m/s).")]
    [SerializeField] private float jumpHorizontalSpeed = 5.8f;

    [Tooltip("Thời gian hồi giữa hai lần nhảy bậc thềm (giây).")]
    [SerializeField] private float jumpCooldown = 1.0f;

    private static readonly RaycastHit[] hitBuffer = new RaycastHit[12];
    private static readonly Collider[] overlapBuffer = new Collider[12];

    private EnemyAIBase ownerAI;
    private Rigidbody rb;
    private NavMeshAgent agent;

    private JumpPhase phase = JumpPhase.None;
    private float phaseTimer;
    private float jumpStartTime;
    private float nextJumpAvailableTime;
    private float queuedVerticalVelocity;
    private Vector3 queuedJumpDirection;
    private bool hasQueuedLaunch;

    private Vector3 initialVisualLocalPos;
    private Quaternion initialVisualLocalRot;
    private Vector3 initialVisualLocalScale;
    private bool hasInitialVisualPose;
    private bool isRootPivot;

    public JumpPhase CurrentPhase => phase;
    public bool IsCrouchingNow => phase == JumpPhase.Crouching;
    public bool IsBusyJumping => phase != JumpPhase.None;

    private void Awake()
    {
        ownerAI = GetComponent<EnemyAIBase>();
        rb = GetComponent<Rigidbody>();
        agent = GetComponent<NavMeshAgent>();

        if (bodyVisualPivot == null)
        {
            bodyVisualPivot = transform;
        }

        isRootPivot = bodyVisualPivot == transform;
        initialVisualLocalPos = bodyVisualPivot.localPosition;
        initialVisualLocalRot = bodyVisualPivot.localRotation;
        initialVisualLocalScale = bodyVisualPivot.localScale;
        hasInitialVisualPose = true;
    }

    private void Update()
    {
        if (ownerAI == null || !ownerAI.enabled)
        {
            CancelJumpAndRestoreAgent();
            UpdateVisualCrouchPose(Time.deltaTime, 0f);
            return;
        }

        if (!ownerAI.HasLandedFromSpawnDrop)
        {
            if (phase != JumpPhase.None)
            {
                CancelJumpAndRestoreAgent();
            }
            UpdateVisualCrouchPose(Time.deltaTime, 0f);
            return;
        }

        bool grounded = ownerAI.IsGroundedOnGroundMask() || HasAnyColliderBelow(0.65f);

        if (phase == JumpPhase.None)
        {
            if (grounded && ownerAI.CanRequestPursuitJump() && Time.time >= nextJumpAvailableTime)
            {
                Vector3 moveDir = ownerAI.DesiredMoveDirectionFlat;
                if (moveDir.sqrMagnitude > 0.01f)
                {
                    EvaluateAndStartStepJump(moveDir.normalized);
                }
            }
        }
        else if (phase == JumpPhase.Crouching)
        {
            if (!ownerAI.CanRequestPursuitJump() || !grounded)
            {
                CancelJumpAndRestoreAgent();
            }
            else
            {
                if (agent != null && agent.enabled && agent.isOnNavMesh)
                {
                    agent.isStopped = true;
                    agent.velocity = Vector3.zero;
                }

                phaseTimer -= Time.deltaTime;
                if (phaseTimer <= 0f)
                {
                    hasQueuedLaunch = true;
                    phase = JumpPhase.Jumping;
                    jumpStartTime = Time.time;
                    phaseTimer = 1.6f;
                }
            }
        }
        else if (phase == JumpPhase.Jumping)
        {
            phaseTimer -= Time.deltaTime;
            bool pastMinAirTime = Time.time - jumpStartTime > 0.16f;
            bool isFallingOrLanded = grounded && (pastMinAirTime || (rb != null && rb.linearVelocity.y <= 0.2f));

            if ((pastMinAirTime && isFallingOrLanded) || phaseTimer <= 0f)
            {
                phase = JumpPhase.None;
                nextJumpAvailableTime = Time.time + Mathf.Max(0.2f, jumpCooldown);
                ownerAI.ReattachAgentToNavMeshSmoothly();
            }
        }

        float crouchAmount = 0f;
        if (phase == JumpPhase.Crouching && grounded)
        {
            float duration = Mathf.Max(0.04f, crouchWindupDuration);
            crouchAmount = Mathf.Clamp01(1f - (phaseTimer / duration));
        }

        UpdateVisualCrouchPose(Time.deltaTime, crouchAmount);
    }

    private void FixedUpdate()
    {
        if (rb == null) return;

        if (hasQueuedLaunch)
        {
            hasQueuedLaunch = false;
            ownerAI.DetachAgentForPhysicsJump();

            Vector3 vel = rb.linearVelocity;
            vel.y = queuedVerticalVelocity;
            vel.x = queuedJumpDirection.x * jumpHorizontalSpeed;
            vel.z = queuedJumpDirection.z * jumpHorizontalSpeed;
            rb.linearVelocity = vel;
            return;
        }

        if (phase == JumpPhase.Crouching)
        {
            Vector3 vel = rb.linearVelocity;
            vel.x = 0f;
            vel.z = 0f;
            rb.linearVelocity = vel;
        }
    }

    private void CancelJumpAndRestoreAgent()
    {
        phase = JumpPhase.None;
        hasQueuedLaunch = false;
        phaseTimer = 0f;
        if (ownerAI != null && ownerAI.HasLandedFromSpawnDrop)
        {
            ownerAI.ReattachAgentToNavMeshSmoothly();
        }
    }

    private bool IsExternalNonTriggerCollider(Collider col)
    {
        if (col == null || col.isTrigger) return false;
        return col.transform.root != transform.root;
    }

    private bool HasAnyColliderBelow(float maxDistance)
    {
        Vector3 rayOrigin = transform.position + Vector3.up * 0.25f;
        int count = Physics.RaycastNonAlloc(rayOrigin, Vector3.down, hitBuffer, maxDistance, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (IsExternalNonTriggerCollider(hitBuffer[i].collider))
            {
                return true;
            }
        }
        return false;
    }

    private bool HasBlockingColliderInSphere(Vector3 center, float radius)
    {
        int count = Physics.OverlapSphereNonAlloc(center, radius, overlapBuffer, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (IsExternalNonTriggerCollider(overlapBuffer[i]))
            {
                return true;
            }
        }
        return false;
    }

    private bool TryFindTopSurfaceAt(Vector3 topDownOrigin, float maxDownDist, out float surfaceY)
    {
        surfaceY = float.NegativeInfinity;
        bool found = false;

        int count = Physics.RaycastNonAlloc(topDownOrigin, Vector3.down, hitBuffer, maxDownDist, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = hitBuffer[i];
            if (!IsExternalNonTriggerCollider(hit.collider)) continue;
            if (hit.normal.y < minWalkableNormalY) continue;

            if (!found || hit.point.y > surfaceY)
            {
                surfaceY = hit.point.y;
                found = true;
            }
        }

        return found;
    }

    private void EvaluateAndStartStepJump(Vector3 dir)
    {
        float maxAllowedHeight = Mathf.Max(minStepHeight + 0.1f, maxStepHeight);
        float checkDist = Mathf.Max(0.4f, stepCheckDistance);
        Vector3 origin = transform.position;

        float sampleStep = 0.15f;
        for (float h = maxAllowedHeight; h >= minStepHeight; h -= sampleStep)
        {
            Vector3 probePos = origin + dir * checkDist + Vector3.up * (h + 0.35f);

            if (!TryFindTopSurfaceAt(probePos, 0.9f, out float stepTopY))
            {
                continue;
            }

            float stepHeight = stepTopY - origin.y;
            if (stepHeight < minStepHeight || stepHeight > maxAllowedHeight)
            {
                continue;
            }

            Vector3 standCheckPos = new Vector3(probePos.x, stepTopY + 0.65f, probePos.z);
            if (HasBlockingColliderInSphere(standCheckPos, 0.32f))
            {
                continue;
            }

            Vector3 highWallCheck = origin + dir * (checkDist * 0.85f) + Vector3.up * (maxAllowedHeight + 0.25f);
            if (HasBlockingColliderInSphere(highWallCheck, 0.28f))
            {
                continue;
            }

            if (!NavMesh.SamplePosition(new Vector3(probePos.x, stepTopY, probePos.z), out _, 1.25f, NavMesh.AllAreas))
            {
                continue;
            }

            float requiredUp = Mathf.Sqrt(Mathf.Max(2f, 2f * Mathf.Abs(Physics.gravity.y) * (stepHeight + 0.3f)));
            queuedVerticalVelocity = Mathf.Max(stepJumpSpeed, requiredUp);
            queuedJumpDirection = dir;
            phase = JumpPhase.Crouching;
            phaseTimer = Mathf.Max(0.04f, crouchWindupDuration);
            hasQueuedLaunch = false;
            return;
        }
    }

    private void UpdateVisualCrouchPose(float dt, float crouchAmount)
    {
        if (bodyVisualPivot == null || !hasInitialVisualPose || dt <= 0f) return;

        float t = 1f - Mathf.Exp(-Mathf.Max(1f, poseLerpSpeed) * dt);

        if (isRootPivot)
        {
            float scaleY = Mathf.Lerp(1f, rootCrouchScaleY, crouchAmount);
            Vector3 targetScale = new Vector3(initialVisualLocalScale.x, initialVisualLocalScale.y * scaleY, initialVisualLocalScale.z);
            bodyVisualPivot.localScale = Vector3.Lerp(bodyVisualPivot.localScale, targetScale, t);
            return;
        }

        Vector3 targetPos = initialVisualLocalPos - Vector3.up * (crouchDropDistance * crouchAmount);
        Quaternion targetRot = initialVisualLocalRot * Quaternion.Euler(crouchPitchAngle * crouchAmount, 0f, 0f);

        bodyVisualPivot.localPosition = Vector3.Lerp(bodyVisualPivot.localPosition, targetPos, t);
        bodyVisualPivot.localRotation = Quaternion.Slerp(bodyVisualPivot.localRotation, targetRot, t);
    }
}