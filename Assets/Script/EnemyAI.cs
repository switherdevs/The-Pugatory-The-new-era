using UnityEngine;
using UnityEngine.AI;

public enum EnemyState { Idle, Chase, Attack, Return, Patrol }

/// <summary>
/// Orchestrator only: reads EnemyTargetSensor, drives EnemyNavMover, and calls into whichever
/// combat component is present (EnemyMeleeAttack or EnemyRangedAttack — exactly one should be
/// attached; that choice IS the melee/ranged classification). Contains no detection, no
/// pathfinding math and no damage logic of its own, so each concern stays in one place.
///
/// Auto-setup: RequireComponent cascades to add EnemyTargetSensor, EnemyNavMover and (through
/// it) NavMeshAgent if any are missing, so a fresh GameObject only needs this script plus one
/// combat script dropped on it — no manual wiring required.
/// </summary>
[RequireComponent(typeof(EnemyTargetSensor))]
[RequireComponent(typeof(EnemyNavMover))]
[DisallowMultipleComponent]
public class EnemyAI : MonoBehaviour
{
    [Header("Fallback (only used if neither Melee nor Ranged attack component is attached)")]
    [SerializeField] private float fallbackAttackRange = 2f;

    [Header("Timing")]
    [Tooltip("How often the high-level state (Idle/Chase/Attack/Return) is re-evaluated. Movement itself still updates every frame.")]
    [SerializeField] private float stateCheckInterval = 0.1f;

    [Tooltip("Distance from spawn point below which the enemy is considered 'home' and goes Idle.")]
    [SerializeField] private float returnThreshold = 0.5f;

    [Header("Random Patrol")]
    [SerializeField] private bool enableRandomPatrol = true;
    [SerializeField] private float patrolRadius = 6f;
    [SerializeField] private float patrolMinWaitTime = 1f;
    [SerializeField] private float patrolMaxWaitTime = 3f;

    [Header("Movement Speed")]
    [Tooltip("Toc do chay nhanh khi o trang thai Chase.")]
    [SerializeField] private float chaseSpeed = 6.5f;

    [Header("Debug / Test (State & Path)")]
    [SerializeField] private EnemyState state = EnemyState.Idle;
    [Tooltip("Bat de giu nguyen trang thai chon o dropdown 'State' khi dang test trong Play Mode.")]
    [SerializeField] private bool lockStateFromInspector = false;
    [Tooltip("Hien thi duong di bang LineRenderer trong Game/Scene view.")]
    [SerializeField] private bool showPathLineRenderer = true;
    [SerializeField] private float pathLineWidth = 0.08f;

    private EnemyTargetSensor sensor;
    private EnemyNavMover mover;
    private EnemyMeleeAttack meleeAttack;
    private EnemyRangedAttack rangedAttack;

    private Vector3 spawnPosition;
    private float nextStateCheck;

    private Vector3 currentPatrolPoint;
    private bool hasPatrolPoint;
    private float patrolWaitTimer;
    private float currentWaitTarget;
    private float baseAgentSpeed;
    private float combatStoppingDistance;
    private bool hasCachedBaseSpeed;
    private LineRenderer pathLine;

    public EnemyState CurrentState => state;

    private void Awake()
    {
        sensor = GetComponent<EnemyTargetSensor>();
        mover = GetComponent<EnemyNavMover>();
        meleeAttack = GetComponent<EnemyMeleeAttack>();
        rangedAttack = GetComponent<EnemyRangedAttack>();
        CacheBaseAgentSpeed();
        EnsurePathLineRenderer();
    }

    private void Start()
    {
        spawnPosition = transform.position;
        CacheBaseAgentSpeed();

        // Let the NavMeshAgent stop at a distance that matches this enemy's actual attack
        // range, instead of leaving the designer to guess stoppingDistance manually.
        if (rangedAttack != null)
        {
            combatStoppingDistance = rangedAttack.PreferredMinDistance;
        }
        else if (meleeAttack != null)
        {
            combatStoppingDistance = meleeAttack.AttackRange * 0.85f;
        }
        else
        {
            combatStoppingDistance = fallbackAttackRange * 0.85f;
        }

        mover.SetStoppingDistance(combatStoppingDistance);

        if (enableRandomPatrol)
        {
            state = EnemyState.Patrol;
            SyncStoppingDistanceForState();
            PickNextPatrolPoint();
        }
    }

    private void Update()
    {
        if (!lockStateFromInspector && Time.time >= nextStateCheck)
        {
            nextStateCheck = Time.time + stateCheckInterval;
            EvaluateState();
        }

        SyncStoppingDistanceForState();
        UpdateMovementSpeed();
        RunState();
        UpdatePathLineRenderer();
    }

    private void SyncStoppingDistanceForState()
    {
        if (mover == null || mover.Agent == null)
        {
            return;
        }

        float desiredStopping = state == EnemyState.Patrol
            ? Mathf.Min(0.35f, Mathf.Max(0.15f, patrolRadius * 0.15f))
            : combatStoppingDistance;

        if (!Mathf.Approximately(mover.Agent.stoppingDistance, desiredStopping))
        {
            mover.SetStoppingDistance(desiredStopping);
        }
    }

    private void CacheBaseAgentSpeed()
    {
        NavMeshAgent agent = mover != null ? mover.Agent : GetComponent<NavMeshAgent>();
        if (agent == null)
        {
            return;
        }

        if (!hasCachedBaseSpeed && agent.speed > 0.01f)
        {
            baseAgentSpeed = agent.speed;
            hasCachedBaseSpeed = true;
        }
        else if (!hasCachedBaseSpeed)
        {
            baseAgentSpeed = 3.5f;
            hasCachedBaseSpeed = true;
        }
    }

    private void UpdateMovementSpeed()
    {
        CacheBaseAgentSpeed();
        NavMeshAgent agent = mover != null ? mover.Agent : null;
        if (agent == null || !hasCachedBaseSpeed)
        {
            return;
        }

        float targetSpeed = baseAgentSpeed;
        if (state == EnemyState.Chase && chaseSpeed > 0f)
        {
            targetSpeed = chaseSpeed;
        }

        if (targetSpeed > 0.01f && !Mathf.Approximately(agent.speed, targetSpeed))
        {
            agent.speed = targetSpeed;
        }
    }

    private void EnsurePathLineRenderer()
    {
        if (!showPathLineRenderer)
        {
            if (pathLine != null)
            {
                pathLine.enabled = false;
            }
            return;
        }

        if (pathLine == null)
        {
            pathLine = GetComponent<LineRenderer>();
            if (pathLine == null)
            {
                pathLine = gameObject.AddComponent<LineRenderer>();
            }
        }

        pathLine.enabled = true;
        pathLine.useWorldSpace = true;
        pathLine.startWidth = pathLineWidth;
        pathLine.endWidth = pathLineWidth;
        pathLine.numCapVertices = 4;

        if (pathLine.sharedMaterial == null)
        {
            Shader unlitShader = Shader.Find("Sprites/Default");
            if (unlitShader != null)
            {
                pathLine.sharedMaterial = new Material(unlitShader);
                pathLine.sharedMaterial.color = Color.cyan;
            }
        }
    }

    private void UpdatePathLineRenderer()
    {
        if (!showPathLineRenderer)
        {
            if (pathLine != null && pathLine.enabled)
            {
                pathLine.enabled = false;
            }
            return;
        }

        if (pathLine == null)
        {
            EnsurePathLineRenderer();
            if (pathLine == null) return;
        }

        pathLine.enabled = true;
        pathLine.startWidth = pathLineWidth;
        pathLine.endWidth = pathLineWidth;

        NavMeshAgent agent = mover != null ? mover.Agent : null;
        if (agent == null || !agent.isOnNavMesh || !agent.hasPath || agent.path.corners.Length == 0)
        {
            pathLine.positionCount = 0;
            return;
        }

        Vector3[] corners = agent.path.corners;
        pathLine.positionCount = corners.Length;
        for (int i = 0; i < corners.Length; i++)
        {
            pathLine.SetPosition(i, corners[i] + Vector3.up * 0.15f);
        }
    }

    private void EvaluateState()
    {
        Transform target = sensor.CurrentTarget;

        if (target == null)
        {
            if (enableRandomPatrol)
            {
                if (state != EnemyState.Patrol)
                {
                    state = EnemyState.Patrol;
                    hasPatrolPoint = false;
                }
                return;
            }

            bool atHome = (transform.position - spawnPosition).sqrMagnitude <= returnThreshold * returnThreshold;
            state = atHome ? EnemyState.Idle : EnemyState.Return;
            return;
        }

        hasPatrolPoint = false;
        patrolWaitTimer = 0f;

        if (rangedAttack != null)
        {
            bool inBand = sensor.DistanceToPlayer >= rangedAttack.PreferredMinDistance &&
                          sensor.DistanceToPlayer <= rangedAttack.PreferredMaxDistance;
            state = (inBand && sensor.HasLineOfSight) ? EnemyState.Attack : EnemyState.Chase;
        }
        else if (meleeAttack != null)
        {
            state = sensor.DistanceToPlayer <= meleeAttack.AttackRange ? EnemyState.Attack : EnemyState.Chase;
        }
        else
        {
            state = sensor.DistanceToPlayer <= fallbackAttackRange ? EnemyState.Attack : EnemyState.Chase;
        }
    }

    private void RunState()
    {
        switch (state)
        {
            case EnemyState.Idle:
                mover.Stop();
                break;

            case EnemyState.Patrol:
                HandlePatrol();
                break;

            case EnemyState.Return:
                mover.MoveTo(spawnPosition);
                if (mover.ReachedDestination)
                {
                    state = EnemyState.Idle;
                }
                break;

            case EnemyState.Chase:
                HandleChase();
                break;

            case EnemyState.Attack:
                HandleAttack();
                break;
        }
    }

    private void HandlePatrol()
    {
        if (!enableRandomPatrol)
        {
            state = EnemyState.Return;
            return;
        }

        if (!hasPatrolPoint)
        {
            PickNextPatrolPoint();
        }

        if (hasPatrolPoint)
        {
            bool moved = mover.MoveTo(currentPatrolPoint);
            if (!moved)
            {
                hasPatrolPoint = false;
                return;
            }

            if (mover.ReachedDestination)
            {
                mover.Stop();
                patrolWaitTimer += Time.deltaTime;
                if (patrolWaitTimer >= currentWaitTarget)
                {
                    patrolWaitTimer = 0f;
                    hasPatrolPoint = false;
                }
            }
        }
    }

    private void PickNextPatrolPoint()
    {
        Vector3 origin = Application.isPlaying ? spawnPosition : transform.position;
        float radius = Mathf.Max(0.5f, patrolRadius);

        for (int attempt = 0; attempt < 6; attempt++)
        {
            Vector2 randomCircle = Random.insideUnitCircle * radius;
            Vector3 candidate = new Vector3(origin.x + randomCircle.x, origin.y, origin.z + randomCircle.y);

            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, Mathf.Max(2f, radius), NavMesh.AllAreas))
            {
                currentPatrolPoint = hit.position;
                hasPatrolPoint = true;
                patrolWaitTimer = 0f;
                currentWaitTarget = Mathf.Max(0f, Random.Range(patrolMinWaitTime, patrolMaxWaitTime));
                return;
            }
        }

        currentPatrolPoint = origin;
        hasPatrolPoint = true;
        patrolWaitTimer = 0f;
        currentWaitTarget = Mathf.Max(0f, Random.Range(patrolMinWaitTime, patrolMaxWaitTime));
    }

    private void HandleChase()
    {
        Transform target = sensor.CurrentTarget;
        if (target == null)
        {
            return;
        }

        if (rangedAttack != null && sensor.DistanceToPlayer < rangedAttack.PreferredMinDistance)
        {
            // Too close for a ranged enemy: back away instead of walking into melee range.
            Vector3 away = (transform.position - target.position);
            away.y = 0f;
            away = away.sqrMagnitude > 0.0001f ? away.normalized : -transform.forward;
            mover.MoveTo(transform.position + away * 3f);
        }
        else
        {
            mover.MoveTo(target.position);
        }
    }

    private void HandleAttack()
    {
        Transform target = sensor.CurrentTarget;
        if (target == null)
        {
            return;
        }

        mover.Stop();
        FaceTarget(target.position);

        if (meleeAttack != null)
        {
            meleeAttack.TryAttack(target);
        }
        else if (rangedAttack != null)
        {
            rangedAttack.TryAttack(target);
        }
    }

    private void FaceTarget(Vector3 targetPosition)
    {
        Vector3 dir = targetPosition - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f)
        {
            return;
        }
        Quaternion look = Quaternion.LookRotation(dir);
        transform.rotation = Quaternion.Slerp(transform.rotation, look, 10f * Time.deltaTime);
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 center = Application.isPlaying ? spawnPosition : transform.position;

        if (enableRandomPatrol)
        {
            Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.45f);
            Gizmos.DrawWireSphere(center, patrolRadius);

            if (hasPatrolPoint)
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawSphere(currentPatrolPoint, 0.25f);
                Gizmos.DrawLine(transform.position, currentPatrolPoint);
            }
        }

        NavMeshAgent agent = mover != null ? mover.Agent : GetComponent<NavMeshAgent>();
        if (agent != null && agent.hasPath && agent.path.corners.Length > 1)
        {
            Gizmos.color = Color.yellow;
            Vector3[] corners = agent.path.corners;
            for (int i = 0; i < corners.Length - 1; i++)
            {
                Gizmos.DrawLine(corners[i] + Vector3.up * 0.15f, corners[i + 1] + Vector3.up * 0.15f);
                Gizmos.DrawSphere(corners[i + 1] + Vector3.up * 0.15f, 0.14f);
            }
        }

        float atkRange = rangedAttack != null
            ? rangedAttack.PreferredMaxDistance
            : (meleeAttack != null ? meleeAttack.AttackRange : fallbackAttackRange);

        Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.45f);
        Gizmos.DrawWireSphere(transform.position, atkRange);
    }
}