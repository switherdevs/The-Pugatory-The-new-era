using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
public class RangedEnemyAI : MonoBehaviour
{
    [Header("Lang Thang")]
    [SerializeField] private float wanderRadius = 8f;
    [SerializeField] private float wanderSpeed = 2.5f;

    [Header("Tầm Nhìn & Tầm Bắn")]
    [SerializeField] private EnemyVisionSensor visionSensor;
    [SerializeField] private LayerMask playerLayer;
    [SerializeField] private float preferredAttackRadius = 12f;
    [SerializeField] private float minSafeRadius = 4f;
    [SerializeField] private string[] coverTags = { "Wall", "Bush" };

    [Header("Báo Động & Choáng")]
    [SerializeField] private LayerMask enemyLayer;
    [SerializeField] private string flashTag = "Flash";
    [SerializeField] private float stunDuration = 3f;

    [Header("Di Chuyển")]
    [SerializeField] private float moveSpeed = 4f;
    [SerializeField] private float rotationSpeed = 14f;
    [SerializeField] private float arriveThreshold = 1f;
    [SerializeField] private float navSampleRadius = 2f;
    [SerializeField] private float heightOffset = 1f;

    [Header("Bắn")]
    [SerializeField] private Transform[] firePoints;
    [SerializeField] private GameObject projectilePrefab;
    [SerializeField] private float projectileSpeed = 20f;
    [SerializeField] private float projectileDamage = 10f;
    [SerializeField] private float fireCooldown = 2f;
    [SerializeField] private bool checkLineOfSightBeforeShoot = true;

    private NavMeshAgent agent;
    private HealthSystem health;
    private EnemySurvivalTactics survival;
    private NavMeshPath path;

    private Transform target;
    private Vector3 lastTargetPos;
    private bool hasLastTargetPos, hasWanderDest, hasCommittedDest, isEngaged;
    private Vector3 homePos, wanderDest, committedDest;
    private float waitTimer, fireTimer, alarmTimer, stunTimer;
    private int fireIdx;
    private Quaternion stunBaseRot;

    private void Awake()
    {
        path = new NavMeshPath();
        agent = GetComponent<NavMeshAgent>();
        health = GetComponent<HealthSystem>();
        survival = GetComponent<EnemySurvivalTactics>() ?? gameObject.AddComponent<EnemySurvivalTactics>();
        visionSensor = visionSensor != null ? visionSensor : (GetComponent<EnemyVisionSensor>() ?? gameObject.AddComponent<EnemyVisionSensor>());
        visionSensor.HeightOffset = heightOffset;
        if (playerLayer.value != 0) visionSensor.PlayerLayer = playerLayer;

        homePos = NavMesh.SamplePosition(transform.position, out NavMeshHit hit, navSampleRadius, NavMesh.AllAreas) ? hit.position : transform.position;
        if (agent != null)
        {
            if (agent.isOnNavMesh) agent.Warp(homePos);
            agent.speed = wanderSpeed;
            agent.acceleration = 20f;
            agent.angularSpeed = 720f;
            agent.updateRotation = false;
            agent.stoppingDistance = Mathf.Max(0.8f, arriveThreshold * 0.8f);
        }

        ResetToWander(true);
    }

    private void OnEnable()
    {
        if (health != null) health.onBiTrungDonChiTiet += OnDetailedHit;
        if (target == null) ResetToWander(true);
    }

    private void OnDisable()
    {
        if (health != null) health.onBiTrungDonChiTiet -= OnDetailedHit;
    }

    private void OnDetailedHit(float dmg, bool _) => OnHitByDamage(Mathf.Max(0.01f, dmg));
    public void TakeDamage(float amount) => OnHitByDamage(amount);

    public void OnHitByDamage(float damageTaken, Transform attacker = null)
    {
        if (damageTaken <= 0f || stunTimer > 0f) return;
        if (survival != null && survival.CurrentMode == SurvivalActionMode.RetreatToHeal) survival.NotifyDamagedWhileHealing();
        if (attacker != null) { target = attacker; lastTargetPos = attacker.position; hasLastTargetPos = true; }
        isEngaged = true;
        if (visionSensor != null) visionSensor.NotifyTargetAcquired(target);
        AlertAllies();
    }

    public void ReceivePlayerAlert(Transform player)
    {
        if (player == null || stunTimer > 0f) return;
        target = player; lastTargetPos = player.position; hasLastTargetPos = true;
        isEngaged = true;
        if (visionSensor != null) visionSensor.NotifyTargetAcquired(player);
    }

    public void ApplyStun(float duration = -1f)
    {
        float d = duration > 0f ? duration : stunDuration;
        if (d <= 0f) return;
        if (stunTimer <= 0f) stunBaseRot = transform.rotation;
        stunTimer = Mathf.Max(stunTimer, d);
        if (EnsureAgent()) StopAgent();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other != null && HasTagInParents(other.gameObject, flashTag)) ApplyStun();
    }

    private void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        alarmTimer = Mathf.Max(0f, alarmTimer - dt);
        fireTimer = Mathf.Max(0f, fireTimer - dt);
        bool navReady = EnsureAgent();

        if (stunTimer > 0f)
        {
            stunTimer -= dt;
            if (navReady) StopAgent();
            transform.rotation = stunBaseRot * Quaternion.Euler(0f, Mathf.Sin(Time.time * 25f) * 20f, 0f);
            if (stunTimer <= 0f) { transform.rotation = stunBaseRot; if (target == null) ResetToWander(true); }
            return;
        }

        if (navReady && visionSensor != null && visionSensor.TryGetGrenadeFleePoint(agent, navSampleRadius, path, out Vector3 fleePos))
        {
            MoveTo(fleePos, moveSpeed * 1.35f);
            FaceDir(MoveDir(), dt);
            return;
        }

        if (visionSensor != null && visionSensor.TickScan(dt, target, out Transform detected, out bool isFresh, out bool lostTarget))
        {
            if (detected != null)
            {
                target = detected;
                lastTargetPos = detected.position;
                hasLastTargetPos = true;
                isEngaged = true;
                if (isFresh) AlertAllies();
            }
            else if (lostTarget)
            {
                ResetToWander(true);
                return;
            }
        }

        Vector3 threat = target != null ? target.position : (hasLastTargetPos ? lastTargetPos : transform.position - transform.forward * 10f);
        SurvivalActionMode mode = survival.Evaluate(dt, target, threat, enemyLayer, heightOffset, navSampleRadius);

        if (mode == SurvivalActionMode.RetreatToHeal)
        {
            if (survival.HasHealSpot && FlatDist(transform.position, survival.HealSpot) > arriveThreshold && navReady)
            { MoveTo(survival.HealSpot, survival.RetreatSpeed); FaceDir(MoveDir(), dt); }
            else { if (navReady) StopAgent(); FaceDir(threat - transform.position, dt); survival.StepHeal(dt, arriveThreshold); }
            return;
        }

        if (mode == SurvivalActionMode.SupportBehindAllies)
        {
            if (navReady && survival.ShieldAlly != null && survival.TryGetBehindAllyPoint(survival.ShieldAlly, threat, navSampleRadius, out Vector3 supPos) && FlatDist(transform.position, supPos) > arriveThreshold)
            { MoveTo(supPos, moveSpeed * 0.7f); FaceDir(MoveDir(), dt); }
            else if (navReady) StopAgent();
            FaceDir(threat - transform.position, dt);
            TryShoot();
            return;
        }

        if (target == null)
        {
            isEngaged = false;
            if (visionSensor != null) visionSensor.SetEngaged(false);
            if (navReady) WanderStep(dt);
            return;
        }

        lastTargetPos = target.position;
        hasLastTargetPos = true;
        float dist = FlatDist(transform.position, target.position);
        float maxVisionR = visionSensor != null ? visionSensor.GetCurrentVisionRadius() : 25f;
        if (!isEngaged && dist > maxVisionR) { ResetToWander(true); return; }

        if (dist > preferredAttackRadius)
        {
            if (navReady) { MoveTo(target.position, moveSpeed); FaceDir(MoveDir(), dt); }
            else FaceDir(target.position - transform.position, dt);
        }
        else
        {
            if (dist < minSafeRadius && navReady) { MoveAway(); FaceDir(MoveDir(), dt); }
            else { if (navReady) StopAgent(); FaceDir(target.position - transform.position, dt); }
            TryShoot();
        }
    }

    private void TryShoot()
    {
        if (fireTimer > 0f || target == null || projectilePrefab == null || firePoints == null || firePoints.Length == 0) return;
        if (checkLineOfSightBeforeShoot && IsBlockedToTarget()) return;

        float mult = (survival != null && survival.IsFrenzyActive) ? survival.RangedFrenzyFireCooldownMultiplier : 1f;
        fireTimer = Mathf.Max(0.1f, fireCooldown * mult);
        float spread = (survival != null && survival.IsFrenzyActive) ? survival.RangedFrenzySpreadAngle : 0f;

        for (int i = 0; i < firePoints.Length; i++)
        {
            int idx = fireIdx++ % firePoints.Length;
            if (firePoints[idx] != null) { SpawnBullet(firePoints[idx], spread); break; }
        }
    }

    private void SpawnBullet(Transform pt, float spread)
    {
        Vector3 dir = ((target.position + Vector3.up * heightOffset) - pt.position).normalized;
        if (spread > 0.01f && dir.sqrMagnitude > 0.001f)
            dir = Quaternion.Euler(Random.Range(-spread * 0.4f, spread * 0.4f), Random.Range(-spread, spread), 0f) * dir;

        GameObject b = Instantiate(projectilePrefab, pt.position, dir.sqrMagnitude > 0.001f ? Quaternion.LookRotation(dir) : pt.rotation);
        if (b.TryGetComponent(out Rigidbody brb)) { brb.isKinematic = false; brb.useGravity = false; brb.linearVelocity = dir.normalized * projectileSpeed; }
        b.SendMessage("InitializeProjectile", projectileDamage, SendMessageOptions.DontRequireReceiver);
    }

    private bool IsBlockedToTarget()
    {
        Transform fp = null;
        foreach (Transform t in firePoints) if (t != null) { fp = t; break; }
        if (fp == null) return false;
        Vector3 to = (target.position + Vector3.up * heightOffset) - fp.position;
        float d = to.magnitude;
        foreach (RaycastHit h in Physics.RaycastAll(fp.position, to.normalized, d, ~0, QueryTriggerInteraction.Collide))
        {
            GameObject go = h.collider?.gameObject;
            if (go == null || go.transform == target || go.transform.IsChildOf(target) || go.transform == transform || go.transform.IsChildOf(transform)) continue;
            if (IsCover(go)) return true;
        }
        return false;
    }

    private void AlertAllies()
    {
        if (target == null || enemyLayer.value == 0 || alarmTimer > 0f) return;
        alarmTimer = 0.75f;
        foreach (MeleeEnemyAI m in FindObjectsByType<MeleeEnemyAI>(FindObjectsSortMode.None))
            if (m.isActiveAndEnabled && (enemyLayer.value & (1 << m.gameObject.layer)) != 0) m.ReceivePlayerAlert(target);
        foreach (RangedEnemyAI r in FindObjectsByType<RangedEnemyAI>(FindObjectsSortMode.None))
            if (r.isActiveAndEnabled && (enemyLayer.value & (1 << r.gameObject.layer)) != 0) r.ReceivePlayerAlert(target);
    }

    private void ResetToWander(bool moveNow)
    {
        target = null; hasLastTargetPos = false; isEngaged = false; hasCommittedDest = false; hasWanderDest = false; waitTimer = 0f;
        if (visionSensor != null) visionSensor.ClearTarget();
        if (moveNow && EnsureAgent() && TryWander(out wanderDest)) { hasWanderDest = true; MoveTo(wanderDest, wanderSpeed); }
    }

    private void WanderStep(float dt)
    {
        if (waitTimer > 0f) { StopAgent(); waitTimer -= dt; return; }
        if (!hasWanderDest) hasWanderDest = TryWander(out wanderDest);
        if (hasWanderDest)
        {
            MoveTo(wanderDest, wanderSpeed);
            FaceDir(MoveDir(), dt);
            if (FlatDist(transform.position, wanderDest) <= arriveThreshold) { hasWanderDest = false; waitTimer = Random.Range(0.5f, 1.5f); StopAgent(); }
        }
    }

    private bool TryWander(out Vector3 pt)
    {
        for (int i = 0; i < 12; i++)
        {
            Vector2 rnd = Random.insideUnitCircle * Mathf.Max(2f, wanderRadius);
            if (NavMesh.SamplePosition(homePos + new Vector3(rnd.x, 0f, rnd.y), out NavMeshHit h, navSampleRadius, NavMesh.AllAreas) && FlatDist(transform.position, h.position) > 0.5f)
            { pt = h.position; return true; }
        }
        pt = transform.position; return false;
    }

    private void MoveAway()
    {
        if (target == null || !EnsureAgent()) return;
        Vector3 away = transform.position - target.position;
        away.y = 0f;
        away = away.sqrMagnitude < 0.001f ? -transform.forward : away.normalized;
        if (NavMesh.SamplePosition(transform.position + away * 3f, out NavMeshHit h, navSampleRadius, NavMesh.AllAreas))
            MoveTo(h.position, moveSpeed);
    }

    private void MoveTo(Vector3 dest, float spd)
    {
        if (!EnsureAgent()) return;
        agent.isStopped = false;
        agent.speed = spd;
        if (!hasCommittedDest || !agent.hasPath || (committedDest - dest).sqrMagnitude > 1.5f)
        {
            Vector3 p = NavMesh.SamplePosition(dest, out NavMeshHit h, navSampleRadius, NavMesh.AllAreas) ? h.position : dest;
            agent.SetDestination(p);
            committedDest = p;
            hasCommittedDest = true;
        }
    }

    private void StopAgent()
    {
        if (!EnsureAgent()) return;
        hasCommittedDest = false;
        agent.isStopped = true;
        agent.velocity = Vector3.zero;
    }

    private Vector3 MoveDir()
    {
        if (agent == null || !agent.isOnNavMesh) return transform.forward;
        Vector3 desired = agent.desiredVelocity;
        desired.y = 0f;
        if (desired.sqrMagnitude > 0.04f) return desired;
        if (agent.hasPath && agent.remainingDistance > agent.stoppingDistance + 0.1f)
        {
            Vector3 s = agent.steeringTarget - transform.position;
            s.y = 0f;
            if (s.sqrMagnitude > 0.04f) return s;
        }
        Vector3 vel = agent.velocity;
        vel.y = 0f;
        if (vel.sqrMagnitude > 0.04f) return vel;
        return transform.forward;
    }

    private void FaceDir(Vector3 dir, float dt)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude >= 0.0004f)
        {
            Quaternion targetRot = Quaternion.LookRotation(dir.normalized, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, rotationSpeed * 30f * dt);
        }
    }

    private bool IsCover(GameObject go)
    {
        if (coverTags == null) return false;
        foreach (string t in coverTags) if (!string.IsNullOrWhiteSpace(t) && HasTagInParents(go, t)) return true;
        return false;
    }

    private float FlatDist(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

    private bool EnsureAgent()
    {
        if (agent == null) return false;
        if (!agent.enabled) agent.enabled = true;
        if (!agent.updatePosition) agent.updatePosition = true;
        if (!agent.isOnNavMesh && NavMesh.SamplePosition(transform.position, out NavMeshHit h, navSampleRadius, NavMesh.AllAreas)) agent.Warp(h.position);
        return agent.isOnNavMesh;
    }

    private static bool HasTagInParents(GameObject go, string tag)
    {
        if (go == null || string.IsNullOrWhiteSpace(tag)) return false;
        for (Transform t = go.transform; t != null; t = t.parent)
        {
            if (t.gameObject.CompareTag(tag)) return true;
        }
        return false;
    }
}