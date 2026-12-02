using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
public class RangedEnemyAI : MonoBehaviour
{
    private enum AIState
    {
        Idle,
        Patrol,
        Wander,
        MoveToRange,
        TakeCover,
        SupportBehindAllies,
        RetreatToHeal,
        AvoidWall,
        Attack,
        FleeGrenade,
        Stunned
    }

    private enum FireMode { Sequential, RandomPoint, AllPointsSimultaneous }

    private static readonly Collider[] ScanBuffer = new Collider[32];
    private static readonly Collider[] CoverOverlapBuffer = new Collider[24];
    private static readonly Collider[] AllyScanBuffer = new Collider[24];
    private static readonly HashSet<string> ValidTagsCache = new HashSet<string>();
    private static readonly HashSet<string> InvalidTagsCache = new HashSet<string>();

    [Header("Canh Gác, Tuần Tra & Lang Thang")]
    [Tooltip("(Bật để quái đứng canh tại chỗ, không di chuyển tuần tra hay đuổi theo khi chưa cần thiết)")]
    [SerializeField] private bool isSentinel = false;
    [Tooltip("(Danh sách các điểm mốc để quái đi tuần tra theo thứ tự)")]
    [SerializeField] private Transform[] patrolPoints;
    [Tooltip("(Bật để tuần tra khép kín vòng lặp; tắt để đi qua lại hai đầu danh sách)")]
    [SerializeField] private bool patrolLoop = true;
    [Tooltip("(Thời gian quái đứng nghỉ tại mỗi điểm tuần tra trước khi đi tiếp, tính bằng giây)")]
    [SerializeField] private float patrolWaitTime = 0.6f;
    [Tooltip("(Bán kính chọn điểm đi lang thang ngẫu nhiên khi không có danh sách điểm tuần tra)")]
    [SerializeField] private float wanderRadius = 8f;
    [Tooltip("(Thời gian nghỉ tối thiểu giữa các lần đi lang thang, tính bằng giây)")]
    [SerializeField] private float wanderMinWaitTime = 0.4f;
    [Tooltip("(Thời gian nghỉ tối đa giữa các lần đi lang thang, tính bằng giây)")]
    [SerializeField] private float wanderMaxWaitTime = 1.2f;
    [Tooltip("(Khoảng cách coi như đã tới điểm tuần tra hoặc điểm lang thang)")]
    [SerializeField] private float wanderArriveThreshold = 1.2f;

    [Header("Bán Kính Tầm Nhìn & Chiều Cao (Trên / Dưới)")]
    [Tooltip("(Layer của Player để quái nhận diện mục tiêu)")]
    [SerializeField] private LayerMask playerLayer;
    [Tooltip("(Bán kính phát hiện Player cơ bản ở trạng thái bình thường)")]
    [SerializeField] private float visionRadius = 18f;
    [Tooltip("(Góc quét tầm nhìn theo phương ngang của quái, tính bằng độ)")]
    [Range(15f, 360f)]
    [SerializeField] private float visionAngle = 110f;
    [Tooltip("(Chiều cao tầm nhìn phía trên mắt quái để phát hiện mục tiêu ở tầng cao hơn)")]
    [SerializeField] private float visionUpperHeight = 3.5f;
    [Tooltip("(Chiều cao tầm nhìn phía dưới mắt quái để phát hiện mục tiêu ở tầng thấp hơn)")]
    [SerializeField] private float visionLowerHeight = 3.0f;

    [Header("Mở Rộng Bán Kính Nhìn & Đệm Khoảng Cách Dí")]
    [Tooltip("(Hệ số nhân bán kính tầm nhìn khi quái đang giao chiến hoặc rượt đuổi)")]
    [SerializeField] private float chaseVisionRadiusMultiplier = 1.35f;
    [Tooltip("(Hệ số nhân giới hạn tầm nhìn trên/dưới khi đang giao chiến hoặc rượt đuổi)")]
    [SerializeField] private float chaseVerticalVisionMultiplier = 1.6f;
    [Tooltip("(Thời gian quái duy trì mục tiêu/vị trí cuối cùng sau khi mất dấu, tính bằng giây)")]
    [SerializeField] private float loseTargetGraceTime = 2.5f;
    [Tooltip("(Chu kỳ quét môi trường và kiểm tra mục tiêu, tính bằng giây)")]
    [SerializeField] private float scanInterval = 0.1f;
    [Tooltip("(Khoảng cách bắn lý tưởng mà quái tầm xa cố gắng giữ khi giao chiến)")]
    [SerializeField] private float preferredAttackRadius = 11f;
    [Tooltip("(Vùng đệm khoảng cách: Player phải vượt quá preferredAttackRadius + chaseResumeBuffer mới khiến quái dí tiếp)")]
    [SerializeField] private float chaseResumeBuffer = 5.5f;
    [Tooltip("(Khoảng cách an toàn tối thiểu; nếu Player tiến lại gần hơn mức này quái sẽ lùi ra)")]
    [SerializeField] private float minSafeRadius = 4.5f;
    [Tooltip("(Đệm lùi lại để tránh việc quái lùi giật liên tục khi Player đứng sát ranh giới an toàn)")]
    [SerializeField] private float retreatBuffer = 1.2f;

    [Header("Chiến Thuật Khi Máu Thấp (≤ 25%)")]
    [Tooltip("(Ngưỡng tỉ lệ máu kích hoạt trạng thái sinh tồn: 0.25 = 25% máu)")]
    [Range(0.05f, 0.9f)]
    [SerializeField] private float lowHpThreshold = 0.25f;
    [Tooltip("(Mục tiêu tỉ lệ máu cần hồi đạt trước khi quay lại chiến đấu: 0.75 = 75% máu)")]
    [Range(0.1f, 1f)]
    [SerializeField] private float healTargetThreshold = 0.75f;
    [Tooltip("(Số lượng đồng đội tối thiểu xung quanh để quái chọn đứng sau đồng đội bắn thay vì bỏ chạy đi hồi máu)")]
    [SerializeField] private int minAlliesForSupport = 2;
    [Tooltip("(Bán kính tìm đồng đội xung quanh để núp sau lưng yểm trợ)")]
    [SerializeField] private float allySupportCheckRadius = 16f;
    [Tooltip("(Chỉ tính đồng đội có máu trên ngưỡng thấp làm lá chắn để tránh cả đám hấp hối đùn đẩy nhau)")]
    [SerializeField] private bool requireHealthyAlliesForShield = true;
    [Tooltip("(Hệ số giảm tốc độ di chuyển khi đi chậm sau đồng đội lúc yếu máu)")]
    [Range(0.2f, 1f)]
    [SerializeField] private float lowHpSupportSpeedMultiplier = 0.5f;
    [Tooltip("(Khoảng cách đứng lùi phía sau đồng đội gần Player nhất)")]
    [SerializeField] private float behindAllyDistance = 3.2f;
    [Tooltip("(Độ lệch ngang nhẹ so với đồng đội để có góc bắn thoáng qua vai đồng đội)")]
    [SerializeField] private float behindAllySideJitter = 1.4f;
    [Tooltip("(Bán kính tìm góc khuất/vật cản để núp hồi máu khi đơn phương)")]
    [SerializeField] private float healCoverSearchRadius = 20f;
    [Tooltip("(Thời gian hồi từ mức máu hiện tại lên 75% máu khi đã vào góc khuất, tính bằng giây)")]
    [SerializeField] private float healDurationToTarget = 5f;
    [Tooltip("(Tốc độ chạy trốn tìm góc khuất khi đơn phương yếu máu)")]
    [SerializeField] private float retreatToHealSpeed = 4.8f;

    [Header("Chiến Thuật Núp Vật Cản & Bắn Góc Khuất")]
    [Tooltip("(Bật để quái chủ động tìm vị trí sau vật cản để núp trong lúc giao chiến)")]
    [SerializeField] private bool preferCoverInCombat = true;
    [Tooltip("(Ưu tiên bắn ngay từ điểm núp/góc khuất nếu đường bắn tới Player không bị che)")]
    [SerializeField] private bool shootFromBlindspotWhenClear = true;
    [Tooltip("(Độ lệch sang hông tối thiểu khi tính điểm ló ra bắn ở góc khuất)")]
    [SerializeField] private float blindspotSideOffset = 1.15f;
    [Tooltip("(Bán kính quanh quái để tìm vật cản làm chỗ núp)")]
    [SerializeField] private float coverSearchRadius = 11f;
    [Tooltip("(Thời gian quái di chuyển ló sang điểm bắn trước khi khai hỏa, tính bằng giây)")]
    [SerializeField] private float peekBeforeFireDuration = 0.35f;
    [Tooltip("(Danh sách Tag vật cản dùng làm chỗ núp và kiểm tra che tầm nhìn/đường đạn)")]
    [SerializeField] private string[] coverTags = { "Wall", "Bush" };

    [Header("Báo Động Layer Enemy")]
    [Tooltip("(Layer các quái đồng minh sẽ nhận thông tin mục tiêu khi quái này phát hiện hoặc bị tấn công)")]
    [SerializeField] private LayerMask enemyLayer;
    [Tooltip("(Thời gian hồi giữa hai lần phát tín hiệu báo động đồng minh, tính bằng giây)")]
    [SerializeField] private float alarmCooldown = 0.75f;

    [Header("Ưu Tiên Tuyệt Đối Né Lựu Đạn")]
    [Tooltip("(Tag nhận diện lựu đạn để quái bỏ mọi hành động khác và chạy trốn)")]
    [SerializeField] private string grenadeTag = "Grenade";
    [Tooltip("(Bán kính nguy hiểm quanh lựu đạn khiến quái phải bỏ chạy)")]
    [SerializeField] private float grenadeDangerRadius = 8.5f;
    [Tooltip("(Vùng đệm thoát hiểm cộng thêm ngoài bán kính nguy hiểm của lựu đạn)")]
    [SerializeField] private float grenadeSafeExitBuffer = 2.0f;
    [Tooltip("(Quãng đường tìm điểm thoát hiểm an toàn ra xa lựu đạn)")]
    [SerializeField] private float grenadeFleeDistance = 11.5f;
    [Tooltip("(Tốc độ di chuyển khi chạy trốn lựu đạn)")]
    [SerializeField] private float grenadeFleeSpeed = 6.8f;
    [Tooltip("(Ngưỡng dịch chuyển của lựu đạn để tính toán lại đường chạy trốn)")]
    [SerializeField] private float grenadeRepathThreshold = 3.0f;

    [Header("Choáng Flash & Animation Xoay (Prototype)")]
    [Tooltip("(Tag vật thể lựu đạn flash gây choáng cho quái)")]
    [SerializeField] private string flashTag = "Flash";
    [Tooltip("(Thời gian quái bị choáng khi trúng flash, tính bằng giây)")]
    [SerializeField] private float stunDuration = 3f;
    [Tooltip("(Góc nghiêng/lắc tối đa khi quái bị choáng)")]
    [SerializeField] private float stunTiltAngle = 28f;
    [Tooltip("(Tốc độ lắc qua lại khi bị choáng)")]
    [SerializeField] private float stunShakeSpeed = 28f;

    [Header("Di Chuyển Mượt, Nhảy Bậc Cao & Địa Hình")]
    [Tooltip("(Tốc độ di chuyển khi tiếp cận tầm bắn, núp góc khuất hoặc lùi giữ khoảng cách)")]
    [SerializeField] private float moveSpeed = 3.5f;
    [Tooltip("(Tốc độ di chuyển khi tuần tra hoặc đi lang thang)")]
    [SerializeField] private float wanderSpeed = 2.5f;
    [Tooltip("(Gia tốc của NavMeshAgent để tăng/giảm tốc mượt mà)")]
    [SerializeField] private float agentAcceleration = 26f;
    [Tooltip("(Thời gian làm mượt tốc độ di chuyển để tránh giật)")]
    [SerializeField] private float speedSmoothTime = 0.08f;
    [Tooltip("(Tốc độ xoay mặt của quái về hướng di chuyển hoặc mục tiêu)")]
    [SerializeField] private float rotationSpeed = 12f;
    [Tooltip("(Ngưỡng khoảng cách coi như đã tới điểm điều hướng, điểm núp hoặc điểm tránh vật cản)")]
    [SerializeField] private float arriveThreshold = 0.9f;
    [Tooltip("(Bán kính dò tìm điểm hợp lệ trên NavMesh)")]
    [SerializeField] private float navSampleRadius = 4f;
    [Tooltip("(Chiều cao bậc thấp mà NavMeshAgent bước qua được mà không cần bật nhảy)")]
    [SerializeField] private float maxStepHeight = 0.55f;
    [Tooltip("(Độ dốc tối đa có thể đi bộ bình thường)")]
    [SerializeField] private float maxWalkableSlopeAngle = 48f;
    [Tooltip("(Chênh lệch độ cao tối đa giữa quái và Player để giữ vùng giao chiến cùng tầng)")]
    [SerializeField] private float combatVerticalTolerance = 2.2f;
    [Tooltip("(Tag tường/vật cản phía trước để quái vòng tránh khi di chuyển)")]
    [SerializeField] private string wallTag = "Wall";
    [Tooltip("(Khoảng cách raycast kiểm tra vật cản phía trước)")]
    [SerializeField] private float wallCheckDistance = 2.2f;
    [Tooltip("(Độ cao tâm mắt/tâm thân từ chân quái dùng cho tầm nhìn, đường ngắm và núp vật cản)")]
    [SerializeField] private float heightOffset = 1f;
    [Tooltip("(Góc rẽ trái/phải khi tìm hướng vòng tránh vật cản)")]
    [SerializeField] private float avoidAngle = 60f;
    [Tooltip("(Quãng đường mỗi bước vòng tránh khi gặp vật cản)")]
    [SerializeField] private float avoidStepDistance = 4.5f;

    [Header("Nhảy Qua Bậc Thềm Cao")]
    [Tooltip("(Bật/tắt khả năng tự bật nhảy qua các bậc thềm cao trên đường đi)")]
    [SerializeField] private bool enableStepJump = true;
    [Tooltip("(Khoảng cách dò phía trước để phát hiện bậc cao cần nhảy lên)")]
    [SerializeField] private float stepJumpProbeDistance = 1.35f;
    [Tooltip("(Chiều cao bậc tối thiểu để kích hoạt nhảy qua bậc)")]
    [SerializeField] private float minJumpStepHeight = 0.6f;
    [Tooltip("(Chiều cao bậc tối đa mà quái có thể nhảy lên)")]
    [SerializeField] private float maxJumpStepHeight = 2.4f;
    [Tooltip("(Vận tốc bật thẳng đứng tối thiểu khi bắt đầu nhảy)")]
    [SerializeField] private float jumpUpSpeed = 7.2f;
    [Tooltip("(Vận tốc lao tới phía trước tối thiểu khi đang nhảy qua bậc)")]
    [SerializeField] private float jumpForwardSpeed = 5.4f;
    [Tooltip("(Trọng lực riêng khi quái đang nhảy qua bậc)")]
    [SerializeField] private float jumpGravity = 20f;
    [Tooltip("(Thời gian hồi giữa hai lần nhảy bậc liên tiếp, tính bằng giây)")]
    [SerializeField] private float jumpCooldown = 0.85f;
    [Tooltip("(Layer các bề mặt/vật cản dùng để dò bậc nhảy và mặt đất tiếp đất)")]
    [SerializeField] private LayerMask jumpObstacleMask = ~0;

    [Header("Hệ Thống Bắn")]
    [Tooltip("(Danh sách các điểm nòng súng/vị trí sinh đạn)")]
    [SerializeField] private Transform[] firePoints;
    [Tooltip("(Prefab viên đạn được sinh ra khi quái khai hỏa)")]
    [SerializeField] private GameObject projectilePrefab;
    [Tooltip("(Chế độ bắn: lần lượt từng nòng, chọn ngẫu nhiên một nòng, hoặc bắn cùng lúc mọi nòng)")]
    [SerializeField] private FireMode fireMode = FireMode.Sequential;
    [Tooltip("(Tốc độ bay của viên đạn khi được bắn ra)")]
    [SerializeField] private float projectileSpeed = 20f;
    [Tooltip("(Lượng sát thương truyền cho viên đạn khi trúng mục tiêu)")]
    [SerializeField] private float projectileDamage = 10f;
    [Tooltip("(Thời gian hồi giữa các lần bắn, tính bằng giây)")]
    [SerializeField] private float fireCooldown = 2f;
    [Tooltip("(Bật để kiểm tra đường bắn có bị coverTags chắn trước khi khai hỏa hay không)")]
    [SerializeField] private bool checkLineOfSightBeforeShoot = true;

    private NavMeshAgent agent;
    private Rigidbody rb;
    private HealthSystem healthSystem;
    private NavMeshPath reusablePath;
    private Transform currentTarget;
    private Vector3 lastKnownPlayerPos;
    private bool hasLastKnownPlayerPos;

    private Transform activeGrenade;
    private Transform lockedGrenadeRef;
    private Vector3 lockedGrenadeOrigin;
    private Vector3 lockedFleeDest;
    private bool hasLockedFleeDest;

    private Vector3 activeCoverPos;
    private Vector3 activePeekPos;
    private bool hasActiveCover;
    private bool canShootDirectlyFromCover;
    private float coverRecheckTimer;

    private bool isLowHpMode;
    private bool isRetreatingToHeal;
    private Vector3 healCoverPos;
    private bool hasHealCoverPos;
    private float healCoverRecheckTimer;
    private float lockedHealRatePerSec;
    private float sideSign;

    private AIState state = AIState.Idle;
    private Vector3 homePos, wanderDest, avoidDest, lastCommittedDest, anchorCombatPos;
    private bool hasCommittedDest, hasAnchorCombatPos, isRetreating;
    private float currentSmoothedSpeed, speedSmoothVelocity;
    private float wanderTimer, scanTimer, fireTimer, loseTimer, alarmTimer, stunTimer, avoidCooldownTimer;
    private int fireIndex;
    private int patrolIndex;
    private int patrolDir = 1;
    private bool isChasingOrEngaged;
    private bool hasWanderDest;
    private bool isHoldingEngagementZone;

    private bool isJumpingStep;
    private float verticalJumpVelocity;
    private Vector3 jumpHorizontalVelocity;
    private float jumpCooldownTimer;

    private Quaternion stunBaseRotation;
    private float stunAnimElapsed;

    private bool HasPatrolPoints()
    {
        if (patrolPoints == null || patrolPoints.Length == 0) return false;
        for (int i = 0; i < patrolPoints.Length; i++)
            if (patrolPoints[i] != null) return true;
        return false;
    }

    private void Awake()
    {
        reusablePath = new NavMeshPath();
        agent = GetComponent<NavMeshAgent>();
        rb = GetComponent<Rigidbody>();
        healthSystem = GetComponent<HealthSystem>();
        sideSign = (GetInstanceID() & 1) == 0 ? 1f : -1f;

        if (agent != null && !agent.enabled) agent.enabled = true;

        if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, navSampleRadius, NavMesh.AllAreas))
        {
            homePos = hit.position;
            if (agent != null && agent.isOnNavMesh) agent.Warp(hit.position);
        }
        else homePos = transform.position;

        ConfigureAgent();
        EnterPatrolState(immediateMove: true);
    }

    private void OnEnable()
    {
        if (healthSystem != null)
        {
            healthSystem.onBiTrungDonChiTiet += HandleDetailedDamage;
        }

        if (agent != null && !agent.enabled) agent.enabled = true;
        if (currentTarget == null && !isSentinel)
        {
            EnterPatrolState(immediateMove: true);
        }
    }

    private void OnDisable()
    {
        if (healthSystem != null)
        {
            healthSystem.onBiTrungDonChiTiet -= HandleDetailedDamage;
        }
    }

    private void HandleDetailedDamage(float damageIntoHealth, bool blockedByShield)
    {
        OnHitByDamage(Mathf.Max(0.01f, damageIntoHealth), null);
    }

    private void ConfigureAgent()
    {
        if (rb != null)
        {
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        if (agent == null) return;
        currentSmoothedSpeed = wanderSpeed;
        agent.speed = wanderSpeed;
        agent.acceleration = Mathf.Max(12f, agentAcceleration);
        agent.angularSpeed = 720f;
        agent.updateRotation = false;
        agent.autoBraking = true;
        agent.stoppingDistance = 0.25f;
        agent.autoTraverseOffMeshLink = true;
        agent.autoRepath = true;
    }

    private void ResetGrenadeFleeLock()
    {
        lockedGrenadeRef = null;
        hasLockedFleeDest = false;
    }

    private void ResetCombatMemory()
    {
        hasActiveCover = false;
        canShootDirectlyFromCover = false;
        isHoldingEngagementZone = false;
        hasAnchorCombatPos = false;
        isRetreating = false;
        hasCommittedDest = false;
        hasHealCoverPos = false;
    }

    private void EnterPatrolState(bool immediateMove = false)
    {
        currentTarget = null;
        hasLastKnownPlayerPos = false;
        isChasingOrEngaged = false;
        avoidDest = Vector3.zero;
        ResetGrenadeFleeLock();
        ResetCombatMemory();

        if (isSentinel)
        {
            state = AIState.Idle;
            if (EnsureAgentReady()) StopAgentSmooth();
            return;
        }

        if (HasPatrolPoints())
        {
            state = AIState.Patrol;
            wanderTimer = 0f;
            if (immediateMove && EnsureAgentReady())
            {
                Transform wp = GetValidPatrolPoint();
                if (wp != null) MoveTo(wp.position, wanderSpeed);
            }
        }
        else
        {
            hasWanderDest = false;
            state = AIState.Wander;
            wanderTimer = 0f;
            if (immediateMove && EnsureAgentReady() && TryPickWanderPoint(out wanderDest))
            {
                hasWanderDest = true;
                MoveTo(wanderDest, wanderSpeed);
            }
        }
    }

    private void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (alarmTimer > 0f) alarmTimer -= dt;
        if (fireTimer > 0f) fireTimer -= dt;
        if (avoidCooldownTimer > 0f) avoidCooldownTimer -= dt;
        if (coverRecheckTimer > 0f) coverRecheckTimer -= dt;
        if (healCoverRecheckTimer > 0f) healCoverRecheckTimer -= dt;
        if (jumpCooldownTimer > 0f) jumpCooldownTimer -= dt;

        if (isJumpingStep)
        {
            UpdateStepJump(dt);
            return;
        }

        bool navReady = EnsureAgentReady();

        if (stunTimer > 0f)
        {
            stunTimer -= dt;
            state = AIState.Stunned;
            if (navReady) StopAgentSmooth();
            UpdateStunRotation(dt);
            if (stunTimer <= 0f)
            {
                transform.rotation = stunBaseRotation;
                if (currentTarget == null) EnterPatrolState(immediateMove: true);
            }
            return;
        }

        ScanGrenadesImmediate();

        if (activeGrenade != null)
        {
            state = AIState.FleeGrenade;
            hasActiveCover = false;
            if (navReady)
            {
                FleeFromLockedDirection(activeGrenade);
                TryTriggerStepJumpIfNeeded(GetMoveDir(), grenadeFleeSpeed);
            }
            return;
        }
        else if (hasLockedFleeDest)
        {
            ResetGrenadeFleeLock();
            hasCommittedDest = false;
        }

        UpdateLowHpDecision(dt, navReady);

        if (isRetreatingToHeal)
        {
            ExecuteRetreatAndHeal(dt, navReady);
            return;
        }

        scanTimer -= dt;
        if (scanTimer <= 0f)
        {
            scanTimer = scanInterval;
            ScanEnvironment();
        }

        if (currentTarget == null)
        {
            isChasingOrEngaged = false;
            isHoldingEngagementZone = false;
            if (isSentinel)
            {
                state = AIState.Idle;
                if (navReady) StopAgentSmooth();
            }
            else
            {
                if (state != AIState.Patrol && state != AIState.Wander && state != AIState.Idle)
                    EnterPatrolState(immediateMove: true);
                if (navReady) HandlePatrolOrWander();
            }
            return;
        }

        lastKnownPlayerPos = currentTarget.position;
        hasLastKnownPlayerPos = true;

        float flatDist = FlatDist(transform.position, currentTarget.position);
        float heightDiff = Mathf.Abs(currentTarget.position.y - transform.position.y);

        if (loseTimer <= 0f && flatDist > GetVisionRadius())
        {
            EnterPatrolState(immediateMove: true);
            return;
        }

        RaycastHit wallHit = default;
        bool wallAhead = avoidCooldownTimer <= 0f && CheckWallAhead(out wallHit);
        UpdateRangeState(flatDist, heightDiff, wallAhead, wallHit);
        ExecuteRangeState(flatDist, heightDiff, navReady);
    }

    private void UpdateLowHpDecision(float dt, bool navReady)
    {
        if (healthSystem == null || healthSystem.DaChet)
        {
            isLowHpMode = false;
            isRetreatingToHeal = false;
            return;
        }

        float hpRatio = healthSystem.TiLeMau;

        if (!isLowHpMode && hpRatio <= lowHpThreshold)
        {
            isLowHpMode = true;
            float missingToTarget = Mathf.Max(1f, (healthSystem.MauToiDa * healTargetThreshold) - healthSystem.MauHienTai);
            lockedHealRatePerSec = missingToTarget / Mathf.Max(0.5f, healDurationToTarget);
            hasHealCoverPos = false;
        }
        else if (isLowHpMode && hpRatio >= healTargetThreshold)
        {
            isLowHpMode = false;
            isRetreatingToHeal = false;
            hasHealCoverPos = false;
            lockedHealRatePerSec = 0f;
            hasCommittedDest = false;
            return;
        }

        if (!isLowHpMode)
        {
            isRetreatingToHeal = false;
            return;
        }

        int allyCount = CountNearbyAllies(out _);
        if (allyCount >= Mathf.Max(1, minAlliesForSupport))
        {
            if (isRetreatingToHeal)
            {
                isRetreatingToHeal = false;
                hasHealCoverPos = false;
                hasCommittedDest = false;
            }
        }
        else
        {
            if (!isRetreatingToHeal)
            {
                isRetreatingToHeal = true;
                hasActiveCover = false;
                hasHealCoverPos = false;
                hasCommittedDest = false;
            }
        }
    }

    private int CountNearbyAllies(out Transform allyClosestToThreat)
    {
        allyClosestToThreat = null;
        int validAllies = 0;
        float bestThreatDist = float.MaxValue;
        Vector3 threatPos = currentTarget != null ? currentTarget.position : (hasLastKnownPlayerPos ? lastKnownPlayerPos : transform.position);

        int mask = enemyLayer.value != 0 ? enemyLayer.value : ~0;
        int count = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up * heightOffset, allySupportCheckRadius, AllyScanBuffer, mask, QueryTriggerInteraction.Collide);

        HashSet<Transform> countedRoots = new HashSet<Transform>();
        for (int i = 0; i < count; i++)
        {
            Collider col = AllyScanBuffer[i];
            if (col == null) continue;

            Transform root = col.transform.root;
            if (root == transform.root || countedRoots.Contains(root)) continue;

            RangedEnemyAI rAi = col.GetComponentInParent<RangedEnemyAI>();
            MeleeEnemyAI mAi = col.GetComponentInParent<MeleeEnemyAI>();
            if (rAi == null && mAi == null) continue;

            HealthSystem allyHp = col.GetComponentInParent<HealthSystem>();
            if (allyHp != null)
            {
                if (allyHp.DaChet) continue;
                if (requireHealthyAlliesForShield && allyHp.TiLeMau <= lowHpThreshold) continue;
            }

            countedRoots.Add(root);
            validAllies++;

            float dToThreat = FlatDist(root.position, threatPos);
            if (dToThreat < bestThreatDist)
            {
                bestThreatDist = dToThreat;
                allyClosestToThreat = root;
            }
        }

        return validAllies;
    }

    private void ExecuteRetreatAndHeal(float dt, bool navReady)
    {
        state = AIState.RetreatToHeal;

        if (currentTarget == null)
        {
            Transform fallback = FindPlayerInRangeFallback();
            if (fallback != null)
            {
                currentTarget = fallback;
                lastKnownPlayerPos = fallback.position;
                hasLastKnownPlayerPos = true;
            }
        }
        else
        {
            lastKnownPlayerPos = currentTarget.position;
            hasLastKnownPlayerPos = true;
        }

        Vector3 threatPos = currentTarget != null ? currentTarget.position : (hasLastKnownPlayerPos ? lastKnownPlayerPos : transform.position - transform.forward * 10f);

        bool needNewCover = !hasHealCoverPos || !IsPositionBlockedFromThreat(healCoverPos, threatPos);
        if (needNewCover && healCoverRecheckTimer <= 0f)
        {
            healCoverRecheckTimer = 0.35f;
            hasHealCoverPos = TryFindHealBlindspot(threatPos, out healCoverPos);
            if (hasHealCoverPos) hasCommittedDest = false;
        }

        if (hasHealCoverPos)
        {
            float distToCover = FlatDist(transform.position, healCoverPos);
            if (distToCover > arriveThreshold * 0.85f)
            {
                if (navReady)
                {
                    MoveTo(healCoverPos, retreatToHealSpeed);
                    Vector3 dir = GetMoveDir();
                    FaceDir(dir);
                    TryTriggerStepJumpIfNeeded(dir, retreatToHealSpeed);
                }
            }
            else
            {
                if (navReady) StopAgentSmooth();
                FaceDir(threatPos - transform.position);

                if (healthSystem != null && !healthSystem.DaChet && healthSystem.TiLeMau < healTargetThreshold)
                {
                    float rate = lockedHealRatePerSec > 0f
                        ? lockedHealRatePerSec
                        : (healthSystem.MauToiDa * (healTargetThreshold - lowHpThreshold)) / Mathf.Max(0.5f, healDurationToTarget);
                    healthSystem.HoiMau(rate * dt);
                }
            }
        }
        else
        {
            Vector3 away = transform.position - threatPos;
            away.y = 0f;
            if (away.sqrMagnitude < 0.001f) away = -transform.forward;
            Vector3 fleePoint = transform.position + away.normalized * 8f;
            if (navReady && NavMesh.SamplePosition(fleePoint, out NavMeshHit hit, navSampleRadius * 1.5f, NavMesh.AllAreas))
            {
                MoveTo(hit.position, retreatToHealSpeed);
                FaceDir(GetMoveDir());
            }
        }
    }

    private bool TryFindHealBlindspot(Vector3 threatPos, out Vector3 outCoverPos)
    {
        outCoverPos = transform.position;
        if (agent == null || !agent.isOnNavMesh) return false;

        int hitCount = Physics.OverlapSphereNonAlloc(transform.position, healCoverSearchRadius, CoverOverlapBuffer, ~0, QueryTriggerInteraction.Collide);
        float bestScore = float.MinValue;
        bool found = false;

        for (int i = 0; i < hitCount; i++)
        {
            Collider col = CoverOverlapBuffer[i];
            if (col == null || col.transform == transform || col.transform.IsChildOf(transform)) continue;
            if (!MatchesAnyCoverTag(col.gameObject)) continue;

            Bounds b = col.bounds;
            Vector3 center = new Vector3(b.center.x, transform.position.y, b.center.z);
            Vector3 awayFromThreat = center - threatPos;
            awayFromThreat.y = 0f;
            if (awayFromThreat.sqrMagnitude < 0.01f) continue;
            awayFromThreat.Normalize();

            float standoff = Mathf.Max(b.extents.x, b.extents.z) + agent.radius + 0.75f;
            Vector3 rawCover = center + awayFromThreat * standoff;

            if (!NavMesh.SamplePosition(rawCover, out NavMeshHit coverHit, navSampleRadius, NavMesh.AllAreas))
                continue;

            if (!IsPositionBlockedFromThreat(coverHit.position, threatPos))
                continue;

            if (!agent.CalculatePath(coverHit.position, reusablePath) || reusablePath.status != NavMeshPathStatus.PathComplete)
                continue;

            float distToThreat = FlatDist(coverHit.position, threatPos);
            float distFromSelf = FlatDist(transform.position, coverHit.position);

            float crowdPenalty = 0f;
            int nearbyAllies = Physics.OverlapSphereNonAlloc(coverHit.position, 2.2f, AllyScanBuffer, enemyLayer.value != 0 ? enemyLayer.value : ~0, QueryTriggerInteraction.Collide);
            for (int a = 0; a < nearbyAllies; a++)
            {
                if (AllyScanBuffer[a] != null && AllyScanBuffer[a].transform.root != transform.root)
                {
                    crowdPenalty -= 12f;
                    break;
                }
            }

            float score = distToThreat * 1.2f - distFromSelf * 0.7f + crowdPenalty;
            if (score > bestScore)
            {
                bestScore = score;
                outCoverPos = coverHit.position;
                found = true;
            }
        }

        return found;
    }

    private bool TryFindBehindAllyPosition(Transform shieldAlly, Vector3 threatPos, out Vector3 standPos)
    {
        standPos = transform.position;
        if (shieldAlly == null || agent == null || !agent.isOnNavMesh) return false;

        Vector3 awayFromThreat = shieldAlly.position - threatPos;
        awayFromThreat.y = 0f;
        if (awayFromThreat.sqrMagnitude < 0.001f) awayFromThreat = -transform.forward;
        awayFromThreat.Normalize();

        Vector3 sideDir = Vector3.Cross(Vector3.up, awayFromThreat).normalized * sideSign;
        Vector3[] candidates =
        {
            shieldAlly.position + awayFromThreat * behindAllyDistance + sideDir * behindAllySideJitter,
            shieldAlly.position + awayFromThreat * behindAllyDistance - sideDir * behindAllySideJitter,
            shieldAlly.position + awayFromThreat * (behindAllyDistance + 1.2f)
        };

        for (int i = 0; i < candidates.Length; i++)
        {
            if (!NavMesh.SamplePosition(candidates[i], out NavMeshHit hit, navSampleRadius, NavMesh.AllAreas))
                continue;

            if (!agent.CalculatePath(hit.position, reusablePath) || reusablePath.status != NavMeshPathStatus.PathComplete)
                continue;

            if (CanFireFromPointToThreat(hit.position, threatPos))
            {
                standPos = hit.position;
                return true;
            }
        }

        if (NavMesh.SamplePosition(candidates[0], out NavMeshHit fallbackHit, navSampleRadius, NavMesh.AllAreas))
        {
            standPos = fallbackHit.position;
            return true;
        }

        return false;
    }

    private bool TryTriggerStepJumpIfNeeded(Vector3 moveDir, float desiredSpeed)
    {
        if (!enableStepJump || isJumpingStep || jumpCooldownTimer > 0f) return false;
        if (agent == null || !agent.isOnNavMesh) return false;

        Vector3 dir = new Vector3(moveDir.x, 0f, moveDir.z);
        if (dir.sqrMagnitude < 0.01f) dir = new Vector3(transform.forward.x, 0f, transform.forward.z);
        if (dir.sqrMagnitude < 0.001f) return false;
        dir.Normalize();

        Vector3 probeOrigin = transform.position + dir * stepJumpProbeDistance + Vector3.up * (maxJumpStepHeight + 0.35f);
        if (!Physics.Raycast(probeOrigin, Vector3.down, out RaycastHit downHit, maxJumpStepHeight + 0.6f, jumpObstacleMask, QueryTriggerInteraction.Ignore))
            return false;

        if (downHit.collider != null && (downHit.transform == transform || downHit.transform.IsChildOf(transform)))
            return false;

        float stepHeight = downHit.point.y - transform.position.y;
        if (stepHeight < minJumpStepHeight || stepHeight > maxJumpStepHeight)
            return false;

        Vector3 horizontalProbeStart = transform.position + Vector3.up * Mathf.Max(0.25f, maxStepHeight);
        if (Physics.Raycast(horizontalProbeStart, dir, out RaycastHit wallBlock, stepJumpProbeDistance + 0.2f, jumpObstacleMask, QueryTriggerInteraction.Ignore))
        {
            if (wallBlock.collider != null && wallBlock.transform != transform && !wallBlock.transform.IsChildOf(transform))
            {
                if (wallBlock.point.y > downHit.point.y + 0.25f && Vector3.Angle(wallBlock.normal, Vector3.up) > maxWalkableSlopeAngle)
                    return false;
            }
        }

        isJumpingStep = true;
        jumpCooldownTimer = jumpCooldown;
        float neededUpVel = Mathf.Sqrt(Mathf.Max(0.5f, stepHeight + 0.35f) * 2f * Mathf.Max(5f, jumpGravity));
        verticalJumpVelocity = Mathf.Max(jumpUpSpeed, neededUpVel);
        float fwdSpeed = Mathf.Max(desiredSpeed, jumpForwardSpeed);
        jumpHorizontalVelocity = dir * fwdSpeed;

        hasCommittedDest = false;
        agent.updatePosition = false;
        agent.isStopped = true;
        FaceDir(dir);
        return true;
    }

    private void UpdateStepJump(float dt)
    {
        verticalJumpVelocity -= Mathf.Max(5f, jumpGravity) * dt;
        Vector3 delta = jumpHorizontalVelocity * dt + Vector3.up * (verticalJumpVelocity * dt);
        transform.position += delta;

        if (verticalJumpVelocity <= 0f)
        {
            if (NavMesh.SamplePosition(transform.position + Vector3.down * 0.2f, out NavMeshHit navHit, 1.35f, NavMesh.AllAreas))
            {
                if (Mathf.Abs(transform.position.y - navHit.position.y) <= 0.45f)
                {
                    FinishStepJump(navHit.position);
                    return;
                }
            }

            if (Physics.Raycast(transform.position + Vector3.up * 0.2f, Vector3.down, out RaycastHit groundHit, 0.55f, jumpObstacleMask, QueryTriggerInteraction.Ignore))
            {
                if (groundHit.collider != null && groundHit.transform != transform && !groundHit.transform.IsChildOf(transform))
                {
                    Vector3 landPos = NavMesh.SamplePosition(groundHit.point, out NavMeshHit hit, navSampleRadius, NavMesh.AllAreas)
                        ? hit.position
                        : groundHit.point;
                    FinishStepJump(landPos);
                }
            }
        }
    }

    private void FinishStepJump(Vector3 landPosition)
    {
        isJumpingStep = false;
        verticalJumpVelocity = 0f;
        jumpHorizontalVelocity = Vector3.zero;
        transform.position = landPosition;

        if (agent != null)
        {
            if (!agent.enabled) agent.enabled = true;
            agent.updatePosition = true;
            if (agent.isOnNavMesh)
            {
                agent.Warp(landPosition);
                agent.isStopped = false;
            }
            else if (NavMesh.SamplePosition(landPosition, out NavMeshHit hit, navSampleRadius, NavMesh.AllAreas))
            {
                agent.Warp(hit.position);
                transform.position = hit.position;
                agent.isStopped = false;
            }
        }

        hasCommittedDest = false;
    }

    private void ScanGrenadesImmediate()
    {
        if (string.IsNullOrWhiteSpace(grenadeTag) || grenadeDangerRadius <= 0f)
        {
            activeGrenade = null;
            return;
        }

        Vector3 eye = transform.position + Vector3.up * heightOffset;
        float effectiveDangerRadius = activeGrenade != null
            ? grenadeDangerRadius + Mathf.Max(0.5f, grenadeSafeExitBuffer)
            : grenadeDangerRadius;

        int count = Physics.OverlapSphereNonAlloc(eye, effectiveDangerRadius, ScanBuffer, ~0, QueryTriggerInteraction.Collide);
        Transform nearestGrenade = null;
        float bestD2 = effectiveDangerRadius * effectiveDangerRadius;

        for (int i = 0; i < count; i++)
        {
            Collider col = ScanBuffer[i];
            if (col == null) continue;
            GameObject gObj = MatchTagUpwards(col.gameObject, grenadeTag);
            if (gObj != null)
            {
                float d2 = (gObj.transform.position - eye).sqrMagnitude;
                if (d2 <= bestD2)
                {
                    bestD2 = d2;
                    nearestGrenade = gObj.transform;
                }
            }
        }

        activeGrenade = nearestGrenade;
    }

    public void OnHitByDamage(float damageTaken, Transform attacker = null)
    {
        if (damageTaken <= 0f || stunTimer > 0f) return;

        Transform source = attacker != null ? attacker : FindPlayerInRangeFallback();
        if (source != null)
        {
            currentTarget = source;
            lastKnownPlayerPos = source.position;
            hasLastKnownPlayerPos = true;
        }

        isChasingOrEngaged = true;
        loseTimer = loseTargetGraceTime;

        if (activeGrenade != null) return;

        if (currentTarget != null)
        {
            if (!isRetreatingToHeal)
            {
                state = isSentinel ? AIState.Attack : (isLowHpMode ? AIState.SupportBehindAllies : AIState.MoveToRange);
                FaceDir(currentTarget.position - transform.position);
            }
            AlertEnemiesInLayer(currentTarget);
        }
        else
        {
            ScanEnvironment(ignoreCover: true);
            if (currentTarget != null) AlertEnemiesInLayer(currentTarget);
        }
    }

    public void TakeDamage(float amount)
    {
        OnHitByDamage(amount, null);
    }

    private Transform FindPlayerInRangeFallback()
    {
        if (playerLayer.value == 0) return null;
        float r = Mathf.Max(GetVisionRadius() * 2f, 40f);
        int count = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up * heightOffset, r, ScanBuffer, playerLayer, QueryTriggerInteraction.Collide);
        Transform best = null;
        float bestD2 = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            Collider c = ScanBuffer[i];
            if (c == null) continue;
            float d2 = (c.transform.position - transform.position).sqrMagnitude;
            if (d2 < bestD2) { bestD2 = d2; best = c.transform; }
        }
        return best;
    }

    public void ReceivePlayerAlert(Transform player)
    {
        if (player == null || stunTimer > 0f) return;
        currentTarget = player;
        lastKnownPlayerPos = player.position;
        hasLastKnownPlayerPos = true;
        isChasingOrEngaged = true;
        loseTimer = loseTargetGraceTime;

        if (activeGrenade == null && !isSentinel && !isRetreatingToHeal)
            state = isLowHpMode ? AIState.SupportBehindAllies : AIState.MoveToRange;
    }

    public void ApplyStun(float duration = -1f)
    {
        float d = duration > 0f ? duration : stunDuration;
        if (d <= 0f) return;
        if (stunTimer <= 0f) stunBaseRotation = transform.rotation;
        stunTimer = Mathf.Max(stunTimer, d);
        stunAnimElapsed = 0f;
        activeGrenade = null;
        ResetGrenadeFleeLock();
        state = AIState.Stunned;
        if (EnsureAgentReady()) StopAgentSmooth();
        UpdateStunRotation(0f);
    }

    private void UpdateStunRotation(float dt)
    {
        stunAnimElapsed += dt;
        float angle = Mathf.Sin(stunAnimElapsed * stunShakeSpeed) * stunTiltAngle;
        transform.rotation = stunBaseRotation * Quaternion.Euler(0f, angle, angle * 0.5f);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other != null && !string.IsNullOrWhiteSpace(flashTag) && MatchTagUpwards(other.gameObject, flashTag) != null)
            ApplyStun();
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (collision?.collider != null && !string.IsNullOrWhiteSpace(flashTag) && MatchTagUpwards(collision.collider.gameObject, flashTag) != null)
            ApplyStun();
    }

    private void AlertEnemiesInLayer(Transform target)
    {
        if (target == null || enemyLayer.value == 0 || alarmTimer > 0f) return;
        alarmTimer = alarmCooldown;

        foreach (MeleeEnemyAI m in FindObjectsByType<MeleeEnemyAI>(FindObjectsSortMode.None))
            if (m != null && m.isActiveAndEnabled && (enemyLayer.value & (1 << m.gameObject.layer)) != 0)
                m.ReceivePlayerAlert(target);

        foreach (RangedEnemyAI r in FindObjectsByType<RangedEnemyAI>(FindObjectsSortMode.None))
            if (r != null && r.isActiveAndEnabled && (enemyLayer.value & (1 << r.gameObject.layer)) != 0)
                r.ReceivePlayerAlert(target);
    }

    private void ScanEnvironment(bool ignoreCover = false)
    {
        Vector3 eye = transform.position + Vector3.up * heightOffset;
        float activeRadius = GetVisionRadius();
        GetEffectiveVerticalBounds(out float upperH, out float lowerH);

        int count = Physics.OverlapSphereNonAlloc(eye, activeRadius, ScanBuffer, playerLayer, QueryTriggerInteraction.Collide);

        Transform bestPlayer = null;
        float bestPlayerD2 = activeRadius * activeRadius;

        for (int i = 0; i < count; i++)
        {
            Collider col = ScanBuffer[i];
            if (col == null) continue;

            Vector3 targetPos = col.transform.position;
            float deltaY = targetPos.y - eye.y;
            if (deltaY > upperH || deltaY < -lowerH) continue;

            Vector3 flatDiff = targetPos - transform.position;
            flatDiff.y = 0f;
            float flatD2 = flatDiff.sqrMagnitude;
            if (flatD2 > bestPlayerD2) continue;

            float flatDist = Mathf.Sqrt(flatD2);
            if (!ignoreCover && !CanSeeTargetWithCoverRules(eye, col.transform, flatDist)) continue;

            bestPlayerD2 = flatD2;
            bestPlayer = col.transform;
        }

        if (bestPlayer != null)
        {
            bool newlySpotted = currentTarget != bestPlayer || !isChasingOrEngaged;
            currentTarget = bestPlayer;
            lastKnownPlayerPos = bestPlayer.position;
            hasLastKnownPlayerPos = true;
            isChasingOrEngaged = true;
            loseTimer = loseTargetGraceTime;
            if (newlySpotted) AlertEnemiesInLayer(currentTarget);
        }
        else if (currentTarget != null && !ignoreCover)
        {
            loseTimer -= scanInterval;
            float distToLostTarget = FlatDist(transform.position, currentTarget.position);
            if (loseTimer <= 0f || distToLostTarget > GetVisionRadius() * 1.2f)
            {
                EnterPatrolState(immediateMove: true);
            }
        }
    }

    private bool CanSeeTargetWithCoverRules(Vector3 eye, Transform candidate, float flatDist)
    {
        if (candidate == null) return false;
        bool blockedByCover = IsPathOrTargetInCover(eye, candidate);
        if (!blockedByCover) return true;

        float maxEngage = preferredAttackRadius + Mathf.Max(0f, chaseResumeBuffer);
        if (isChasingOrEngaged && flatDist <= maxEngage)
            return true;

        return false;
    }

    private bool IsPathOrTargetInCover(Vector3 eye, Transform candidate)
    {
        Vector3 targetCenter = candidate.position + Vector3.up * heightOffset;

        int targetCoverCount = Physics.OverlapSphereNonAlloc(targetCenter, 0.35f, CoverOverlapBuffer, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < targetCoverCount; i++)
        {
            Collider c = CoverOverlapBuffer[i];
            if (c == null || c.transform == candidate || c.transform.IsChildOf(candidate)) continue;
            if (MatchesAnyCoverTag(c.gameObject)) return true;
        }

        Vector3 toTarget = targetCenter - eye;
        float dist = toTarget.magnitude;
        if (dist <= 0.01f) return false;

        RaycastHit[] hits = Physics.RaycastAll(eye, toTarget / dist, dist, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < hits.Length; i++)
        {
            GameObject hitObj = hits[i].collider?.gameObject;
            if (hitObj == null || hitObj.transform == candidate || hitObj.transform.IsChildOf(candidate) || hitObj.transform == transform || hitObj.transform.IsChildOf(transform))
                continue;
            if (MatchesAnyCoverTag(hitObj)) return true;
        }

        return false;
    }

    private bool MatchesAnyCoverTag(GameObject obj)
    {
        if (obj == null || coverTags == null) return false;
        for (int i = 0; i < coverTags.Length; i++)
        {
            string t = coverTags[i];
            if (!string.IsNullOrWhiteSpace(t) && MatchTagUpwards(obj, t) != null)
                return true;
        }
        return false;
    }

    private void FleeFromLockedDirection(Transform threat)
    {
        if (threat == null || agent == null || !agent.isOnNavMesh) return;

        bool grenadeChanged = lockedGrenadeRef != threat;
        bool grenadeMovedFar = hasLockedFleeDest &&
                               (threat.position - lockedGrenadeOrigin).sqrMagnitude > grenadeRepathThreshold * grenadeRepathThreshold;
        float safeExitRadius = grenadeDangerRadius + Mathf.Max(0.5f, grenadeSafeExitBuffer);

        if (!hasLockedFleeDest || grenadeChanged || grenadeMovedFar)
        {
            if (TryFindFurthestSafePoint(threat.position, out Vector3 bestEscapePos))
            {
                lockedGrenadeRef = threat;
                lockedGrenadeOrigin = threat.position;
                lockedFleeDest = bestEscapePos;
                hasLockedFleeDest = true;
                hasCommittedDest = false;
            }
        }

        if (hasLockedFleeDest)
        {
            bool reachedFleeSpot = FlatDist(transform.position, lockedFleeDest) <= arriveThreshold;
            bool outsideDanger = FlatDist(transform.position, threat.position) >= safeExitRadius;

            if (reachedFleeSpot && outsideDanger)
            {
                StopAgentSmooth();
                FaceDir(threat.position - transform.position);
            }
            else
            {
                MoveTo(lockedFleeDest, grenadeFleeSpeed);
                FaceDir(GetMoveDir());
            }
        }
    }

    private bool TryFindFurthestSafePoint(Vector3 threatPos, out Vector3 bestPoint)
    {
        Vector3 awayDir = transform.position - threatPos;
        awayDir.y = 0f;
        if (awayDir.sqrMagnitude < 0.001f) awayDir = -transform.forward;
        awayDir.Normalize();

        float bestScore = float.MinValue;
        bestPoint = transform.position;
        bool foundAny = false;

        const int angleSamples = 12;
        float[] distanceMultipliers = { 1f, 0.75f };

        for (int m = 0; m < distanceMultipliers.Length; m++)
        {
            float dist = Mathf.Max(4f, grenadeFleeDistance) * distanceMultipliers[m];
            for (int i = 0; i < angleSamples; i++)
            {
                float angle = (360f / angleSamples) * i;
                Vector3 candidateDir = Quaternion.Euler(0f, angle, 0f) * awayDir;
                Vector3 rawCandidate = transform.position + candidateDir * dist;

                if (!NavMesh.SamplePosition(rawCandidate, out NavMeshHit hit, navSampleRadius * 1.5f, NavMesh.AllAreas))
                    continue;

                if (!agent.CalculatePath(hit.position, reusablePath) || reusablePath.status == NavMeshPathStatus.PathInvalid)
                    continue;

                Vector3 actualEnd = reusablePath.corners.Length > 0
                    ? reusablePath.corners[reusablePath.corners.Length - 1]
                    : hit.position;

                float distFromThreat = FlatDist(actualEnd, threatPos);
                float alignmentBonus = Vector3.Dot(candidateDir, awayDir) * 2.5f;
                float partialPenalty = reusablePath.status == NavMeshPathStatus.PathPartial ? -4f : 0f;

                float minPathThreatDist = GetMinDistanceToPath(threatPos, reusablePath.corners);
                float dangerPassPenalty = minPathThreatDist < 2.2f ? -14f : 0f;

                float score = distFromThreat + alignmentBonus + partialPenalty + dangerPassPenalty;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestPoint = actualEnd;
                    foundAny = true;
                }
            }
        }

        return foundAny;
    }

    private float GetMinDistanceToPath(Vector3 point, Vector3[] corners)
    {
        if (corners == null || corners.Length == 0) return float.MaxValue;
        float minD = Vector3.Distance(point, corners[0]);
        for (int i = 0; i < corners.Length - 1; i++)
        {
            Vector3 a = corners[i];
            Vector3 b = corners[i + 1];
            Vector3 ab = b - a;
            float lenSqr = ab.sqrMagnitude;
            float t = lenSqr > 0.0001f ? Mathf.Clamp01(Vector3.Dot(point - a, ab) / lenSqr) : 0f;
            Vector3 proj = a + ab * t;
            float d = Vector3.Distance(point, proj);
            if (d < minD) minD = d;
        }
        return minD;
    }

    private void UpdateRangeState(float flatDist, float heightDiff, bool wallAhead, RaycastHit wallHit)
    {
        if (state == AIState.AvoidWall)
        {
            if (FlatDist(transform.position, avoidDest) <= arriveThreshold || !wallAhead)
            {
                avoidCooldownTimer = 0.6f;
                state = isLowHpMode ? AIState.SupportBehindAllies : (isHoldingEngagementZone ? AIState.Attack : AIState.MoveToRange);
            }
            return;
        }

        if (flatDist > GetVisionRadius() && loseTimer <= 0f)
        {
            EnterPatrolState(immediateMove: true);
            return;
        }

        isChasingOrEngaged = true;
        if (isSentinel) { state = AIState.Attack; return; }

        if (isLowHpMode)
        {
            state = AIState.SupportBehindAllies;
            return;
        }

        bool differentElevation = heightDiff > combatVerticalTolerance;
        float chaseResumeRadius = preferredAttackRadius + Mathf.Max(1.0f, chaseResumeBuffer);

        if (!differentElevation && flatDist <= preferredAttackRadius)
        {
            isHoldingEngagementZone = true;
            if (!hasAnchorCombatPos)
            {
                anchorCombatPos = transform.position;
                hasAnchorCombatPos = true;
            }
        }
        else if (differentElevation || flatDist > chaseResumeRadius)
        {
            isHoldingEngagementZone = false;
            hasAnchorCombatPos = false;
            hasActiveCover = false;
            canShootDirectlyFromCover = false;
        }

        bool needsToChase = !isHoldingEngagementZone;

        float hardRetreatThreshold = Mathf.Max(0.5f, minSafeRadius - Mathf.Max(0f, retreatBuffer));
        if (!differentElevation)
        {
            if (flatDist < hardRetreatThreshold) isRetreating = true;
            else if (flatDist >= minSafeRadius) isRetreating = false;
        }
        else
        {
            isRetreating = false;
        }

        bool tooCloseToPlayer = isRetreating;

        if ((needsToChase || tooCloseToPlayer) && wallAhead && TryFindAvoidPoint(wallHit.normal, out avoidDest))
        {
            avoidCooldownTimer = 0.45f;
            state = AIState.AvoidWall;
            return;
        }

        if (needsToChase)
        {
            state = AIState.MoveToRange;
            return;
        }

        if (tooCloseToPlayer)
        {
            hasActiveCover = false;
            MoveAway();
            state = AIState.Attack;
            return;
        }

        if (preferCoverInCombat && coverSearchRadius > 0f && coverTags != null && coverTags.Length > 0)
        {
            bool coverInvalid = !hasActiveCover ||
                                !IsPointStillSafeCover(activeCoverPos, currentTarget.position) ||
                                FlatDist(activeCoverPos, currentTarget.position) > chaseResumeRadius ||
                                FlatDist(activeCoverPos, currentTarget.position) < hardRetreatThreshold;

            if (coverInvalid && coverRecheckTimer <= 0f)
            {
                coverRecheckTimer = 0.6f;
                hasActiveCover = TryFindTacticalCover(currentTarget.position, out activeCoverPos, out activePeekPos, out canShootDirectlyFromCover);
            }

            if (hasActiveCover)
            {
                state = AIState.TakeCover;
                return;
            }
        }

        state = AIState.Attack;
    }

    private void ExecuteRangeState(float flatDist, float heightDiff, bool navReady)
    {
        Vector3 targetPos = currentTarget != null ? currentTarget.position : (hasLastKnownPlayerPos ? lastKnownPlayerPos : transform.position);

        switch (state)
        {
            case AIState.Idle:
                if (navReady) StopAgentSmooth();
                break;

            case AIState.SupportBehindAllies:
                float slowSpeed = moveSpeed * Mathf.Clamp(lowHpSupportSpeedMultiplier, 0.2f, 1f);
                CountNearbyAllies(out Transform frontAlly);

                if (navReady && frontAlly != null && TryFindBehindAllyPosition(frontAlly, targetPos, out Vector3 supportPos))
                {
                    if (FlatDist(transform.position, supportPos) > arriveThreshold * 0.7f)
                    {
                        MoveTo(supportPos, slowSpeed);
                        TryTriggerStepJumpIfNeeded(GetMoveDir(), slowSpeed);
                    }
                    else
                    {
                        StopAgentSmooth();
                    }
                }
                else if (navReady)
                {
                    StopAgentSmooth();
                }

                FaceDir(targetPos - transform.position);
                if (fireTimer <= 0f && CanShoot())
                {
                    Fire();
                    fireTimer = fireCooldown;
                }
                break;

            case AIState.MoveToRange:
                if (navReady)
                {
                    MoveTo(targetPos, moveSpeed);
                    Vector3 dir = GetMoveDir();
                    FaceDir(dir);
                    TryTriggerStepJumpIfNeeded(dir, moveSpeed);
                }
                else FaceDir(targetPos - transform.position);
                break;

            case AIState.AvoidWall:
                if (navReady)
                {
                    MoveTo(avoidDest, moveSpeed);
                    Vector3 dir = GetMoveDir();
                    FaceDir(dir);
                    TryTriggerStepJumpIfNeeded(dir, moveSpeed);
                }
                break;

            case AIState.TakeCover:
                if (!hasActiveCover)
                {
                    state = AIState.Attack;
                    break;
                }

                bool shootFromCoverNow = shootFromBlindspotWhenClear && canShootDirectlyFromCover;
                bool readyToPeekAndShoot = !shootFromCoverNow && fireTimer <= Mathf.Max(0.15f, peekBeforeFireDuration);
                Vector3 desiredStandPos = (readyToPeekAndShoot && !shootFromCoverNow) ? activePeekPos : activeCoverPos;
                float distToStand = FlatDist(transform.position, desiredStandPos);

                if (navReady)
                {
                    if (distToStand > arriveThreshold * 0.65f)
                    {
                        MoveTo(desiredStandPos, moveSpeed);
                        Vector3 dir = GetMoveDir();
                        FaceDir(readyToPeekAndShoot ? (targetPos - transform.position) : dir);
                        TryTriggerStepJumpIfNeeded(dir, moveSpeed);
                    }
                    else
                    {
                        StopAgentSmooth();
                        FaceDir(targetPos - transform.position);
                    }
                }
                else
                {
                    FaceDir(targetPos - transform.position);
                }

                bool inFiringSpot = shootFromCoverNow
                    ? distToStand <= arriveThreshold * 0.9f
                    : (!readyToPeekAndShoot || distToStand <= arriveThreshold * 0.9f);

                if (fireTimer <= 0f && inFiringSpot && CanShoot())
                {
                    Fire();
                    fireTimer = fireCooldown;
                }
                break;

            case AIState.Attack:
                if (navReady)
                {
                    if (!isRetreating)
                    {
                        StopAgentSmooth();
                    }
                    else
                    {
                        TryTriggerStepJumpIfNeeded(GetMoveDir(), moveSpeed);
                    }
                }

                FaceDir(targetPos - transform.position);
                if (fireTimer <= 0f && CanShoot())
                {
                    Fire();
                    fireTimer = fireCooldown;
                }
                break;
        }
    }

    private bool TryFindTacticalCover(Vector3 threatPos, out Vector3 outCoverPos, out Vector3 outPeekPos, out bool outCanShootFromCover)
    {
        outCoverPos = transform.position;
        outPeekPos = transform.position;
        outCanShootFromCover = false;

        if (agent == null || !agent.isOnNavMesh) return false;

        int hitCount = Physics.OverlapSphereNonAlloc(transform.position, coverSearchRadius, CoverOverlapBuffer, ~0, QueryTriggerInteraction.Collide);
        if (hitCount <= 0) return false;

        float bestScore = float.MinValue;
        bool found = false;
        float maxEngage = preferredAttackRadius + Mathf.Max(1.0f, chaseResumeBuffer);

        for (int i = 0; i < hitCount; i++)
        {
            Collider col = CoverOverlapBuffer[i];
            if (col == null || col.transform == transform || col.transform.IsChildOf(transform)) continue;
            if (!MatchesAnyCoverTag(col.gameObject)) continue;

            Bounds b = col.bounds;
            Vector3 center = new Vector3(b.center.x, transform.position.y, b.center.z);
            Vector3 awayFromThreat = center - threatPos;
            awayFromThreat.y = 0f;
            if (awayFromThreat.sqrMagnitude < 0.01f) continue;
            awayFromThreat.Normalize();

            float standoff = Mathf.Max(b.extents.x, b.extents.z) + agent.radius + 0.65f;
            Vector3 rawCover = center + awayFromThreat * standoff;

            if (!NavMesh.SamplePosition(rawCover, out NavMeshHit coverHit, navSampleRadius, NavMesh.AllAreas))
                continue;

            float distToThreat = FlatDist(coverHit.position, threatPos);
            if (distToThreat < minSafeRadius || distToThreat > maxEngage) continue;
            if (Mathf.Abs(coverHit.position.y - threatPos.y) > combatVerticalTolerance) continue;

            if (!IsPositionBlockedFromThreat(coverHit.position, threatPos)) continue;

            if (!agent.CalculatePath(coverHit.position, reusablePath) || reusablePath.status != NavMeshPathStatus.PathComplete)
                continue;

            bool directShotFromCover = CanFireFromPointToThreat(coverHit.position, threatPos);

            Vector3 sideDir = Vector3.Cross(Vector3.up, awayFromThreat).normalized;
            float sideOffset = Mathf.Max(b.extents.x, b.extents.z) + agent.radius + Mathf.Max(0.85f, blindspotSideOffset);
            Vector3[] peekCandidates =
            {
                coverHit.position + sideDir * sideOffset,
                coverHit.position - sideDir * sideOffset
            };

            Vector3 validPeek = coverHit.position;
            bool hasValidPeek = directShotFromCover;
            for (int p = 0; p < peekCandidates.Length; p++)
            {
                if (NavMesh.SamplePosition(peekCandidates[p], out NavMeshHit peekHit, 2f, NavMesh.AllAreas))
                {
                    if (!IsPositionBlockedFromThreat(peekHit.position, threatPos) && CanFireFromPointToThreat(peekHit.position, threatPos))
                    {
                        validPeek = peekHit.position;
                        hasValidPeek = true;
                        break;
                    }
                }
            }

            if (!hasValidPeek) continue;

            float distFromSelf = FlatDist(transform.position, coverHit.position);
            float blindspotBonus = directShotFromCover ? 8f : 0f;
            float score = 15f - distFromSelf + (distToThreat * 0.4f) + blindspotBonus;

            if (score > bestScore)
            {
                bestScore = score;
                outCoverPos = coverHit.position;
                outPeekPos = validPeek;
                outCanShootFromCover = directShotFromCover;
                found = true;
            }
        }

        return found;
    }

    private bool CanFireFromPointToThreat(Vector3 standPos, Vector3 threatPos)
    {
        if (currentTarget == null) return false;
        Vector3 origin = standPos + Vector3.up * heightOffset;
        Vector3 targetPt = threatPos + Vector3.up * heightOffset;
        Vector3 toTarget = targetPt - origin;
        float dist = toTarget.magnitude;
        if (dist <= 0.1f) return true;

        RaycastHit[] hits = Physics.RaycastAll(origin, toTarget / dist, dist, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < hits.Length; i++)
        {
            GameObject hitObj = hits[i].collider?.gameObject;
            if (hitObj == null || hitObj.transform == currentTarget || hitObj.transform.IsChildOf(currentTarget) || hitObj.transform == transform || hitObj.transform.IsChildOf(transform))
                continue;
            if (MatchesAnyCoverTag(hitObj)) return false;
        }
        return true;
    }

    private bool IsPositionBlockedFromThreat(Vector3 standPos, Vector3 threatPos)
    {
        Vector3 from = threatPos + Vector3.up * heightOffset;
        Vector3 to = standPos + Vector3.up * heightOffset;
        Vector3 dir = to - from;
        float dist = dir.magnitude;
        if (dist <= 0.1f) return false;

        RaycastHit[] hits = Physics.RaycastAll(from, dir / dist, dist, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < hits.Length; i++)
        {
            GameObject obj = hits[i].collider?.gameObject;
            if (obj == null || obj.transform == transform || obj.transform.IsChildOf(transform)) continue;
            if (currentTarget != null && (obj.transform == currentTarget || obj.transform.IsChildOf(currentTarget))) continue;
            if (MatchesAnyCoverTag(obj)) return true;
        }
        return false;
    }

    private bool IsPointStillSafeCover(Vector3 coverPos, Vector3 threatPos)
    {
        return IsPositionBlockedFromThreat(coverPos, threatPos);
    }

    private static bool SafeCompareTag(GameObject obj, string tagName)
    {
        if (obj == null || string.IsNullOrWhiteSpace(tagName)) return false;
        if (InvalidTagsCache.Contains(tagName)) return false;
        if (!ValidTagsCache.Contains(tagName))
        {
            try
            {
                obj.CompareTag(tagName);
                ValidTagsCache.Add(tagName);
            }
            catch (UnityException)
            {
                InvalidTagsCache.Add(tagName);
                return false;
            }
        }
        return obj.CompareTag(tagName);
    }

    private static GameObject MatchTagUpwards(GameObject obj, string tagName)
    {
        if (obj == null || string.IsNullOrWhiteSpace(tagName) || InvalidTagsCache.Contains(tagName)) return null;
        for (Transform t = obj.transform; t != null; t = t.parent)
        {
            if (SafeCompareTag(t.gameObject, tagName)) return t.gameObject;
        }
        return null;
    }

    private float GetVisionRadius() => isChasingOrEngaged ? visionRadius * Mathf.Max(1f, chaseVisionRadiusMultiplier) : visionRadius;

    private void GetEffectiveVerticalBounds(out float upper, out float lower)
    {
        float mult = isChasingOrEngaged ? Mathf.Max(1f, chaseVerticalVisionMultiplier) : 1f;
        upper = Mathf.Max(0.1f, visionUpperHeight) * mult;
        lower = Mathf.Max(0.1f, visionLowerHeight) * mult;
    }

    private float FlatDist(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

    private bool EnsureAgentReady()
    {
        if (isJumpingStep) return false;
        if (agent == null) return false;
        if (!agent.enabled) agent.enabled = true;
        if (!agent.updatePosition) agent.updatePosition = true;
        if (!agent.isOnNavMesh && NavMesh.SamplePosition(transform.position, out NavMeshHit hit, navSampleRadius, NavMesh.AllAreas))
            agent.Warp(hit.position);
        return agent.isOnNavMesh;
    }

    private void HandlePatrolOrWander()
    {
        if (HasPatrolPoints())
        {
            HandlePatrol();
            return;
        }
        HandleWander();
    }

    private void HandlePatrol()
    {
        Transform wp = GetValidPatrolPoint();
        if (wp == null) { HandleWander(); return; }

        if (state == AIState.Idle)
        {
            StopAgentSmooth();
            wanderTimer -= Time.deltaTime;
            if (wanderTimer <= 0f)
            {
                state = AIState.Patrol;
                MoveTo(wp.position, wanderSpeed);
            }
            return;
        }

        state = AIState.Patrol;
        MoveTo(wp.position, wanderSpeed);
        FaceDir(GetMoveDir());
        TryTriggerStepJumpIfNeeded(GetMoveDir(), wanderSpeed);

        bool arrived = FlatDist(transform.position, wp.position) <= wanderArriveThreshold &&
                       Mathf.Abs(transform.position.y - wp.position.y) <= combatVerticalTolerance;

        if (arrived)
        {
            AdvancePatrolIndex();
            if (patrolWaitTime > 0.05f)
            {
                state = AIState.Idle;
                wanderTimer = patrolWaitTime;
                StopAgentSmooth();
            }
            else
            {
                Transform nextWp = GetValidPatrolPoint();
                if (nextWp != null) MoveTo(nextWp.position, wanderSpeed);
            }
        }
    }

    private Transform GetValidPatrolPoint()
    {
        for (int i = 0; i < patrolPoints.Length; i++)
        {
            int idx = Mathf.Clamp(patrolIndex, 0, patrolPoints.Length - 1);
            if (patrolPoints[idx] != null) { patrolIndex = idx; return patrolPoints[idx]; }
            AdvancePatrolIndex();
        }
        return null;
    }

    private void AdvancePatrolIndex()
    {
        if (patrolPoints == null || patrolPoints.Length <= 1) return;
        if (patrolLoop)
        {
            patrolIndex = (patrolIndex + 1) % patrolPoints.Length;
        }
        else
        {
            if (patrolIndex >= patrolPoints.Length - 1) patrolDir = -1;
            else if (patrolIndex <= 0) patrolDir = 1;
            patrolIndex = Mathf.Clamp(patrolIndex + patrolDir, 0, patrolPoints.Length - 1);
        }
    }

    private void HandleWander()
    {
        if (state == AIState.Idle)
        {
            StopAgentSmooth();
            wanderTimer -= Time.deltaTime;
            if (wanderTimer <= 0f)
            {
                if (TryPickWanderPoint(out wanderDest))
                {
                    hasWanderDest = true;
                    state = AIState.Wander;
                    MoveTo(wanderDest, wanderSpeed);
                }
                else
                {
                    wanderTimer = 0.25f;
                }
            }
            return;
        }

        state = AIState.Wander;
        if (!hasWanderDest && TryPickWanderPoint(out wanderDest))
        {
            hasWanderDest = true;
        }

        if (hasWanderDest)
        {
            MoveTo(wanderDest, wanderSpeed);
            FaceDir(GetMoveDir());
            TryTriggerStepJumpIfNeeded(GetMoveDir(), wanderSpeed);

            bool reached = (FlatDist(transform.position, wanderDest) <= wanderArriveThreshold &&
                            Mathf.Abs(transform.position.y - wanderDest.y) <= combatVerticalTolerance) ||
                           (agent != null && agent.isOnNavMesh && !agent.pathPending && agent.remainingDistance <= wanderArriveThreshold && agent.velocity.sqrMagnitude < 0.12f);
            if (reached)
            {
                hasWanderDest = false;
                float wait = Random.Range(wanderMinWaitTime, wanderMaxWaitTime);
                if (wait > 0.05f)
                {
                    state = AIState.Idle;
                    wanderTimer = wait;
                    StopAgentSmooth();
                }
                else if (TryPickWanderPoint(out wanderDest))
                {
                    hasWanderDest = true;
                    MoveTo(wanderDest, wanderSpeed);
                }
            }
        }
        else if (TryPickWanderPoint(out wanderDest))
        {
            hasWanderDest = true;
            MoveTo(wanderDest, wanderSpeed);
        }
    }

    private bool TryPickWanderPoint(out Vector3 pt)
    {
        float r = Mathf.Max(2f, wanderRadius);
        Vector3[] centers = { transform.position, homePos };

        for (int cIdx = 0; cIdx < centers.Length; cIdx++)
        {
            for (int i = 0; i < 20; i++)
            {
                Vector2 c = Random.insideUnitCircle * r;
                Vector3 candidate = centers[cIdx] + new Vector3(c.x, 0f, c.y);
                if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, navSampleRadius * 1.5f, NavMesh.AllAreas))
                {
                    if (agent != null && agent.isOnNavMesh && reusablePath != null &&
                        agent.CalculatePath(hit.position, reusablePath) &&
                        reusablePath.status != NavMeshPathStatus.PathInvalid &&
                        reusablePath.corners.Length >= 1)
                    {
                        Vector3 dest = reusablePath.corners[reusablePath.corners.Length - 1];
                        if (FlatDist(transform.position, dest) > 0.5f)
                        {
                            pt = dest;
                            return true;
                        }
                    }
                    else if (FlatDist(transform.position, hit.position) > 0.5f)
                    {
                        pt = hit.position;
                        return true;
                    }
                }
            }
        }

        pt = transform.position;
        return false;
    }

    private void MoveAway()
    {
        if (isJumpingStep || agent == null || !agent.isOnNavMesh || currentTarget == null) return;
        Vector3 away = transform.position - currentTarget.position;
        away.y = 0f;
        if (away.sqrMagnitude < 0.001f) away = -transform.forward;
        float retreatDist = Mathf.Max(2.2f, minSafeRadius - FlatDist(transform.position, currentTarget.position) + 1.2f);
        Vector3 pos = transform.position + away.normalized * retreatDist;
        if (NavMesh.SamplePosition(pos, out NavMeshHit hit, navSampleRadius, NavMesh.AllAreas))
            MoveTo(hit.position, moveSpeed);
    }

    private Vector3 GetMoveDir()
    {
        if (isJumpingStep) return jumpHorizontalVelocity;
        if (agent == null || !agent.isOnNavMesh) return transform.forward;
        if (agent.velocity.sqrMagnitude > 0.16f) return agent.velocity;
        if (agent.hasPath && agent.remainingDistance > agent.stoppingDistance + 0.2f)
        {
            Vector3 toSteer = agent.steeringTarget - transform.position;
            toSteer.y = 0f;
            if (toSteer.sqrMagnitude > 0.06f) return toSteer;
        }
        return transform.forward;
    }

    private bool CheckWallAhead(out RaycastHit hit)
    {
        hit = default;
        Vector3 dir = GetMoveDir();
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f) dir = transform.forward;
        dir.Normalize();

        float probeHeight = Mathf.Max(maxStepHeight + 0.15f, heightOffset * 0.75f);
        Vector3 origin = transform.position + Vector3.up * probeHeight;

        if (Physics.Raycast(origin, dir, out RaycastHit rawHit, wallCheckDistance, ~0, QueryTriggerInteraction.Ignore))
        {
            if (MatchTagUpwards(rawHit.collider?.gameObject, wallTag) != null)
            {
                float slopeAngle = Vector3.Angle(rawHit.normal, Vector3.up);
                if (slopeAngle > maxWalkableSlopeAngle)
                {
                    hit = rawHit;
                    return true;
                }
            }
        }
        return false;
    }

    private bool TryFindAvoidPoint(Vector3 normal, out Vector3 point)
    {
        Vector3 baseDir = currentTarget != null ? currentTarget.position - transform.position : transform.forward;
        baseDir.y = 0f;
        if (baseDir.sqrMagnitude < 0.001f) baseDir = transform.forward;
        baseDir.Normalize();

        Vector3[] dirs = {
            Quaternion.Euler(0f, -avoidAngle, 0f) * baseDir,
            Quaternion.Euler(0f, avoidAngle, 0f) * baseDir,
            Quaternion.Euler(0f, -avoidAngle * 1.5f, 0f) * normal.normalized,
            Quaternion.Euler(0f, avoidAngle * 1.5f, 0f) * normal.normalized
        };
        foreach (Vector3 d in dirs)
        {
            if (NavMesh.SamplePosition(transform.position + d.normalized * avoidStepDistance, out NavMeshHit hit, navSampleRadius, NavMesh.AllAreas))
            {
                if (agent != null && agent.isOnNavMesh && reusablePath != null &&
                    agent.CalculatePath(hit.position, reusablePath) &&
                    reusablePath.status != NavMeshPathStatus.PathInvalid)
                {
                    point = hit.position;
                    return true;
                }
            }
        }
        point = transform.position;
        return false;
    }

    private bool CanShoot()
    {
        if (projectilePrefab == null || firePoints == null || firePoints.Length == 0 || currentTarget == null) return false;
        if (!checkLineOfSightBeforeShoot) return true;

        Transform fp = null;
        foreach (Transform t in firePoints) if (t != null) { fp = t; break; }
        if (fp == null) return false;

        Vector3 toTarget = (currentTarget.position + Vector3.up * heightOffset) - fp.position;
        float dist = toTarget.magnitude;
        RaycastHit[] hits = Physics.RaycastAll(fp.position, toTarget.normalized, dist, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < hits.Length; i++)
        {
            GameObject hitObj = hits[i].collider?.gameObject;
            if (hitObj == null || hitObj.transform == currentTarget || hitObj.transform.IsChildOf(currentTarget) || hitObj.transform == transform || hitObj.transform.IsChildOf(transform))
                continue;
            if (MatchesAnyCoverTag(hitObj)) return false;
        }
        return true;
    }

    private void Fire()
    {
        if (fireMode == FireMode.AllPointsSimultaneous)
        {
            foreach (Transform p in firePoints) if (p != null) SpawnBullet(p);
            return;
        }
        if (fireMode == FireMode.RandomPoint)
        {
            Transform p = firePoints[Random.Range(0, firePoints.Length)];
            if (p != null) SpawnBullet(p);
            return;
        }
        for (int i = 0; i < firePoints.Length; i++)
        {
            int idx = fireIndex % firePoints.Length;
            fireIndex = (fireIndex + 1) % firePoints.Length;
            if (firePoints[idx] != null) { SpawnBullet(firePoints[idx]); break; }
        }
    }

    private void SpawnBullet(Transform point)
    {
        Vector3 aim = currentTarget != null ? currentTarget.position + Vector3.up * heightOffset : point.position + point.forward * 10f;
        Vector3 dir = (aim - point.position).normalized;
        GameObject bullet = Instantiate(projectilePrefab, point.position, dir.sqrMagnitude > 0.001f ? Quaternion.LookRotation(dir) : point.rotation);
        if (bullet.TryGetComponent(out Rigidbody rb))
        {
            if (rb.isKinematic)
            {
                rb.isKinematic = false;
                rb.useGravity = false;
            }
            rb.linearVelocity = dir * projectileSpeed;
        }
        bullet.SendMessage("InitializeProjectile", projectileDamage, SendMessageOptions.DontRequireReceiver);
    }

    private void MoveTo(Vector3 dest, float targetSpeed)
    {
        if (isJumpingStep || agent == null || !agent.isOnNavMesh) return;
        agent.isStopped = false;

        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        currentSmoothedSpeed = Mathf.SmoothDamp(currentSmoothedSpeed, targetSpeed, ref speedSmoothVelocity, Mathf.Max(0.02f, speedSmoothTime), Mathf.Infinity, dt);
        agent.speed = currentSmoothedSpeed;
        agent.acceleration = Mathf.Max(12f, agentAcceleration);

        if (!hasCommittedDest || !agent.hasPath || (lastCommittedDest - dest).sqrMagnitude > 0.36f)
        {
            Vector3 resolvedDest = dest;
            if (NavMesh.SamplePosition(dest, out NavMeshHit hit, navSampleRadius, NavMesh.AllAreas))
                resolvedDest = hit.position;

            if (!hasCommittedDest || !agent.hasPath || (agent.destination - resolvedDest).sqrMagnitude > 0.25f)
            {
                agent.SetDestination(resolvedDest);
                lastCommittedDest = resolvedDest;
                hasCommittedDest = true;
            }
        }
    }

    private void StopAgentSmooth()
    {
        if (isJumpingStep || agent == null || !agent.isOnNavMesh) return;
        hasCommittedDest = false;
        currentSmoothedSpeed = Mathf.MoveTowards(currentSmoothedSpeed, 0f, agent.acceleration * Time.deltaTime);
        speedSmoothVelocity = 0f;
        agent.speed = currentSmoothedSpeed;
        agent.isStopped = true;
        agent.velocity = Vector3.Lerp(agent.velocity, Vector3.zero, Mathf.Min(1f, Time.deltaTime * 14f));
    }

    private void FaceDir(Vector3 dir)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude >= 0.004f)
        {
            Quaternion targetRot = Quaternion.LookRotation(dir.normalized);
            if (Quaternion.Angle(transform.rotation, targetRot) < 1.2f) return;
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Mathf.Min(1f, rotationSpeed * Time.deltaTime));
        }
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 eye = transform.position + Vector3.up * heightOffset;

        Gizmos.color = Color.yellow;
        DrawVisionRadius(eye, visionRadius, visionAngle, visionUpperHeight, visionLowerHeight);

        float chaseR = visionRadius * Mathf.Max(1f, chaseVisionRadiusMultiplier);
        float chaseVertMult = Mathf.Max(1f, chaseVerticalVisionMultiplier);
        Gizmos.color = new Color(1f, 0.55f, 0f);
        DrawVisionRadius(eye, chaseR, visionAngle, visionUpperHeight * chaseVertMult, visionLowerHeight * chaseVertMult);

        Gizmos.color = Color.green;
        DrawHorizontalRing(eye, preferredAttackRadius);

        Gizmos.color = new Color(0.2f, 0.8f, 1f);
        DrawHorizontalRing(eye, preferredAttackRadius + Mathf.Max(1.0f, chaseResumeBuffer));

        Gizmos.color = new Color(1f, 0.2f, 0.6f);
        DrawHorizontalRing(eye, grenadeDangerRadius);

        if (hasLockedFleeDest)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(transform.position + Vector3.up * 0.2f, lockedFleeDest + Vector3.up * 0.2f);
            Gizmos.DrawWireSphere(lockedFleeDest, 0.45f);
        }

        if (hasActiveCover)
        {
            Gizmos.color = Color.blue;
            Gizmos.DrawWireSphere(activeCoverPos, 0.4f);
            Gizmos.color = Color.magenta;
            Gizmos.DrawLine(activeCoverPos + Vector3.up * 0.2f, activePeekPos + Vector3.up * 0.2f);
            Gizmos.DrawWireSphere(activePeekPos, 0.35f);
        }

        if (hasHealCoverPos)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(healCoverPos, 0.5f);
        }
    }

    private void DrawVisionRadius(Vector3 eye, float radius, float fovAngle, float upper, float lower)
    {
        if (radius <= 0f) return;

        float halfAngle = Mathf.Clamp(fovAngle * 0.5f, 5f, 180f);
        Vector3 forward = new Vector3(transform.forward.x, 0f, transform.forward.z);
        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
        forward.Normalize();

        Vector3 leftDir = Quaternion.Euler(0f, -halfAngle, 0f) * forward;
        Vector3 rightDir = Quaternion.Euler(0f, halfAngle, 0f) * forward;

        Vector3 topOrigin = eye + Vector3.up * upper;
        Vector3 bottomOrigin = eye - Vector3.up * lower;

        Color prevColor = Gizmos.color;
        Gizmos.color = Color.red;
        Gizmos.DrawLine(eye, eye + leftDir * radius);
        Gizmos.DrawLine(eye, eye + rightDir * radius);
        Gizmos.color = prevColor;

        DrawVisionArc(eye, forward, halfAngle, radius);
        DrawVisionArc(topOrigin, forward, halfAngle, radius);
        DrawVisionArc(bottomOrigin, forward, halfAngle, radius);

        Gizmos.DrawLine(topOrigin + leftDir * radius, bottomOrigin + leftDir * radius);
        Gizmos.DrawLine(topOrigin + rightDir * radius, bottomOrigin + rightDir * radius);
        Gizmos.DrawLine(topOrigin + forward * radius, bottomOrigin + forward * radius);
    }

    private void DrawVisionArc(Vector3 origin, Vector3 forward, float halfAngle, float radius, int segments = 24)
    {
        float startAngle = -halfAngle;
        float step = (halfAngle * 2f) / segments;
        Vector3 prev = origin + (Quaternion.Euler(0f, startAngle, 0f) * forward) * radius;
        Gizmos.DrawLine(origin, prev);

        for (int i = 1; i <= segments; i++)
        {
            float a = startAngle + i * step;
            Vector3 next = origin + (Quaternion.Euler(0f, a, 0f) * forward) * radius;
            Gizmos.DrawLine(prev, next);
            prev = next;
        }

        Gizmos.DrawLine(origin, prev);
    }

    private void DrawHorizontalRing(Vector3 center, float radius, int segments = 48)
    {
        if (radius <= 0f) return;
        float step = 360f / segments;
        Vector3 prev = center + new Vector3(radius, 0f, 0f);
        for (int i = 1; i <= segments; i++)
        {
            float rad = Mathf.Deg2Rad * (i * step);
            Vector3 next = center + new Vector3(Mathf.Cos(rad) * radius, 0f, Mathf.Sin(rad) * radius);
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }
}
