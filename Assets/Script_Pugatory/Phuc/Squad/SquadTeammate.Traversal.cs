using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// IRON STORM mobility half of <see cref="SquadTeammate"/>:
/// heavy-momentum NavMeshAgent tuning (acceleration + brakingDistance), blitz sprint, the
/// controlled ledge-drop state machine (raycast ground + SamplePosition + clearance + cooldown,
/// never drops into void), and the single centralized <see cref="ApplyAgentSpeed"/> authority
/// for every agent.speed write in the squad.
/// </summary>
public partial class SquadTeammate
{
    // Agent momentum
    private float agentAcceleration = 26f;
    private float agentBrakingDistance = 1.6f;

    // Blitz sprint
    private bool blitzSprintEnabled = true;
    private float blitzSprintDistance = 12f;
    private float blitzSprintMultiplier = 1.75f;
    private float blitzSprintRampTime = 0.35f;

    // Ledge drop
    private bool ledgeDropEnabled = true;
    private float ledgeDropMinHeight = 1.2f;
    private float ledgeDropMaxHeight = 5f;
    private float ledgeDropProbeDistance = 1.4f;
    private float ledgeDropClearanceRadius = 0.6f;
    private float ledgeDropCooldown = 2.5f;
    private float ledgeDropTimeout = 1.2f;

    // Centralized speed inputs
    private float speedBrakeFactor = 1f;
    private float blitzBlend;
    private bool blitzActive;

    // Ledge-drop state machine
    private bool isLedgeDropping;
    private Vector3 ledgeDropTarget;
    private float ledgeDropStartTime;
    private float nextLedgeDropTime;
    private Vector3 ledgeDropVelocity;
    private float ledgeDropGravity = 18f;
    private float ledgeDropHorizontalSpeed = 5f;

    // Jump state machine (jump up / gap jump)
    private bool isJumping;
    private Vector3 jumpStartPos;
    private Vector3 jumpTarget;
    private float jumpStartTime;
    private float jumpDuration;
    private float jumpArcHeight;
    private float jumpGravity = 18f;
    private float nextJumpTime;
    private float jumpCooldown = 1.5f;

    // Fallback warp
    private float nextFallbackWarpTime;

    // Traversal config mirrors (mutable runtime copies of SquadConfig)
    private bool jumpUpEnabled = true;
    private float jumpUpMaxHeight = 1f;
    private float jumpUpProbeDistance = 1.6f;
    private bool jumpGapEnabled = true;
    private float jumpGapMaxDistance = 3.5f;
    private float jumpGapProbeDistance = 1.5f;
    private bool fallbackWarpEnabled = true;
    private int fallbackWarpMaxAttempts = 3;
    private float fallbackWarpCooldown = 3f;
    private float fallbackWarpRadius = 8f;

    public bool IsLedgeDropping => isLedgeDropping;
    public bool IsJumping => isJumping;
    public bool IsBlitzSprinting => blitzActive;
    public float BlitzBlend => blitzBlend;
    public float AgentAcceleration => agentAcceleration;
    public float AgentBrakingDistance => agentBrakingDistance;

    private void InitIronStormTraversal(SquadConfig cfg)
    {
        agentAcceleration = Mathf.Max(1f, cfg.agentAcceleration);
        agentBrakingDistance = Mathf.Max(0f, cfg.agentBrakingDistance);

        blitzSprintEnabled = cfg.blitzSprintEnabled;
        blitzSprintDistance = Mathf.Max(0f, cfg.blitzSprintDistance);
        blitzSprintMultiplier = Mathf.Max(1f, cfg.blitzSprintMultiplier);
        blitzSprintRampTime = Mathf.Max(0.01f, cfg.blitzSprintRampTime);

        ledgeDropEnabled = cfg.ledgeDropEnabled;
        ledgeDropMinHeight = Mathf.Max(0.2f, cfg.ledgeDropMinHeight);
        ledgeDropMaxHeight = Mathf.Max(ledgeDropMinHeight, cfg.ledgeDropMaxHeight);
        ledgeDropProbeDistance = Mathf.Max(0.2f, cfg.ledgeDropProbeDistance);
        ledgeDropClearanceRadius = Mathf.Max(0.1f, cfg.ledgeDropClearanceRadius);
        ledgeDropCooldown = Mathf.Max(0f, cfg.ledgeDropCooldown);
        ledgeDropTimeout = Mathf.Max(0.2f, cfg.ledgeDropTimeout);

        jumpUpEnabled = cfg.jumpUpEnabled;
        jumpUpMaxHeight = Mathf.Max(0.2f, cfg.jumpUpMaxHeight);
        jumpUpProbeDistance = Mathf.Max(0.2f, cfg.jumpUpProbeDistance);
        jumpGapEnabled = cfg.jumpGapEnabled;
        jumpGapMaxDistance = Mathf.Max(0.5f, cfg.jumpGapMaxDistance);
        jumpGapProbeDistance = Mathf.Max(0.2f, cfg.jumpGapProbeDistance);
        fallbackWarpEnabled = cfg.fallbackWarpEnabled;
        fallbackWarpMaxAttempts = Mathf.Max(1, cfg.fallbackWarpMaxAttempts);
        fallbackWarpCooldown = Mathf.Max(0f, cfg.fallbackWarpCooldown);
        fallbackWarpRadius = Mathf.Max(1f, cfg.fallbackWarpRadius);
    }

    /// <summary>
    /// Unity's NavMeshAgent exposes acceleration + autoBraking/stoppingDistance (there is no
    /// "brakingDistance" property in Unity 6), so the heavy-momentum tuning sets acceleration
    /// here and the braking ramp distance is applied in <see cref="BrakeAgent"/> through
    /// <see cref="EffectiveBrakingDistance"/>.
    /// </summary>
    private void ApplyAgentTuning()
    {
        if (agent == null) return;
        agent.acceleration = agentAcceleration;
        agent.autoBraking = true;
    }

    /// <summary>Arrival braking ramp distance: the wider of the legacy brake zone and Iron Storm's.</summary>
    private float EffectiveBrakingDistance => Mathf.Max(arrivalBrakeDistance, agentBrakingDistance);

    // ---------------------------------------------------------------------
    // Centralized speed authority — the ONLY place that writes agent.speed.
    // ---------------------------------------------------------------------

    /// <summary>
    /// Single source of truth for teammate travel speed: base, catch-up sprint, blitz sprint,
    /// yield step-back and arrival braking all funnel through here. Pass an explicit override to
    /// pin an exact speed (strafe orbit, blitz, braking curve).
    /// </summary>
    private void ApplyAgentSpeed(float overrideSpeed = -1f)
    {
        if (agent == null) return;

        float speed;
        if (overrideSpeed >= 0f)
        {
            speed = overrideSpeed;
        }
        else
        {
            speed = allySpeed;
            if (catchUpEnabled && catchUpBlend > 0f && !isYielding)
            {
                speed *= Mathf.Lerp(1f, catchUpSpeedMultiplier, catchUpBlend);
            }
            if (blitzSprintEnabled && blitzBlend > 0f)
            {
                speed *= Mathf.Lerp(1f, blitzSprintMultiplier, blitzBlend);
            }
            if (isYielding)
            {
                speed *= Mathf.Max(1f, playerYieldSpeedMultiplier);
            }
            if (speedBrakeFactor < 1f)
            {
                speed *= speedBrakeFactor;
            }
        }

        agent.speed = Mathf.Max(0.05f, speed);
    }

    // ---------------------------------------------------------------------
    // Blitz sprint
    // ---------------------------------------------------------------------

    private void UpdateBlitz(float distanceToTarget, bool chasing)
    {
        if (!blitzSprintEnabled || blitzSprintMultiplier <= 1f)
        {
            blitzActive = false;
            blitzBlend = 0f;
            return;
        }

        if (!blitzActive)
        {
            if (chasing && distanceToTarget >= blitzSprintDistance) blitzActive = true;
        }
        else if (!chasing || distanceToTarget <= blitzSprintDistance * 0.5f)
        {
            blitzActive = false;
        }

        float target = blitzActive ? 1f : 0f;
        blitzBlend = Mathf.MoveTowards(blitzBlend, target, Time.deltaTime / blitzSprintRampTime);
    }

    private void DecayBlitz()
    {
        if (blitzBlend <= 0f)
        {
            blitzActive = false;
            blitzBlend = 0f;
            return;
        }
        blitzActive = false;
        blitzBlend = Mathf.MoveTowards(blitzBlend, 0f, Time.deltaTime / blitzSprintRampTime);
    }

    // ---------------------------------------------------------------------
    // Ledge drop state machine
    // ---------------------------------------------------------------------

    /// <summary>
    /// Returns true while a drop owns the transform (combat tick must not steer the agent).
    /// </summary>
    private bool TryLedgeDrop(Vector3 targetPos)
    {
        if (isLedgeDropping)
        {
            TickLedgeDrop();
            return true;
        }

        if (!ledgeDropEnabled) return false;
        if (Time.time < nextLedgeDropTime) return false;
        if (agent == null || !agent.isOnNavMesh) return false;

        // Only consider a drop when the target really is below us and the path is unhealthy.
        float heightDrop = transform.position.y - targetPos.y;
        if (heightDrop < ledgeDropMinHeight) return false;

        bool pathTrouble = agent.pathStatus == NavMeshPathStatus.PathPartial ||
                           agent.pathStatus == NavMeshPathStatus.PathInvalid ||
                           agent.pathPending ||
                           agent.remainingDistance == Mathf.Infinity;
        if (!pathTrouble) return false;

        if (!TryFindLedgeLanding(targetPos, out Vector3 landing)) return false;

        BeginLedgeDrop(landing);
        return true;
    }

    private bool TryFindLedgeLanding(Vector3 targetPos, out Vector3 landing)
    {
        landing = transform.position;

        Vector3 flatDir = targetPos - transform.position;
        flatDir.y = 0f;
        if (flatDir.sqrMagnitude < 0.0001f) return false;
        flatDir.Normalize();

        Vector3 probeOrigin = transform.position + Vector3.up * 0.4f;
        // Must be a real edge: the forward probe has no floor, the drop probe does.
        if (Physics.Raycast(probeOrigin + flatDir * ledgeDropProbeDistance, Vector3.down, 1.0f, pickupLosMask, QueryTriggerInteraction.Ignore))
        {
            return false;
        }

        Vector3 dropOrigin = transform.position + flatDir * ledgeDropProbeDistance + Vector3.up * 0.4f;
        float maxProbe = ledgeDropMaxHeight + 1f;
        if (!Physics.Raycast(dropOrigin, Vector3.down, out RaycastHit groundHit, maxProbe, pickupLosMask, QueryTriggerInteraction.Ignore))
        {
            // No floor below: never drop into void.
            return false;
        }

        float drop = transform.position.y - groundHit.point.y;
        if (drop < ledgeDropMinHeight || drop > ledgeDropMaxHeight) return false;

        // Landing spot must be walkable NavMesh, not a collider edge.
        if (!NavMesh.SamplePosition(groundHit.point, out NavMeshHit navHit, 1.2f, NavMesh.AllAreas)) return false;
        if (Mathf.Abs(navHit.position.y - groundHit.point.y) > 0.6f) return false;

        // Clearance: nothing solid where the capsule will land.
        Vector3 clearanceCenter = navHit.position + Vector3.up * (ledgeDropClearanceRadius + 0.1f);
        if (Physics.CheckSphere(clearanceCenter, ledgeDropClearanceRadius, pickupLosMask, QueryTriggerInteraction.Ignore))
        {
            return false;
        }

        // The landing must actually close the distance to the target.
        if (FlatDistance(navHit.position, targetPos) >= FlatDistance(transform.position, targetPos)) return false;

        landing = navHit.position;
        return true;
    }

    private void BeginLedgeDrop(Vector3 landing)
    {
        isLedgeDropping = true;
        ledgeDropTarget = landing;
        ledgeDropStartTime = Time.time;
        ledgeDropVelocity = Vector3.zero;
        isStrafing = false;
        hasDestination = false;

        if (agent != null)
        {
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }
            agent.enabled = false;
        }
    }

    private void TickLedgeDrop()
    {
        float dt = Time.deltaTime;
        ledgeDropVelocity.y -= ledgeDropGravity * dt;

        Vector3 pos = transform.position + ledgeDropVelocity * dt;
        Vector3 flatTo = ledgeDropTarget - pos;
        flatTo.y = 0f;
        float flatDist = flatTo.magnitude;
        if (flatDist > 0.02f)
        {
            pos += flatTo / flatDist * Mathf.Min(flatDist, ledgeDropHorizontalSpeed * dt);
        }

        // Never sink below the landing floor.
        if (pos.y < ledgeDropTarget.y) pos.y = ledgeDropTarget.y;
        transform.position = pos;

        bool landed = pos.y <= ledgeDropTarget.y + 0.1f && flatDist <= 0.35f;
        if (landed || Time.time - ledgeDropStartTime >= ledgeDropTimeout)
        {
            FinishLedgeDrop();
        }
    }

    private void FinishLedgeDrop()
    {
        isLedgeDropping = false;
        nextLedgeDropTime = Time.time + ledgeDropCooldown;

        // Snap onto the sampled NavMesh before re-enabling the agent so Unity never complains
        // about an off-mesh agent.
        Vector3 finalPos = ledgeDropTarget;
        if (NavMesh.SamplePosition(transform.position, out NavMeshHit selfHit, 1.5f, NavMesh.AllAreas))
        {
            finalPos = selfHit.position;
        }
        transform.position = finalPos;

        if (agent != null)
        {
            agent.enabled = true;
            if (agent.isOnNavMesh)
            {
                agent.Warp(finalPos);
                agent.isStopped = false;
            }
        }

        lastValidNavMeshPos = finalPos;
        hasValidNavMeshPos = true;
        hasDestination = false;
        speedBrakeFactor = 1f;
    }

    // ---------------------------------------------------------------------
    // Jump up / gap jump state machine
    // ---------------------------------------------------------------------

    /// <summary>
    /// Attempt a jump up onto a higher NavMesh surface directly ahead (step-up / vault).
    /// Requires the destination to be above the teammate, a solid edge in front, and a
    /// walkable landing on NavMesh.
    /// </summary>
    private bool TryJumpUp(Vector3 destination)
    {
        if (!jumpUpEnabled || isJumping || Time.time < nextJumpTime) return false;
        if (agent == null || !agent.isOnNavMesh) return false;

        Vector3 toDest = destination - transform.position;
        toDest.y = 0f;
        float dist = toDest.magnitude;
        if (dist < 0.4f || dist > jumpUpProbeDistance) return false;

        float heightDiff = destination.y - transform.position.y;
        if (heightDiff < 0.15f || heightDiff > jumpUpMaxHeight) return false;

        // Must be a real step/wall ahead, not an open ramp.
        Vector3 probeOrigin = transform.position + Vector3.up * 0.5f + toDest.normalized * 0.4f;
        if (!Physics.Raycast(probeOrigin, Vector3.down, jumpUpMaxHeight + 1f, pickupLosMask, QueryTriggerInteraction.Ignore)) return false;

        // Landing must be on NavMesh at the destination height.
        if (!NavMesh.SamplePosition(destination, out NavMeshHit hit, 1f, NavMesh.AllAreas)) return false;
        if (Mathf.Abs(hit.position.y - destination.y) > 0.5f) return false;

        BeginJump(hit.position);
        return true;
    }

    /// <summary>
    /// Attempt a gap jump across a broken NavMesh path to a landing on the far side.
    /// Only tried when the normal path is Partial/Invalid.
    /// </summary>
    private bool TryGapJump(Vector3 destination)
    {
        if (!jumpGapEnabled || isJumping || Time.time < nextJumpTime) return false;
        if (agent == null || !agent.isOnNavMesh) return false;

        bool pathBroken = agent.pathStatus == NavMeshPathStatus.PathPartial ||
                          agent.pathStatus == NavMeshPathStatus.PathInvalid;
        if (!pathBroken) return false;

        Vector3 toDest = destination - transform.position;
        toDest.y = 0f;
        float dist = toDest.magnitude;
        if (dist < 1f || dist > jumpGapMaxDistance) return false;

        if (!NavMesh.SamplePosition(destination, out NavMeshHit hit, jumpGapProbeDistance, NavMesh.AllAreas)) return false;
        if (Mathf.Abs(hit.position.y - destination.y) > 0.6f) return false;

        BeginJump(hit.position);
        return true;
    }

    private void BeginJump(Vector3 target)
    {
        isJumping = true;
        jumpStartPos = transform.position;
        jumpTarget = target;
        jumpStartTime = Time.time;
        jumpDuration = Mathf.Max(0.3f, Vector3.Distance(jumpStartPos, jumpTarget) / 6f);
        // Arc clears the step height plus a margin.
        jumpArcHeight = Mathf.Max(jumpUpMaxHeight + 0.5f, 1.2f);
        nextJumpTime = Time.time + jumpCooldown;
        isStrafing = false;
        hasDestination = false;

        if (agent != null)
        {
            agent.isStopped = true;
            agent.ResetPath();
            agent.enabled = false;
        }
    }

    private void TickJump()
    {
        if (!isJumping) return;

        float t = (Time.time - jumpStartTime) / jumpDuration;
        if (t >= 1f)
        {
            FinishJump();
            return;
        }

        t = Mathf.Clamp01(t);
        Vector3 pos = Vector3.Lerp(jumpStartPos, jumpTarget, t);
        pos.y = jumpStartPos.y + Mathf.Sin(t * Mathf.PI) * jumpArcHeight;
        transform.position = pos;
    }

    private void FinishJump()
    {
        isJumping = false;
        if (agent != null)
        {
            agent.enabled = true;
            Vector3 land = jumpTarget;
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit selfHit, 1.5f, NavMesh.AllAreas))
            {
                land = selfHit.position;
            }
            agent.Warp(land);
            agent.isStopped = false;
        }
        lastValidNavMeshPos = jumpTarget;
        hasValidNavMeshPos = true;
        hasDestination = false;
    }

    /// <summary>
    /// Orchestrates jump-up then gap-jump when normal pathing is broken. Returns true when a
    /// jump owns the transform this frame.
    /// </summary>
    private bool TryTraversal(Vector3 destination)
    {
        if (TryJumpUp(destination)) return true;
        if (TryGapJump(destination)) return true;
        return false;
    }

    /// <summary>
    /// Exhaustive fallback warp: after pathing, detour, and traversal are all exhausted,
    /// warp to a valid NavMesh point near the Player. Never warps into void.
    /// </summary>
    private bool TryFallbackWarp(Vector3 playerPos)
    {
        if (!fallbackWarpEnabled || Time.time < nextFallbackWarpTime) return false;
        if (agent == null) return false;

        nextFallbackWarpTime = Time.time + fallbackWarpCooldown;

        for (int i = 0; i < fallbackWarpMaxAttempts; i++)
        {
            float angle = i * (Mathf.PI * 2f / Mathf.Max(1, fallbackWarpMaxAttempts));
            float radius = fallbackWarpRadius * (0.4f + 0.6f * (i / (float)Mathf.Max(1, fallbackWarpMaxAttempts - 1)));
            Vector3 candidate = playerPos + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
            if (TryWarp(candidate)) return true;
        }
        return false;
    }
}
