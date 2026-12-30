using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// IRON STORM mobility half of <see cref="SquadTeammate"/>:
/// heavy-momentum NavMeshAgent tuning (acceleration + brakingDistance), blitz sprint, the
/// controlled ledge-drop state machine (raycast ground + SamplePosition + clearance + cooldown,
/// never drops into void), the vault/climb/gap-jump state machine, footsteps audio, the
/// threshold + fallback warp guards, and the single centralized <see cref="ApplyAgentSpeed"/>
/// authority for every agent.speed write in the squad.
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
    private Vector3 ledgeDropTargetTransform;
    private float ledgeDropStartTime;
    private float nextLedgeDropTime;
    private Vector3 ledgeDropVelocity;
    private float ledgeDropGravity = 18f;
    private float ledgeDropHorizontalSpeed = 5f;

    // Jump state machine (vault / jump up / gap jump)
    private bool isJumping;
    private Vector3 jumpStartPos;
    private Vector3 jumpTarget;
    private float jumpStartTime;
    private float jumpDuration;
    private float jumpArcHeight;
    private float nextJumpTime;
    private float jumpCooldown = 1.5f;

    // Fallback / threshold warp guards
    private float nextFallbackWarpTime;
    private float nextThresholdWarpTime;
    private int farWarpAttempts;
    private int fallbackWarpAttemptsUsed;
    private float brokenPathStallTime;
    private float warpReleaseDistance = 12f;
    private float warpCooldown = 2f;
    private int warpMaxAttempts = 3;
    private float warpPostWarpGrace = 1.5f;

    // Phase 4 path-first gate (Phase 1 stack: used when the flow motor is OFF).
    // Walking/detour is tried FIRST; Jump / Vault / GapJump only after the path has been
    // genuinely broken AND the ally stalled past the timeout.
    private bool pathFirstEnabled = true;
    private float pathFirstStallTimeout = 1.2f;
    private float p1BrokenPathStall;
    private int pathFirstDefers;
    private int pathFirstAirLaunches;

    // Traversal config mirrors (mutable runtime copies of SquadConfig)
    private bool jumpUpEnabled = true;
    private float jumpUpMaxHeight = 1.4f;
    private float jumpUpProbeDistance = 1.6f;
    private bool jumpGapEnabled = true;
    private float jumpGapMaxDistance = 4.5f;
    private float jumpGapProbeDistance = 1.5f;
    private bool fallbackWarpEnabled = true;
    private int fallbackWarpMaxAttempts = 3;
    private float fallbackWarpCooldown = 3f;
    private float fallbackWarpRadius = 8f;
    private float fallbackWarpExhaustionTime = 1f;
    private float fallbackWarpMinPlayerDistance = 12f;
    private int fallbackWarpAttemptLimit = 3;

    // Footsteps audio
    private AudioSource footstepSource;
    private AudioClip footstepClip;
    private AudioClip landingClip;
    private float footstepVolume = 0.45f;
    private float landingVolume = 0.65f;
    private float footstepStepDistance = 1.8f;
    private float footstepPitchRandomness = 0.08f;
    private float footstepMinSpeed = 0.6f;
    private float footstepAccum;
    private Vector3 lastFootstepPos;
    private bool hasLastFootstepPos;
    private float warpSilenceUntil;

    // Telemetry (verification harness)
    private int warpCount;
    private int fallbackWarpCount;
    private int thresholdWarpCount;
    private int landingWarpCount;
    private WarpReason lastWarpReason = WarpReason.Landing;
    private float lastWarpTime = -999f;
    // Flow-motor audio (null-safe: unmapped clip = silent, never borrows footstepClip).
    private AudioClip flowJumpPackClip;
    private AudioClip flowZipClip;
    private float flowJumpPackVolume = 0.7f;
    private float flowZipVolume = 0.6f;
    private int jumpCount;
    private int ledgeDropCount;
    private int footstepCount;
    private int landingCount;
    private float lastFootstepTime = -999f;

    /// <summary>
    /// NavMesh-space Y of the ally's feet. A capsule NavMeshAgent auto-sets baseOffset to half
    /// its height, so transform.position.y = navY + baseOffset. Every traversal height test must
    /// compare against this, never against transform.position.y, or rises read 1m too low and
    /// drops read 1m too high (climb/vault/ledge would never trigger).
    /// </summary>
    private float SelfNavY => SelfNavPos.y;

    /// <summary>NavMesh-space position (feet on the mesh), for storing/restoring agent positions.</summary>
    private Vector3 SelfNavPos
    {
        get
        {
            Vector3 p = transform.position;
            p.y -= AgentBaseOffset;
            return p;
        }
    }

    /// <summary>Auto baseOffset of the capsule agent (0 for a bare agent, height/2 for a capsule).</summary>
    private float AgentBaseOffset => agent != null ? agent.baseOffset : 0f;

    /// <summary>Convert a NavMesh-space point back to transform space for transform.position writes.</summary>
    private Vector3 NavToTransform(Vector3 navPos)
    {
        navPos.y += AgentBaseOffset;
        return navPos;
    }

    public bool IsLedgeDropping => isLedgeDropping;
    public bool IsJumping => isJumping;
    public bool IsBlitzSprinting => blitzActive;
    public float BlitzBlend => blitzBlend;
    public float AgentAcceleration => agentAcceleration;
    public float AgentBrakingDistance => agentBrakingDistance;
    public int WarpCount => warpCount;
    public int FallbackWarpCount => fallbackWarpCount;
    public int ThresholdWarpCount => thresholdWarpCount;
    public int LandingWarpCount => landingWarpCount;
    public WarpReason LastWarpReason => lastWarpReason;
    public float LastWarpTime => lastWarpTime;
    public int JumpCount => jumpCount;
    public int LedgeDropCount => ledgeDropCount;
    public int FootstepCount => footstepCount;
    public int LandingCount => landingCount;
    public float LastFootstepTime => lastFootstepTime;
    public float BrokenPathStallTime => brokenPathStallTime;
    public float WarpTriggerDistance => warpTriggerDistance;
    /// <summary>Phase 4: how many times the path-first gate deferred an air move in favour of walking.</summary>
    public int PathFirstDefers => pathFirstDefers;
    /// <summary>Phase 4: how many air moves actually launched (only after a genuine dead end).</summary>
    public int PathFirstAirLaunches => pathFirstAirLaunches;

    /// <summary>Phase 3 fix pass telemetry: true while the current order bypasses Player-proximity
    /// gating (Rally with ping / MoveToArea / any DesignatedPoint order).</summary>
    public bool IsOrderAnchoredTransit => IsPointAnchoredOrder;
    public bool HasLockedRingSlot => hasLockedRingSlot;
    public bool HasSeparationPush => hasSeparationPush;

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
        fallbackWarpExhaustionTime = Mathf.Max(0.1f, cfg.fallbackWarpExhaustionTime);
        fallbackWarpMinPlayerDistance = Mathf.Max(0f, cfg.fallbackWarpMinPlayerDistance);
        fallbackWarpAttemptLimit = Mathf.Max(1, cfg.fallbackWarpAttemptLimit);

        pathFirstEnabled = cfg.flowPathFirstEnabled;
        pathFirstStallTimeout = Mathf.Max(0f, cfg.flowPathFirstStallTimeout);

        warpReleaseDistance = Mathf.Max(0f, cfg.warpReleaseDistance);
        warpCooldown = Mathf.Max(0f, cfg.warpCooldown);
        warpMaxAttempts = Mathf.Max(1, cfg.warpMaxAttempts);
        warpPostWarpGrace = Mathf.Max(0f, cfg.warpPostWarpGrace);

        footstepClip = cfg.footstepClip;
        landingClip = cfg.landingClip;
        footstepVolume = Mathf.Clamp01(cfg.footstepVolume);
        landingVolume = Mathf.Clamp01(cfg.landingVolume);
        footstepStepDistance = Mathf.Max(0.2f, cfg.footstepStepDistance);
        footstepPitchRandomness = Mathf.Clamp(cfg.footstepPitchRandomness, 0f, 0.5f);
        footstepMinSpeed = Mathf.Max(0.05f, cfg.footstepMinSpeed);

        // Flow-motor audio (policy #3): jumppack/zipline stay SILENT when unmapped.
        // Never borrow footstepClip for these two channels.
        flowJumpPackClip = cfg.flowJumpPackClip;
        flowZipClip = cfg.flowZipClip;
        flowJumpPackVolume = Mathf.Clamp01(cfg.flowJumpPackVolume);
        flowZipVolume = Mathf.Clamp01(cfg.flowZipVolume);

        // Silent fallback when clips are unassigned: no AudioSource is created, no errors.
        if (footstepClip == null && landingClip == null)
        {
            footstepAccum = 0f;
            hasLastFootstepPos = false;
        }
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
    // Footsteps audio
    // ---------------------------------------------------------------------

    private void EnsureFootstepAudioSource()
    {
        if (footstepSource != null) return;
        footstepSource = gameObject.AddComponent<AudioSource>();
        footstepSource.playOnAwake = false;
        footstepSource.loop = false;
        footstepSource.spatialBlend = 1f;
        footstepSource.minDistance = 1.5f;
        footstepSource.maxDistance = 25f;
        footstepSource.volume = 1f;
    }

    /// <summary>
    /// Distance-accumulator footsteps: only fires while the agent is genuinely travelling on the
    /// NavMesh. Silent when stopped/holding, during jump/ledge-drop, and for a grace window after
    /// any warp. No clip assigned = no AudioSource and no errors.
    /// </summary>
    private void TickFootsteps()
    {
        if (isDead || isJumping || isLedgeDropping)
        {
            footstepAccum = 0f;
            hasLastFootstepPos = false;
            return;
        }

        if (Time.time < warpSilenceUntil)
        {
            footstepAccum = 0f;
            hasLastFootstepPos = false;
            return;
        }

        if (footstepClip == null)
        {
            footstepAccum = 0f;
            hasLastFootstepPos = false;
            return;
        }

        if (agent == null || !agent.enabled || !agent.isOnNavMesh)
        {
            footstepAccum = 0f;
            hasLastFootstepPos = false;
            return;
        }

        Vector3 pos = transform.position;
        if (!hasLastFootstepPos)
        {
            lastFootstepPos = pos;
            hasLastFootstepPos = true;
            footstepAccum = 0f;
            return;
        }

        float moved = FlatDistance(pos, lastFootstepPos);
        lastFootstepPos = pos;

        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        float planarSpeed = moved / dt;
        bool travelling = !agent.isStopped &&
                          agent.velocity.sqrMagnitude >= footstepMinSpeed * footstepMinSpeed &&
                          planarSpeed >= footstepMinSpeed;

        if (!travelling)
        {
            footstepAccum = 0f;
            return;
        }

        footstepAccum += moved;
        if (footstepAccum < footstepStepDistance) return;

        footstepAccum = 0f;
        PlayFootstep();
    }

    private void PlayFootstep()
    {
        if (footstepClip == null) return;
        EnsureFootstepAudioSource();
        if (footstepSource == null) return;

        float pitch = 1f + Random.Range(-footstepPitchRandomness, footstepPitchRandomness);
        footstepSource.pitch = Mathf.Clamp(pitch, 0.5f, 2f);
        footstepSource.PlayOneShot(footstepClip, footstepVolume);
        footstepCount++;
        lastFootstepTime = Time.time;
    }

    private void PlayLanding()
    {
        AudioClip clip = landingClip != null ? landingClip : footstepClip;
        if (clip == null) return;
        EnsureFootstepAudioSource();
        if (footstepSource == null) return;

        footstepSource.pitch = 1f;
        footstepSource.PlayOneShot(clip, landingVolume);
        landingCount++;
    }

    /// <summary>
    /// Flow-motor audio: jumppack is SILENT when unmapped. Never borrows footstepClip
    /// (audio policy #3). Null-safe: no clip = no AudioSource, no error.
    /// </summary>
    private void PlayFlowJumpPack()
    {
        if (flowJumpPackClip == null) return;
        EnsureFootstepAudioSource();
        if (footstepSource == null) return;
        footstepSource.pitch = 1f;
        footstepSource.PlayOneShot(flowJumpPackClip, flowJumpPackVolume);
    }

    /// <summary>
    /// Flow-motor audio: zipline is SILENT when unmapped. Never borrows footstepClip.
    /// </summary>
    private void PlayFlowZip()
    {
        if (flowZipClip == null) return;
        EnsureFootstepAudioSource();
        if (footstepSource == null) return;
        footstepSource.pitch = 1f;
        footstepSource.PlayOneShot(flowZipClip, flowZipVolume);
    }

    /// <summary>
    /// Unified warp authority callback handed to SquadFlowMotor: every motor landing
    /// (zip exit / jump land / jumppack land) is tagged WarpReason.Landing so it can never
    /// be counted as a distance-threshold warp.
    /// </summary>
    private bool FlowMotorWarpAuthority(Vector3 navPos)
    {
        return TryWarp(navPos, 0f, WarpReason.Landing);
    }

    /// <summary>Called on every successful warp: mutes footsteps for the grace window.</summary>
    private void NotifyWarped()
    {
        warpSilenceUntil = Time.time + warpPostWarpGrace;
        footstepAccum = 0f;
        hasLastFootstepPos = false;
        if (footstepSource != null && footstepSource.isPlaying)
        {
            footstepSource.Stop();
        }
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
        // Compare in NavMesh space: transform.position.y is baseOffset above the mesh, so mixing
        // spaces made every real 1.2m ledge read as a 0.2m step and drops never triggered.
        float targetNavY = targetPos.y;
        if (NavMesh.SamplePosition(targetPos, out NavMeshHit targetNav, 2f, NavMesh.AllAreas))
        {
            targetNavY = targetNav.position.y;
        }
        float heightDrop = SelfNavY - targetNavY;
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
        landing = SelfNavPos;

        Vector3 selfNav = SelfNavPos;
        Vector3 flatDir = targetPos - selfNav;
        flatDir.y = 0f;
        if (flatDir.sqrMagnitude < 0.0001f) return false;
        flatDir.Normalize();

        Vector3 probeOrigin = selfNav + Vector3.up * 0.4f;
        // Must be a real edge: the forward probe has no floor, the drop probe does.
        if (Physics.Raycast(probeOrigin + flatDir * ledgeDropProbeDistance, Vector3.down, 1.0f, pickupLosMask, QueryTriggerInteraction.Ignore))
        {
            return false;
        }

        Vector3 dropOrigin = selfNav + flatDir * ledgeDropProbeDistance + Vector3.up * 0.4f;
        float maxProbe = ledgeDropMaxHeight + 1f;
        if (!Physics.Raycast(dropOrigin, Vector3.down, out RaycastHit groundHit, maxProbe, pickupLosMask, QueryTriggerInteraction.Ignore))
        {
            // No floor below: never drop into void.
            return false;
        }

        float drop = SelfNavY - groundHit.point.y;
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
        if (FlatDistance(navHit.position, targetPos) >= FlatDistance(selfNav, targetPos)) return false;

        landing = navHit.position;
        return true;
    }

    private void BeginLedgeDrop(Vector3 landing)
    {
        isLedgeDropping = true;
        ledgeDropTarget = landing;
        ledgeDropTargetTransform = NavToTransform(landing);
        ledgeDropStartTime = Time.time;
        ledgeDropVelocity = Vector3.zero;
        isStrafing = false;
        hasDestination = false;
        footstepAccum = 0f;
        hasLastFootstepPos = false;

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

        // Transform-space drop: ledgeDropTargetTransform already includes baseOffset, so the
        // capsule centre lands exactly on the sampled NavMesh height.
        Vector3 pos = transform.position + ledgeDropVelocity * dt;
        Vector3 flatTo = ledgeDropTargetTransform - pos;
        flatTo.y = 0f;
        float flatDist = flatTo.magnitude;
        if (flatDist > 0.02f)
        {
            pos += flatTo / flatDist * Mathf.Min(flatDist, ledgeDropHorizontalSpeed * dt);
        }

        // Never sink below the landing floor.
        if (pos.y < ledgeDropTargetTransform.y) pos.y = ledgeDropTargetTransform.y;
        transform.position = pos;

        bool landed = pos.y <= ledgeDropTargetTransform.y + 0.1f && flatDist <= 0.35f;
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
        // about an off-mesh agent. Sample the NavMesh-space (feet) position, then lift back to
        // transform space for the write and for agent.Warp (which takes NavMesh space).
        Vector3 finalNav = ledgeDropTarget;
        Vector3 feetNav = SelfNavPos;
        if (NavMesh.SamplePosition(feetNav, out NavMeshHit selfHit, 1.5f, NavMesh.AllAreas))
        {
            finalNav = selfHit.position;
        }
        transform.position = NavToTransform(finalNav);

        // Unified warp authority: landing warps are tagged WarpReason.Landing so they can never
        // be counted as distance-threshold warps.
        if (agent != null)
        {
            agent.enabled = true;
            bool warped = TryWarp(finalNav, 0f, WarpReason.Landing);
            if (warped || agent.isOnNavMesh)
            {
                agent.isStopped = false;
            }
        }

        lastValidNavMeshPos = finalNav;
        hasValidNavMeshPos = true;
        hasDestination = false;
        speedBrakeFactor = 1f;
        ledgeDropCount++;
        ApplyAgentSpeed();
        PlayLanding();
    }

    // ---------------------------------------------------------------------
    // Jump up / vault / gap jump state machine
    // ---------------------------------------------------------------------

    /// <summary>
    /// Climb onto a higher NavMesh surface ahead (step-up / high terrain). Scans forward for a
    /// higher walkable landing within <see cref="jumpUpMaxHeight"/> and jump probe range, and
    /// only accepts landings that actually move toward the destination.
    /// </summary>
    private bool TryJumpUp(Vector3 destination)
    {
        if (!jumpUpEnabled || isJumping || isLedgeDropping || Time.time < nextJumpTime) return false;
        if (agent == null || !agent.isOnNavMesh) return false;

        // Everything below works in NavMesh space (feet on the mesh). transform.position sits
        // baseOffset above the mesh on a capsule agent, so mixing the two made a 1.0m climb read
        // as 0.0m and step-up never fired.
        Vector3 origin = SelfNavPos;
        Vector3 toDest = destination - origin;
        toDest.y = 0f;
        float dist = toDest.magnitude;
        if (dist < 0.25f) return false;
        Vector3 dir = toDest / dist;

        // 1) Direct higher destination within jump range.
        if (dist <= jumpUpProbeDistance)
        {
            if (NavMesh.SamplePosition(destination, out NavMeshHit directHit, 1.0f, NavMesh.AllAreas))
            {
                float directRise = directHit.position.y - origin.y;
                if (directRise >= 0.25f && directRise <= jumpUpMaxHeight &&
                    FlatDistance(directHit.position, destination) <= 1.0f &&
                    HasClearLanding(directHit.position))
                {
                    BeginJump(directHit.position, Mathf.Max(1.0f, directRise + 0.45f));
                    return true;
                }
            }
        }

        // 2) Terrain step/cliff ahead: fan-scan a narrow cone in front of the ally for a higher
        //    walkable landing. A single-point probe cannot find it: the NavMesh is eroded by the
        //    agent radius on BOTH sides of a ledge, so standing at the base of a 1m wall puts the
        //    upper NavMesh ~0.7m away horizontally. Sample with a radius over a small cone instead.
        float maxProbe = Mathf.Min(jumpUpProbeDistance, dist);
        Vector3 right = Vector3.Cross(Vector3.up, dir);
        float[] laterals = { 0f, -0.45f, 0.45f };
        float destDist = FlatDistance(origin, destination);
        for (float d = 0.35f; d <= maxProbe + 0.001f; d += 0.25f)
        {
            for (int li = 0; li < laterals.Length; li++)
            {
                Vector3 basePos = origin + dir * d + right * laterals[li];
                for (float h = 0.3f; h <= jumpUpMaxHeight + 0.001f; h += 0.25f)
                {
                    Vector3 candidate = basePos + Vector3.up * h;
                    if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 0.7f, NavMesh.AllAreas)) continue;

                    float rise = hit.position.y - origin.y;
                    if (rise < 0.3f || rise > jumpUpMaxHeight) continue;
                    // Reject a sample that snapped to something behind/beside us instead of ahead.
                    if (FlatDistance(hit.position, origin) > jumpUpProbeDistance + 1.0f) continue;
                    if (FlatDistance(hit.position, destination) >= destDist - 0.05f) continue;
                    if (!HasClearLanding(hit.position)) continue;

                    BeginJump(hit.position, Mathf.Max(1.0f, rise + 0.45f));
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Vault a low obstacle (railing/crate/low wall) that blocks a broken path. Requires a real
    /// obstacle collider ahead, a top low enough to clear, and a walkable NavMesh landing on the
    /// far side that moves toward the destination.
    /// </summary>
    private bool TryVaultLowObstacle(Vector3 destination)
    {
        if (!jumpUpEnabled || isJumping || isLedgeDropping || Time.time < nextJumpTime) return false;
        if (agent == null || !agent.isOnNavMesh) return false;

        Vector3 origin = SelfNavPos;
        Vector3 toDest = destination - origin;
        toDest.y = 0f;
        float dist = toDest.magnitude;
        if (dist < 0.6f) return false;
        Vector3 dir = toDest / dist;

        float probe = Mathf.Min(dist, jumpUpProbeDistance + 1.0f);
        Vector3 sphereOrigin = origin + Vector3.up * 0.55f;
        if (!Physics.SphereCast(sphereOrigin, 0.22f, dir, out RaycastHit hit, probe, pickupLosMask, QueryTriggerInteraction.Ignore))
        {
            return false;
        }
        if (hit.collider == null || hit.collider.transform.IsChildOf(transform)) return false;

        // Measure the obstacle top: raycast down from above the hit point.
        float topY = hit.point.y;
        Vector3 topProbe = hit.point + dir * 0.2f + Vector3.up * (jumpUpMaxHeight + 0.8f);
        if (Physics.Raycast(topProbe, Vector3.down, out RaycastHit topHit, jumpUpMaxHeight + 1.0f, pickupLosMask, QueryTriggerInteraction.Ignore))
        {
            topY = topHit.point.y;
        }

        float obstacleHeight = topY - origin.y;
        if (obstacleHeight < 0.25f || obstacleHeight > jumpUpMaxHeight) return false;

        float obstacleDist = FlatDistance(origin, hit.point);
        if (obstacleDist < 0.2f) return false;

        // Landing must be on NavMesh beyond the obstacle. Scan outward from just past the
        // obstacle instead of a single fixed +1.1m probe: a 0.4m-thick wall needs the landing
        // ~0.45m clear of the FAR face, and a diagonal approach (skirt waypoint) shrinks the X
        // clearance, so the fixed probe landed inside the wall's clearance radius and
        // HasClearLanding rejected it (measured on the vault rig after the bubble clamp).
        float destDist = FlatDistance(origin, destination);
        float scanEnd = Mathf.Min(dist, obstacleDist + 2.6f);
        for (float landingDist = obstacleDist + 0.6f; landingDist <= scanEnd + 0.001f; landingDist += 0.2f)
        {
            Vector3 landingCandidate = origin + dir * landingDist;
            if (!NavMesh.SamplePosition(landingCandidate, out NavMeshHit navHit, 0.8f, NavMesh.AllAreas)) continue;
            if (Mathf.Abs(navHit.position.y - origin.y) > 1.2f) continue;
            if (FlatDistance(navHit.position, destination) >= destDist - 0.05f) continue;
            if (!HasClearLanding(navHit.position)) continue;

            BeginJump(navHit.position, Mathf.Max(0.9f, obstacleHeight + 0.45f));
            return true;
        }
        return false;
    }

    /// <summary>
    /// Gap jump across a broken NavMesh hole to a walkable landing on the far side. The gap must
    /// actually exist (no ground/NavMesh), the landing must be on NavMesh within jump range, and
    /// the jump must close the distance to the destination. Never jumps into void.
    /// </summary>
    private bool TryGapJump(Vector3 destination)
    {
        if (!jumpGapEnabled || isJumping || isLedgeDropping || Time.time < nextJumpTime) return false;
        if (agent == null || !agent.isOnNavMesh) return false;

        Vector3 origin = SelfNavPos;
        Vector3 toDest = destination - origin;
        toDest.y = 0f;
        float dist = toDest.magnitude;
        if (dist < 0.8f) return false;
        Vector3 dir = toDest / dist;

        float maxJump = Mathf.Min(jumpGapMaxDistance, dist);

        // 1) Locate the gap: a forward point with no walkable ground at this height and no
        // NavMesh. Ground far below (a pit) also counts as a gap.
        bool sawGap = false;
        float gapStart = 0f;
        for (float d = 0.4f; d <= maxJump + 0.001f; d += 0.3f)
        {
            Vector3 p = origin + dir * d;
            bool hasGround = Physics.Raycast(p + Vector3.up * 1.0f, Vector3.down, out RaycastHit groundHit, 2.5f, pickupLosMask, QueryTriggerInteraction.Ignore);
            bool groundAtHeight = hasGround && groundHit.point.y >= origin.y - 1.0f;
            bool hasNav = NavMesh.SamplePosition(p, out _, 0.35f, NavMesh.AllAreas);
            if (!groundAtHeight && !hasNav)
            {
                sawGap = true;
                gapStart = d;
                break;
            }
        }
        if (!sawGap) return false;

        // 2) Find the first valid NavMesh landing beyond the gap.
        float minLanding = Mathf.Min(gapStart + 0.8f, maxJump);
        for (float d = minLanding; d <= maxJump + 0.001f; d += 0.3f)
        {
            Vector3 p = origin + dir * d;
            if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 0.6f, NavMesh.AllAreas)) continue;
            if (Mathf.Abs(hit.position.y - origin.y) > 1.5f) continue;
            if (FlatDistance(hit.position, destination) >= FlatDistance(origin, destination) - 0.05f) continue;
            if (!HasClearLanding(hit.position)) continue;

            float jumpDist = FlatDistance(origin, hit.position);
            if (jumpDist > jumpGapMaxDistance) continue;

            BeginJump(hit.position, Mathf.Max(1.0f, 0.8f + jumpDist * 0.15f));
            return true;
        }

        return false;
    }

    /// <summary>
    /// Landing clearance test. The NavMesh is already eroded by the agent radius (0.5m), so any
    /// sampled landing is guaranteed clear of obstacle colliders in XZ — testing a LARGER sphere
    /// here (ledgeDropClearanceRadius defaults to 0.6m) rejected every landing next to the very
    /// obstacle we are vaulting or stepping onto, which is why vault/climb never fired. Test a
    /// radius just under the agent radius, plus a head-room capsule for anything overhead.
    /// </summary>
    private bool HasClearLanding(Vector3 landing)
    {
        float radius = Mathf.Min(ledgeDropClearanceRadius, 0.45f);
        Vector3 clearanceCenter = landing + Vector3.up * (radius + 0.1f);
        if (Physics.CheckSphere(clearanceCenter, radius, pickupLosMask, QueryTriggerInteraction.Ignore))
        {
            return false;
        }

        // Head room: the capsule must fit above the landing.
        float height = agent != null ? Mathf.Max(1f, agent.height) : 1.8f;
        Vector3 feet = landing + Vector3.up * (radius + 0.15f);
        Vector3 head = landing + Vector3.up * (height - radius - 0.1f);
        return !Physics.CheckCapsule(feet, head, radius * 0.85f, pickupLosMask, QueryTriggerInteraction.Ignore);
    }

    private void BeginJump(Vector3 target, float arcHeight)
    {
        isJumping = true;
        // Arc math runs in transform space: jumpStartPos is the live transform position and
        // jumpTarget is lifted by baseOffset so the capsule centre lands on the NavMesh height.
        jumpStartPos = transform.position;
        jumpTarget = NavToTransform(target);
        jumpStartTime = Time.time;
        jumpDuration = Mathf.Clamp(Vector3.Distance(jumpStartPos, jumpTarget) / 6f, 0.3f, 1.2f);
        jumpArcHeight = Mathf.Max(0.9f, arcHeight);
        nextJumpTime = Time.time + jumpCooldown;
        isStrafing = false;
        hasDestination = false;
        footstepAccum = 0f;
        hasLastFootstepPos = false;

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

    /// <summary>Called every frame from Update while isJumping owns the transform.</summary>
    private void TickJump()
    {
        if (!isJumping) return;

        float elapsed = Time.time - jumpStartTime;
        // Hard timeout: never let a broken jump latch isJumping forever.
        if (elapsed >= jumpDuration || elapsed > jumpDuration + 0.5f)
        {
            FinishJump();
            return;
        }

        float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, jumpDuration));
        Vector3 pos = Vector3.Lerp(jumpStartPos, jumpTarget, t);
        pos.y = Mathf.Lerp(jumpStartPos.y, jumpTarget.y, t) + Mathf.Sin(t * Mathf.PI) * jumpArcHeight;
        transform.position = pos;
    }

    private void FinishJump()
    {
        isJumping = false;
        nextJumpTime = Time.time + jumpCooldown;

        // jumpTarget is transform space; convert back to NavMesh space before sampling/warping.
        Vector3 targetNav = jumpTarget;
        targetNav.y -= AgentBaseOffset;
        Vector3 land = targetNav;
        if (NavMesh.SamplePosition(targetNav, out NavMeshHit hit, 1.5f, NavMesh.AllAreas))
        {
            land = hit.position;
        }
        transform.position = NavToTransform(land);

        // Unified warp authority: landing warps are tagged WarpReason.Landing so they can never
        // be counted as distance-threshold warps.
        if (agent != null)
        {
            agent.enabled = true;
            bool warped = TryWarp(land, 0f, WarpReason.Landing);
            if (warped || agent.isOnNavMesh)
            {
                agent.isStopped = false;
            }
        }

        lastValidNavMeshPos = land;
        hasValidNavMeshPos = true;
        hasDestination = false;
        speedBrakeFactor = 1f;
        jumpCount++;
        ApplyAgentSpeed();
        PlayLanding();
    }

    /// <summary>
    /// Orchestrates climb then vault then gap-jump when normal pathing is broken. Returns true
    /// when a jump owns the transform this frame.
    /// </summary>
    private bool TryTraversal(Vector3 destination)
    {
        if (TryJumpUp(destination)) return true;
        if (TryVaultLowObstacle(destination)) return true;
        if (TryGapJump(destination)) return true;
        return false;
    }

    // ---------------------------------------------------------------------
    // Warp guards: threshold warp + exhaustive fallback warp
    // ---------------------------------------------------------------------

    /// <summary>
    /// Destination used by every warp: the formation slot with the ally-vs-ally separation and
    /// Player bubble clamp applied, then NavMesh-projected. Warping to the raw slot put the ally
    /// inside the Player bubble (slot is formationRadius=2m from the Player while the bubble is
    /// playerSeparationRadius), so the clearance test rejected the slot and the expanding sample
    /// radii dropped the ally 12-20m away from formation.
    /// </summary>
    private Vector3 ResolveWarpDestination()
    {
        Transform player = manager != null ? manager.PlayerTransform : null;
        if (player == null) return ResolveSlotPosition();
        Vector3 slot = ResolveSlotPosition();
        Vector3 separated = ApplySeparation(slot, player.position);
        return ResolveNavMeshDestination(separated);
    }

    /// <summary>Warp landing clearance: never inside the Player bubble, clamped so a large
    /// playerSeparationRadius cannot reject every candidate.</summary>
    private float WarpPlayerClearance => Mathf.Clamp(playerSeparationRadius * 0.8f, 1f, 2.5f);

    /// <summary>
    /// Far-distance catch-up warp. Respects <see cref="warpTriggerDistance"/> with hysteresis
    /// (<see cref="warpReleaseDistance"/>), a cooldown and a per-episode attempt cap so an ally
    /// never warps repeatedly after a move. Returns true only when a warp actually executed.
    /// </summary>
    private bool TryFarWarp(float distToPlayer)
    {
        // Phase 2: a committed flow route may legitimately exceed warpTriggerDistance; the
        // exemption is bounded by the motor's route-stall timer so a dead route re-enables warp.
        if (flowMotor != null && flowMotor.RouteWarpExempt) return false;

        // Phase 3 fix pass (Failure 2): a point-anchored order (Rally with a live ping, MoveToArea,
        // DefenseSquare on a ping) is anchored on the PING, not on the Player. distToPlayer is
        // meaningless for it: warping to the formation slot teleports the ally back to the Player
        // and the order never completes. The ONLY legal warp here is the recovery warp to the
        // order's own recovery point, and ONLY once the order-stall clock has run for the full
        // unrecoverable-stall timeout (a normal long march never reaches that state).
        if (IsPointAnchoredOrder)
        {
            if (orderStallTime < fallbackWarpExhaustionTime) return false;
            if (orderRecoveryWarpCount >= fallbackWarpAttemptLimit) return false;
            if (Time.time < nextOrderRecoveryWarpTime) return false;
            if (agent == null || !agent.enabled) return false;

            nextOrderRecoveryWarpTime = Time.time + fallbackWarpCooldown;
            Vector3 orderRecovery = ResolveOrderRecoveryPoint(manager != null ? manager.PlayerTransform : null);
            if (!TryWarp(orderRecovery, WarpPlayerClearance, WarpReason.Fallback)) return false;

            orderRecoveryWarpCount++;
            orderRecoveryWarpTotal++;
            ResetOrderStallClock();
            return true;
        }

        if (distToPlayer <= warpReleaseDistance)
        {
            farWarpAttempts = 0;
            return false;
        }
        if (distToPlayer <= warpTriggerDistance) return false;
        if (Time.time < nextThresholdWarpTime) return false;
        if (farWarpAttempts >= warpMaxAttempts) return false;
        if (agent == null || !agent.enabled || !agent.isOnNavMesh) return false;

        nextThresholdWarpTime = Time.time + warpCooldown;
        Vector3 slot = ResolveWarpDestination();
        if (!TryWarp(slot, WarpPlayerClearance, WarpReason.Threshold)) return false;

        farWarpAttempts++;
        return true;
    }

    /// <summary>
    /// Exhaustive fallback warp: ONLY after pathing, detour, and traversal are all exhausted
    /// (broken path + stalled for <see cref="fallbackWarpExhaustionTime"/> + no active detour),
    /// and ONLY when the ally is genuinely far from the Player (never a spurious warp-back when
    /// the Player is nearby). Gated by cooldown, per-episode attempt cap, and NavMesh sampling
    /// outside the Player bubble — never warps into void or onto the Player.
    /// </summary>
    private bool TryFallbackWarp(float distToPlayer)
    {
        if (!fallbackWarpEnabled || agent == null || !agent.enabled || !agent.isOnNavMesh) return false;

        // Phase 2: never fallback-warp out of an in-progress flow route (bounded exemption).
        if (flowMotor != null && flowMotor.RouteWarpExempt)
        {
            brokenPathStallTime = 0f;
            return false;
        }

        // Phase 3 fix pass (Failure 2): a point-anchored order must never be pulled back to the
        // Player's formation slot by the generic fallback warp. Instead the recovery target is the
        // ORDER's own recovery point (never the Player slot), and the Player-proximity gate does
        // not apply because the order is anchored on the ping, not on the Player.
        bool pointAnchored = IsPointAnchoredOrder;

        // Never fallback-warp a nearby ally back onto the Player.
        if (!pointAnchored && distToPlayer <= fallbackWarpMinPlayerDistance)
        {
            brokenPathStallTime = 0f;
            fallbackWarpAttemptsUsed = 0;
            return false;
        }

        if (fallbackWarpAttemptsUsed >= fallbackWarpAttemptLimit) return false;
        if (Time.time < nextFallbackWarpTime) return false;
        if (isDetouring || isJumping || isLedgeDropping) return false;

        bool pathBroken = agent.pathStatus == NavMeshPathStatus.PathPartial ||
                          agent.pathStatus == NavMeshPathStatus.PathInvalid;

        // Point-anchored orders judge stall on the NET-displacement clock (orderStallTime), never on
        // instantaneous velocity: an ally pinned on an island rim oscillates 0.1..3.2 m/s while its
        // net displacement stays zero, so a velocity veto kept the escape hatch permanently shut.
        if (pointAnchored)
        {
            if (!pathBroken)
            {
                brokenPathStallTime = 0f;
                return false;
            }
            if (orderStallTime < fallbackWarpExhaustionTime) return false;

            nextFallbackWarpTime = Time.time + fallbackWarpCooldown;
            Transform orderPlayer = manager != null ? manager.PlayerTransform : null;
            Vector3 recovery = ResolveOrderRecoveryPoint(orderPlayer);
            if (TryWarp(recovery, WarpPlayerClearance, WarpReason.Fallback))
            {
                fallbackWarpAttemptsUsed++;
                brokenPathStallTime = 0f;
                ResetOrderStallClock();
                return true;
            }
            return false;
        }

        // `agent.isStopped` must not veto the stall test: StopAgent() sets it, so a legitimately
        // dead route that had already been stopped could never be classified as stalled.
        bool stalled = agent.velocity.sqrMagnitude < 0.04f;
        if (!pathBroken || !stalled)
        {
            brokenPathStallTime = 0f;
            return false;
        }

        brokenPathStallTime += Time.deltaTime;
        if (brokenPathStallTime < fallbackWarpExhaustionTime) return false;

        nextFallbackWarpTime = Time.time + fallbackWarpCooldown;

        // Try valid NavMesh points around the separated formation destination, outside the
        // Player bubble. Start at the destination itself so a reachable slot wins before the
        // ring scan falls back to offsets.
        Vector3 slot = ResolveWarpDestination();
        float clearance = WarpPlayerClearance;
        if (TryWarp(slot, clearance, WarpReason.Fallback))
        {
            fallbackWarpAttemptsUsed++;
            brokenPathStallTime = 0f;
            return true;
        }

        int attempts = Mathf.Max(1, fallbackWarpMaxAttempts);
        for (int i = 0; i < attempts; i++)
        {
            float angle = i * (Mathf.PI * 2f / attempts);
            float radius = fallbackWarpRadius * (0.25f + 0.75f * (i / (float)Mathf.Max(1, attempts - 1)));
            Vector3 candidate = slot + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
            if (TryWarp(candidate, clearance, WarpReason.Fallback))
            {
                fallbackWarpAttemptsUsed++;
                brokenPathStallTime = 0f;
                return true;
            }
        }

        return false;
    }
}
