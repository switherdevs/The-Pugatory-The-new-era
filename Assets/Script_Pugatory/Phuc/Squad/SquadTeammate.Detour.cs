using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// IRON STORM obstacle half of <see cref="SquadTeammate"/>:
/// ±45°/±70° alternate lane scan when the NavMesh path is Partial/Invalid or the agent stalls,
/// a light impulse for small non-kinematic Rigidbody props, and anti-stacking so several
/// teammates never funnel into the same corridor.
/// </summary>
public partial class SquadTeammate
{
    // Lane detour
    private bool laneDetourEnabled = true;
    private float detourLaneAngleNear = 45f;
    private float detourLaneAngleFar = 70f;
    private float detourLaneProbeDistance = 4.5f;
    private float detourStallTime = 0.7f;
    private float detourStallMoveEpsilon = 0.12f;
    private float detourLaneHoldTime = 1.8f;
    private float propPushImpulse = 0.6f;
    private float propPushMaxMass = 25f;
    private float propPushRadius = 0.85f;
    private float propPushCooldown = 0.6f;

    // Detour state
    private bool isDetouring;
    private Vector3 detourLanePoint;
    private float detourHoldUntil;
    private Vector3 detourAnchorPos;
    private float detourStallTimer;
    private float nextDetourScanTime;
    private float nextPropPushTime;

    // Shared prop push bookkeeping (per-prop cooldown, no per-frame allocation).
    private static readonly Dictionary<int, float> s_propPushUntil = new Dictionary<int, float>();
    private static readonly List<Rigidbody> s_propBuffer = new List<Rigidbody>(8);

    public bool IsDetouring => isDetouring;
    public Vector3 DetourLanePoint => detourLanePoint;
    public float DetourStallTimer => detourStallTimer;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetDetourStatics()
    {
        s_propPushUntil.Clear();
        s_propBuffer.Clear();
    }

    private void InitIronStormDetour(SquadConfig cfg)
    {
        laneDetourEnabled = cfg.laneDetourEnabled;
        detourLaneAngleNear = Mathf.Clamp(cfg.detourLaneAngleNear, 5f, 85f);
        detourLaneAngleFar = Mathf.Clamp(cfg.detourLaneAngleFar, detourLaneAngleNear, 89f);
        detourLaneProbeDistance = Mathf.Max(0.5f, cfg.detourLaneProbeDistance);
        detourStallTime = Mathf.Max(0.1f, cfg.detourStallTime);
        detourStallMoveEpsilon = Mathf.Max(0f, cfg.detourStallMoveEpsilon);
        detourLaneHoldTime = Mathf.Max(0.2f, cfg.detourLaneHoldTime);
        propPushImpulse = Mathf.Max(0f, cfg.propPushImpulse);
        propPushMaxMass = Mathf.Max(0.1f, cfg.propPushMaxMass);
        propPushRadius = Mathf.Max(0.1f, cfg.propPushRadius);
        propPushCooldown = Mathf.Max(0.05f, cfg.propPushCooldown);

        detourAnchorPos = transform.position;
    }

    /// <summary>
    /// Returns true while a detour lane owns the agent destination (caller must not overwrite it
    /// with the straight-line destination this frame).
    /// </summary>
    private bool TickDetour(Vector3 desiredDestination)
    {
        if (!laneDetourEnabled || agent == null || !agent.isOnNavMesh) return false;

        if (isDetouring)
        {
            if (Time.time < detourHoldUntil &&
                Vector3.Distance(transform.position, detourLanePoint) > Mathf.Max(agent.stoppingDistance, 0.35f))
            {
                PushPropsAhead();
                return true;
            }
            isDetouring = false;
            hasDestination = false;
        }

        if (Time.time < nextDetourScanTime) return false;

        bool pathBroken = agent.pathStatus == NavMeshPathStatus.PathPartial ||
                          agent.pathStatus == NavMeshPathStatus.PathInvalid;

        bool stalled = false;
        if (!pathBroken && detourStallTime > 0f)
        {
            float moved = FlatDistance(transform.position, detourAnchorPos);
            if (moved > detourStallMoveEpsilon)
            {
                detourAnchorPos = transform.position;
                detourStallTimer = 0f;
            }
            else
            {
                detourStallTimer += Time.deltaTime;
                // Only counts as a stall if the agent is actually supposed to be travelling.
                stalled = detourStallTimer >= detourStallTime &&
                          agent.velocity.sqrMagnitude < 0.04f &&
                          !agent.isStopped;
            }
        }
        else
        {
            detourAnchorPos = transform.position;
            detourStallTimer = 0f;
        }

        if (!pathBroken && !stalled) return false;

        nextDetourScanTime = Time.time + 0.35f;

        if (!TryPickDetourLane(desiredDestination, out Vector3 lane))
        {
            // Nothing usable: reset the stall timer so we do not spam the scan every frame.
            detourStallTimer = 0f;
            detourAnchorPos = transform.position;
            return false;
        }

        detourLanePoint = lane;
        detourHoldUntil = Time.time + detourLaneHoldTime;
        isDetouring = true;
        detourStallTimer = 0f;
        detourAnchorPos = transform.position;

        agent.isStopped = false;
        agent.SetDestination(lane);
        lastDestination = lane;
        hasDestination = true;
        ApplyAgentSpeed();
        return true;
    }

    private bool TryPickDetourLane(Vector3 desiredDestination, out Vector3 lane)
    {
        lane = transform.position;

        Vector3 toTarget = desiredDestination - transform.position;
        toTarget.y = 0f;
        float dist = toTarget.magnitude;
        if (dist < 0.05f) return false;
        toTarget /= dist;

        float probe = Mathf.Min(detourLaneProbeDistance, dist);
        float[] angles = { detourLaneAngleNear, -detourLaneAngleNear, detourLaneAngleFar, -detourLaneAngleFar };

        float bestScore = float.MinValue;
        bool found = false;

        for (int i = 0; i < angles.Length; i++)
        {
            Quaternion rot = Quaternion.AngleAxis(angles[i], Vector3.up);
            Vector3 dir = rot * toTarget;
            Vector3 candidate = transform.position + dir * probe;

            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 1.6f, NavMesh.AllAreas)) continue;

            // Lane must actually progress toward the target instead of running backwards.
            Vector3 toLane = hit.position - transform.position;
            toLane.y = 0f;
            if (toLane.sqrMagnitude < 0.04f) continue;
            if (Vector3.Dot(toLane.normalized, toTarget) < 0.25f) continue;

            // Reject a lane whose NavMesh path is still broken.
            NavMeshPath path = new NavMeshPath();
            if (!NavMesh.CalculatePath(transform.position, hit.position, NavMesh.AllAreas, path)) continue;
            if (path.status != NavMeshPathStatus.PathComplete) continue;

            // Anti-stacking: prefer the lane no ally is already heading into.
            float score = Vector3.Distance(hit.position, desiredDestination);
            List<SquadTeammate> mates = SquadManager.AliveTeammates;
            for (int m = 0; m < mates.Count; m++)
            {
                SquadTeammate other = mates[m];
                if (other == null || other == this || other.IsDead) continue;
                if (FlatDistance(other.transform.position, hit.position) < separationRadius * 1.5f)
                {
                    score += 6f;
                }
                if (other.isDetouring && FlatDistance(other.detourLanePoint, hit.position) < separationRadius)
                {
                    score += 8f;
                }
            }

            if (score > bestScore)
            {
                bestScore = score;
                lane = hit.position;
                found = true;
            }
        }

        return found;
    }

    /// <summary>
    /// Light impulse on small non-kinematic Rigidbody props blocking the teammate.
    /// Static world geometry and heavy/kinematic objects are left untouched.
    /// </summary>
    private void PushPropsAhead()
    {
        if (propPushImpulse <= 0f) return;
        if (Time.time < nextPropPushTime) return;
        if (agent == null || !agent.isOnNavMesh) return;

        Vector3 velocity = agent.desiredVelocity;
        velocity.y = 0f;
        Vector3 dir = velocity.sqrMagnitude > 0.04f ? velocity.normalized : transform.forward;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) return;
        dir.Normalize();

        Vector3 origin = transform.position + Vector3.up * 0.6f;
        nextPropPushTime = Time.time + 0.15f;

        Collider[] hits = Physics.OverlapSphere(origin + dir * propPushRadius, propPushRadius, pickupLosMask, QueryTriggerInteraction.Ignore);
        if (hits == null || hits.Length == 0) return;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i];
            if (col == null) continue;
            Rigidbody rb = col.attachedRigidbody;
            if (rb == null || rb.isKinematic) continue;
            if (rb.mass > propPushMaxMass) continue;
            if (rb.transform.IsChildOf(transform)) continue;

            int id = rb.GetInstanceID();
            if (s_propPushUntil.TryGetValue(id, out float until) && Time.time < until) continue;
            s_propPushUntil[id] = Time.time + propPushCooldown;

            Vector3 pushDir = rb.worldCenterOfMass - origin;
            pushDir.y = 0f;
            if (pushDir.sqrMagnitude < 0.0001f) pushDir = dir;
            pushDir.Normalize();

            rb.AddForce((pushDir + Vector3.up * 0.15f).normalized * propPushImpulse, ForceMode.Impulse);
        }
    }
}
