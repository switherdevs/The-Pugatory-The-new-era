using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(NavMeshAgent))]
public abstract class EnemyAIBase : MonoBehaviour
{
    public enum EnemyState
    {
        Patrol,
        Idle,
        Chase,
        Attack
    }

    [Header("Target & Vision")]
    [Tooltip("Tag của đối tượng Player để quái nhận diện mục tiêu.")]
    public string playerTag = "Player";

    [Tooltip("Điểm gốc xoay vùng nhìn của quái (ví dụ đầu hoặc mắt). Nếu để trống sẽ lấy chính GameObject này.")]
    [SerializeField] protected GameObject visionPivot;

    [Tooltip("Bán kính tầm nhìn tối đa của quái (mét).")]
    [SerializeField] protected float viewRadius = 15f;

    [Tooltip("Góc quét tầm nhìn theo chiều ngang của quái (độ, tối đa 360).")]
    [Range(0f, 360f)]
    [SerializeField] protected float viewAngle = 110f;

    [Tooltip("Tốc độ xoay vùng nhìn hướng về phía Player.")]
    [SerializeField] protected float visionRotateSpeed = 8f;

    [Tooltip("Tốc độ xoay thân quái theo hướng di chuyển hoặc hướng mục tiêu.")]
    [SerializeField] protected float bodyRotateSpeed = 8f;

    [Header("Obstacle, Ground & Allies")]
    [Tooltip("Tag của tường hoặc vật cản để nhận diện chướng ngại vật khi quét.")]
    [TagSelector]
    public string wallTag = "Wall";

    [Tooltip("LayerMask của mặt đất để kiểm tra chạm đất và rơi xuống NavMesh.")]
    [SerializeField] protected LayerMask groundLayerMask;

    [Tooltip("LayerMask của đồng đội quái để tách/né nhau, không chen lấn hoặc kẹt vào nhau.")]
    [SerializeField] protected LayerMask enemyLayerMask;

    [Tooltip("LayerMask các vật cản đứng/tường chặn tầm nhìn. KHÔNG tick Ground Layer vào đây.")]
    [SerializeField] protected LayerMask obstacleMask;

    [Tooltip("Khoảng cách quét phía trước để phát hiện tường/vật cản (mét).")]
    [SerializeField] protected float wallDetectDistance = 2.5f;

    [Tooltip("Bán kính quét các quái đồng đội xung quanh để tách hướng di chuyển.")]
    [SerializeField] protected float allyAvoidRadius = 1.6f;

    [Tooltip("Lực đẩy nhẹ bổ sung khi có đồng đội đứng sát trên NavMesh.")]
    [SerializeField] protected float allyAvoidForce = 1.5f;

    [Header("NavMesh & Spawn Drop Settings")]
    [Tooltip("Bán kính tối đa tìm điểm NavMesh gần nhất khi rơi đáp đất hoặc khi tiếp đất sau cú nhảy.")]
    [SerializeField] protected float navSnapSearchRadius = 3.5f;

    [Tooltip("Thời gian tối đa chờ rơi lúc mới vào game trước khi tự bật/snap lên NavMesh (giây).")]
    [SerializeField] protected float maxSpawnDropWaitTime = 1.0f;

    [Tooltip("Gia tốc di chuyển của NavMeshAgent (m/s²).")]
    [SerializeField] protected float agentAcceleration = 28f;

    [Tooltip("Tốc độ xoay tối đa của NavMeshAgent (độ/giây).")]
    [SerializeField] protected float agentAngularSpeed = 480f;

    [Tooltip("Mức độ tránh vật cản/đồng đội của NavMeshAgent.")]
    [SerializeField] protected ObstacleAvoidanceType avoidanceQuality = ObstacleAvoidanceType.HighQualityObstacleAvoidance;

    [Header("Movement & Spacing")]
    [Tooltip("Tốc độ di chuyển cơ bản của quái (m/s).")]
    [SerializeField] protected float moveSpeed = 4f;

    [Tooltip("Hệ số nhân tốc độ khi truy đuổi (Chase).")]
    [SerializeField] protected float chaseSpeedMultiplier = 1.25f;

    [Tooltip("Hệ số nhân tốc độ khi tuần tra hoặc đi tìm kiếm sau khi mất dấu.")]
    [SerializeField] protected float patrolSpeedMultiplier = 0.75f;

    [Tooltip("Khoảng cách lý tưởng quái muốn giữ với Player khi giao chiến.")]
    [SerializeField] protected float preferredDistance = 8f;

    [Tooltip("Vùng dung sai quanh khoảng cách lý tưởng để quái đứng giữ vị trí ổn định.")]
    [SerializeField] protected float distanceTolerance = 1.5f;

    [Header("Patrol, Idle & Search Settings")]
    [Tooltip("Bán kính tuần tra ngẫu nhiên quanh điểm gốc của quái (mét).")]
    [SerializeField] protected float patrolRadius = 8f;

    [Tooltip("Khoảng cách coi như quái đã tới điểm tuần tra hoặc điểm tìm kiếm (mét).")]
    [SerializeField] protected float waypointReachDistance = 1.2f;

    [Tooltip("Thời gian đứng Idle sau khi hoàn thành một chặng tuần tra trước khi tuần tra tiếp (giây).")]
    [SerializeField] protected float idleAfterPatrolDuration = 3f;

    [Tooltip("Thời gian đi tìm kiếm quanh vị trí cuối của Player sau khi mất dấu trước khi quay về tuần tra (giây).")]
    [SerializeField] protected float searchAfterLostDuration = 5f;

    [Tooltip("Chu kỳ đổi điểm đi tìm ngẫu nhiên khi đang tìm kiếm sau khi mất dấu (giây).")]
    [SerializeField] protected float searchMoveInterval = 1.25f;

    [Tooltip("Bán kính tìm kiếm xung quanh vị trí cuối cùng nhìn thấy Player (mét).")]
    [SerializeField] protected float searchRadius = 4.5f;

    [Header("Gizmos Settings")]
    [Tooltip("Bật/tắt vẽ Gizmos tầm nhìn, vùng tuần tra và khoảng cách giữ mục tiêu trong Scene.")]
    [SerializeField] protected bool showGizmos = true;

    [Tooltip("Màu vẽ vùng nhìn của quái.")]
    [SerializeField] protected Color visionColor = new Color(1f, 0.85f, 0.1f, 0.9f);

    [Tooltip("Màu vẽ tia quét tầm nhìn/vật cản.")]
    [SerializeField] protected Color wallScanColor = new Color(0.2f, 0.85f, 1f, 0.9f);

    [Tooltip("Màu vẽ vòng khoảng cách lý tưởng giữ với mục tiêu.")]
    [SerializeField] protected Color preferredRangeColor = new Color(0.25f, 1f, 0.45f, 0.75f);

    [Tooltip("Màu vẽ vòng bán kính tuần tra.")]
    [SerializeField] protected Color patrolRangeColor = new Color(0.45f, 0.75f, 1f, 0.65f);

    [Tooltip("Màu vẽ vùng quét né đồng đội.")]
    [SerializeField] protected Color navSafetyColor = new Color(1f, 0.55f, 0.15f, 0.85f);

    protected Rigidbody rb;
    protected NavMeshAgent agent;
    protected Transform playerTransform;
    protected bool isPlayerInSight;
    protected EnemyState currentState = EnemyState.Patrol;

    private EnemyAlarmSystem alarmSystem;
    private EnemyJumpMover jumpMover;
    private EnemyWallPathFinder wallPathFinder;
    private float stateTimer;
    private float searchRepickTimer;
    private float spawnElapsedTimer;
    private Vector3 patrolAnchorPos;
    private bool hasPatrolAnchor;
    private Vector3 currentPatrolDest;
    private Vector3 lastKnownPlayerPos;
    private bool hasLastKnownPlayerPos;
    private Vector3 currentSearchDest;
    private bool hasPatrolDest;
    private bool isSearchingAfterLost;
    private Vector3 desiredMoveDirectionFlat;
    private bool hasLandedFromSpawnDrop;
    private bool manualAgentSuspendedForJump;
    private readonly Collider[] allyBuffer = new Collider[8];
    private readonly RaycastHit[] groundProbeHits = new RaycastHit[8];

    private float externalSpeedMultiplier = 1f;
    private bool isStunned;

    private bool hasAlertDestination;
    private Vector3 alertDestination;
    private float alertHoldTimer;
    private bool alertUseChaseSpeed;

    private float woundedHoldTimer;

    public EnemyState CurrentState => currentState;
    public Transform PlayerTransform => playerTransform;
    public LayerMask GroundLayerMask => groundLayerMask;
    public LayerMask EnemyLayerMask => enemyLayerMask;
    public Vector3 DesiredMoveDirectionFlat => desiredMoveDirectionFlat;
    public bool HasLandedFromSpawnDrop => hasLandedFromSpawnDrop;
    public bool IsInPursuitState => currentState == EnemyState.Chase || currentState == EnemyState.Attack;

    private static bool IsValidWorldPoint(Vector3 p)
    {
        return !(float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z) ||
                 float.IsInfinity(p.x) || float.IsInfinity(p.y) || float.IsInfinity(p.z));
    }

    public int GetEffectiveObstacleMask()
    {
        return obstacleMask.value & ~groundLayerMask.value;
    }

    public bool IsGroundedOnGroundMask()
    {
        return IsGrounded();
    }

    public bool CanRequestPursuitJump()
    {
        if (!enabled || isStunned || !hasLandedFromSpawnDrop) return false;
        if (currentState != EnemyState.Chase) return false;
        if (playerTransform == null) return false;
        return IsGrounded();
    }

    public void DetachAgentForPhysicsJump()
    {
        manualAgentSuspendedForJump = true;
        if (agent != null && agent.enabled)
        {
            agent.isStopped = true;
            agent.enabled = false;
        }
        if (rb != null)
        {
            rb.isKinematic = false;
            rb.useGravity = true;
        }
    }

    public void ReattachAgentToNavMeshSmoothly()
    {
        manualAgentSuspendedForJump = false;
        if (!hasLandedFromSpawnDrop || agent == null) return;

        float searchRadius = Mathf.Max(1.5f, navSnapSearchRadius);
        if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, searchRadius, NavMesh.AllAreas) &&
            IsValidWorldPoint(hit.position))
        {
            if (rb != null)
            {
                rb.linearVelocity = Vector3.zero;
                rb.isKinematic = true;
                rb.useGravity = false;
            }
            ConfigureAgentDefaults();
            agent.enabled = true;
            agent.Warp(hit.position);
            agent.isStopped = false;
        }
    }

    private void PrepareSpawnGravityDrop()
    {
        hasLandedFromSpawnDrop = false;
        spawnElapsedTimer = 0f;

        if (agent != null)
        {
            if (agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
            }
            agent.enabled = false;
        }

        if (rb != null)
        {
            rb.isKinematic = false;
            rb.useGravity = true;
        }
    }

    private Vector3 GetSafeSearchAnchor()
    {
        if (hasLastKnownPlayerPos && IsValidWorldPoint(lastKnownPlayerPos))
        {
            return lastKnownPlayerPos;
        }
        if (IsValidWorldPoint(transform.position))
        {
            return transform.position;
        }
        if (hasPatrolAnchor && IsValidWorldPoint(patrolAnchorPos))
        {
            return patrolAnchorPos;
        }
        return transform.position;
    }

    private bool HasSolidSurfaceBelow(float maxDist)
    {
        Vector3 checkPos = transform.position + Vector3.up * 0.25f;
        if (groundLayerMask.value != 0 &&
            Physics.Raycast(checkPos, Vector3.down, maxDist, groundLayerMask.value, QueryTriggerInteraction.Ignore))
        {
            return true;
        }

        int hitCount = Physics.RaycastNonAlloc(checkPos, Vector3.down, groundProbeHits, maxDist, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hitCount; i++)
        {
            Collider col = groundProbeHits[i].collider;
            if (col == null || col.isTrigger) continue;
            if (col.transform.root == transform.root) continue;
            return true;
        }

        return false;
    }

    private bool IsGrounded()
    {
        if (HasSolidSurfaceBelow(0.65f))
        {
            return true;
        }
        return agent != null && agent.enabled && agent.isOnNavMesh;
    }

    private void ConfigureAgentDefaults()
    {
        if (agent == null) return;
        agent.updatePosition = true;
        agent.updateRotation = false;
        agent.acceleration = Mathf.Max(4f, agentAcceleration);
        agent.angularSpeed = Mathf.Max(90f, agentAngularSpeed);
        agent.obstacleAvoidanceType = avoidanceQuality;
        agent.stoppingDistance = Mathf.Max(0.1f, waypointReachDistance * 0.5f);
    }

    private void UpdateSpawnDropAndNavMeshActivation()
    {
        spawnElapsedTimer += Time.deltaTime;

        if (hasLandedFromSpawnDrop)
        {
            if (!manualAgentSuspendedForJump && agent != null && !agent.enabled && IsGrounded())
            {
                ReattachAgentToNavMeshSmoothly();
            }
            return;
        }

        if (agent != null && agent.enabled)
        {
            agent.enabled = false;
        }
        if (rb != null && (rb.isKinematic || !rb.useGravity))
        {
            rb.isKinematic = false;
            rb.useGravity = true;
        }

        bool touchedGround = HasSolidSurfaceBelow(0.65f);
        bool timedOutNearNavMesh = spawnElapsedTimer >= Mathf.Max(0.25f, maxSpawnDropWaitTime);

        if (touchedGround || timedOutNearNavMesh)
        {
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit navHit, Mathf.Max(2.0f, navSnapSearchRadius), NavMesh.AllAreas) &&
                IsValidWorldPoint(navHit.position))
            {
                hasLandedFromSpawnDrop = true;
                if (!hasPatrolAnchor)
                {
                    patrolAnchorPos = navHit.position;
                    hasPatrolAnchor = true;
                }
                ReattachAgentToNavMeshSmoothly();
                PickNextPatrolDestination();
                return;
            }
        }
    }

    private void StopNavAgentMovement()
    {
        desiredMoveDirectionFlat = Vector3.zero;
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
        }
    }

    private void DriveAgentToward(Vector3 worldTargetPos, float speed)
    {
        if (!IsValidWorldPoint(worldTargetPos)) return;

        float finalSpeed = Mathf.Max(0f, speed) * externalSpeedMultiplier;

        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            Vector3 dest = worldTargetPos;
            if (NavMesh.SamplePosition(worldTargetPos, out NavMeshHit hit, 2.5f, NavMesh.AllAreas) && IsValidWorldPoint(hit.position))
            {
                dest = hit.position;
            }

            agent.isStopped = false;
            agent.speed = finalSpeed;
            agent.acceleration = Mathf.Max(4f, agentAcceleration);
            agent.angularSpeed = Mathf.Max(90f, agentAngularSpeed);
            agent.SetDestination(dest);

            Vector3 steerDir = agent.desiredVelocity;
            steerDir.y = 0f;
            if (steerDir.sqrMagnitude < 0.0025f && agent.hasPath && agent.path.corners.Length >= 2)
            {
                Vector3 cornerDelta = agent.path.corners[1] - transform.position;
                cornerDelta.y = 0f;
                if (cornerDelta.sqrMagnitude > 0.01f)
                {
                    steerDir = cornerDelta;
                }
            }
            if (steerDir.sqrMagnitude < 0.0025f)
            {
                Vector3 directDelta = dest - transform.position;
                directDelta.y = 0f;
                if (directDelta.sqrMagnitude > 0.01f)
                {
                    steerDir = directDelta;
                }
            }

            if (steerDir.sqrMagnitude > 0.0001f)
            {
                steerDir = ApplyAllySeparationOnNavMesh(steerDir.normalized);
                desiredMoveDirectionFlat = steerDir;
                Quaternion bodyRot = Quaternion.LookRotation(steerDir);
                transform.rotation = Quaternion.Slerp(transform.rotation, bodyRot, bodyRotateSpeed * Time.deltaTime);
            }
            return;
        }

        Vector3 fallbackDelta = worldTargetPos - transform.position;
        fallbackDelta.y = 0f;
        if (fallbackDelta.sqrMagnitude > 0.001f)
        {
            Vector3 flatDir = fallbackDelta.normalized;
            desiredMoveDirectionFlat = flatDir;
            Quaternion bodyRot = Quaternion.LookRotation(flatDir);
            transform.rotation = Quaternion.Slerp(transform.rotation, bodyRot, bodyRotateSpeed * Time.deltaTime);
            if (rb != null && !rb.isKinematic)
            {
                Vector3 vel = rb.linearVelocity;
                vel.x = flatDir.x * finalSpeed;
                vel.z = flatDir.z * finalSpeed;
                rb.linearVelocity = vel;
            }
        }
    }

    private Vector3 ApplyAllySeparationOnNavMesh(Vector3 moveDir)
    {
        if (allyAvoidRadius <= 0.01f || allyAvoidForce <= 0.001f || enemyLayerMask.value == 0) return moveDir;

        int count = Physics.OverlapSphereNonAlloc(transform.position, allyAvoidRadius, allyBuffer, enemyLayerMask.value, QueryTriggerInteraction.Ignore);
        Vector3 push = Vector3.zero;

        for (int i = 0; i < count; i++)
        {
            Collider col = allyBuffer[i];
            if (col == null || col.transform.root == transform.root) continue;

            Vector3 away = transform.position - col.transform.position;
            away.y = 0f;
            float dist = away.magnitude;
            if (dist > 0.0001f && dist < allyAvoidRadius)
            {
                push += away.normalized * (1f - dist / allyAvoidRadius);
            }
        }

        if (push.sqrMagnitude > 0.0001f)
        {
            Vector3 combined = moveDir + push.normalized * (allyAvoidForce * 0.25f);
            if (combined.sqrMagnitude > 0.0001f)
            {
                return combined.normalized;
            }
        }

        return moveDir;
    }

    public void SetExternalSpeedMultiplier(float multiplier)
    {
        externalSpeedMultiplier = Mathf.Clamp(multiplier, 0.05f, 2f);
    }

    public void SetStunState(bool stunned)
    {
        isStunned = stunned;
        if (isStunned)
        {
            StopNavAgentMovement();
        }
    }

    public void HoldPositionForWounded(float duration)
    {
        if (IsInPursuitState) return;
        woundedHoldTimer = Mathf.Max(woundedHoldTimer, Mathf.Max(0.1f, duration));
        hasAlertDestination = false;
        alertHoldTimer = 0f;
        SwitchState(EnemyState.Idle);
    }

    public void InvestigateAlertLocation(Vector3 worldPos, float holdAtDestinationDuration, bool chaseSpeed = true)
    {
        if (IsInPursuitState || !IsValidWorldPoint(worldPos)) return;

        woundedHoldTimer = 0f;
        alertDestination = worldPos;
        hasAlertDestination = true;
        alertHoldTimer = Mathf.Max(0f, holdAtDestinationDuration);
        alertUseChaseSpeed = chaseSpeed;
        isSearchingAfterLost = false;
        SwitchState(EnemyState.Patrol);
    }

    public virtual void SetTarget(Transform target)
    {
        if (target == null || !IsValidWorldPoint(target.position)) return;
        playerTransform = target;
        lastKnownPlayerPos = target.position;
        hasLastKnownPlayerPos = true;
        isSearchingAfterLost = false;
        hasAlertDestination = false;
        alertHoldTimer = 0f;
        woundedHoldTimer = 0f;
        SwitchState(EnemyState.Chase);
    }

    protected virtual void Awake()
    {
        rb = GetComponent<Rigidbody>();
        agent = GetComponent<NavMeshAgent>();

        alarmSystem = GetComponent<EnemyAlarmSystem>();
        if (alarmSystem == null)
        {
            alarmSystem = GetComponentInParent<EnemyAlarmSystem>();
        }

        jumpMover = GetComponent<EnemyJumpMover>();
        if (jumpMover == null)
        {
            jumpMover = GetComponentInParent<EnemyJumpMover>();
        }

        wallPathFinder = GetComponent<EnemyWallPathFinder>();
        if (wallPathFinder == null)
        {
            wallPathFinder = GetComponentInParent<EnemyWallPathFinder>();
        }

        if (visionPivot == null) visionPivot = gameObject;
        ConfigureAgentDefaults();
        PrepareSpawnGravityDrop();

        if (IsValidWorldPoint(transform.position))
        {
            patrolAnchorPos = transform.position;
            hasPatrolAnchor = true;
        }
    }

    protected virtual void Start()
    {
        if (playerTransform == null && !string.IsNullOrEmpty(playerTag))
        {
            GameObject playerObj = GameObject.FindGameObjectWithTag(playerTag);
            if (playerObj != null && IsValidWorldPoint(playerObj.transform.position))
            {
                playerTransform = playerObj.transform;
                lastKnownPlayerPos = playerTransform.position;
                hasLastKnownPlayerPos = true;
            }
        }

        PrepareSpawnGravityDrop();
        currentState = EnemyState.Patrol;
        PickNextPatrolDestination();
    }

    protected virtual void Update()
    {
        UpdateSpawnDropAndNavMeshActivation();

        if (isStunned || !hasLandedFromSpawnDrop)
        {
            desiredMoveDirectionFlat = Vector3.zero;
            return;
        }

        if (jumpMover != null && jumpMover.IsBusyJumping)
        {
            return;
        }

        bool canSeePlayer = playerTransform != null && IsValidWorldPoint(playerTransform.position) && CheckVision();
        isPlayerInSight = canSeePlayer;

        if (canSeePlayer)
        {
            bool wasNotPursuing = !IsInPursuitState;

            lastKnownPlayerPos = playerTransform.position;
            hasLastKnownPlayerPos = true;
            isSearchingAfterLost = false;
            hasAlertDestination = false;
            alertHoldTimer = 0f;
            woundedHoldTimer = 0f;

            if (currentState == EnemyState.Patrol || currentState == EnemyState.Idle)
            {
                SwitchState(EnemyState.Chase);
            }

            if (wasNotPursuing && alarmSystem != null)
            {
                alarmSystem.TriggerPlayerSpottedAlert(playerTransform);
            }
        }
        else if (currentState == EnemyState.Chase || currentState == EnemyState.Attack)
        {
            if (!isSearchingAfterLost)
            {
                isSearchingAfterLost = true;
                stateTimer = Mathf.Max(0.1f, searchAfterLostDuration);
                searchRepickTimer = 0f;
                Vector3 searchCenter = GetSafeSearchAnchor();
                currentSearchDest = GetRandomPointAround(searchCenter, searchRadius, searchCenter);
                currentState = EnemyState.Chase;
            }
        }

        switch (currentState)
        {
            case EnemyState.Patrol:
                UpdatePatrolState();
                break;

            case EnemyState.Idle:
                UpdateIdleState();
                break;

            case EnemyState.Chase:
                UpdateChaseState(canSeePlayer);
                break;

            case EnemyState.Attack:
                UpdateAttackState(canSeePlayer);
                break;
        }
    }

    protected virtual void FixedUpdate()
    {
    }

    protected void SwitchState(EnemyState nextState)
    {
        if (currentState == nextState) return;
        currentState = nextState;

        if (nextState == EnemyState.Idle)
        {
            StopNavAgentMovement();
            stateTimer = Mathf.Max(0.1f, idleAfterPatrolDuration);
            hasPatrolDest = false;
        }
        else if (nextState == EnemyState.Patrol)
        {
            isSearchingAfterLost = false;
            if (!hasAlertDestination)
            {
                PickNextPatrolDestination();
            }
        }
    }

    private void UpdatePatrolState()
    {
        if (hasAlertDestination && IsValidWorldPoint(alertDestination))
        {
            Vector3 toAlert = alertDestination - transform.position;
            toAlert.y = 0f;

            if (toAlert.magnitude <= waypointReachDistance)
            {
                StopNavAgentMovement();
                if (alertHoldTimer > 0f)
                {
                    alertHoldTimer -= Time.deltaTime;
                    return;
                }

                hasAlertDestination = false;
                SwitchState(EnemyState.Idle);
                return;
            }

            float spd = alertUseChaseSpeed ? moveSpeed * chaseSpeedMultiplier : moveSpeed * patrolSpeedMultiplier;
            Vector3 alertTarget = wallPathFinder != null && wallPathFinder.IsTestEnabled
                ? wallPathFinder.GetSmoothPatrolDestination(alertDestination)
                : alertDestination;
            DriveAgentToward(alertTarget, spd);
            return;
        }

        if (!hasPatrolDest || !IsValidWorldPoint(currentPatrolDest))
        {
            PickNextPatrolDestination();
        }

        Vector3 toDest = currentPatrolDest - transform.position;
        toDest.y = 0f;

        if (toDest.magnitude <= waypointReachDistance)
        {
            StopNavAgentMovement();
            SwitchState(EnemyState.Idle);
            return;
        }

        Vector3 patrolTarget = wallPathFinder != null && wallPathFinder.IsTestEnabled
            ? wallPathFinder.GetSmoothPatrolDestination(currentPatrolDest)
            : currentPatrolDest;
        DriveAgentToward(patrolTarget, moveSpeed * patrolSpeedMultiplier);
    }

    private void UpdateIdleState()
    {
        StopNavAgentMovement();

        if (woundedHoldTimer > 0f)
        {
            woundedHoldTimer -= Time.deltaTime;
            if (woundedHoldTimer <= 0f)
            {
                woundedHoldTimer = 0f;
                SwitchState(EnemyState.Patrol);
            }
            return;
        }

        stateTimer -= Time.deltaTime;
        if (stateTimer <= 0f)
        {
            SwitchState(EnemyState.Patrol);
        }
    }

    private void UpdateChaseState(bool canSeePlayer)
    {
        if (wallPathFinder != null && wallPathFinder.IsTestEnabled && wallPathFinder.TryDropDownTowardPlayerBelow())
        {
            return;
        }

        if (canSeePlayer && playerTransform != null)
        {
            RotateVisionToTarget(playerTransform.position);

            if (IsInAttackRange())
            {
                StopNavAgentMovement();
                SwitchState(EnemyState.Attack);
                HandleCombatInAttackRange();
                return;
            }

            if (wallPathFinder != null && wallPathFinder.IsTestEnabled &&
                wallPathFinder.TryGetChaseDestination(out Vector3 chaseTarget, out bool holdStill))
            {
                if (holdStill)
                {
                    StopNavAgentMovement();
                    return;
                }
                DriveAgentToward(chaseTarget, moveSpeed * chaseSpeedMultiplier);
                return;
            }

            DriveAgentToward(playerTransform.position, moveSpeed * chaseSpeedMultiplier);
            return;
        }

        stateTimer -= Time.deltaTime;
        if (stateTimer <= 0f)
        {
            isSearchingAfterLost = false;
            SwitchState(EnemyState.Patrol);
            return;
        }

        searchRepickTimer -= Time.deltaTime;
        Vector3 searchCenter = GetSafeSearchAnchor();
        Vector3 toSearch = currentSearchDest - transform.position;
        toSearch.y = 0f;

        if (!IsValidWorldPoint(currentSearchDest) || toSearch.magnitude <= waypointReachDistance || searchRepickTimer <= 0f)
        {
            currentSearchDest = GetRandomPointAround(searchCenter, searchRadius, searchCenter);
            searchRepickTimer = Mathf.Max(0.4f, searchMoveInterval);
            toSearch = currentSearchDest - transform.position;
            toSearch.y = 0f;
        }

        if (toSearch.sqrMagnitude > 0.01f)
        {
            Vector3 searchTarget = wallPathFinder != null && wallPathFinder.IsTestEnabled
                ? wallPathFinder.GetSmoothPatrolDestination(currentSearchDest)
                : currentSearchDest;
            DriveAgentToward(searchTarget, moveSpeed * patrolSpeedMultiplier);
        }
        else
        {
            StopNavAgentMovement();
        }
    }

    private void UpdateAttackState(bool canSeePlayer)
    {
        if (!canSeePlayer || playerTransform == null)
        {
            SwitchState(EnemyState.Chase);
            return;
        }

        RotateVisionToTarget(playerTransform.position);

        if (!IsInAttackRange())
        {
            SwitchState(EnemyState.Chase);
            return;
        }

        HandleCombatInAttackRange();
    }

    private void PickNextPatrolDestination()
    {
        Vector3 anchor = hasPatrolAnchor && IsValidWorldPoint(patrolAnchorPos) ? patrolAnchorPos : transform.position;
        currentPatrolDest = GetRandomPointAround(anchor, patrolRadius, anchor);
        hasPatrolDest = true;
    }

    private static Vector3 GetRandomPointAround(Vector3 center, float radius, Vector3 fallbackPos)
    {
        Vector3 safeCenter = IsValidWorldPoint(center) ? center : (IsValidWorldPoint(fallbackPos) ? fallbackPos : center);
        float r = Mathf.Max(0.5f, radius);
        for (int attempt = 0; attempt < 8; attempt++)
        {
            Vector2 offset = Random.insideUnitCircle * r;
            Vector3 candidate = new Vector3(safeCenter.x + offset.x, safeCenter.y, safeCenter.z + offset.y);
            if (IsValidWorldPoint(candidate))
            {
                if (NavMesh.SamplePosition(candidate, out NavMeshHit navHit, 2.0f, NavMesh.AllAreas) && IsValidWorldPoint(navHit.position))
                {
                    return navHit.position;
                }
                return candidate;
            }
        }
        return safeCenter;
    }

    protected void MoveAlongHorizontalDirection(Vector3 dir, float speed, bool allowChaseNavJump = false)
    {
        Vector3 flatDir = new Vector3(dir.x, 0f, dir.z);
        if (flatDir.sqrMagnitude < 0.0001f) return;
        flatDir.Normalize();
        desiredMoveDirectionFlat = flatDir;

        Quaternion bodyRot = Quaternion.LookRotation(flatDir);
        transform.rotation = Quaternion.Slerp(transform.rotation, bodyRot, bodyRotateSpeed * Time.deltaTime);

        Vector3 targetPt = transform.position + flatDir * Mathf.Max(1.5f, waypointReachDistance * 1.5f);
        DriveAgentToward(targetPt, speed);
    }

    protected void MoveCombatSpacing(bool strictHoldPositionInBand, bool allowChaseOutward = false)
    {
        if (playerTransform == null || !IsValidWorldPoint(playerTransform.position)) return;

        Vector3 toPlayer = playerTransform.position - transform.position;
        toPlayer.y = 0f;
        float currentDist = toPlayer.magnitude;
        if (currentDist < 0.001f) return;

        Vector3 dirToPlayer = toPlayer / currentDist;
        Quaternion bodyRot = Quaternion.LookRotation(dirToPlayer);
        transform.rotation = Quaternion.Slerp(transform.rotation, bodyRot, bodyRotateSpeed * Time.deltaTime);

        float minBand = Mathf.Max(0.5f, preferredDistance - distanceTolerance);
        float maxBand = preferredDistance + distanceTolerance;

        if (strictHoldPositionInBand && currentDist >= minBand && currentDist <= maxBand)
        {
            StopNavAgentMovement();
            return;
        }

        Vector3 desiredTarget = Vector3.zero;
        bool shouldMove = false;

        if (currentDist < minBand)
        {
            desiredTarget = transform.position - dirToPlayer * Mathf.Max(1.5f, minBand - currentDist + 0.5f);
            shouldMove = true;
        }
        else if (currentDist > maxBand && (!strictHoldPositionInBand || allowChaseOutward))
        {
            desiredTarget = playerTransform.position;
            shouldMove = true;
        }

        if (shouldMove)
        {
            DriveAgentToward(desiredTarget, moveSpeed);
        }
        else
        {
            StopNavAgentMovement();
        }
    }

    protected void MoveWithSpacingAndAvoidance()
    {
        MoveCombatSpacing(strictHoldPositionInBand: false, allowChaseOutward: true);
    }

    private bool CheckVision()
    {
        if (playerTransform == null) return false;

        Transform pivotTf = visionPivot != null ? visionPivot.transform : transform;
        Vector3 dirToPlayer = playerTransform.position - pivotTf.position;
        float distToPlayer = dirToPlayer.magnitude;

        if (distToPlayer > viewRadius || distToPlayer < 0.001f)
        {
            return false;
        }

        Vector3 flatDir = new Vector3(dirToPlayer.x, 0f, dirToPlayer.z).normalized;
        Vector3 flatForward = new Vector3(pivotTf.forward.x, 0f, pivotTf.forward.z).normalized;

        if (Vector3.Angle(flatForward, flatDir) <= viewAngle * 0.5f)
        {
            int effectiveObstacleMask = GetEffectiveObstacleMask();
            if (effectiveObstacleMask == 0) return true;

            if (!Physics.Raycast(pivotTf.position, dirToPlayer / distToPlayer, out RaycastHit hit, distToPlayer, effectiveObstacleMask, QueryTriggerInteraction.Ignore))
            {
                return true;
            }
            if ((!string.IsNullOrEmpty(playerTag) && hit.collider.CompareTag(playerTag)) || hit.collider.transform.root == playerTransform.root)
            {
                return true;
            }
        }

        return false;
    }

    private void RotateVisionToTarget(Vector3 worldTargetPos)
    {
        Transform pivotTf = visionPivot != null ? visionPivot.transform : transform;
        Vector3 dir = worldTargetPos - pivotTf.position;
        if (dir.sqrMagnitude < 0.001f) return;

        Quaternion targetRot = Quaternion.LookRotation(dir);
        pivotTf.rotation = Quaternion.Slerp(pivotTf.rotation, targetRot, visionRotateSpeed * Time.deltaTime);
    }

    protected abstract bool IsInAttackRange();
    protected abstract void HandleCombatInAttackRange();

    protected virtual void OnDrawGizmosSelected()
    {
        if (!showGizmos) return;

        Transform pivotTf = visionPivot != null ? visionPivot.transform : transform;
        Vector3 origin = pivotTf.position;

        Gizmos.color = visionColor;
        Gizmos.DrawWireSphere(origin, viewRadius);

        float halfAngle = viewAngle * 0.5f;
        Vector3 leftDir = Quaternion.Euler(0f, -halfAngle, 0f) * pivotTf.forward;
        Vector3 rightDir = Quaternion.Euler(0f, halfAngle, 0f) * pivotTf.forward;
        Gizmos.DrawRay(origin, leftDir.normalized * viewRadius);
        Gizmos.DrawRay(origin, rightDir.normalized * viewRadius);

        int segments = 24;
        Vector3 prevPt = origin + leftDir.normalized * viewRadius;
        for (int i = 1; i <= segments; i++)
        {
            float t = (float)i / segments;
            float angle = Mathf.Lerp(-halfAngle, halfAngle, t);
            Vector3 dir = Quaternion.Euler(0f, angle, 0f) * pivotTf.forward;
            Vector3 nextPt = origin + dir.normalized * viewRadius;
            Gizmos.DrawLine(prevPt, nextPt);
            prevPt = nextPt;
        }

        Gizmos.color = wallScanColor;
        Gizmos.DrawRay(transform.position + Vector3.up * 1.0f, transform.forward * wallDetectDistance);

        Gizmos.color = preferredRangeColor;
        DrawHorizontalCircle(transform.position, preferredDistance, 32);

        Gizmos.color = patrolRangeColor;
        Vector3 pCenter = Application.isPlaying && hasPatrolAnchor ? patrolAnchorPos : transform.position;
        DrawHorizontalCircle(pCenter, patrolRadius, 32);

        Gizmos.color = navSafetyColor;
        DrawHorizontalCircle(transform.position, allyAvoidRadius, 24);
    }

    protected static void DrawHorizontalCircle(Vector3 center, float radius, int segments)
    {
        if (radius <= 0f) return;
        float step = (Mathf.PI * 2f) / Mathf.Max(8, segments);
        Vector3 prev = center + new Vector3(radius, 0f, 0f);
        for (int i = 1; i <= segments; i++)
        {
            float a = step * i;
            Vector3 next = center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }
}