using UnityEngine;
using UnityEngine.AI;

public sealed class EnemyTagSelectorAttribute : PropertyAttribute { }
public sealed class EnemyLayerSelectorAttribute : PropertyAttribute { }

#if UNITY_EDITOR
[UnityEditor.CustomPropertyDrawer(typeof(EnemyTagSelectorAttribute))]
public sealed class EnemyTagSelectorDrawer : UnityEditor.PropertyDrawer
{
    public override void OnGUI(Rect position, UnityEditor.SerializedProperty property, GUIContent label)
    {
        if (property.propertyType != UnityEditor.SerializedPropertyType.String)
        {
            UnityEditor.EditorGUI.PropertyField(position, property, label);
            return;
        }

        UnityEditor.EditorGUI.BeginProperty(position, label, property);
        string currentTag = string.IsNullOrEmpty(property.stringValue) ? "Untagged" : property.stringValue;
        GUIContent fieldLabel = new GUIContent(label.text, label.tooltip);
        string selectedTag = UnityEditor.EditorGUI.TagField(position, fieldLabel, currentTag);
        property.stringValue = selectedTag;
        UnityEditor.EditorGUI.EndProperty();
    }
}

[UnityEditor.CustomPropertyDrawer(typeof(EnemyLayerSelectorAttribute))]
public sealed class EnemyLayerSelectorDrawer : UnityEditor.PropertyDrawer
{
    public override void OnGUI(Rect position, UnityEditor.SerializedProperty property, GUIContent label)
    {
        if (property.propertyType != UnityEditor.SerializedPropertyType.Integer)
        {
            UnityEditor.EditorGUI.PropertyField(position, property, label);
            return;
        }

        UnityEditor.EditorGUI.BeginProperty(position, label, property);
        int currentLayer = Mathf.Clamp(property.intValue, 0, 31);
        GUIContent fieldLabel = new GUIContent(label.text, label.tooltip);
        property.intValue = UnityEditor.EditorGUI.LayerField(position, fieldLabel, currentLayer);
        UnityEditor.EditorGUI.EndProperty();
    }
}
#endif

[RequireComponent(typeof(Rigidbody))]
public abstract class EnemyAIBase : MonoBehaviour
{
    public enum EnemyState
    {
        Patrol,
        Chase,
        Attack,
        Idle
    }

    [Header("Target & Vision")]
    [Tooltip("Tag của đối tượng Player để quái nhận diện mục tiêu.")]
    [EnemyTagSelector] public string playerTag = "Player";

    [Tooltip("Điểm gốc xoay vùng nhìn của quái (ví dụ đầu hoặc mắt). Nếu để trống sẽ lấy chính GameObject này.")]
    [SerializeField] protected GameObject visionPivot;

    [Tooltip("Bán kính tầm nhìn tối đa của quái (mét).")]
    [SerializeField] protected float viewRadius = 15f;

    [Tooltip("Góc quét tầm nhìn theo chiều ngang của quái (độ, tối đa 360).")]
    [Range(0, 360)]
    [SerializeField] protected float viewAngle = 110f;

    [Tooltip("Tốc độ xoay vùng nhìn hướng về phía Player.")]
    [SerializeField] protected float visionRotateSpeed = 8f;

    [Tooltip("Tốc độ xoay thân quái theo hướng di chuyển hoặc hướng mục tiêu.")]
    [SerializeField] protected float bodyRotateSpeed = 5f;

    [Header("Obstacle, Ground & Allies")]
    [Tooltip("Tag của tường hoặc vật cản để nhận diện chướng ngại vật khi quét.")]
    [EnemyTagSelector] public string wallTag = "Wall";

    [Tooltip("Layer của mặt đất để kiểm tra chạm đất và mép vực (tránh té vực).")]
    [EnemyLayerSelector][SerializeField] protected int groundLayer = 0;

    [Tooltip("Layer của đồng đội quái để tách/né nhau, không chen lấn hoặc kẹt vào nhau.")]
    [EnemyLayerSelector][SerializeField] protected int enemyLayer = 0;

    [Tooltip("LayerMask các vật cản đứng/tường chặn tầm nhìn và né tường. KHÔNG tick Ground Layer vào đây.")]
    [SerializeField] protected LayerMask obstacleMask;

    [Tooltip("Khoảng cách quét phía trước để phát hiện tường/vật cản cần né (mét).")]
    [SerializeField] protected float wallDetectDistance = 2.5f;

    [Tooltip("Lực đẩy/độ ưu tiên trượt ngang khỏi tường khi phát hiện vật cản.")]
    [SerializeField] protected float wallAvoidForce = 2.5f;

    [Tooltip("Bán kính quét các quái đồng đội xung quanh để tách hướng di chuyển.")]
    [SerializeField] protected float allyAvoidRadius = 1.6f;

    [Tooltip("Lực né đồng đội cùng Enemy Layer.")]
    [SerializeField] protected float allyAvoidForce = 2.2f;

    [Header("Edge & Chase Nav Jump")]
    [Tooltip("Bật chống té vực: không bước sang chỗ thiếu mặt đất thuộc Ground Layer bên dưới.")]
    [SerializeField] protected bool preventFallingOffCliff = true;

    [Tooltip("Khoảng cách dò mặt đất phía trước tính từ thân quái (mét).")]
    [SerializeField] protected float edgeCheckDistance = 1.1f;

    [Tooltip("Chiều sâu tối đa dò tìm Ground Layer phía dưới để tránh vực sâu (mét).")]
    [SerializeField] protected float maxDropCheckHeight = 3.5f;

    [Tooltip("Ngưỡng độ cao vật cản phía trước để quái nhảy vượt khi đang rượt (mét).")]
    [SerializeField] protected float navStepJumpThreshold = 1.1f;

    [Tooltip("Khoảng cách dò bậc thềm/vật cản phía trước khi đang rượt (mét).")]
    [SerializeField] protected float navJumpProbeDistance = 1.2f;

    [Tooltip("Vận tốc nhảy thẳng đứng khi vượt bậc thềm/vật cản lúc đang rượt (m/s).")]
    [SerializeField] protected float jumpSpeed = 7.5f;

    [Tooltip("Thời gian hồi giữa hai lần nhảy khi đang rượt (giây).")]
    [SerializeField] protected float jumpCooldown = 1.5f;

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
    [Tooltip("Bật/tắt vẽ Gizmos tầm nhìn, quét tường, né đồng đội, kiểm tra mép và vùng tuần tra trong Scene.")]
    [SerializeField] protected bool showGizmos = true;

    [Tooltip("Màu vẽ vùng nhìn của quái.")]
    [SerializeField] protected Color visionColor = new Color(1f, 0.85f, 0.1f, 0.9f);

    [Tooltip("Màu vẽ tia và vòng quét tránh tường phía trước.")]
    [SerializeField] protected Color wallScanColor = new Color(0.2f, 0.85f, 1f, 0.9f);

    [Tooltip("Màu vẽ vòng khoảng cách lý tưởng giữ với mục tiêu.")]
    [SerializeField] protected Color preferredRangeColor = new Color(0.25f, 1f, 0.45f, 0.75f);

    [Tooltip("Màu vẽ vòng bán kính tuần tra.")]
    [SerializeField] protected Color patrolRangeColor = new Color(0.45f, 0.75f, 1f, 0.65f);

    [Tooltip("Màu vẽ vùng quét né đồng đội và kiểm tra mép đất.")]
    [SerializeField] protected Color navSafetyColor = new Color(1f, 0.55f, 0.15f, 0.85f);

    protected Rigidbody rb;
    protected Transform playerTransform;
    protected bool isPlayerInSight;
    protected EnemyState currentState = EnemyState.Patrol;

    private float stateTimer;
    private float searchRepickTimer;
    private float nextJumpTime;
    private bool pendingJump;
    private Vector3 patrolAnchorPos;
    private bool hasPatrolAnchor;
    private Vector3 currentPatrolDest;
    private Vector3 lastKnownPlayerPos;
    private bool hasLastKnownPlayerPos;
    private Vector3 currentSearchDest;
    private bool hasPatrolDest;
    private bool isSearchingAfterLost;
    private Vector3 desiredHorizontalVelocity;
    private readonly RaycastHit[] hitBuffer = new RaycastHit[6];
    private readonly Collider[] allyBuffer = new Collider[8];
    private NavMeshPath cachedPath;

    public EnemyState CurrentState => currentState;

    private static bool IsValidWorldPoint(Vector3 p)
    {
        if (float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z) ||
            float.IsInfinity(p.x) || float.IsInfinity(p.y) || float.IsInfinity(p.z))
        {
            return false;
        }
        return new Vector2(p.x, p.z).sqrMagnitude > 2.25f;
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

    private bool IsGrounded()
    {
        int groundMask = 1 << groundLayer;
        Vector3 checkPos = transform.position + Vector3.up * 0.15f;
        return Physics.Raycast(checkPos, Vector3.down, 0.35f, groundMask);
    }

    public virtual void SetTarget(Transform target)
    {
        if (target == null || !IsValidWorldPoint(target.position)) return;
        playerTransform = target;
        lastKnownPlayerPos = target.position;
        hasLastKnownPlayerPos = true;
        isSearchingAfterLost = false;
        SwitchState(EnemyState.Chase);
    }

    protected virtual void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.isKinematic = false;
        rb.useGravity = true;
        rb.constraints = RigidbodyConstraints.FreezeRotation;

        if (TryGetComponent<NavMeshAgent>(out NavMeshAgent agent))
        {
            agent.enabled = false;
        }

        if (visionPivot == null) visionPivot = gameObject;
        cachedPath = new NavMeshPath();
        TryCapturePatrolAnchor();
    }

    protected virtual void Start()
    {
        TryCapturePatrolAnchor();

        if (playerTransform == null)
        {
            GameObject playerObj = GameObject.FindGameObjectWithTag(playerTag);
            if (playerObj != null && IsValidWorldPoint(playerObj.transform.position))
            {
                playerTransform = playerObj.transform;
                lastKnownPlayerPos = playerTransform.position;
                hasLastKnownPlayerPos = true;
            }
        }

        currentState = EnemyState.Patrol;
        PickNextPatrolDestination();
    }

    private void TryCapturePatrolAnchor()
    {
        if (!hasPatrolAnchor && IsValidWorldPoint(transform.position))
        {
            patrolAnchorPos = transform.position;
            hasPatrolAnchor = true;
        }
    }

    protected virtual void Update()
    {
        TryCapturePatrolAnchor();
        desiredHorizontalVelocity = Vector3.zero;

        bool canSeePlayer = playerTransform != null && IsValidWorldPoint(playerTransform.position) && CheckVision();
        isPlayerInSight = canSeePlayer;

        if (canSeePlayer)
        {
            lastKnownPlayerPos = playerTransform.position;
            hasLastKnownPlayerPos = true;
            isSearchingAfterLost = false;

            if (currentState == EnemyState.Patrol || currentState == EnemyState.Idle)
            {
                SwitchState(EnemyState.Chase);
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
        if (rb == null) return;

        Vector3 vel = rb.linearVelocity;
        if (pendingJump)
        {
            vel.y = jumpSpeed;
            pendingJump = false;
        }

        vel.x = desiredHorizontalVelocity.x;
        vel.z = desiredHorizontalVelocity.z;
        rb.linearVelocity = vel;
    }

    protected void SwitchState(EnemyState nextState)
    {
        if (currentState == nextState) return;
        currentState = nextState;

        if (nextState == EnemyState.Idle)
        {
            stateTimer = Mathf.Max(0.1f, idleAfterPatrolDuration);
            hasPatrolDest = false;
        }
        else if (nextState == EnemyState.Patrol)
        {
            isSearchingAfterLost = false;
            PickNextPatrolDestination();
        }
    }

    private void UpdatePatrolState()
    {
        if (!hasPatrolDest || !IsValidWorldPoint(currentPatrolDest))
        {
            PickNextPatrolDestination();
        }

        Vector3 toDest = currentPatrolDest - transform.position;
        toDest.y = 0f;

        if (toDest.magnitude <= waypointReachDistance)
        {
            SwitchState(EnemyState.Idle);
            return;
        }

        if (toDest.sqrMagnitude > 0.01f)
        {
            MoveAlongHorizontalDirection(toDest.normalized, moveSpeed * patrolSpeedMultiplier, allowChaseNavJump: false);
        }
    }

    private void UpdateIdleState()
    {
        stateTimer -= Time.deltaTime;
        if (stateTimer <= 0f)
        {
            SwitchState(EnemyState.Patrol);
        }
    }

    private void UpdateChaseState(bool canSeePlayer)
    {
        if (canSeePlayer && playerTransform != null)
        {
            RotateVisionToTarget(playerTransform.position);

            if (IsInAttackRange())
            {
                SwitchState(EnemyState.Attack);
                HandleCombatInAttackRange();
                return;
            }

            Vector3 steerDir = ComputeNavSteeredDirection(playerTransform.position);
            if (steerDir.sqrMagnitude > 0.01f)
            {
                MoveAlongHorizontalDirection(steerDir, moveSpeed * chaseSpeedMultiplier, allowChaseNavJump: true);
            }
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
            MoveAlongHorizontalDirection(toSearch.normalized, moveSpeed * patrolSpeedMultiplier, allowChaseNavJump: false);
        }
    }

    private Vector3 ComputeNavSteeredDirection(Vector3 targetWorldPos)
    {
        if (!IsValidWorldPoint(targetWorldPos)) return Vector3.zero;

        Vector3 direct = targetWorldPos - transform.position;
        direct.y = 0f;
        if (direct.sqrMagnitude < 0.001f) return Vector3.zero;
        Vector3 directNorm = direct.normalized;

        if (cachedPath != null &&
            NavMesh.SamplePosition(transform.position, out NavMeshHit startHit, 1.5f, NavMesh.AllAreas) &&
            NavMesh.SamplePosition(targetWorldPos, out NavMeshHit endHit, 2.0f, NavMesh.AllAreas) &&
            IsValidWorldPoint(endHit.position) &&
            NavMesh.CalculatePath(startHit.position, endHit.position, NavMesh.AllAreas, cachedPath) &&
            cachedPath.status != NavMeshPathStatus.PathInvalid &&
            cachedPath.corners.Length >= 2)
        {
            Vector3 nextCorner = cachedPath.corners[1];
            if (IsValidWorldPoint(nextCorner))
            {
                Vector3 toCorner = nextCorner - transform.position;
                toCorner.y = 0f;
                if (toCorner.sqrMagnitude > 0.04f)
                {
                    return toCorner.normalized;
                }
            }
        }

        return directNorm;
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
                if (NavMesh.SamplePosition(candidate, out NavMeshHit navHit, 1.5f, NavMesh.AllAreas) && IsValidWorldPoint(navHit.position))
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

        Quaternion bodyRot = Quaternion.LookRotation(flatDir);
        transform.rotation = Quaternion.Slerp(transform.rotation, bodyRot, bodyRotateSpeed * Time.deltaTime);

        Vector3 steered = ApplyWallAvoidance(flatDir);
        steered = ApplyAllyAvoidance(steered);
        steered = ResolveCliffAndChaseNavJump(steered, allowChaseNavJump);

        if (steered.sqrMagnitude > 0.0001f)
        {
            desiredHorizontalVelocity = steered.normalized * Mathf.Max(0f, speed);
        }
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
            return;
        }

        Vector3 desiredMove = Vector3.zero;
        if (currentDist < minBand)
        {
            desiredMove = -dirToPlayer;
        }
        else if (currentDist > maxBand && (!strictHoldPositionInBand || allowChaseOutward))
        {
            desiredMove = dirToPlayer;
        }

        if (desiredMove.sqrMagnitude > 0.01f)
        {
            desiredMove = ApplyAllyAvoidance(desiredMove);
            desiredMove = ApplyWallAvoidance(desiredMove);
            desiredMove = ResolveCliffAndChaseNavJump(desiredMove, allowChaseNavJump: false);
            if (desiredMove.sqrMagnitude > 0.0001f)
            {
                desiredHorizontalVelocity = desiredMove.normalized * moveSpeed;
            }
        }
    }

    protected void MoveWithSpacingAndAvoidance()
    {
        MoveCombatSpacing(strictHoldPositionInBand: false, allowChaseOutward: true);
    }

    private Vector3 ApplyAllyAvoidance(Vector3 moveDir)
    {
        if (allyAvoidRadius <= 0.01f || allyAvoidForce <= 0.001f) return moveDir;

        int count = Physics.OverlapSphereNonAlloc(transform.position, allyAvoidRadius, allyBuffer);
        Vector3 push = Vector3.zero;

        for (int i = 0; i < count; i++)
        {
            Collider col = allyBuffer[i];
            if (col == null) continue;
            if (col.transform.root == transform.root) continue;
            if (col.gameObject.layer != enemyLayer) continue;

            Vector3 away = transform.position - col.transform.position;
            away.y = 0f;
            float dist = away.magnitude;
            if (dist > 0.0001f && dist < allyAvoidRadius)
            {
                float weight = 1f - (dist / allyAvoidRadius);
                push += away.normalized * weight;
            }
        }

        if (push.sqrMagnitude > 0.0001f)
        {
            Vector3 combined = moveDir + push.normalized * allyAvoidForce;
            if (combined.sqrMagnitude > 0.0001f)
            {
                return combined.normalized;
            }
        }

        return moveDir;
    }

    private int GetEffectiveObstacleMask()
    {
        int groundBit = 1 << groundLayer;
        return obstacleMask.value & ~groundBit;
    }

    private float GetBodyRadius()
    {
        if (TryGetComponent<CapsuleCollider>(out CapsuleCollider cap)) return cap.radius;
        if (TryGetComponent<SphereCollider>(out SphereCollider sph)) return sph.radius;
        return 0.5f;
    }

    private Vector3 ResolveCliffAndChaseNavJump(Vector3 moveDir, bool allowChaseNavJump)
    {
        if (moveDir.sqrMagnitude < 0.0001f) return Vector3.zero;

        float r = GetBodyRadius();
        float checkDist = Mathf.Max(0.25f, edgeCheckDistance);

        if (allowChaseNavJump && currentState == EnemyState.Chase && IsGrounded() && Time.time >= nextJumpTime)
        {
            int effectiveMask = GetEffectiveObstacleMask();
            float probeDist = Mathf.Max(0.5f, navJumpProbeDistance);
            if (effectiveMask != 0)
            {
                Vector3 lowOrigin = transform.position + Vector3.up * 0.25f;
                Vector3 highOrigin = transform.position + Vector3.up * (Mathf.Max(0.6f, navStepJumpThreshold) + 0.25f);
                bool hitLowObstacle = Physics.Raycast(lowOrigin, moveDir, out RaycastHit lowHit, probeDist, effectiveMask)
                                      && lowHit.collider.gameObject.layer != groundLayer;
                bool clearHighObstacle = !Physics.Raycast(highOrigin, moveDir, probeDist + 0.25f, effectiveMask);

                if (hitLowObstacle && clearHighObstacle &&
                    NavMesh.SamplePosition(transform.position + moveDir * probeDist, out NavMeshHit navHit, 1.5f, NavMesh.AllAreas))
                {
                    if (navHit.position.y - transform.position.y >= navStepJumpThreshold * 0.5f)
                    {
                        pendingJump = true;
                        nextJumpTime = Time.time + jumpCooldown;
                        return moveDir;
                    }
                }
            }
        }

        if (!preventFallingOffCliff) return moveDir;

        int groundMask = 1 << groundLayer;
        Vector3 aheadFootPos = transform.position + moveDir * (r + checkDist) + Vector3.up * 0.2f;
        bool hasGroundAhead = Physics.Raycast(aheadFootPos, Vector3.down, maxDropCheckHeight + 0.2f, groundMask);

        if (!hasGroundAhead)
        {
            Vector3 tangentLeft = Quaternion.Euler(0f, -65f, 0f) * moveDir;
            Vector3 tangentRight = Quaternion.Euler(0f, 65f, 0f) * moveDir;

            bool leftSafe = HasGroundInDir(tangentLeft, r + checkDist, maxDropCheckHeight, groundMask);
            bool rightSafe = HasGroundInDir(tangentRight, r + checkDist, maxDropCheckHeight, groundMask);

            if (leftSafe && !rightSafe) return tangentLeft.normalized;
            if (rightSafe && !leftSafe) return tangentRight.normalized;
            if (leftSafe && rightSafe)
            {
                return Vector3.Dot(tangentLeft, transform.right) >= Vector3.Dot(tangentRight, transform.right)
                    ? tangentLeft.normalized
                    : tangentRight.normalized;
            }

            return Vector3.zero;
        }

        return moveDir;
    }

    private bool HasGroundInDir(Vector3 dir, float dist, float dropCheck, int groundMask)
    {
        Vector3 pos = transform.position + dir.normalized * dist + Vector3.up * 0.2f;
        return Physics.Raycast(pos, Vector3.down, dropCheck + 0.2f, groundMask);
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

            if (!Physics.Raycast(pivotTf.position, dirToPlayer / distToPlayer, out RaycastHit hit, distToPlayer, effectiveObstacleMask))
            {
                return true;
            }
            if (hit.collider.CompareTag(playerTag) || hit.collider.transform.root == playerTransform.root)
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

    private Vector3 ApplyWallAvoidance(Vector3 moveDir)
    {
        int effectiveObstacleMask = GetEffectiveObstacleMask();
        if (effectiveObstacleMask == 0 || wallDetectDistance <= 0.05f) return moveDir;

        float r = GetBodyRadius();
        Vector3 origin = transform.position + Vector3.up * 1.0f;
        int hitCount = Physics.SphereCastNonAlloc(origin, Mathf.Max(0.15f, r * 0.75f), moveDir, hitBuffer, wallDetectDistance, effectiveObstacleMask);

        for (int i = 0; i < hitCount; i++)
        {
            Collider hitCol = hitBuffer[i].collider;
            if (hitCol == null) continue;
            if (hitCol.transform.root == transform.root) continue;
            if (hitCol.gameObject.layer == groundLayer) continue;

            Vector3 wallNormal = hitBuffer[i].normal;
            wallNormal.y = 0f;
            if (wallNormal.sqrMagnitude > 0.001f)
            {
                Vector3 slideDir = Vector3.ProjectOnPlane(moveDir, wallNormal).normalized;
                return (slideDir + wallNormal.normalized * wallAvoidForce).normalized;
            }
        }

        return moveDir;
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

        float r = GetBodyRadius();
        Vector3 wallOrigin = transform.position + Vector3.up * 1.0f;
        Gizmos.color = wallScanColor;
        Gizmos.DrawRay(wallOrigin, transform.forward * wallDetectDistance);
        Gizmos.DrawWireSphere(wallOrigin + transform.forward * wallDetectDistance, Mathf.Max(0.15f, r * 0.75f));

        Gizmos.color = preferredRangeColor;
        DrawHorizontalCircle(transform.position, preferredDistance, 32);

        Gizmos.color = patrolRangeColor;
        Vector3 pCenter = Application.isPlaying && hasPatrolAnchor ? patrolAnchorPos : transform.position;
        DrawHorizontalCircle(pCenter, patrolRadius, 32);

        Gizmos.color = navSafetyColor;
        DrawHorizontalCircle(transform.position, allyAvoidRadius, 24);
        Vector3 edgeOrigin = transform.position + transform.forward * (r + edgeCheckDistance) + Vector3.up * 0.2f;
        Gizmos.DrawLine(edgeOrigin, edgeOrigin + Vector3.down * (maxDropCheckHeight + 0.2f));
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