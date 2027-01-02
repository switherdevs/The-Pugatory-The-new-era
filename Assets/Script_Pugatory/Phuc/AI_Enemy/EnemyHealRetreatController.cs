using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

[DisallowMultipleComponent]
public class EnemyHealRetreatController : MonoBehaviour
{
    private enum RetreatPhase
    {
        None,
        MovingToHide,
        Healing,
        CounterAttacking
    }

    [Header("HP Thresholds & Healing")]
    [Range(0.05f, 0.9f)]
    [SerializeField] private float triggerHpRatio = 0.25f;
    [Range(0.2f, 1f)]
    [SerializeField] private float resumeCombatHpRatio = 0.80f;
    [SerializeField] private float healPerSecond = 12f;

    [Header("Ally Requirement")]
    [SerializeField] private float allySearchRadius = 20f;
    [SerializeField] private float allyCheckInterval = 0.4f;

    [Header("Far Hide Spot & Player Attack Counter")]
    [SerializeField] private float minSafeDistanceFromPlayer = 8.5f;
    [SerializeField] private float playerAttackDetectRadius = 14f;
    [SerializeField] private float counterAttackDuration = 2.5f;
    [SerializeField] private float meleeCooldownMultiplier = 0.55f;
    [SerializeField] private float rangedCooldownMultiplier = 0.55f;
    [SerializeField] private float rejectSpotCooldown = 4.0f;

    [Header("Hidden Spot & Movement")]
    [SerializeField] private float coverSearchRadius = 18f;
    [SerializeField] private float hideClearance = 0.9f;
    [SerializeField] private float navSampleRadius = 2.2f;
    [SerializeField] private float arrivalTolerance = 0.65f;
    [SerializeField] private float retreatSpeed = 6.0f;
    [SerializeField] private float searchCooldown = 1.0f;

    [Header("Gizmos")]
    [SerializeField] private bool showGizmos = true;
    [SerializeField] private bool showGizmosAlways = false;
    [SerializeField] private bool showAllyRadiusGizmo = true;
    [SerializeField] private bool showCoverSearchGizmo = true;
    [SerializeField] private bool showSafeDistanceGizmo = true;
    [SerializeField] private bool showAttackDetectGizmo = true;

    private static readonly Collider[] s_obstacleBuffer = new Collider[24];
    private static readonly float[] s_angleOffsets = { 0f, 30f, -30f, 60f, -60f, 90f, -90f, 120f, -120f, 150f, -150f, 180f };
    private static Transform s_cachedPlayer;

    private HealthSystem healthSystem;
    private EnemyTargetSensor sensor;
    private EnemyNavMover mover;
    private EnemyAI enemyAI;
    private EnemyMeleeAttack meleeAttack;
    private EnemyRangedAttack rangedAttack;
    private NavMeshPath reusablePath;

    private FieldInfo meleeCooldownField;
    private FieldInfo rangedCooldownField;
    private float baseMeleeCooldown;
    private float baseRangedCooldown;
    private bool hasCachedAttackCooldowns;
    private bool isCounterBuffActive;

    private RetreatPhase phase = RetreatPhase.None;
    private Vector3 hidePoint;
    private Vector3 lastRejectedSpot;
    private float rejectSpotUntilTime;
    private float nextAllyCheckTime;
    private float nextSearchTime;
    private float lastPlayerHp;
    private float lastPlayerArmor;
    private bool hasPlayerBaseline;
    private float counterEndTime;
    private bool cachedHasAliveAlly;
    private float savedAgentSpeed;
    private bool hasSavedAgentSpeed;
    private EnemyBodyStatusEffect bodyStatus;

    /// <summary>
    /// Writes agent speed through the single authority (EnemyBodyStatusEffect) when present so
    /// the retreat speed is still multiplied by slow / cripple factors; falls back to a direct
    /// write on prefabs that do not carry the component.
    /// </summary>
    private void DatTocDoAgent(float speed)
    {
        if (mover == null || mover.Agent == null)
        {
            return;
        }

        if (bodyStatus == null)
        {
            bodyStatus = GetComponent<EnemyBodyStatusEffect>();
        }

        if (bodyStatus != null)
        {
            bodyStatus.DatTocDoMongMuon(speed);
            return;
        }

        // Gay chan = khoa di chuyen: khong bao gio ghi speed khac 0 (ke ca khi prefab thieu
        // EnemyBodyStatusEffect).
        if (enemyAI != null && enemyAI.IsCrippled)
        {
            mover.Agent.speed = 0f;
            return;
        }

        mover.Agent.speed = speed;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticPlayerCache()
    {
        s_cachedPlayer = null;
    }

    private void Awake()
    {
        reusablePath = new NavMeshPath();
        CacheCooldownFields();
        BindComponents();
        CachePlayerTransform();
    }

    private void OnEnable()
    {
        BindComponents();
        CachePlayerTransform();
        CacheAttackCooldowns();
        nextAllyCheckTime = 0f;
        nextSearchTime = 0f;
    }

    private void OnDisable()
    {
        RestoreCombatControl();
    }

    private void CacheCooldownFields()
    {
        meleeCooldownField = typeof(EnemyMeleeAttack).GetField("attackCooldown", BindingFlags.Instance | BindingFlags.NonPublic);
        rangedCooldownField = typeof(EnemyRangedAttack).GetField("attackCooldown", BindingFlags.Instance | BindingFlags.NonPublic);
    }

    private void CacheAttackCooldowns()
    {
        if (hasCachedAttackCooldowns)
        {
            return;
        }

        if (meleeAttack != null && meleeCooldownField != null)
        {
            baseMeleeCooldown = (float)meleeCooldownField.GetValue(meleeAttack);
        }

        if (rangedAttack != null && rangedCooldownField != null)
        {
            baseRangedCooldown = (float)rangedCooldownField.GetValue(rangedAttack);
        }

        if (meleeAttack != null || rangedAttack != null)
        {
            hasCachedAttackCooldowns = true;
        }
    }

    private void BindComponents()
    {
        if (healthSystem == null)
        {
            TryGetComponent(out healthSystem);
            if (healthSystem == null)
            {
                healthSystem = gameObject.AddComponent<HealthSystem>();
            }
        }

        if (sensor == null)
        {
            TryGetComponent(out sensor);
            if (sensor == null)
            {
                sensor = gameObject.AddComponent<EnemyTargetSensor>();
            }
        }

        if (mover == null)
        {
            TryGetComponent(out mover);
            if (mover == null)
            {
                mover = gameObject.AddComponent<EnemyNavMover>();
            }
        }

        if (enemyAI == null)
        {
            TryGetComponent(out enemyAI);
        }

        if (meleeAttack == null)
        {
            TryGetComponent(out meleeAttack);
        }

        if (rangedAttack == null)
        {
            TryGetComponent(out rangedAttack);
        }

        CacheAttackCooldowns();
    }

    private void CachePlayerTransform()
    {
        if (sensor != null && sensor.CurrentTarget != null)
        {
            s_cachedPlayer = sensor.CurrentTarget;
            return;
        }

        if (s_cachedPlayer == null)
        {
            GameObject foundPlayer = GameObject.FindGameObjectWithTag("Player");
            if (foundPlayer != null)
            {
                s_cachedPlayer = foundPlayer.transform;
            }
        }
    }

    private Transform GetPlayerTransform()
    {
        if (sensor != null && sensor.CurrentTarget != null)
        {
            s_cachedPlayer = sensor.CurrentTarget;
            return s_cachedPlayer;
        }

        if (s_cachedPlayer == null)
        {
            CachePlayerTransform();
        }

        return s_cachedPlayer;
    }

    private void Update()
    {
        BindComponents();
        TrackPlayerAttackSignals();

        if (healthSystem == null || healthSystem.DaChet)
        {
            RestoreCombatControl();
            return;
        }

        // Crippled / rescue / medic-channel victims must stay in EnemyAI.AllEnemies so allies and medics can find them.
        if (enemyAI != null && (enemyAI.IsCrippled || enemyAI.RescueBusy || enemyAI.RescueTick != null))
        {
            RestoreCombatControl();
            return;
        }

        bool hasAliveAlly = CheckAliveAllyNearby();

        if (phase == RetreatPhase.None)
        {
            if (healthSystem.TiLeMau <= triggerHpRatio && hasAliveAlly && Time.time >= nextSearchTime)
            {
                nextSearchTime = Time.time + searchCooldown;
                if (TryFindFarHiddenSpot(out Vector3 foundSpot))
                {
                    hidePoint = foundSpot;
                    EnterRetreatMovement();
                }
            }
            return;
        }

        if (!hasAliveAlly)
        {
            RestoreCombatControl();
            return;
        }

        if (phase == RetreatPhase.MovingToHide || phase == RetreatPhase.Healing)
        {
            if (IsPlayerAttackingNearby())
            {
                lastRejectedSpot = hidePoint;
                rejectSpotUntilTime = Time.time + rejectSpotCooldown;
                counterEndTime = Time.time + Mathf.Max(0.5f, counterAttackDuration);
                EnterCounterAttack();
                return;
            }
        }

        if (phase == RetreatPhase.MovingToHide)
        {
            TickMovingToHide();
        }
        else if (phase == RetreatPhase.Healing)
        {
            TickHealing();
        }
        else if (phase == RetreatPhase.CounterAttacking)
        {
            TickCounterAttack();
        }
    }

    private void TrackPlayerAttackSignals()
    {
        Transform player = GetPlayerTransform();
        if (player == null)
        {
            hasPlayerBaseline = false;
            return;
        }

        if (player.TryGetComponent(out HealthSystem playerHealth))
        {
            float hp = playerHealth.MauHienTai;
            float armor = playerHealth.GiapHienTai;

            if (!hasPlayerBaseline)
            {
                lastPlayerHp = hp;
                lastPlayerArmor = armor;
                hasPlayerBaseline = true;
                return;
            }

            if (hp < lastPlayerHp - 0.01f || armor < lastPlayerArmor - 0.01f)
            {
                float dist = GetHorizontalDistance(transform.position, player.position);
                if (dist <= Mathf.Max(2f, playerAttackDetectRadius) && healthSystem.TiLeMau <= triggerHpRatio)
                {
                    counterEndTime = Time.time + Mathf.Max(0.5f, counterAttackDuration);
                    if (phase == RetreatPhase.MovingToHide || phase == RetreatPhase.Healing)
                    {
                        lastRejectedSpot = hidePoint;
                        rejectSpotUntilTime = Time.time + rejectSpotCooldown;
                        EnterCounterAttack();
                    }
                }
            }

            lastPlayerHp = hp;
            lastPlayerArmor = armor;
        }
    }

    private bool IsPlayerAttackingNearby()
    {
        Transform player = GetPlayerTransform();
        if (player == null)
        {
            return false;
        }

        float dist = GetHorizontalDistance(transform.position, player.position);
        if (dist > Mathf.Max(2f, playerAttackDetectRadius))
        {
            return false;
        }

        if (player.TryGetComponent(out HealthSystem playerHealth))
        {
            if (hasPlayerBaseline && (playerHealth.MauHienTai < lastPlayerHp - 0.01f || playerHealth.GiapHienTai < lastPlayerArmor - 0.01f))
            {
                return true;
            }
        }

        MonoBehaviour[] behaviours = player.GetComponentsInChildren<MonoBehaviour>(false);
        for (int i = 0; i < behaviours.Length; i++)
        {
            MonoBehaviour mb = behaviours[i];
            if (mb == null)
            {
                continue;
            }

            string lowerName = mb.GetType().Name.ToLowerInvariant();
            if (lowerName.Contains("shoot") || lowerName.Contains("attack") || lowerName.Contains("weapon") || lowerName.Contains("fire"))
            {
                if (Input.GetMouseButton(0) || Input.GetKey(KeyCode.F))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void EnterRetreatMovement()
    {
        DisableCounterBuff();
        phase = RetreatPhase.MovingToHide;

        if (enemyAI != null && enemyAI.enabled)
        {
            enemyAI.enabled = false;
        }

        if (mover != null && mover.Agent != null)
        {
            if (!hasSavedAgentSpeed)
            {
                savedAgentSpeed = mover.Agent.speed;
                hasSavedAgentSpeed = true;
            }
            if (retreatSpeed > 0.01f)
            {
                DatTocDoAgent(retreatSpeed);
            }
            mover.Agent.stoppingDistance = Mathf.Max(0.35f, arrivalTolerance * 0.6f);
        }
    }

    private void EnterCounterAttack()
    {
        phase = RetreatPhase.CounterAttacking;
        EnableCounterBuff();

        if (enemyAI != null && !enemyAI.enabled)
        {
            enemyAI.enabled = true;
        }

        if (mover != null && mover.Agent != null && hasSavedAgentSpeed)
        {
            DatTocDoAgent(savedAgentSpeed);
            hasSavedAgentSpeed = false;
        }
    }

    private void EnableCounterBuff()
    {
        CacheAttackCooldowns();
        if (isCounterBuffActive)
        {
            return;
        }

        if (meleeAttack != null && meleeCooldownField != null)
        {
            float boosted = Mathf.Max(0.15f, baseMeleeCooldown * Mathf.Clamp(meleeCooldownMultiplier, 0.15f, 1f));
            meleeCooldownField.SetValue(meleeAttack, boosted);
        }

        if (rangedAttack != null && rangedCooldownField != null)
        {
            float boosted = Mathf.Max(0.15f, baseRangedCooldown * Mathf.Clamp(rangedCooldownMultiplier, 0.15f, 1f));
            rangedCooldownField.SetValue(rangedAttack, boosted);
        }

        isCounterBuffActive = true;
    }

    private void DisableCounterBuff()
    {
        if (!isCounterBuffActive)
        {
            return;
        }

        if (meleeAttack != null && meleeCooldownField != null)
        {
            meleeCooldownField.SetValue(meleeAttack, baseMeleeCooldown);
        }

        if (rangedAttack != null && rangedCooldownField != null)
        {
            rangedCooldownField.SetValue(rangedAttack, baseRangedCooldown);
        }

        isCounterBuffActive = false;
    }

    private void TickMovingToHide()
    {
        if (mover == null || mover.Agent == null || !mover.Agent.isOnNavMesh)
        {
            RestoreCombatControl();
            return;
        }

        float planarDistToHide = GetHorizontalDistance(transform.position, hidePoint);
        if (planarDistToHide <= arrivalTolerance || mover.ReachedDestination)
        {
            mover.Stop();
            ZeroAgentHorizontalVelocity(mover.Agent);
            phase = RetreatPhase.Healing;
            return;
        }

        if (!mover.MoveTo(hidePoint))
        {
            RestoreCombatControl();
        }
    }

    private void TickHealing()
    {
        if (mover != null)
        {
            mover.Stop();
            if (mover.Agent != null && mover.Agent.isOnNavMesh)
            {
                ZeroAgentHorizontalVelocity(mover.Agent);
            }
        }

        float healAmount = Mathf.Max(0f, healPerSecond) * Time.deltaTime;
        if (healAmount > 0f && healthSystem.MauHienTai < healthSystem.MauToiDa)
        {
            healthSystem.HoiMau(healAmount);
        }

        if (healthSystem.TiLeMau >= resumeCombatHpRatio)
        {
            RestoreCombatControl();
        }
    }

    private void TickCounterAttack()
    {
        if (Time.time >= counterEndTime || healthSystem.TiLeMau >= resumeCombatHpRatio)
        {
            DisableCounterBuff();
            if (healthSystem.TiLeMau <= triggerHpRatio && TryFindFarHiddenSpot(out Vector3 newSpot))
            {
                hidePoint = newSpot;
                EnterRetreatMovement();
                return;
            }
            RestoreCombatControl();
        }
    }

    private void RestoreCombatControl()
    {
        phase = RetreatPhase.None;
        DisableCounterBuff();

        if (mover != null && mover.Agent != null && hasSavedAgentSpeed)
        {
            DatTocDoAgent(savedAgentSpeed);
            hasSavedAgentSpeed = false;
        }

        if (enemyAI != null && !enemyAI.enabled && healthSystem != null && !healthSystem.DaChet)
        {
            enemyAI.enabled = true;
        }
    }

    private bool CheckAliveAllyNearby()
    {
        if (Time.time < nextAllyCheckTime)
        {
            return cachedHasAliveAlly;
        }

        nextAllyCheckTime = Time.time + Mathf.Max(0.1f, allyCheckInterval);
        cachedHasAliveAlly = false;

        float radiusSqr = allySearchRadius * allySearchRadius;
        EnemyAI[] allEnemies = UnityEngine.Object.FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);

        for (int i = 0; i < allEnemies.Length; i++)
        {
            EnemyAI other = allEnemies[i];
            if (other == null || other.gameObject == gameObject || !other.isActiveAndEnabled)
            {
                continue;
            }

            float distSqr = (other.transform.position - transform.position).sqrMagnitude;
            if (distSqr > radiusSqr)
            {
                continue;
            }

            if (other.TryGetComponent(out HealthSystem allyHealth))
            {
                if (!allyHealth.DaChet)
                {
                    cachedHasAliveAlly = true;
                    break;
                }
            }
            else
            {
                cachedHasAliveAlly = true;
                break;
            }
        }

        return cachedHasAliveAlly;
    }

    private bool TryFindFarHiddenSpot(out Vector3 bestSpot)
    {
        bestSpot = default;

        if (!TryGetThreatReferencePosition(out Vector3 threatPos))
        {
            return false;
        }

        int mask = sensor != null ? sensor.ObstacleMask : ~0;
        float eye = sensor != null ? sensor.EyeHeight : 1.6f;
        float minFarDist = Mathf.Max(1f, minSafeDistanceFromPlayer);

        int hitCount = Physics.OverlapSphereNonAlloc(
            transform.position,
            coverSearchRadius,
            s_obstacleBuffer,
            mask,
            QueryTriggerInteraction.Ignore
        );

        float bestScore = float.MaxValue;
        bool foundAny = false;
        bool hasRejected = Time.time < rejectSpotUntilTime;

        for (int i = 0; i < hitCount; i++)
        {
            Collider col = s_obstacleBuffer[i];
            if (col == null)
            {
                continue;
            }

            Bounds bounds = col.bounds;
            if (bounds.size.y < eye * 0.7f)
            {
                continue;
            }

            Vector3 baseAwayDir = bounds.center - threatPos;
            baseAwayDir.y = 0f;
            if (baseAwayDir.sqrMagnitude < 0.0001f)
            {
                baseAwayDir = transform.position - threatPos;
                baseAwayDir.y = 0f;
            }
            if (baseAwayDir.sqrMagnitude < 0.0001f)
            {
                continue;
            }
            baseAwayDir.Normalize();

            float pushDist = Mathf.Max(bounds.extents.x, bounds.extents.z) + hideClearance;

            for (int a = 0; a < s_angleOffsets.Length; a++)
            {
                Vector3 dir = Quaternion.Euler(0f, s_angleOffsets[a], 0f) * baseAwayDir;
                Vector3 candidate = bounds.center + dir * pushDist;

                if (!NavMesh.SamplePosition(candidate, out NavMeshHit navHit, navSampleRadius + hideClearance, NavMesh.AllAreas))
                {
                    continue;
                }

                Vector3 spot = navHit.position;

                if (hasRejected && GetHorizontalDistance(spot, lastRejectedSpot) < 2.2f)
                {
                    continue;
                }

                float distToThreat = GetHorizontalDistance(spot, threatPos);
                if (distToThreat < minFarDist)
                {
                    continue;
                }

                if (!IsSpotHiddenFromThreat(spot, threatPos, mask, eye))
                {
                    continue;
                }

                if (!CanReachSpot(spot))
                {
                    continue;
                }

                float distToSelf = Vector3.Distance(transform.position, spot);
                float score = distToSelf - distToThreat * 0.4f;

                if (score < bestScore)
                {
                    bestScore = score;
                    bestSpot = spot;
                    foundAny = true;
                }
            }
        }

        return foundAny;
    }

    private bool TryGetThreatReferencePosition(out Vector3 threatPos)
    {
        Transform player = GetPlayerTransform();
        if (player != null)
        {
            threatPos = player.position;
            return true;
        }

        if (sensor != null && sensor.CurrentTarget != null)
        {
            threatPos = sensor.CurrentTarget.position;
            return true;
        }

        if (sensor != null && sensor.HasLastKnownPosition)
        {
            threatPos = sensor.LastKnownPosition;
            return true;
        }

        threatPos = default;
        return false;
    }

    private static bool IsSpotHiddenFromThreat(Vector3 hideGround, Vector3 threatGround, int obstacleMask, float eyeHeight)
    {
        bool eyeBlocked = IsRayBlocked(hideGround + Vector3.up * eyeHeight, threatGround + Vector3.up * (eyeHeight * 0.5f), obstacleMask);
        bool chestBlocked = IsRayBlocked(hideGround + Vector3.up * (eyeHeight * 0.5f), threatGround + Vector3.up * (eyeHeight * 0.5f), obstacleMask);
        return eyeBlocked || chestBlocked;
    }

    private static bool IsRayBlocked(Vector3 origin, Vector3 targetPoint, int obstacleMask)
    {
        Vector3 delta = targetPoint - origin;
        float dist = delta.magnitude;
        if (dist <= 0.05f)
        {
            return false;
        }

        return Physics.Raycast(origin, delta / dist, dist, obstacleMask, QueryTriggerInteraction.Ignore);
    }

    private bool CanReachSpot(Vector3 destination)
    {
        if (mover == null || mover.Agent == null || !mover.Agent.isOnNavMesh || reusablePath == null)
        {
            return false;
        }

        reusablePath.ClearCorners();
        bool hasPath = mover.Agent.CalculatePath(destination, reusablePath);
        return hasPath && reusablePath.status == NavMeshPathStatus.PathComplete;
    }

    private static float GetHorizontalDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    private static void ZeroAgentHorizontalVelocity(NavMeshAgent agent)
    {
        if (agent == null || !agent.isOnNavMesh)
        {
            return;
        }

        agent.velocity = Vector3.zero;
    }

    private void OnDrawGizmos()
    {
        if (!showGizmos || !showGizmosAlways)
        {
            return;
        }
        DrawRetreatGizmos(0.55f);
    }

    private void OnDrawGizmosSelected()
    {
        if (!showGizmos)
        {
            return;
        }
        DrawRetreatGizmos(1f);
    }

    private void DrawRetreatGizmos(float alphaScale)
    {
        float s = Mathf.Clamp01(alphaScale);
        Vector3 selfGround = transform.position;

        if (showAllyRadiusGizmo && allySearchRadius > 0.01f)
        {
            DrawHorizontalCircle(selfGround, allySearchRadius, new Color(0.2f, 0.95f, 0.5f, 0.55f * s), 0.05f);
        }

        if (showCoverSearchGizmo && coverSearchRadius > 0.01f)
        {
            DrawHorizontalCircle(selfGround, coverSearchRadius, new Color(0.25f, 0.75f, 1f, 0.6f * s), 0.08f);
        }

        if (showAttackDetectGizmo && playerAttackDetectRadius > 0.01f)
        {
            DrawHorizontalCircle(selfGround, playerAttackDetectRadius, new Color(1f, 0.45f, 0.15f, 0.55f * s), 0.11f);
        }

        Transform player = GetPlayerTransform();
        if (showSafeDistanceGizmo && player != null && minSafeDistanceFromPlayer > 0.01f)
        {
            DrawHorizontalCircle(player.position, minSafeDistanceFromPlayer, new Color(1f, 0.15f, 0.25f, 0.75f * s), 0.14f);
        }

        if (phase == RetreatPhase.MovingToHide || phase == RetreatPhase.Healing)
        {
            Vector3 hideRaised = hidePoint + Vector3.up * 0.15f;
            Gizmos.color = phase == RetreatPhase.Healing
                ? new Color(0.2f, 1f, 0.4f, 0.95f * s)
                : new Color(1f, 0.85f, 0.15f, 0.95f * s);

            Gizmos.DrawSphere(hideRaised, 0.26f);
            Gizmos.DrawLine(selfGround + Vector3.up * 0.15f, hideRaised);
            DrawHorizontalCircle(hidePoint, Mathf.Max(0.15f, arrivalTolerance), new Color(0.35f, 1f, 0.65f, 0.8f * s), 0.12f);
        }

        if (Time.time < rejectSpotUntilTime && lastRejectedSpot != Vector3.zero)
        {
            Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.8f * s);
            Gizmos.DrawWireSphere(lastRejectedSpot + Vector3.up * 0.15f, 0.3f);
        }
    }

    private static void DrawHorizontalCircle(Vector3 center, float radius, Color color, float yOffset, int segments = 48)
    {
        if (radius <= 0.01f)
        {
            return;
        }

        Color prev = Gizmos.color;
        Gizmos.color = color;

        int safeSegments = Mathf.Max(12, segments);
        float step = (Mathf.PI * 2f) / safeSegments;
        Vector3 baseCenter = new Vector3(center.x, center.y + yOffset, center.z);

        Vector3 prevPoint = baseCenter + new Vector3(Mathf.Cos(0f) * radius, 0f, Mathf.Sin(0f) * radius);
        for (int i = 1; i <= safeSegments; i++)
        {
            float rad = i * step;
            Vector3 nextPoint = baseCenter + new Vector3(Mathf.Cos(rad) * radius, 0f, Mathf.Sin(rad) * radius);
            Gizmos.DrawLine(prevPoint, nextPoint);
            prevPoint = nextPoint;
        }

        Gizmos.color = prev;
    }
}