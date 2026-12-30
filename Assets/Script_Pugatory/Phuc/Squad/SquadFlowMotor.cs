using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Minimal flow motor for a squad ally (Phase 2 prototype). NOT a copy of the Player controller:
/// no CharacterController, no camera, no InputSystem, no Animator, no Rigidbody.
///
/// GROUND OWNERSHIP RULE (locked):
///   State.Ground -> the NavMeshAgent owns the transform. The motor only READS agent.velocity /
///                   agent.position / agent.pathStatus and emits footstep events. It never writes
///                   transform.position while State == Ground.
///   State.Air    -> the motor disables the agent and owns transform.position (arc or jumppack).
///   State.Zip    -> the motor disables the agent and owns transform.position (ZipLineTrack lerp).
///   State.Warp   -> transient: agent re-enabled, landing position handed to the squad's single
///                   warp authority (SquadTeammate.TryWarp with WarpReason.Landing) so no landing
///                   can ever be counted as a distance-threshold warp.
///
/// The motor never touches PlayerZipLineController.allTracks; it keeps its own isolated cache.
/// </summary>
public class SquadFlowMotor : MonoBehaviour
{
    public enum State
    {
        Ground,
        Air,
        Zip,
        Warp,
        // Phase 3 — APPEND-ONLY: controlled ledge drop owns the transform like Air/Zip.
        LedgeDrop
    }

    private enum AirKind
    {
        None,
        Arc,
        JumpPack
    }

    // ---- contract events (null-safe; audio is wired by SquadTeammate, never borrowed) ----
    public event Action OnFootstep;
    public event Action OnLand;
    public event Action OnJumpPack;
    public event Action OnZip;

    // ---- isolated zipline cache (NOT PlayerZipLineController.allTracks) ----
    private static readonly List<ZipLineTrack> s_trackCache = new List<ZipLineTrack>();

    // ---- per-track occupancy + stagger (Phase 3, FR-12) ----
    // Keyed by track instance; value = Time.time when the last rider entered. One rider at a
    // time per wire, and the next one waits flowZipEntryStaggerDelay so 4 capsules never stack.
    private static readonly Dictionary<ZipLineTrack, float> s_trackLastEntry = new Dictionary<ZipLineTrack, float>();
    private static readonly Dictionary<ZipLineTrack, int> s_trackRiders = new Dictionary<ZipLineTrack, int>();
    private static int s_exitFanCounter;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetTrackCache()
    {
        s_trackCache.Clear();
        s_trackLastEntry.Clear();
        s_trackRiders.Clear();
        s_exitFanCounter = 0;
    }

    private static void RefreshTrackCache()
    {
        s_trackCache.RemoveAll(t => t == null);
        if (s_trackCache.Count > 0) return;
        ZipLineTrack[] found = FindObjectsByType<ZipLineTrack>(FindObjectsSortMode.None);
        for (int i = 0; i < found.Length; i++)
        {
            if (found[i] != null && !s_trackCache.Contains(found[i])) s_trackCache.Add(found[i]);
        }
    }

    // ---- wiring ----
    private NavMeshAgent agent;
    private Func<Vector3, bool> warpToNav;
    private int losMask = ~0;

    // ---- state ----
    private State state = State.Ground;
    private AirKind airKind = AirKind.None;
    private Vector3 destination;
    private bool hasDestination;
    private bool zipRouteCommitted;
    private Vector3 moveDir;
    private float moveSpeed;

    // ---- ground / footsteps ----
    private float footstepAccum;
    private Vector3 lastFootPos;
    private bool hasLastFootPos;

    // ---- air ----
    private Vector3 airStart;
    private Vector3 airTargetNav;
    private float airStartTime;
    private float airDuration;
    private float airArc;
    private Vector3 airVelocity;
    private float airTimeoutAt;
    private float nextAirTime;

    // ---- jumppack ----
    private float jumpPackEnergy;
    private float jumpPackRegenAt;

    // ---- ledge drop (Phase 3, FR-11) ----
    private Vector3 ledgeTargetNav;
    private Vector3 ledgeVelocity;
    private float ledgeTimeoutAt;
    private float nextLedgeTime;
    private float ledgeStartY;
    private int ledgeFailures;

    // ---- zip ----
    private ZipLineTrack zipTrack;
    private float zipProgress;
    private float zipSpeed;
    private Vector3 zipApproach;
    private bool hasZipApproach;

    // ---- tuning (from SquadConfig, appended fields only) ----
    private bool stepUpEnabled = true;
    private float stepUpMaxHeight = 1.4f;
    private float stepUpProbeDistance = 1.6f;
    private bool vaultEnabled = true;
    private bool gapJumpEnabled = true;
    private float gapJumpMaxDistance = 4.5f;
    private bool jumpPackEnabled = true;
    private float jumpPackCooldown = 1.5f;
    private float jumpPackLaunchUpSpeed = 14f;
    private float jumpPackMidAirBoostUpSpeed = 11f;
    private float jumpPackAirGravity = -20f;
    private float jumpPackAirMoveSpeed = 8.5f;
    private float jumpPackBoostMoveSpeed = 16f;
    private float jumpPackMaxEnergy = 100f;
    private float jumpPackBaseDrainRate = 12f;
    private float jumpPackEnergyRegenRate = 16f;
    private float jumpPackRegenDelay = 1f;
    private bool zipEnabled = true;
    private float zipEntryRadius = 8f;
    private float zipMountHeight = 1.5f;
    private float zipSpeedStart = 8f;
    private float zipSpeedMax = 16f;
    private float zipAcceleration = 6f;
    private float zipExitSampleRadius = 6f;
    private float airTimeout = 3f;
    private float footstepStepDistance = 1.8f;
    private float footstepMinSpeed = 0.6f;
    private float routeWarpGrace = 8f;

    // ---- phase 3 tuning (ledge drop + zip stagger) ----
    private bool ledgeDropEnabled = true;
    private float ledgeDropMinHeight = 1.2f;
    private float ledgeDropMaxHeight = 6f;
    private float ledgeDropProbeDistance = 1.4f;
    private float ledgeDropClearanceRadius = 0.6f;
    private float ledgeDropTimeout = 1.2f;
    private float ledgeDropCooldown = 2.5f;
    private float zipEntryStaggerDelay = 0.45f;
    private float zipExitOffsetRadius = 1f;

    // ---- phase 4: path-first traversal ----
    // Walking the NavMesh is the default; Jump / JumpPack / LedgeDrop are the last resort.
    private bool pathFirstEnabled = true;
    private float pathFirstStallTimeout = 1.2f;
    private float pathFirstDetourHold = 1.5f;
    private float pathFirstDetourProbe = 4.5f;
    private float pathFirstDetourScanInterval = 0.35f;
    private const int MaxPathFirstDetourAttempts = 2;
    private bool detouring;
    private Vector3 detourLanePoint;
    private float detourHoldUntil;
    private float nextDetourScanTime;
    private int detourAttemptsInEpisode;
    private NavMeshPath detourPath;
    private int lastAirGateReason;

    // ---- telemetry ----
    private int footstepEvents;
    private int landEvents;
    private int jumpPackUses;
    private int airJumps;
    private int zipRides;
    private int ledgeDrops;
    private int pathFirstDefers;
    private int detourLanes;
    private int airAfterBrokenPath;
    private int airAfterStall;
    private float stallTime;
    private float routeTime;
    private float routeStallTime;
    private Vector3 lastRoutePos;
    private bool hasLastRoutePos;

    public bool Active { get; private set; }
    public State CurrentState => state;
    public bool IsGrounded => state == State.Ground && agent != null && agent.enabled && agent.isOnNavMesh;
    public bool IsHandlingRoute => state == State.Zip || state == State.Air || state == State.LedgeDrop || zipRouteCommitted;
    /// <summary>
    /// True while a multi-leg route (zip/air) is in progress AND has not stalled past
    /// <see cref="routeWarpGrace"/>. This is the ONLY thing that may suspend the far-distance
    /// warp: a 123 m zip route exceeds the 100 m warpTriggerDistance, so without it the
    /// catch-up warp fires mid-route and the whole flow is skipped (measured: prototype only
    /// passed with warpTriggerDistance reflected to 1000). Bounded so a dead route can never
    /// permanently disable catch-up.
    /// </summary>
    public bool RouteWarpExempt => Active && IsHandlingRoute && routeStallTime <= routeWarpGrace;
    public float RouteStallTime => routeStallTime;
    public int FootstepEvents => footstepEvents;
    public int LandEvents => landEvents;
    public int JumpPackUses => jumpPackUses;
    public int AirJumps => airJumps;
    public int ZipRides => zipRides;
    public int LedgeDrops => ledgeDrops;
    public int PathFirstDefers => pathFirstDefers;
    public int DetourLanes => detourLanes;
    public int AirAfterBrokenPath => airAfterBrokenPath;
    public int AirAfterStall => airAfterStall;
    public bool IsDetouring => detouring;
    public float StallTime => stallTime;
    public float JumpPackEnergy => jumpPackEnergy;
    public float ZipProgress => zipProgress;
    public Vector3 Destination => destination;
    public bool HasDestination => hasDestination;

    public void Init(SquadConfig cfg, NavMeshAgent ownerAgent, Func<Vector3, bool> warpAuthority)
    {
        agent = ownerAgent;
        warpToNav = warpAuthority;
        Active = cfg != null && cfg.useFlowMotor;

        stepUpEnabled = cfg.flowStepUpEnabled;
        stepUpMaxHeight = Mathf.Max(0.2f, cfg.flowStepUpMaxHeight);
        stepUpProbeDistance = Mathf.Max(0.2f, cfg.flowStepUpProbeDistance);
        vaultEnabled = cfg.flowVaultEnabled;
        gapJumpEnabled = cfg.flowGapJumpEnabled;
        gapJumpMaxDistance = Mathf.Max(0.5f, cfg.flowGapJumpMaxDistance);
        jumpPackEnabled = cfg.flowJumpPackEnabled;
        jumpPackCooldown = Mathf.Max(0f, cfg.flowJumpPackCooldown);
        jumpPackLaunchUpSpeed = cfg.flowJumpPackLaunchUpSpeed;
        jumpPackMidAirBoostUpSpeed = cfg.flowJumpPackMidAirBoostUpSpeed;
        jumpPackAirGravity = cfg.flowJumpPackAirGravity;
        jumpPackAirMoveSpeed = cfg.flowJumpPackAirMoveSpeed;
        jumpPackBoostMoveSpeed = cfg.flowJumpPackBoostMoveSpeed;
        jumpPackMaxEnergy = Mathf.Max(1f, cfg.flowJumpPackMaxEnergy);
        jumpPackBaseDrainRate = Mathf.Max(0f, cfg.flowJumpPackBaseDrainRate);
        jumpPackEnergyRegenRate = Mathf.Max(0f, cfg.flowJumpPackEnergyRegenRate);
        jumpPackRegenDelay = Mathf.Max(0f, cfg.flowJumpPackRegenDelay);
        zipEnabled = cfg.flowZipEnabled;
        zipEntryRadius = Mathf.Max(1f, cfg.flowZipEntryRadius);
        zipMountHeight = cfg.flowZipMountHeight;
        zipSpeedStart = Mathf.Max(0.5f, cfg.flowZipSpeedStart);
        zipSpeedMax = Mathf.Max(zipSpeedStart, cfg.flowZipSpeedMax);
        zipAcceleration = Mathf.Max(0f, cfg.flowZipAcceleration);
        zipExitSampleRadius = Mathf.Max(1f, cfg.flowZipExitSampleRadius);
        airTimeout = Mathf.Max(0.5f, cfg.flowAirTimeout);
        footstepStepDistance = Mathf.Max(0.2f, cfg.flowFootstepStepDistance);
        footstepMinSpeed = Mathf.Max(0.05f, cfg.flowFootstepMinSpeed);
        routeWarpGrace = Mathf.Max(0f, cfg.flowRouteWarpGrace);
        ledgeDropEnabled = cfg.ledgeDropEnabled;
        ledgeDropMinHeight = Mathf.Max(0.2f, cfg.ledgeDropMinHeight);
        ledgeDropMaxHeight = Mathf.Max(ledgeDropMinHeight, cfg.ledgeDropMaxHeight);
        ledgeDropProbeDistance = Mathf.Max(0.4f, cfg.ledgeDropProbeDistance);
        ledgeDropClearanceRadius = Mathf.Max(0.2f, cfg.ledgeDropClearanceRadius);
        ledgeDropTimeout = Mathf.Max(0.2f, cfg.ledgeDropTimeout);
        ledgeDropCooldown = Mathf.Max(0.2f, cfg.ledgeDropCooldown);
        zipEntryStaggerDelay = Mathf.Max(0f, cfg.flowZipEntryStaggerDelay);
        zipExitOffsetRadius = Mathf.Max(0f, cfg.flowZipExitOffsetRadius);
        jumpPackEnergy = jumpPackMaxEnergy;

        pathFirstEnabled = cfg.flowPathFirstEnabled;
        pathFirstStallTimeout = Mathf.Max(0f, cfg.flowPathFirstStallTimeout);
        pathFirstDetourHold = Mathf.Max(0.2f, cfg.flowPathFirstDetourHold);
        pathFirstDetourProbe = Mathf.Max(0.5f, cfg.flowPathFirstDetourProbe);
        pathFirstDetourScanInterval = Mathf.Max(0.05f, cfg.flowPathFirstDetourScanInterval);
        detourPath = new NavMeshPath();

        int allyLayer = LayerMask.NameToLayer("Ally");
        int playerLayer = LayerMask.NameToLayer("Player");
        int weaponLayer = LayerMask.NameToLayer("Weapon");
        int ignore = 0;
        if (allyLayer >= 0) ignore |= 1 << allyLayer;
        if (playerLayer >= 0) ignore |= 1 << playerLayer;
        if (weaponLayer >= 0) ignore |= 1 << weaponLayer;
        losMask = ~ignore;

        state = State.Ground;
        airKind = AirKind.None;
        hasDestination = false;
        hasLastFootPos = false;
        footstepAccum = 0f;
        hasLastRoutePos = false;
        routeStallTime = 0f;
        detouring = false;
        detourAttemptsInEpisode = 0;
        nextDetourScanTime = 0f;
    }

    // ---------------------------------------------------------------------
    // Contract
    // ---------------------------------------------------------------------

    /// <summary>Direct steering (used by Air/Zip only; ignored in Ground where the agent owns motion).</summary>
    public void SetMove(Vector3 direction, float speed)
    {
        moveDir = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.zero;
        moveSpeed = Mathf.Max(0f, speed);
    }

    /// <summary>Ground destination. The agent still owns the actual path; the motor only watches it.</summary>
    public void SetDestination(Vector3 dest)
    {
        destination = dest;
        hasDestination = true;
    }

    /// <summary>
    /// Pre-flight route check used by the far-warp gate BEFORE the motor has a destination (the
    /// very first frame of a long trip). Returns true and commits the zip route when the
    /// destination can only be reached through a flow route, so the catch-up warp does not
    /// preempt it (ledge -> Du_day = 123 m vs warpTriggerDistance 100 m).
    /// </summary>
    public bool CanHandleRouteTo(Vector3 dest)
    {
        if (!Active) return false;
        if (state != State.Ground) return true; // already airborne / on the wire
        ZipLineTrack track;
        if (zipEnabled && FindZipForDestination(dest, out track))
        {
            zipRouteCommitted = true;
            routeStallTime = 0f;
            return true;
        }
        return false;
    }

    public void ClearDestination()
    {
        hasDestination = false;
        zipRouteCommitted = false;
        detouring = false;
        detourAttemptsInEpisode = 0;
        moveDir = Vector3.zero;
        moveSpeed = 0f;
        if (state == State.Zip && zipTrack != null) ReleaseTrack(zipTrack);
    }

    private float BaseOffset => agent != null ? agent.baseOffset : 0f;

    private Vector3 FeetPos
    {
        get
        {
            Vector3 p = transform.position;
            p.y -= BaseOffset;
            return p;
        }
    }

    // ---------------------------------------------------------------------
    // Tick
    // ---------------------------------------------------------------------

    public void Tick(float dt)
    {
        if (!Active) return;
        if (dt <= 0f) dt = Time.deltaTime;

        switch (state)
        {
            case State.Ground:
                TickGround(dt);
                break;
            case State.Air:
                TickAir(dt);
                break;
            case State.Zip:
                TickZip(dt);
                break;
            case State.LedgeDrop:
                TickLedgeDrop(dt);
                break;
            case State.Warp:
                state = State.Ground;
                break;
        }

        // Route-progress telemetry for the bounded far-warp exemption: a route that is genuinely
        // moving keeps the exemption alive, a route that stops moving loses it after routeWarpGrace.
        if (IsHandlingRoute)
        {
            if (!hasLastRoutePos)
            {
                lastRoutePos = transform.position;
                hasLastRoutePos = true;
            }
            else
            {
                float movedRoute = Vector3.Distance(transform.position, lastRoutePos);
                lastRoutePos = transform.position;
                if (movedRoute / dt < 0.25f) routeStallTime += dt;
                else routeStallTime = 0f;
            }
        }
        else
        {
            hasLastRoutePos = false;
            routeStallTime = 0f;
        }

        // Jump-pack energy regen (SpaceMarineJumpPack numeric model).
        if (jumpPackEnergy < jumpPackMaxEnergy && Time.time >= jumpPackRegenAt)
        {
            jumpPackEnergy = Mathf.Min(jumpPackMaxEnergy, jumpPackEnergy + jumpPackEnergyRegenRate * dt);
        }
    }

    private void TickGround(float dt)
    {
        if (agent == null || !agent.enabled) return;

        TickGroundFootsteps(dt);

        if (!hasDestination || !agent.isOnNavMesh)
        {
            // No live destination: stall telemetry must decay instead of freezing at its last
            // value (measured: stall pinned at 39.15 forever after every landing reset
            // hasDestination=false, so the counter lied about the ally being stuck).
            stallTime = 0f;
            detouring = false;
            detourAttemptsInEpisode = 0;
            return;
        }

        // Stall telemetry FIRST: it used to sit below the zip-route early-return, so while a zip
        // route was committed (or the path read PathComplete) stallTime froze at its last value
        // (measured run 2: stall pinned at 1.00 for 158 frames). Base it on real agent motion
        // instead of pathStatus.
        bool stalled = !agent.isStopped && agent.velocity.sqrMagnitude < 0.04f;
        stallTime = stalled ? stallTime + dt : 0f;

        // `pathBroken` MUST be computed before the zip branch. DriveToZipApproach overwrites the
        // agent destination with the wire approach, so the agent's pathStatus reads PathComplete
        // while walking there and every traversal guard below was skipped. An ally whose wire
        // start has no NavMesh near it (measured: Du_day start has none within 12 m) therefore
        // never fell through to step-up/vault/gap/ledge/jumppack and just stood there.
        bool pathBroken = agent.pathStatus == NavMeshPathStatus.PathPartial ||
                          agent.pathStatus == NavMeshPathStatus.PathInvalid;

        // A committed zip route that has stopped making progress loses its exemption (and its
        // commitment) after the route grace window, so a dead wire can never hijack the ally.
        if (zipRouteCommitted && routeStallTime > routeWarpGrace)
        {
            zipRouteCommitted = false;
            hasZipApproach = false;
        }

        // Zip first: when the destination sits on the far island the only connector is the wire
        // (measured: zipStartNav -> zipEndNav = PathPartial, 0 NavMesh along t=0.10..0.85).
        ZipLineTrack zipCandidate = null;
        if (zipEnabled && FindZipForDestination(destination, out zipCandidate))
        {
            Vector3 approachPoint;
            if (TryFindZipApproach(zipCandidate, out approachPoint))
            {
                zipRouteCommitted = true;
                if (TryZipEntry(zipCandidate)) return;
                DriveToZipApproach(approachPoint);
                // Keep walking to the wire while traversal still gets a say on a broken path.
                if (!pathBroken) return;
            }
        }
        else
        {
            zipRouteCommitted = false;
            hasZipApproach = false;
        }

        // ---- Phase 4 PATH-FIRST GATE ------------------------------------------------
        // Walking is the default answer to a broken path. While a detour lane owns the agent
        // destination the real destination's pathStatus is not being measured (the agent is
        // walking the LANE), so we must not read pathBroken this frame at all — reading it
        // would end the lane on the very next frame and ping-pong forever.
        if (pathFirstEnabled && detouring)
        {
            pathFirstDefers++;
            if (Time.time < detourHoldUntil &&
                FlatDist(transform.position, detourLanePoint) > Mathf.Max(agent.stoppingDistance, 0.35f))
            {
                return;
            }
            // Lane finished (reached or hold expired): hand the real destination back and let
            // the next frame re-measure whether the lane actually opened a walkable route.
            detouring = false;
            detourAttemptsInEpisode++;
            nextDetourScanTime = Time.time + pathFirstDetourScanInterval;
            ReissueDestination();
            return;
        }

        if (!pathBroken)
        {
            detourAttemptsInEpisode = 0;
            return;
        }

        if (pathFirstEnabled)
        {
            // 1) A walkable detour lane is a NavMesh path, never an air move: try it first.
            if (TickPathFirstDetour())
            {
                pathFirstDefers++;
                return;
            }

            // 2) Only a GENUINE dead end earns an air move: either the NavMesh stayed broken and
            //    the ally stalled for the full stall timeout, or every detour lane was spent.
            int gate = PathFirstAirGate();
            if (gate == 0)
            {
                pathFirstDefers++;
                return;
            }
            lastAirGateReason = gate;
        }
        else
        {
            lastAirGateReason = 0;
        }

        if (Time.time >= nextAirTime)
        {
            bool launched = false;
            if (stepUpEnabled && TryStepUp(destination)) launched = true;
            else if (vaultEnabled && TryVault(destination)) launched = true;
            else if (gapJumpEnabled && TryGapJump(destination)) launched = true;
            // FR-11: destination is on a lower floor and no NavMesh connects the two levels.
            else if (ledgeDropEnabled && Time.time >= nextLedgeTime && TryLedgeDrop(destination)) launched = true;

            if (launched)
            {
                if (lastAirGateReason == 1) airAfterStall++;
                else if (lastAirGateReason == 2) airAfterBrokenPath++;
                return;
            }
        }

        if (jumpPackEnabled && Time.time >= nextAirTime && TryJumpPackTo(destination))
        {
            if (lastAirGateReason == 1) airAfterStall++;
            else if (lastAirGateReason == 2) airAfterBrokenPath++;
        }
    }

    /// <summary>
    /// Path-first air gate. Returns 0 while walking still deserves a chance, 1 when the ally
    /// stalled for the full <see cref="pathFirstStallTimeout"/> on a broken path, 2 when the
    /// detour-lane budget for this broken-path episode is spent (genuinely unwalkable).
    /// </summary>
    private int PathFirstAirGate()
    {
        if (stallTime >= pathFirstStallTimeout) return 1;
        if (detourAttemptsInEpisode >= MaxPathFirstDetourAttempts) return 2;
        return 0;
    }

    /// <summary>Re-issues the real destination to the agent after a detour lane released it.</summary>
    private void ReissueDestination()
    {
        if (agent == null || !agent.enabled || !agent.isOnNavMesh) return;
        agent.isStopped = false;
        agent.SetDestination(destination);
    }

    /// <summary>
    /// Path-first lane detour: when the NavMesh path to the destination is Partial/Invalid, scan
    /// ±45°/±70° walkable lanes and pick the one that is genuinely reachable AND shortens the
    /// remaining flat distance. Returns true while a lane owns the agent destination.
    /// </summary>
    private bool TickPathFirstDetour()
    {
        if (agent == null || !agent.isOnNavMesh) return false;
        if (Time.time < nextDetourScanTime) return false;
        if (detourAttemptsInEpisode >= MaxPathFirstDetourAttempts) return false;

        Vector3 lane;
        if (!TryPickPathFirstLane(out lane))
        {
            detourAttemptsInEpisode++;
            nextDetourScanTime = Time.time + pathFirstDetourScanInterval;
            return false;
        }

        detourLanes++;
        detouring = true;
        detourLanePoint = lane;
        detourHoldUntil = Time.time + pathFirstDetourHold;
        nextDetourScanTime = Time.time + pathFirstDetourScanInterval;
        agent.isStopped = false;
        agent.SetDestination(lane);
        return true;
    }

    private bool TryPickPathFirstLane(out Vector3 lane)
    {
        lane = transform.position;
        if (detourPath == null) detourPath = new NavMeshPath();

        Vector3 origin = transform.position;
        Vector3 toDest = destination - origin;
        toDest.y = 0f;
        float dist = toDest.magnitude;
        if (dist < 0.8f) return false;
        Vector3 dir = toDest / dist;

        float probe = Mathf.Min(pathFirstDetourProbe, dist);
        float[] angles = { 45f, -45f, 70f, -70f };
        float bestScore = float.MinValue;
        bool found = false;

        for (int i = 0; i < angles.Length; i++)
        {
            Quaternion rot = Quaternion.AngleAxis(angles[i], Vector3.up);
            Vector3 candidate = origin + (rot * dir) * probe;
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 1.6f, NavMesh.AllAreas)) continue;

            Vector3 toLane = hit.position - origin;
            toLane.y = 0f;
            if (toLane.sqrMagnitude < 0.04f) continue;
            if (Vector3.Dot(toLane.normalized, dir) < 0.25f) continue;

            // The lane must be walkable from here (complete path, never a partial hop).
            if (!NavMesh.CalculatePath(origin, hit.position, NavMesh.AllAreas, detourPath)) continue;
            if (detourPath.status != NavMeshPathStatus.PathComplete) continue;

            // ...and it must actually shorten the remaining walk, else it is a random sidestep.
            float laneToDest = FlatDist(hit.position, destination);
            if (laneToDest >= dist - 0.2f) continue;

            float score = -laneToDest;
            // Anti-stacking: avoid the lane another ally already occupies.
            List<SquadTeammate> mates = SquadManager.AliveTeammates;
            for (int m = 0; m < mates.Count; m++)
            {
                SquadTeammate other = mates[m];
                if (other == null || other.IsDead) continue;
                if (ReferenceEquals(other.transform, transform)) continue;
                if (FlatDist(other.transform.position, hit.position) < 1.2f) score -= 3f;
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
    /// Resolves the walkable NavMesh point under a wire start, walking down from the anchor
    /// (measured 6.77 m above ground on Du_day) and widening the sample radius. Returns false when
    /// the entry is unreachable: the caller must then drop the zip route instead of committing to
    /// a wire it can never board (measured deadlock: the ally walked to a wire start with no
    /// NavMesh within 12 m and stalled there forever).
    /// </summary>
    private bool TryFindZipApproach(ZipLineTrack track, out Vector3 approach)
    {
        approach = Vector3.zero;
        if (track == null || track.StartPoint == null) return false;
        Vector3 start = track.StartPoint.position;
        float[] drops = { 2f, 4f, 6f, 7.5f, 9f, 12f };
        for (int i = 0; i < drops.Length; i++)
        {
            Vector3 probe = start - Vector3.up * drops[i];
            float[] radii = { 1.5f, 3f, 6f, 12f };
            for (int r = 0; r < radii.Length; r++)
            {
                if (!NavMesh.SamplePosition(probe, out NavMeshHit hit, radii[r], NavMesh.AllAreas)) continue;
                // Reject an island that is not under the wire (a roof/table far above the ground).
                if (Mathf.Abs(hit.position.y - probe.y) > 4f) continue;
                approach = hit.position;
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Steer the NavMeshAgent to the walkable NavMesh point under the wire start. This is a
    /// destination command only — the agent still owns transform.position in State.Ground.
    /// </summary>
    private void DriveToZipApproach(Vector3 approach)
    {
        // Re-issue the approach destination whenever the AGENT's own destination is not the
        // approach point. Comparing against the cached zipApproach was a bug: the cache survived
        // across runs, so on a repeat trip the SetDestination was skipped and the agent kept
        // walking the formation-slot path (measured run 2: walked the high island north and
        // stalled at the edge -> fallback warp).
        if (!hasZipApproach ||
            Vector3.Distance(approach, zipApproach) > 0.5f ||
            Vector3.Distance(agent.destination, approach) > 1.0f)
        {
            zipApproach = approach;
            hasZipApproach = true;
            agent.isStopped = false;
            agent.SetDestination(approach);
        }
        if (agent.isStopped) agent.isStopped = false;
    }

    /// <summary>
    /// Footsteps come from the AGENT's real velocity in Ground (agent owns the transform), so a
    /// stopped/holding ally is silent. Distance accumulator mirrors the Phase 1 cadence.
    /// </summary>
    private void TickGroundFootsteps(float dt)
    {
        if (!agent.isOnNavMesh || agent.isStopped)
        {
            footstepAccum = 0f;
            hasLastFootPos = false;
            return;
        }

        Vector3 pos = transform.position;
        if (!hasLastFootPos)
        {
            lastFootPos = pos;
            hasLastFootPos = true;
            footstepAccum = 0f;
            return;
        }

        Vector3 delta = pos - lastFootPos;
        delta.y = 0f;
        float moved = delta.magnitude;
        lastFootPos = pos;

        bool travelling = agent.velocity.magnitude >= footstepMinSpeed && moved / dt >= footstepMinSpeed;
        if (!travelling)
        {
            footstepAccum = 0f;
            return;
        }

        footstepAccum += moved;
        if (footstepAccum < footstepStepDistance) return;
        footstepAccum = 0f;
        footstepEvents++;
        OnFootstep?.Invoke();
    }

    // ---------------------------------------------------------------------
    // Zipline (ZipLineTrack read-only; isolated cache)
    // ---------------------------------------------------------------------

    /// <summary>True when a track can carry us toward the destination (destination sits on the low side).</summary>
    private bool FindZipForDestination(Vector3 dest, out ZipLineTrack track)
    {
        track = null;
        if (!zipEnabled) return false;
        RefreshTrackCache();
        for (int i = 0; i < s_trackCache.Count; i++)
        {
            ZipLineTrack t = s_trackCache[i];
            if (t == null || t.StartPoint == null || t.EndPoint == null) continue;
            float dStart = Vector3.Distance(dest, t.StartPoint.position);
            float dEnd = Vector3.Distance(dest, t.EndPoint.position);
            if (dEnd >= dStart) continue;
            // Must actually be on the far island, not merely a few metres past the start.
            if (dEnd > dStart * 0.5f) continue;

            // We must be on the HIGH side ourselves. Without this the ally that just landed on
            // the low island still sees "destination is on the low side", walks back to the wire
            // start and re-rides forever (measured loop on Du_day).
            float selfToStart = FlatDist(transform.position, t.StartPoint.position);
            float selfToEnd = FlatDist(transform.position, t.EndPoint.position);
            if (selfToEnd <= selfToStart) continue;

            track = t;
            return true;
        }
        return false;
    }

    private bool TryZipEntry(ZipLineTrack track)
    {
        if (!zipEnabled || track == null) return false;
        if (agent == null || !agent.enabled || !agent.isOnNavMesh) return false;

        Vector3 toStart = transform.position - track.StartPoint.position;
        toStart.y = 0f;
        if (toStart.magnitude > zipEntryRadius) return false;

        // FR-12: one rider at a time per wire + entry stagger so 4 capsules never stack.
        int riders;
        if (s_trackRiders.TryGetValue(track, out riders) && riders > 0) return false;
        float lastEntry;
        if (zipEntryStaggerDelay > 0f &&
            s_trackLastEntry.TryGetValue(track, out lastEntry) &&
            Time.time - lastEntry < zipEntryStaggerDelay)
        {
            return false;
        }

        BeginZip(track);
        return true;
    }

    private void BeginZip(ZipLineTrack track)
    {
        zipTrack = track;
        zipProgress = 0f;
        zipSpeed = zipSpeedStart;
        state = State.Zip;
        s_trackRiders[track] = 1;
        s_trackLastEntry[track] = Time.time;

        if (agent != null)
        {
            if (agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }
            agent.enabled = false;
        }

        // Mount the wire: feet hang zipMountHeight under the cable.
        Vector3 wire = track.GetPointAtProgress(0f);
        transform.position = wire - Vector3.up * zipMountHeight;
        footstepAccum = 0f;
        hasLastFootPos = false;
        zipRides++;
        OnZip?.Invoke();
    }

    private void TickZip(float dt)
    {
        if (zipTrack == null || zipTrack.StartPoint == null || zipTrack.EndPoint == null)
        {
            FinishZip();
            return;
        }

        float len = Mathf.Max(0.01f, zipTrack.Length);
        zipSpeed = Mathf.Min(zipSpeedMax, zipSpeed + zipAcceleration * dt);
        zipProgress = Mathf.Clamp01(zipProgress + (zipSpeed * dt) / len);

        Vector3 wire = zipTrack.GetPointAtProgress(zipProgress);
        Vector3 target = wire - Vector3.up * zipMountHeight;
        Vector3 delta = target - transform.position;
        SetMove(delta.sqrMagnitude > 0.0001f ? delta : zipTrack.GetDirection(), zipSpeed);
        transform.position = Vector3.MoveTowards(transform.position, target, Mathf.Max(moveSpeed, 1f) * dt * 1.35f);

        if (zipProgress >= 0.999f) FinishZip();
    }

    private void FinishZip()
    {
        ZipLineTrack finished = zipTrack;
        Vector3 exitNav = Vector3.zero;
        bool hasExit = false;
        if (finished != null && finished.EndPoint != null)
        {
            Vector3 end = finished.EndPoint.position;
            // FR-12: fan the exit points around EndPoint so 4 capsules landing back-to-back
            // never occupy the same NavMesh spot.
            int slot = s_exitFanCounter++;
            float angle = (slot % 8) * 45f * Mathf.Deg2Rad;
            Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * zipExitOffsetRadius;
            float[] radii = { zipExitSampleRadius, zipExitSampleRadius * 2f, zipExitSampleRadius * 4f };
            if (zipExitOffsetRadius > 0f)
            {
                for (int i = 0; i < radii.Length && !hasExit; i++)
                {
                    if (NavMesh.SamplePosition(end + offset, out NavMeshHit fanHit, radii[i], NavMesh.AllAreas))
                    {
                        exitNav = fanHit.position;
                        hasExit = true;
                    }
                }
            }
            for (int i = 0; i < radii.Length && !hasExit; i++)
            {
                if (NavMesh.SamplePosition(end, out NavMeshHit hit, radii[i], NavMesh.AllAreas))
                {
                    exitNav = hit.position;
                    hasExit = true;
                }
            }
        }

        ReleaseTrack(finished);
        zipTrack = null;
        zipProgress = 0f;
        moveDir = Vector3.zero;
        moveSpeed = 0f;

        if (!hasExit)
        {
            // No NavMesh under the exit: do NOT warp into void. Drop back to Ground and let the
            // squad's fallback warp handle it.
            state = State.Ground;
            if (agent != null) agent.enabled = true;
            return;
        }

        LandAt(exitNav);
    }

    /// <summary>FR-12: free the wire for the next rider (called on every exit path, incl. abort).</summary>
    private static void ReleaseTrack(ZipLineTrack track)
    {
        if (track == null) return;
        s_trackRiders.Remove(track);
    }

    private void OnDisable()
    {
        // Never leave a dead motor holding the wire: the other 3 allies would queue forever.
        if (state == State.Zip && zipTrack != null) ReleaseTrack(zipTrack);
    }

    // ---------------------------------------------------------------------
    // FR-11 — controlled ledge drop (Flow Motor port of SquadTeammate.TryLedgeDrop)
    // ---------------------------------------------------------------------

    /// <summary>
    /// The destination is on a lower floor and no NavMesh path connects the two levels. Probe for
    /// a real edge in front of us, verify the floor below is walkable NavMesh (never void) and
    /// that a capsule fits there, then fall under gravity and land through LandAt.
    /// </summary>
    private bool TryLedgeDrop(Vector3 dest)
    {
        if (!ledgeDropEnabled) return false;
        if (agent == null || !agent.isOnNavMesh) return false;

        Vector3 origin = FeetPos;
        // The destination handed in is frequently NOT on the NavMesh (it is the resolved order post
        // or a formation point projected off-mesh), and the old build compared dropNeeded against
        // that RAW y, so a genuine lower floor was rejected (or a phantom drop was accepted).
        // Sample the destination onto its own NavMesh band first.
        Vector3 destNav;
        if (!TrySampleLanding(dest, out destNav)) return false;
        float dropNeeded = origin.y - destNav.y;
        if (dropNeeded < ledgeDropMinHeight || dropNeeded > ledgeDropMaxHeight) return false;

        Vector3 toDest = destNav - origin;
        toDest.y = 0f;
        float flat = toDest.magnitude;
        if (flat < 0.5f) return false;
        Vector3 dir = toDest / flat;

        // 1) Find the edge: walk forward until the ground under our feet disappears.
        float probe = Mathf.Min(ledgeDropProbeDistance + 0.6f, flat);
        float edgeDist = -1f;
        for (float d = 0.3f; d <= probe + 0.001f; d += 0.25f)
        {
            Vector3 p = origin + dir * d;
            bool groundHere = Physics.Raycast(p + Vector3.up * 0.6f, Vector3.down, out RaycastHit gh,
                                             1.4f, losMask, QueryTriggerInteraction.Ignore) &&
                              gh.point.y >= origin.y - 0.4f;
            if (!groundHere)
            {
                edgeDist = d;
                break;
            }
        }
        if (edgeDist < 0f) return false;

        // 2) Find a walkable landing on the lower floor beyond the edge.
        Vector3 landing;
        if (!TryFindLedgeLanding(origin, dir, edgeDist, flat, destNav, out landing)) return false;

        BeginLedgeDrop(landing);
        return true;
    }

    private bool TryFindLedgeLanding(Vector3 origin, Vector3 dir, float edgeDist, float flat,
                                     Vector3 dest, out Vector3 landing)
    {
        landing = Vector3.zero;
        float maxOut = Mathf.Min(flat, edgeDist + ledgeDropProbeDistance + 3.5f);
        float[] drops = { 0.5f, 1.5f, 3.0f, 4.5f, 6.5f };
        for (float d = edgeDist + 0.3f; d <= maxOut + 0.001f; d += 0.4f)
        {
            for (int i = 0; i < drops.Length; i++)
            {
                Vector3 probe = origin + dir * d + Vector3.down * drops[i];
                if (!NavMesh.SamplePosition(probe, out NavMeshHit hit, 1.0f, NavMesh.AllAreas)) continue;
                float drop = origin.y - hit.position.y;
                if (drop < ledgeDropMinHeight || drop > ledgeDropMaxHeight) continue;
                if (FlatDist(hit.position, origin) < 0.8f) continue;
                // Landing must be closer to the destination than we are, else it's a detour.
                if (FlatDist(hit.position, dest) >= flat - 0.05f) continue;
                if (!HasClearLanding(hit.position)) continue;
                landing = hit.position;
                return true;
            }
        }
        return false;
    }

    private void BeginLedgeDrop(Vector3 targetNav)
    {
        state = State.LedgeDrop;
        ledgeTargetNav = targetNav;
        ledgeStartY = FeetPos.y;
        ledgeTimeoutAt = Time.time + ledgeDropTimeout;
        ledgeVelocity = Vector3.zero;

        Vector3 flatTo = targetNav - FeetPos;
        flatTo.y = 0f;
        // Solve the horizontal push from the REAL fall time (h = 1/2 g t^2) instead of the drop
        // timeout. Using timeout gave 1.55 m/s for a 1.86 m hop off a 2 m ledge, so the capsule
        // fell 2 m while travelling only 0.78 m and landed back on the lip — measured as 34
        // ledge drops + 36 landing warps in 40 s on one ally.
        float gravity = jumpPackAirGravity < -0.01f ? Mathf.Abs(jumpPackAirGravity) : 20f;
        float drop = Mathf.Max(0.1f, ledgeStartY - targetNav.y);
        float fallTime = Mathf.Sqrt(2f * drop / gravity);
        float flatDist = flatTo.magnitude;
        float horizSpeed = flatDist > 0.0001f
            ? Mathf.Clamp(flatDist / Mathf.Max(0.1f, fallTime), 0.5f, 8f)
            : 0f;
        ledgeVelocity = flatDist > 0.0001f ? flatTo.normalized * horizSpeed : Vector3.zero;
        ledgeVelocity.y = 0f;

        // A ledge drop is an air attempt: share the air cooldown so step-up/vault/gap/jumppack
        // cannot fire on the very next frame and fight the drop for the transform.
        nextAirTime = Time.time + Mathf.Max(0.2f, ledgeDropTimeout);
        DisableAgentForAir();
        ledgeDrops++;
    }

    private void TickLedgeDrop(float dt)
    {
        float gravity = jumpPackAirGravity < -0.01f ? jumpPackAirGravity : -20f;
        ledgeVelocity.y += gravity * dt;

        Vector3 next = transform.position + ledgeVelocity * dt;
        float floorY = ledgeTargetNav.y + BaseOffset;
        bool descending = ledgeVelocity.y <= 0f;
        bool belowFloor = next.y <= floorY;

        if ((descending && belowFloor) || Time.time >= ledgeTimeoutAt)
        {
            // Never drop into void: if the probe went wrong, sample the NavMesh under us first.
            // The sample MUST stay in the target's own vertical band — a 2 m radius around the
            // landing grabbed the lip we just jumped off (measured: nav y 2.48 vs target 0.48),
            // so LandAt warped the ally straight back up onto the table and the drop repeated.
            Vector3 land = ledgeTargetNav;
            Vector3 under = new Vector3(next.x, floorY, next.z);
            if (NavMesh.SamplePosition(under, out NavMeshHit hit, 1.5f, NavMesh.AllAreas) &&
                Mathf.Abs(hit.position.y - ledgeTargetNav.y) <= 0.75f &&
                hit.position.y <= ledgeStartY - ledgeDropMinHeight)
            {
                land = hit.position;
            }
            transform.position = new Vector3(next.x, floorY, next.z);
            FinishLedgeDrop(land);
            return;
        }

        transform.position = next;
    }

    private void FinishLedgeDrop(Vector3 land)
    {
        ledgeVelocity = Vector3.zero;

        // A drop that did not actually descend (landed back at lip height) is a FAILED attempt:
        // back off exponentially so a bad probe can never machine-gun retries every cooldown.
        bool failed = land.y > ledgeStartY - ledgeDropMinHeight * 0.5f;
        ledgeFailures = failed ? ledgeFailures + 1 : 0;

        // Real per-attempt cooldown from config (ledgeDropCooldown = 2.5 s), not the drop timeout:
        // reusing ledgeDropTimeout let the same ally retry a failed drop every 1.2 s forever.
        float cooldown = ledgeDropCooldown * Mathf.Pow(2f, Mathf.Min(3, ledgeFailures));
        nextLedgeTime = Time.time + cooldown;
        nextAirTime = Mathf.Max(nextAirTime, Time.time + Mathf.Max(0.2f, ledgeDropTimeout));
        LandAt(land);
    }

    // ---------------------------------------------------------------------
    // AirFlow: step-up / vault / gap jump / jumppack
    // ---------------------------------------------------------------------

    private bool TryStepUp(Vector3 dest)
    {
        if (agent == null || !agent.isOnNavMesh) return false;
        Vector3 origin = FeetPos;
        Vector3 toDest = dest - origin;
        toDest.y = 0f;
        float dist = toDest.magnitude;
        if (dist < 0.25f) return false;
        Vector3 dir = toDest / dist;

        if (dist <= stepUpProbeDistance &&
            NavMesh.SamplePosition(dest, out NavMeshHit directHit, 1.0f, NavMesh.AllAreas))
        {
            float rise = directHit.position.y - origin.y;
            if (rise >= 0.25f && rise <= stepUpMaxHeight &&
                FlatDist(directHit.position, dest) <= 1.0f &&
                HasClearLanding(directHit.position))
            {
                BeginArcAir(directHit.position, Mathf.Max(1.0f, rise + 0.45f));
                return true;
            }
        }

        float maxProbe = Mathf.Min(stepUpProbeDistance, dist);
        Vector3 right = Vector3.Cross(Vector3.up, dir);
        float[] laterals = { 0f, -0.45f, 0.45f };
        float destDist = FlatDist(origin, dest);
        for (float d = 0.35f; d <= maxProbe + 0.001f; d += 0.25f)
        {
            for (int li = 0; li < laterals.Length; li++)
            {
                Vector3 basePos = origin + dir * d + right * laterals[li];
                for (float h = 0.3f; h <= stepUpMaxHeight + 0.001f; h += 0.25f)
                {
                    if (!NavMesh.SamplePosition(basePos + Vector3.up * h, out NavMeshHit hit, 0.7f, NavMesh.AllAreas)) continue;
                    float rise = hit.position.y - origin.y;
                    if (rise < 0.3f || rise > stepUpMaxHeight) continue;
                    if (FlatDist(hit.position, origin) > stepUpProbeDistance + 1.0f) continue;
                    if (FlatDist(hit.position, dest) >= destDist - 0.05f) continue;
                    if (!HasClearLanding(hit.position)) continue;
                    BeginArcAir(hit.position, Mathf.Max(1.0f, rise + 0.45f));
                    return true;
                }
            }
        }
        return false;
    }

    private bool TryVault(Vector3 dest)
    {
        if (agent == null || !agent.isOnNavMesh) return false;
        Vector3 origin = FeetPos;
        Vector3 toDest = dest - origin;
        toDest.y = 0f;
        float dist = toDest.magnitude;
        if (dist < 0.6f) return false;
        Vector3 dir = toDest / dist;

        float probe = Mathf.Min(dist, stepUpProbeDistance + 1.0f);
        if (!Physics.SphereCast(origin + Vector3.up * 0.55f, 0.22f, dir, out RaycastHit hit, probe, losMask, QueryTriggerInteraction.Ignore))
            return false;
        if (hit.collider == null || hit.collider.transform.IsChildOf(transform)) return false;

        float topY = hit.point.y;
        Vector3 topProbe = hit.point + dir * 0.2f + Vector3.up * (stepUpMaxHeight + 0.8f);
        if (Physics.Raycast(topProbe, Vector3.down, out RaycastHit topHit, stepUpMaxHeight + 1.0f, losMask, QueryTriggerInteraction.Ignore))
            topY = topHit.point.y;

        float obstacleHeight = topY - origin.y;
        if (obstacleHeight < 0.25f || obstacleHeight > stepUpMaxHeight) return false;

        float obstacleDist = FlatDist(origin, hit.point);
        if (obstacleDist < 0.2f) return false;

        float landingDist = Mathf.Min(dist, obstacleDist + 1.1f);
        if (!NavMesh.SamplePosition(origin + dir * landingDist, out NavMeshHit navHit, 1.0f, NavMesh.AllAreas)) return false;
        if (Mathf.Abs(navHit.position.y - origin.y) > 1.2f) return false;
        if (FlatDist(navHit.position, dest) >= FlatDist(origin, dest) - 0.05f) return false;
        if (!HasClearLanding(navHit.position)) return false;

        BeginArcAir(navHit.position, Mathf.Max(0.9f, obstacleHeight + 0.45f));
        return true;
    }

    private bool TryGapJump(Vector3 dest)
    {
        if (agent == null || !agent.isOnNavMesh) return false;
        Vector3 origin = FeetPos;
        Vector3 toDest = dest - origin;
        toDest.y = 0f;
        float dist = toDest.magnitude;
        if (dist < 0.8f) return false;
        Vector3 dir = toDest / dist;
        float maxJump = Mathf.Min(gapJumpMaxDistance, dist);

        bool sawGap = false;
        float gapStart = 0f;
        for (float d = 0.4f; d <= maxJump + 0.001f; d += 0.3f)
        {
            Vector3 p = origin + dir * d;
            bool hasGround = Physics.Raycast(p + Vector3.up * 1.0f, Vector3.down, out RaycastHit groundHit, 2.5f, losMask, QueryTriggerInteraction.Ignore);
            bool groundAtHeight = hasGround && groundHit.point.y >= origin.y - 1.0f;
            if (!groundAtHeight && !NavMesh.SamplePosition(p, out _, 0.35f, NavMesh.AllAreas))
            {
                sawGap = true;
                gapStart = d;
                break;
            }
        }
        if (!sawGap) return false;

        float minLanding = Mathf.Min(gapStart + 0.8f, maxJump);
        for (float d = minLanding; d <= maxJump + 0.001f; d += 0.3f)
        {
            if (!NavMesh.SamplePosition(origin + dir * d, out NavMeshHit hit, 0.6f, NavMesh.AllAreas)) continue;
            if (Mathf.Abs(hit.position.y - origin.y) > 1.5f) continue;
            if (FlatDist(hit.position, dest) >= FlatDist(origin, dest) - 0.05f) continue;
            if (!HasClearLanding(hit.position)) continue;
            float jumpDist = FlatDist(origin, hit.position);
            if (jumpDist > gapJumpMaxDistance) continue;
            BeginArcAir(hit.position, Mathf.Max(1.0f, 0.8f + jumpDist * 0.15f));
            return true;
        }
        return false;
    }

    /// <summary>
    /// Jump-pack launch. Numeric model comes from SpaceMarineJumpPack (launchUpSpeed, airGravity,
    /// boostMoveSpeed, energy drain/regen) so the ally never exceeds the Player's own pack.
    /// Requires a walkable, clear NavMesh landing before launching — never fires into void.
    /// </summary>
    private bool TryJumpPackTo(Vector3 dest)
    {
        if (!jumpPackEnabled) return false;
        if (agent == null || !agent.isOnNavMesh) return false;
        if (jumpPackEnergy < jumpPackBaseDrainRate) return false;

        Vector3 origin = FeetPos;
        Vector3 toDest = dest - origin;
        toDest.y = 0f;
        float dist = toDest.magnitude;
        if (dist < 1.5f) return false;

        // Landing = destination projected on the NavMesh, must be clear and inside pack range.
        // NOTE: the previous guard compared the landing distance against dist - 0.25 and so
        // rejected every real jump — the landing IS the destination (measured: jp=0 in both the
        // prototype and the GroundNav A/B). The meaningful guard is min/max pack range.
        //
        // The sample used to be a single 2.0 m sphere with a 0.75 m height band, so a destination
        // on a platform lip / uneven floor was rejected outright and the ally never jumped. The
        // radii now escalate and the band is generous, but the landing is still required to sit
        // on the level the destination asked for (never a table 2 m above the floor).
        Vector3 destNav;
        if (!TrySampleLanding(dest, out destNav)) return false;

        float landingDist = FlatDist(destNav, origin);
        if (landingDist < 1.5f) return false;

        float gravity = Mathf.Abs(jumpPackAirGravity);
        float packAirTime = gravity > 0.01f ? 2f * jumpPackLaunchUpSpeed / gravity : 0f;
        float maxRange = jumpPackBoostMoveSpeed * packAirTime;
        float rise = destNav.y - origin.y;
        // A pack can only gain as much altitude as its launch impulse buys: v0^2 / 2g.
        float maxRise = gravity > 0.01f
            ? Mathf.Max(2f, (jumpPackLaunchUpSpeed * jumpPackLaunchUpSpeed) / (2f * gravity))
            : 6f;
        if (rise > maxRise + 0.5f) return false;

        // Too far for one burn: hop toward the destination instead of refusing. The old guard
        // (`landingDist > maxRange * 0.9`) rejected the whole jump, so a long cross-island gap was
        // never attempted at all (measured: jumpPackUses = 0 on the whole map).
        if (landingDist > maxRange * 0.9f)
        {
            Vector3 hopDir = toDest / Mathf.Max(0.001f, dist);
            float hopDist = Mathf.Min(landingDist * 0.85f, maxRange * 0.8f);
            Vector3 hopProbe = origin + hopDir * hopDist;
            Vector3 hopNav;
            if (!TrySampleLanding(hopProbe, out hopNav)) return false;
            float hopRise = hopNav.y - origin.y;
            if (hopRise > maxRise + 0.5f) return false;
            if (FlatDist(hopNav, origin) < 1.5f) return false;
            if (!HasClearLanding(hopNav)) return false;
            BeginJumpPack(hopNav);
            return true;
        }

        if (!HasClearLanding(destNav)) return false;

        BeginJumpPack(destNav);
        return true;
    }

    /// <summary>
    /// NavMesh landing sample with escalating radii. Keeps the landing on the destination's own
    /// level band (never a table/roof island metres above) but tolerates uneven floors.
    /// </summary>
    private bool TrySampleLanding(Vector3 dest, out Vector3 nav)
    {
        nav = Vector3.zero;
        float[] radii = { 2f, 4f, 8f, 12f };
        float[] bands = { 0.75f, 1.5f, 2.5f, 3.5f };
        for (int i = 0; i < radii.Length; i++)
        {
            if (!NavMesh.SamplePosition(dest, out NavMeshHit hit, radii[i], NavMesh.AllAreas)) continue;
            if (Mathf.Abs(hit.position.y - dest.y) > bands[i]) continue;
            nav = hit.position;
            return true;
        }
        return false;
    }

    private void BeginJumpPack(Vector3 targetNav)
    {
        state = State.Air;
        airKind = AirKind.JumpPack;
        airTargetNav = targetNav;
        airStart = transform.position;
        airStartTime = Time.time;
        airTimeoutAt = Time.time + airTimeout;
        airDuration = 0f;
        airArc = 0f;

        Vector3 dir = targetNav - FeetPos;
        dir.y = 0f;
        // Horizontal speed is solved from the ballistic air time so the pack actually lands on
        // the target. Using the raw boost speed made the ally travel ~18 m sideways in 1.4 s and
        // overshoot the platform (measured from the numeric model: v0=14, g=-20 -> t=1.4 s,
        // 16 m/s * 1.4 s = 22 m vs a 2 m gap). jumpPackBoostMoveSpeed is the cap.
        float gravity = Mathf.Abs(jumpPackAirGravity);
        float rise = targetNav.y - FeetPos.y;
        float airTime = 1f;
        if (gravity > 0.01f)
        {
            float disc = jumpPackLaunchUpSpeed * jumpPackLaunchUpSpeed - 2f * gravity * rise;
            if (disc < 0f) disc = 0f;
            airTime = (jumpPackLaunchUpSpeed + Mathf.Sqrt(disc)) / gravity;
        }
        float flatDist = dir.magnitude;
        float horizSpeed = airTime > 0.05f ? Mathf.Clamp(flatDist / airTime, 0.5f, jumpPackBoostMoveSpeed)
                                           : jumpPackBoostMoveSpeed;

        SetMove(dir.sqrMagnitude > 0.0001f ? dir : transform.forward, horizSpeed);

        airVelocity = moveDir * horizSpeed;
        airVelocity.y = jumpPackLaunchUpSpeed;

        jumpPackEnergy = Mathf.Max(0f, jumpPackEnergy - jumpPackBaseDrainRate);
        jumpPackRegenAt = Time.time + jumpPackRegenDelay;
        jumpPackUses++;
        nextAirTime = Time.time + jumpPackCooldown;
        DisableAgentForAir();
        OnJumpPack?.Invoke();
    }

    private void BeginArcAir(Vector3 targetNav, float arcHeight)
    {
        state = State.Air;
        airKind = AirKind.Arc;
        airTargetNav = targetNav;
        airStart = transform.position;
        Vector3 targetTransform = targetNav;
        targetTransform.y += BaseOffset;
        airDuration = Mathf.Clamp(Vector3.Distance(airStart, targetTransform) / 6f, 0.3f, 1.2f);
        airArc = Mathf.Max(0.9f, arcHeight);
        airStartTime = Time.time;
        airTimeoutAt = Time.time + airTimeout;
        airJumps++;
        nextAirTime = Time.time + jumpPackCooldown;
        DisableAgentForAir();
    }

    private void DisableAgentForAir()
    {
        if (agent == null) return;
        if (agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.ResetPath();
        }
        agent.enabled = false;
        footstepAccum = 0f;
        hasLastFootPos = false;
    }

    private void TickAir(float dt)
    {
        if (airKind == AirKind.Arc)
        {
            float elapsed = Time.time - airStartTime;
            if (elapsed >= airDuration || Time.time >= airTimeoutAt)
            {
                FinishAir();
                return;
            }

            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, airDuration));
            Vector3 targetTransform = airTargetNav;
            targetTransform.y += BaseOffset;
            Vector3 pos = Vector3.Lerp(airStart, targetTransform, t);
            pos.y = Mathf.Lerp(airStart.y, targetTransform.y, t) + Mathf.Sin(t * Mathf.PI) * airArc;
            transform.position = pos;
            return;
        }

        // JumpPack: real vertical integration with the SpaceMarineJumpPack gravity constant.
        airVelocity.y += jumpPackAirGravity * dt;
        Vector3 flatTo = airTargetNav - FeetPos;
        flatTo.y = 0f;
        Vector3 horiz = flatTo.sqrMagnitude > 0.0001f ? flatTo.normalized * moveSpeed : Vector3.zero;
        airVelocity.x = horiz.x;
        airVelocity.z = horiz.z;

        Vector3 next = transform.position + airVelocity * dt;
        float floorY = airTargetNav.y + BaseOffset;
        bool descending = airVelocity.y <= 0f;
        bool belowFloor = next.y <= floorY;
        if ((descending && belowFloor) || Time.time >= airTimeoutAt)
        {
            Vector3 snapped = new Vector3(next.x, floorY, next.z);
            transform.position = snapped;
            FinishAir();
            return;
        }
        transform.position = next;
    }

    private void FinishAir()
    {
        airKind = AirKind.None;
        moveDir = Vector3.zero;
        moveSpeed = 0f;

        // Re-project the landing on the NavMesh (the arc can overshoot a moving target).
        Vector3 land = airTargetNav;
        if (NavMesh.SamplePosition(airTargetNav, out NavMeshHit hit, 1.5f, NavMesh.AllAreas))
        {
            land = hit.position;
        }
        LandAt(land);
    }

    /// <summary>
    /// Single landing path for Air/Zip: snap the transform to the sampled NavMesh (transform space),
    /// re-enable the agent, then hand the position to the squad's unified warp authority so the
    /// landing is tagged WarpReason.Landing and can never spoof the far-distance warp counter.
    /// </summary>
    private void LandAt(Vector3 navPos)
    {
        state = State.Warp;
        Vector3 transformPos = navPos;
        transformPos.y += BaseOffset;
        transform.position = transformPos;

        if (agent != null)
        {
            agent.enabled = true;
            bool warped = warpToNav != null && warpToNav(navPos);
            if (warped || agent.isOnNavMesh)
            {
                agent.isStopped = false;
            }
        }

        state = State.Ground;
        zipRouteCommitted = false;
        hasDestination = false;
        footstepAccum = 0f;
        hasLastFootPos = false;
        landEvents++;
        OnLand?.Invoke();
    }

    // ---------------------------------------------------------------------
    // Guards
    // ---------------------------------------------------------------------

    /// <summary>Landing clearance guard: capsule must fit (no obstacle, head room) at the landing.</summary>
    private bool HasClearLanding(Vector3 landing)
    {
        float radius = 0.45f;
        if (Physics.CheckSphere(landing + Vector3.up * (radius + 0.1f), radius, losMask, QueryTriggerInteraction.Ignore))
            return false;

        float height = agent != null ? Mathf.Max(1f, agent.height) : 1.8f;
        Vector3 feet = landing + Vector3.up * (radius + 0.15f);
        Vector3 head = landing + Vector3.up * (height - radius - 0.1f);
        return !Physics.CheckCapsule(feet, head, radius * 0.85f, losMask, QueryTriggerInteraction.Ignore);
    }

    private static float FlatDist(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }
}
