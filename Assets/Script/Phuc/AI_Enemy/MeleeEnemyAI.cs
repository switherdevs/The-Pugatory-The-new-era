using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
public class MeleeEnemyAI : MonoBehaviour
{
    private enum AIState { Idle, Patrol, Wander, Chase, AvoidWall, Attack, Cooldown, FleeGrenade, Stunned }

    private static readonly Collider[] ScanBuffer = new Collider[32];
    private static readonly Collider[] CoverOverlapBuffer = new Collider[16];
    private static readonly HashSet<string> ValidTagsCache = new HashSet<string>();
    private static readonly HashSet<string> InvalidTagsCache = new HashSet<string>();

    [Header("Canh Gác, Tuần Tra & Lang Thang")]
    [SerializeField] private bool isSentinel = false;
    [Tooltip("Danh sách điểm tuần tra. Nếu có phần tử, quái sẽ tuần tra theo các điểm này thay vì lang thang ngẫu nhiên.")]
    [SerializeField] private Transform[] patrolPoints;
    [SerializeField] private bool patrolLoop = true;
    [SerializeField] private float patrolWaitTime = 0.6f;
    [SerializeField] private float wanderRadius = 8f;
    [SerializeField] private float wanderMinWaitTime = 0.4f;
    [SerializeField] private float wanderMaxWaitTime = 1.2f;
    [SerializeField] private float wanderArriveThreshold = 1.2f;

    [Header("Bán Kính Tầm Nhìn & Chiều Cao (Trên / Dưới)")]
    [SerializeField] private LayerMask playerLayer;
    [SerializeField] private float visionRadius = 12f;
    [Range(15f, 360f)]
    [SerializeField] private float visionAngle = 110f;
    [SerializeField] private float visionUpperHeight = 2.5f;
    [SerializeField] private float visionLowerHeight = 2.0f;

    [Header("Mở Rộng Bán Kính Nhìn Khi Rượt Player")]
    [SerializeField] private float chaseVisionRadiusMultiplier = 1.4f;
    [SerializeField] private float chaseVerticalVisionMultiplier = 1.6f;
    [SerializeField] private float loseTargetGraceTime = 2.5f;
    [SerializeField] private float scanInterval = 0.1f;
    [SerializeField] private float attackRangeRadius = 2.2f;

    [Header("Núp Tường & Bụi Cây (Hỗ trợ cả Trigger)")]
    [SerializeField] private string[] coverTags = { "Wall", "Bush" };

    [Header("Báo Động Layer Enemy")]
    [SerializeField] private LayerMask enemyLayer;
    [SerializeField] private float alarmCooldown = 0.75f;

    [Header("Ưu Tiên Tuyệt Đối Né Lựu Đạn")]
    [SerializeField] private string grenadeTag = "Grenade";
    [SerializeField] private float grenadeDangerRadius = 8f;
    [Tooltip("Khoảng cách an toàn cộng thêm để quái thoát hẳn vùng nổ trước khi quay lại truy sát.")]
    [SerializeField] private float grenadeSafeExitBuffer = 2.0f;
    [SerializeField] private float grenadeFleeDistance = 11f;
    [SerializeField] private float grenadeFleeSpeed = 6.8f;
    [SerializeField] private float grenadeRepathThreshold = 2.5f;

    [Header("Choáng Flash & Animation Xoay (Prototype)")]
    [SerializeField] private string flashTag = "Flash";
    [SerializeField] private float stunDuration = 3f;
    [SerializeField] private float stunTiltAngle = 28f;
    [SerializeField] private float stunShakeSpeed = 28f;

    [Header("Di Chuyển Mượt (Chống Trượt/Giật) & Địa Hình Gồ Ghề")]
    [SerializeField] private float moveSpeed = 4.5f;
    [SerializeField] private float wanderSpeed = 2.8f;
    [SerializeField] private float agentAcceleration = 25f;
    [SerializeField] private float speedSmoothTime = 0.12f;
    [SerializeField] private float rotationSpeed = 12f;
    [SerializeField] private float arriveThreshold = 0.9f;
    [SerializeField] private float navSampleRadius = 4f;
    [SerializeField] private float maxStepHeight = 0.55f;
    [SerializeField] private float maxWalkableSlopeAngle = 48f;
    [SerializeField] private float attackVerticalTolerance = 1.6f;
    [SerializeField] private string wallTag = "Wall";
    [SerializeField] private float wallCheckDistance = 2.2f;
    [SerializeField] private float heightOffset = 1f;
    [SerializeField] private float avoidAngle = 55f;
    [SerializeField] private float avoidStepDistance = 4f;

    [Header("Cận Chiến")]
    [SerializeField] private float attackCooldown = 1.5f;
    [SerializeField] private float hitCheckRadius = 1.3f;
    [SerializeField] private float hitForwardOffset = 1.4f;
    [SerializeField] private float attackDamage = 15f;

    private NavMeshAgent agent;
    private NavMeshPath reusablePath;
    private Transform currentTarget;
    private Vector3 lastKnownPlayerPos;
    private bool hasLastKnownPlayerPos;

    private Transform activeGrenade;
    private Transform lockedGrenadeRef;
    private Vector3 lockedGrenadeOrigin;
    private Vector3 lockedFleeDest;
    private bool hasLockedFleeDest;

    private AIState state = AIState.Idle;
    private Vector3 homePos, wanderDest, avoidDest, lastCommittedDest;
    private bool hasCommittedDest;
    private float currentSmoothedSpeed, speedSmoothVelocity;
    private float wanderTimer, scanTimer, cooldownTimer, loseTimer, alarmTimer, stunTimer, avoidCooldownTimer;
    private int patrolIndex;
    private int patrolDir = 1;
    private bool isChasingOrEngaged;
    private bool hasWanderDest;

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
        if (agent != null && !agent.enabled) agent.enabled = true;
        if (currentTarget == null && !isSentinel)
        {
            EnterPatrolState(immediateMove: true);
        }
    }

    private void ConfigureAgent()
    {
        if (agent == null) return;
        currentSmoothedSpeed = wanderSpeed;
        agent.speed = wanderSpeed;
        agent.acceleration = Mathf.Max(10f, agentAcceleration);
        agent.angularSpeed = 540f;
        agent.updateRotation = false;
        agent.autoBraking = true;
        agent.stoppingDistance = 0.35f;
        agent.autoTraverseOffMeshLink = true;
        agent.autoRepath = true;
    }

    private void ResetGrenadeFleeLock()
    {
        lockedGrenadeRef = null;
        hasLockedFleeDest = false;
    }

    private void EnterPatrolState(bool immediateMove = false)
    {
        currentTarget = null;
        hasLastKnownPlayerPos = false;
        isChasingOrEngaged = false;
        avoidDest = Vector3.zero;
        hasCommittedDest = false;
        ResetGrenadeFleeLock();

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
        if (alarmTimer > 0f) alarmTimer -= Time.deltaTime;
        if (cooldownTimer > 0f) cooldownTimer -= Time.deltaTime;
        if (avoidCooldownTimer > 0f) avoidCooldownTimer -= Time.deltaTime;

        bool navReady = EnsureAgentReady();

        if (stunTimer > 0f)
        {
            stunTimer -= Time.deltaTime;
            state = AIState.Stunned;
            if (navReady) StopAgentSmooth();
            UpdateStunRotation();
            if (stunTimer <= 0f)
            {
                transform.rotation = stunBaseRotation;
                if (currentTarget == null) EnterPatrolState(immediateMove: true);
            }
            return;
        }

        // Quét lựu đạn mỗi frame để ưu tiên bỏ chạy tuyệt đối
        ScanGrenadesImmediate();

        if (activeGrenade != null)
        {
            state = AIState.FleeGrenade;
            if (navReady) FleeFromLockedDirection(activeGrenade);
            return;
        }
        else if (hasLockedFleeDest)
        {
            ResetGrenadeFleeLock();
            hasCommittedDest = false;
        }

        scanTimer -= Time.deltaTime;
        if (scanTimer <= 0f)
        {
            scanTimer = scanInterval;
            ScanEnvironment();
        }

        if (currentTarget == null)
        {
            isChasingOrEngaged = false;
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
        RaycastHit wallHit = default;
        bool wallAhead = avoidCooldownTimer <= 0f && CheckWallAhead(out wallHit);
        UpdateCombatState(flatDist, heightDiff, wallAhead, wallHit);
        ExecuteCombatState(flatDist, heightDiff, navReady);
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
            state = isSentinel ? AIState.Idle : AIState.Chase;
            if (EnsureAgentReady() && !isSentinel)
            {
                MoveTo(currentTarget.position, moveSpeed);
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
        float r = Mathf.Max(GetVisionRadius() * 2f, 35f);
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

        if (activeGrenade == null && !isSentinel)
            state = AIState.Chase;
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
        UpdateStunRotation();
    }

    private void UpdateStunRotation()
    {
        stunAnimElapsed += Time.deltaTime;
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
            if (loseTimer <= 0f)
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

        if (isChasingOrEngaged && flatDist <= attackRangeRadius)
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
            bool reachedFleeSpot = Vector3.Distance(transform.position, lockedFleeDest) <= arriveThreshold;
            bool outsideDanger = Vector3.Distance(transform.position, threat.position) >= safeExitRadius;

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

                float distFromThreat = Vector3.Distance(actualEnd, threatPos);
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
        if (agent == null) return false;
        if (!agent.enabled) agent.enabled = true;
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

        bool arrived = FlatDist(transform.position, wp.position) <= wanderArriveThreshold &&
                       Mathf.Abs(transform.position.y - wp.position.y) <= attackVerticalTolerance;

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

            bool reached = (FlatDist(transform.position, wanderDest) <= wanderArriveThreshold &&
                            Mathf.Abs(transform.position.y - wanderDest.y) <= attackVerticalTolerance) ||
                           (agent != null && agent.isOnNavMesh && !agent.pathPending && agent.remainingDistance <= wanderArriveThreshold && agent.velocity.sqrMagnitude < 0.15f);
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

    private void UpdateCombatState(float flatDist, float heightDiff, bool wallAhead, RaycastHit wallHit)
    {
        if (state == AIState.AvoidWall)
        {
            if (FlatDist(transform.position, avoidDest) <= arriveThreshold || !wallAhead)
            {
                avoidCooldownTimer = 0.6f;
                bool inMeleeRange = flatDist <= attackRangeRadius && heightDiff <= attackVerticalTolerance;
                state = inMeleeRange ? AIState.Attack : AIState.Chase;
            }
            return;
        }
        if (flatDist > GetVisionRadius() && loseTimer <= 0f)
        {
            EnterPatrolState(immediateMove: true);
            return;
        }

        isChasingOrEngaged = true;

        if (flatDist <= attackRangeRadius && heightDiff <= attackVerticalTolerance)
        {
            state = cooldownTimer <= 0f ? AIState.Attack : AIState.Cooldown;
            return;
        }

        if (isSentinel) { state = AIState.Idle; return; }
        if (wallAhead && TryFindAvoidPoint(wallHit.normal, out avoidDest))
        {
            avoidCooldownTimer = 0.45f;
            state = AIState.AvoidWall;
            return;
        }
        state = AIState.Chase;
    }

    private void ExecuteCombatState(float flatDist, float heightDiff, bool navReady)
    {
        Vector3 targetPos = currentTarget != null ? currentTarget.position : (hasLastKnownPlayerPos ? lastKnownPlayerPos : transform.position);

        switch (state)
        {
            case AIState.Idle:
                if (navReady) StopAgentSmooth();
                if (isSentinel) FaceDir(targetPos - transform.position);
                break;
            case AIState.Chase:
                if (navReady) { MoveTo(targetPos, moveSpeed); FaceDir(GetMoveDir()); }
                else FaceDir(targetPos - transform.position);
                break;
            case AIState.AvoidWall:
                if (navReady) { MoveTo(avoidDest, moveSpeed); FaceDir(GetMoveDir()); }
                break;
            case AIState.Attack:
                if (navReady) StopAgentSmooth();
                FaceDir(targetPos - transform.position);
                PerformMeleeAttack();
                cooldownTimer = attackCooldown;
                state = AIState.Cooldown;
                break;
            case AIState.Cooldown:
                bool outOfReach = flatDist > attackRangeRadius || heightDiff > attackVerticalTolerance;
                if (!isSentinel && outOfReach && navReady) { MoveTo(targetPos, moveSpeed); FaceDir(GetMoveDir()); }
                else { if (navReady) StopAgentSmooth(); FaceDir(targetPos - transform.position); }
                break;
        }
    }

    private Vector3 GetMoveDir()
    {
        if (agent == null || !agent.isOnNavMesh) return transform.forward;
        if (agent.velocity.sqrMagnitude > 0.12f) return agent.velocity;
        if (agent.hasPath && agent.remainingDistance > agent.stoppingDistance + 0.15f)
        {
            Vector3 toSteer = agent.steeringTarget - transform.position;
            toSteer.y = 0f;
            if (toSteer.sqrMagnitude > 0.04f) return toSteer;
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

    private void MoveTo(Vector3 dest, float targetSpeed)
    {
        if (agent == null || !agent.isOnNavMesh) return;
        agent.isStopped = false;

        currentSmoothedSpeed = Mathf.SmoothDamp(currentSmoothedSpeed, targetSpeed, ref speedSmoothVelocity, Mathf.Max(0.01f, speedSmoothTime));
        agent.speed = currentSmoothedSpeed;
        agent.acceleration = Mathf.Max(10f, agentAcceleration);

        if (!hasCommittedDest || !agent.hasPath || (lastCommittedDest - dest).sqrMagnitude > 0.25f)
        {
            Vector3 resolvedDest = dest;
            if (NavMesh.SamplePosition(dest, out NavMeshHit hit, navSampleRadius, NavMesh.AllAreas))
                resolvedDest = hit.position;

            if (!hasCommittedDest || !agent.hasPath || (agent.destination - resolvedDest).sqrMagnitude > 0.2f)
            {
                agent.SetDestination(resolvedDest);
                lastCommittedDest = resolvedDest;
                hasCommittedDest = true;
            }
        }
    }

    private void StopAgentSmooth()
    {
        if (agent == null || !agent.isOnNavMesh) return;
        hasCommittedDest = false;
        currentSmoothedSpeed = 0f;
        speedSmoothVelocity = 0f;
        agent.isStopped = true;
        agent.velocity = Vector3.Lerp(agent.velocity, Vector3.zero, Time.deltaTime * 18f);
    }

    private void FaceDir(Vector3 dir)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude >= 0.0025f)
        {
            Quaternion targetRot = Quaternion.LookRotation(dir.normalized);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, rotationSpeed * Time.deltaTime);
        }
    }

    private void PerformMeleeAttack()
    {
        Vector3 center = transform.position + transform.forward * hitForwardOffset + Vector3.up * heightOffset;
        foreach (Collider c in Physics.OverlapSphere(center, hitCheckRadius, playerLayer))
            if (c != null && c.transform != transform && !c.transform.IsChildOf(transform))
                c.SendMessage("TakeDamage", attackDamage, SendMessageOptions.DontRequireReceiver);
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

        Gizmos.color = new Color(1f, 0.35f, 0f);
        DrawHorizontalRing(eye, attackRangeRadius);

        Gizmos.color = new Color(1f, 0.2f, 0.6f);
        DrawHorizontalRing(eye, grenadeDangerRadius);

        if (hasLockedFleeDest)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(transform.position + Vector3.up * 0.2f, lockedFleeDest + Vector3.up * 0.2f);
            Gizmos.DrawWireSphere(lockedFleeDest, 0.45f);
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