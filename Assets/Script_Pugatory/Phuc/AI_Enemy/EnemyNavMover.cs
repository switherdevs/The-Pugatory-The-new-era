using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Movement only: wraps NavMeshAgent with throttled, hysteresis-based repathing so agents
/// don't recompute paths every frame (no jitter / erratic turning), auto-recovers from
/// spawning off the NavMesh, and disables Rigidbody physics so it never fights the agent.
/// Works with NavMeshLink / multi-floor surfaces automatically because every destination
/// request is resolved through NavMesh.SamplePosition and NavMeshAgent's own pathfinding —
/// the agent is never moved or warped off the mesh.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
[DisallowMultipleComponent]
public class EnemyNavMover : MonoBehaviour
{
    [Header("Path Update")]
    [Tooltip("Minimum time between path recalculations.")]
    [SerializeField] private float repathInterval = 0.2f;

    [Tooltip("Destination must move at least this far before a recalculation is requested.")]
    [SerializeField] private float destinationThreshold = 0.5f;

    [Tooltip("Max distance to search on the NavMesh when snapping a requested position onto it.")]
    [SerializeField] private float sampleRadius = 2f;

    public NavMeshAgent Agent { get; private set; }

    private Vector3 lastRequestedDestination;
    private float nextRepathTime;
    private bool hasDestination;
    private EnemyBodyStatusEffect bodyStatus;

    private void Awake()
    {
        Agent = GetComponent<NavMeshAgent>();
        ConfigureAgentDefaults();

        // An enemy sometimes also carries a Rigidbody (e.g. for ragdoll/physics hit reactions
        // added later). A non-kinematic Rigidbody fights NavMeshAgent's own movement, so force
        // it kinematic rather than requiring the designer to remember to set this manually.
        if (TryGetComponent<Rigidbody>(out var rb))
        {
            rb.isKinematic = true;
        }
    }

    private void Start()
    {
        // Recover gracefully if the enemy was spawned slightly off the baked NavMesh
        // (common with manually placed prefabs on uneven ground).
        if (!Agent.isOnNavMesh && NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 5f, NavMesh.AllAreas))
        {
            Agent.Warp(hit.position);
        }
    }

    private void ConfigureAgentDefaults()
    {
        Agent.autoBraking = false;           // we control stop/attack transitions via state logic
        Agent.autoTraverseOffMeshLink = true; // handles NavMeshLink crossings (stairs/jumps/teleports) automatically
        Agent.obstacleAvoidanceType = ObstacleAvoidanceType.MedQualityObstacleAvoidance; // balanced cost for many agents
        Agent.avoidancePriority = Random.Range(20, 80); // de-synchronize agents so they don't deadlock trying to out-priority each other
    }

    public void SetStoppingDistance(float distance)
    {
        Agent.stoppingDistance = Mathf.Max(0f, distance);
    }

    /// <summary>
    /// Requests movement toward a world position. Recalculates the path only when the
    /// destination has moved meaningfully AND enough time has passed since the last
    /// recalculation — this is what prevents constant repathing/jitter while still
    /// following a moving target.
    /// </summary>
    public bool MoveTo(Vector3 worldPosition)
    {
        if (!Agent.isOnNavMesh)
        {
            return false;
        }

        // Body-state lock (stun / permanent cripple): never hand a destination to the agent and
        // never clear the stop flag. Callers treat false as "cannot move right now".
        if (DangBiKhoaDiChuyen())
        {
            hasDestination = false;
            // ResetPath() clears the stop flag: drop the path first, then assert isStopped.
            if (Agent.hasPath)
            {
                Agent.ResetPath();
            }
            if (!Agent.isStopped)
            {
                Agent.isStopped = true;
            }
            return false;
        }

        if (Agent.isStopped)
        {
            Agent.isStopped = false;
        }

        bool movedEnough = !hasDestination || Vector3.Distance(lastRequestedDestination, worldPosition) >= destinationThreshold;
        bool intervalElapsed = Time.time >= nextRepathTime;

        if (hasDestination && !(movedEnough && intervalElapsed))
        {
            return true; // current path is still good enough, avoid a useless recompute
        }

        if (!NavMesh.SamplePosition(worldPosition, out NavMeshHit hit, sampleRadius, NavMesh.AllAreas))
        {
            return false; // target position has no reachable NavMesh nearby right now
        }

        Agent.SetDestination(hit.position);
        lastRequestedDestination = worldPosition;
        hasDestination = true;
        nextRepathTime = Time.time + repathInterval;
        return true;
    }

    /// <summary>
    /// Forgets the cached destination and repath timer without touching the agent's stop flag or
    /// speed. Call before requesting a destination that may be close to a stale cached one, so
    /// MoveTo does not early-return on old hysteresis state.
    /// </summary>
    public void ClearDestination()
    {
        hasDestination = false;
        nextRepathTime = 0f;
    }

    public void Stop()
    {
        hasDestination = false;
        if (Agent.isOnNavMesh)
        {
            // ResetPath() clears the stop flag, so it must run before isStopped is asserted.
            if (Agent.hasPath)
            {
                Agent.ResetPath();
            }
            if (!Agent.isStopped)
            {
                Agent.isStopped = true;
            }
        }
    }

    /// <summary>
    /// True while a body-state effect (stun) owns the agent's stop flag. MoveTo must not clear
    /// isStopped in that case, otherwise AI movement requests would instantly cancel the stun.
    /// </summary>
    private bool DangBiKhoaDiChuyen()
    {
        if (bodyStatus == null)
        {
            bodyStatus = GetComponent<EnemyBodyStatusEffect>();
        }
        return bodyStatus != null && bodyStatus.DangKhoaDiChuyen;
    }

    public bool ReachedDestination =>
        Agent.isOnNavMesh && !Agent.pathPending &&
        Agent.remainingDistance <= Agent.stoppingDistance &&
        (!Agent.hasPath || Agent.velocity.sqrMagnitude < 0.01f);
}