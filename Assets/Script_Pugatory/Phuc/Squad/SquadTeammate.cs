using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// One AI teammate: NavMesh formation follow with hysteresis, anti-shove spacing, table/prop weapon pickup,
/// idle wander around stationary Player, command state, ranged/melee combat, and L4D2 warp with safe fallback.
/// </summary>
public partial class SquadTeammate : MonoBehaviour
{
    // Tuning loaded from SquadConfig (Resources/SquadConfig) in Init; defaults match code baseline.
    private float rangedMeleeThreshold = 8f;
    private float maxRangedRange = 24f;
    private float warpTriggerDistance = 30f;
    private float maxHealth = 100f;
    private float meleeDamage = 12f;
    private float rangedDamage = 6f;
    private float meleeCooldown = 0.8f;
    private float rangedCooldown = 0.35f;

    // Follow hysteresis
    private float followActivationDistance = 1.5f;
    private float followDeadzone = 0.6f;
    private float followReactionDelay = 0.35f;
    private float destinationRepathThreshold = 0.25f;

    // Spacing & braking
    private float separationRadius = 0.9f;
    private float playerSeparationRadius = 1.5f;
    private float arrivalBrakeDistance = 2.0f;
    private float arrivalMinSpeedFactor = 0.35f;
    private bool useObstacleAvoidance = true;
    private float allySpeed = 4.2f;
    private float allyAngularSpeed = 540f;
    private float allyStoppingDistance = 0.5f;

    // Pickup
    private float pickupDetectRadius = 12f;
    private float pickupScanInterval = 0.8f;
    private float pickupNavSampleRadius = 2.5f;
    private float pickupNavSampleExpandedRadius = 5f;
    private float pickupReachHeight = 2.0f;
    private float pickupReachRadius = 1.6f;
    private float pickupLineOfSightHeight = 1.0f;
    private bool pickupOnlyWhenUnarmed = false;

    // Wander
    private bool idleWanderEnabled = true;
    private float playerIdleDelay = 2.5f;
    private float playerMoveEpsilon = 0.05f;
    private float wanderMinRadius = 2.5f;
    private float wanderMaxRadius = 6f;
    private float wanderIntervalMin = 2.5f;
    private float wanderIntervalMax = 5.5f;
    private float wanderNavSampleRadius = 2f;
    private float wanderLosCheckHeight = 1.2f;
    private bool wanderRequireLos = true;
    private float wanderMoveTimeout = 8f;
    private float wanderAvoidPlayerRadius = 2.0f;

    // Yield / step-back when the Player walks toward us
    private bool enablePlayerYield = true;
    private float playerYieldRadius = 1.8f;
    private float playerYieldExitRadius = 2.8f;
    private float playerYieldStepDistance = 1.8f;
    private float playerYieldApproachDot = 0.35f;
    private float playerYieldSpeedMultiplier = 1.15f;

    // Polish Warp & Combat Avoidance
    private float combatAllyAvoidRadius = 1.2f;
    private float combatAllyAvoidWeight = 2.5f;
    private float combatEnemyAvoidRadius = 1.6f;
    private float combatEnemyAvoidWeight = 2.0f;
    private float combatManeuverSmoothing = 8f;

    // Catch-up sprint when the Player pulls far ahead
    private bool catchUpEnabled = true;
    private float catchUpActivationDistance = 8f;
    private float catchUpReleaseDistance = 5f;
    private float catchUpSpeedMultiplier = 1.6f;
    private float catchUpRampTime = 0.6f;

    private int pickupLosMask = ~0;

    // ---- Phase 3 orders (FR-01 scatter hunt, FR-04..FR-08 formation/defense/move orders) ----
    private float scatterFlankRadius = 12f;
    private float squareDefenseRadius = 2.6f;
    private float frontlineDefenseDistance = 4f;
    private float frontlineSpacing = 1.8f;
    private float combatEngagementRadiusOrdered = 55f;
    private float formationRadius = 2.8f;
    private Vector3 orderAnchor;
    private bool hasOrderAnchor;
    private bool orderAnchorFromPoint;
    private int orderAnchorVersion;
    private bool atOrderPost;

    // ---- Phase 3 fix pass: anti-ping-pong (deadzone / cooldown / damping) ----
    // Locked defaults per pre-flight decision 4: 0.25 m deadzone, 0.35 s cooldown, 0.5 damping.
    private float separationDeadzone = 0.25f;
    private float separationCooldown = 0.35f;
    private float separationDamping = 0.5f;
    private Vector3 separationPush;
    private bool hasSeparationPush;
    private float nextSeparationPushTime;
    private Vector3 lockedRingSlot;
    private Vector3 lockedRingAnchor;
    private bool hasLockedRingSlot;
    private Vector3 scatterPointCache;
    private int scatterCacheTargetId;
    private bool scatterCacheLatch;
    private float scatterCacheUntil;

    // Order-transit stall telemetry for the point-anchored recovery warp (Failure 2 escape hatch).
    private Vector3 lastOrderPos;
    private bool hasLastOrderPos;
    private float lastOrderSampleTime;
    private bool orderMakingProgress;
    private float orderStallTime;
    private float nextOrderRecoveryWarpTime;
    private int orderRecoveryWarpCount;
    private int orderRecoveryBudgetResets;
    private int orderRecoveryWarpTotal;
    private int orderRecoveryBudgetResetTotal;
    private float nextOrderRepathTime;
    private float nextReseatTime;

    /// <summary>Recovery warps spent on the CURRENT point-anchored transit (reset when the order
    /// changes or the ally actually reaches its post).</summary>
    public int OrderRecoveryWarpCount => orderRecoveryWarpCount;
    /// <summary>How many times the recovery budget was cleared (new order or arrival).</summary>
    public int OrderRecoveryBudgetResets => orderRecoveryBudgetResets;
    /// <summary>Session-lifetime total of recovery warps (never cleared by order change or arrival),
    /// so evidence runs can still report the count after the per-episode counter resets on arrival.</summary>
    public int OrderRecoveryWarpTotal => orderRecoveryWarpTotal;
    /// <summary>Session-lifetime total of recovery-budget refunds (episode resets + cooldown refunds).</summary>
    public int OrderRecoveryBudgetResetTotal => orderRecoveryBudgetResetTotal;
    /// <summary>Seconds the ally has been unable to make progress on the current point order.</summary>
    public float OrderStallTime => orderStallTime;

    private static readonly System.Collections.Generic.HashSet<int> s_claimedPickupIds = new System.Collections.Generic.HashSet<int>();
    private static readonly float[] WarpRadii = { 6f, 12f, 20f };
    private int squadIndex = 1;
    private string displayName = "ALLY_1";

    // Net-displacement progress window. Measured bug: an ally jittering against an island rim
    // keeps agent.velocity oscillating (0.1..3.2 m/s) while its NET displacement is zero, so a
    // per-frame "moved / deltaTime" test reset the stall clock forever and the recovery warp
    // never fired. Progress is therefore judged on net displacement over this window.
    private const float OrderProgressWindow = 0.5f;
    private const float OrderProgressMinDisplacement = 0.35f;

    /// <summary>
    /// Why a warp happened. Every warp goes through TryWarp with an explicit reason so a landing
    /// warp (zip exit / jump land) or a fallback warp can NEVER be counted as a distance-threshold
    /// warp. warpTriggerDistance only ever applies to WarpReason.Threshold.
    /// </summary>
    public enum WarpReason
    {
        Threshold,
        Fallback,
        Landing
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPickupClaims()
    {
        s_claimedPickupIds.Clear();
    }

    public static void ReleasePickupClaim(GameObject weapon)
    {
        if (weapon != null) s_claimedPickupIds.Remove(weapon.GetInstanceID());
    }

    private bool TryClaimPickup(GameObject weapon)
    {
        if (weapon == null) return false;
        int id = weapon.GetInstanceID();
        if (s_claimedPickupIds.Contains(id)) return false;
        s_claimedPickupIds.Add(id);
        return true;
    }

    private void ReleaseOwnPickupClaim()
    {
        if (pickupTarget != null) s_claimedPickupIds.Remove(pickupTarget.GetInstanceID());
    }

    private SquadManager manager;
    private NavMeshAgent agent;
    private SquadFlowMotor flowMotor;
    private Renderer bodyRenderer;
    private Vector3 slotOffset;
    private Vector3 lastValidNavMeshPos;
    private bool hasValidNavMeshPos;

    private SquadCommand command = SquadCommand.Follow;
    private bool isSelected;
    private bool isDead;
    private float health = 100f;
    private GameObject heldWeapon;
    private float lastWarpWarningTime;

    // Follow state
    private Vector3 followAnchor;
    private bool hasFollowAnchor;
    private bool isChasing;
    private float reactionTimer = -1f;
    private Vector3 lastDestination;
    private bool hasDestination;

    // Wander state
    private Vector3 lastPlayerPos;
    private bool hasLastPlayerPos;
    private float playerIdleTimer;
    private bool isWandering;
    private float wanderWaitUntil;
    private float wanderRestUntil;
    private float wanderTimeoutAt;

    // Yield / catch-up state
    private bool isYielding;
    private float yieldHoldUntil;
    private bool catchUpActive;
    private float catchUpBlend;

    // Pickup state
    private GameObject pickupTarget;
    private Vector3 pickupDestination;
    private float nextPickupScanTime;
    private float pickupDeadline;

    public bool IsDead => isDead;
    public bool HasWeapon => heldWeapon != null;
    public GameObject HeldWeapon => heldWeapon;
    public SquadCommand CurrentCommand => command;
    public float Health => health;
    /// <summary>Phase 4 overhead HUD: max health of this ally (no HealthSystem edit needed).</summary>
    public float MaxHealth => maxHealth;
    /// <summary>Phase 4 overhead HUD: 1-based squad order (#1..#4), stable for the session.</summary>
    public int SquadIndex => squadIndex;
    public void SetSquadIndex(int index) { squadIndex = index; }
    /// <summary>Phase 4 overhead HUD: the ally's display name (assigned once at spawn).</summary>
    public string DisplayName => displayName;
    public void SetDisplayName(string value) { displayName = string.IsNullOrEmpty(value) ? ("ALLY_" + squadIndex) : value; }
    /// <summary>
    /// Phase 4 path preview: the point this ally is currently walking to. Reads the flow motor's
    /// destination when it is active (it mirrors the real destination every frame), otherwise the
    /// NavMeshAgent's own destination. Returns false when the ally has no live target.
    /// </summary>
    public bool TryGetPathTarget(out Vector3 target)
    {
        if (flowMotor != null && flowMotor.Active && flowMotor.HasDestination)
        {
            target = flowMotor.Destination;
            return true;
        }
        if (agent != null && agent.enabled && agent.isOnNavMesh && agent.hasPath)
        {
            target = agent.destination;
            return true;
        }
        target = transform.position;
        return false;
    }
    public bool IsWandering => isWandering;
    public bool IsChasing => isChasing;
    public bool IsPickingUp => pickupTarget != null;
    public bool IsReactionPending => reactionTimer >= 0f;
    public bool IsYielding => isYielding;
    public bool IsCatchUpSprinting => catchUpActive;
    public float CatchUpBlend => catchUpBlend;
    public float CurrentSpeedSetting => agent != null ? agent.speed : allySpeed;
    public Vector3 FollowAnchor => followAnchor;
    public bool IsAtOrderPost => atOrderPost;

    /// <summary>
    /// FR-04..FR-08: the five Phase 3 commands that pin the teammate to a formation post instead
    /// of free-roaming. While one of these is active the ally still fires (and still obeys the
    /// Ambush Gate) but never detaches to chase.
    /// </summary>
    public bool IsOrderedFormation
    {
        get
        {
            return command == SquadCommand.Rally || command == SquadCommand.FormationAttack ||
                   command == SquadCommand.DefenseSquare || command == SquadCommand.DefenseFrontline ||
                   command == SquadCommand.MoveToArea;
        }
    }

    /// <summary>
    /// Decision H: only the three combat formations unlock the extended 55 m leash. Rally and
    /// MoveToArea are transit orders and keep the default 38 m scatter leash.
    /// </summary>
    public bool HasExtendedLeash
    {
        get
        {
            return command == SquadCommand.FormationAttack || command == SquadCommand.DefenseSquare ||
                   command == SquadCommand.DefenseFrontline;
        }
    }

    /// <summary>
    /// Phase 3 fix pass (Failure 2): true while the ally is marching to an order anchored on a
    /// DesignatedPoint (Rally with an active ping, MoveToArea, DefenseSquare on a ping). Those
    /// orders are POINT-anchored, not Player-anchored, so Player-proximity gating must never pull
    /// them back: the far-warp, the fallback warp and the follow re-anchor are all suppressed while
    /// this is true and the ally is not stalled. Rally WITHOUT a ping anchors on the Player and
    /// therefore returns false (it keeps every Player-relative guard).
    /// </summary>
    public bool IsPointAnchoredOrder
    {
        get
        {
            if (!IsOrderedFormation) return false;
            if (!hasOrderAnchor || !orderAnchorFromPoint) return false;
            return command == SquadCommand.MoveToArea ||
                   command == SquadCommand.Rally ||
                   command == SquadCommand.DefenseSquare;
        }
    }

    public void Init(SquadManager owner, Vector3 formationOffset)
    {
        manager = owner;
        slotOffset = formationOffset;
        SquadConfig cfg = SquadConfig.Active;
        rangedMeleeThreshold = Mathf.Max(0f, cfg.rangedMeleeThreshold);
        maxRangedRange = Mathf.Max(0.1f, cfg.maxRangedRange);
        warpTriggerDistance = Mathf.Max(1f, cfg.warpTriggerDistance);
        maxHealth = Mathf.Max(1f, cfg.maxHealth);
        health = maxHealth;
        meleeDamage = cfg.meleeDamage;
        rangedDamage = cfg.rangedDamage;
        meleeCooldown = cfg.meleeCooldown;
        rangedCooldown = cfg.rangedCooldown;

        followActivationDistance = Mathf.Max(0f, cfg.followActivationDistance);
        followDeadzone = Mathf.Max(0f, cfg.followDeadzone);
        followReactionDelay = Mathf.Max(0f, cfg.followReactionDelay);
        destinationRepathThreshold = Mathf.Max(0.01f, cfg.destinationRepathThreshold);

        separationRadius = Mathf.Max(0f, cfg.separationRadius);
        playerSeparationRadius = Mathf.Max(0f, cfg.playerSeparationRadius);

        // Bubble unification (Phase 1, decision G): the conflicting clamp branch is neutralised.
        // The asset now carries consistent values (playerSeparationRadius 2.0 vs formationRadius
        // 2.8), so the Player bubble no longer fights the formation ring. Both legacy config
        // fields (unifyPlayerBubble / playerBubbleMaxFraction) stay in SquadConfig for
        // backwards-compatible asset loading and are intentionally unused here.
        // playerSeparationRadius is taken as authored.

        arrivalBrakeDistance = Mathf.Max(0.01f, cfg.arrivalBrakeDistance);
        arrivalMinSpeedFactor = Mathf.Clamp(cfg.arrivalMinSpeedFactor, 0.05f, 1f);
        useObstacleAvoidance = cfg.useObstacleAvoidance;
        allySpeed = Mathf.Max(0.1f, cfg.allySpeed);
        allyAngularSpeed = Mathf.Max(0f, cfg.allyAngularSpeed);
        allyStoppingDistance = Mathf.Max(0f, cfg.allyStoppingDistance);

        combatAllyAvoidRadius = Mathf.Max(0.1f, cfg.combatAllyAvoidRadius);
        combatAllyAvoidWeight = Mathf.Max(0f, cfg.combatAllyAvoidWeight);
        combatEnemyAvoidRadius = Mathf.Max(0.1f, cfg.combatEnemyAvoidRadius);
        combatEnemyAvoidWeight = Mathf.Max(0f, cfg.combatEnemyAvoidWeight);
        combatManeuverSmoothing = Mathf.Max(0.5f, cfg.combatManeuverSmoothing);
        pickupScanInterval = Mathf.Max(0.1f, cfg.pickupScanInterval);
        pickupNavSampleRadius = Mathf.Max(0.1f, cfg.pickupNavSampleRadius);
        pickupNavSampleExpandedRadius = Mathf.Max(pickupNavSampleRadius, cfg.pickupNavSampleExpandedRadius);
        pickupReachHeight = Mathf.Max(0f, cfg.pickupReachHeight);
        pickupReachRadius = Mathf.Max(0.1f, cfg.pickupReachRadius);
        pickupLineOfSightHeight = cfg.pickupLineOfSightHeight;
        pickupOnlyWhenUnarmed = cfg.pickupOnlyWhenUnarmed;

        idleWanderEnabled = cfg.idleWanderEnabled;
        playerIdleDelay = Mathf.Max(0f, cfg.playerIdleDelay);
        playerMoveEpsilon = Mathf.Max(0f, cfg.playerMoveEpsilon);
        wanderMinRadius = Mathf.Max(0f, cfg.wanderMinRadius);
        wanderMaxRadius = Mathf.Max(wanderMinRadius, cfg.wanderMaxRadius);
        wanderIntervalMin = Mathf.Max(0f, cfg.wanderIntervalMin);
        wanderIntervalMax = Mathf.Max(wanderIntervalMin, cfg.wanderIntervalMax);
        wanderNavSampleRadius = Mathf.Max(0.1f, cfg.wanderNavSampleRadius);
        wanderLosCheckHeight = cfg.wanderLosCheckHeight;
        wanderRequireLos = cfg.wanderRequireLos;
        wanderMoveTimeout = Mathf.Max(0.5f, cfg.wanderMoveTimeout);
        wanderAvoidPlayerRadius = Mathf.Max(0f, cfg.wanderAvoidPlayerRadius);

        enablePlayerYield = cfg.enablePlayerYield;
        playerYieldRadius = Mathf.Max(0f, cfg.playerYieldRadius);
        playerYieldExitRadius = Mathf.Max(playerYieldRadius, cfg.playerYieldExitRadius);
        playerYieldStepDistance = Mathf.Max(0.1f, cfg.playerYieldStepDistance);
        playerYieldApproachDot = Mathf.Clamp01(cfg.playerYieldApproachDot);
        playerYieldSpeedMultiplier = Mathf.Max(1f, cfg.playerYieldSpeedMultiplier);
        yieldCombatSuppress = cfg.yieldCombatSuppress;
        yieldBlockDistance = Mathf.Max(0.1f, cfg.yieldBlockDistance);
        yieldContactRadius = Mathf.Max(0.1f, cfg.yieldContactRadius);

        catchUpEnabled = cfg.catchUpEnabled;
        catchUpActivationDistance = Mathf.Max(0f, cfg.catchUpActivationDistance);
        catchUpReleaseDistance = Mathf.Clamp(cfg.catchUpReleaseDistance, 0f, catchUpActivationDistance);
        catchUpSpeedMultiplier = Mathf.Max(1f, cfg.catchUpSpeedMultiplier);
        catchUpRampTime = Mathf.Max(0.01f, cfg.catchUpRampTime);

        scatterFlankRadius = Mathf.Max(0f, cfg.scatterFlankRadius);
        squareDefenseRadius = Mathf.Max(0.5f, cfg.squareDefenseRadius);
        frontlineDefenseDistance = Mathf.Max(0.5f, cfg.frontlineDefenseDistance);
        frontlineSpacing = Mathf.Max(0.2f, cfg.frontlineSpacing);
        combatEngagementRadiusOrdered = Mathf.Max(1f, cfg.combatEngagementRadiusOrdered);
        formationRadius = Mathf.Max(0.5f, cfg.formationRadius);

        int allyLayer = LayerMask.NameToLayer("Ally");
        int playerLayer = LayerMask.NameToLayer("Player");
        int weaponLayer = LayerMask.NameToLayer("Weapon");
        int ignore = 0;
        if (allyLayer >= 0) ignore |= 1 << allyLayer;
        if (playerLayer >= 0) ignore |= 1 << playerLayer;
        if (weaponLayer >= 0) ignore |= 1 << weaponLayer;
        pickupLosMask = ~ignore;

        agent = GetComponent<NavMeshAgent>();
        bodyRenderer = GetComponentInChildren<Renderer>();
        if (agent != null)
        {
            agent.angularSpeed = allyAngularSpeed;
            agent.stoppingDistance = allyStoppingDistance;
            agent.obstacleAvoidanceType = useObstacleAvoidance
                ? ObstacleAvoidanceType.GoodQualityObstacleAvoidance
                : ObstacleAvoidanceType.NoObstacleAvoidance;
            agent.avoidancePriority = 30 + Mathf.Abs(GetInstanceID() % 30);
        }

        // Phase 2 flow motor (behind useFlowMotor, default OFF = Phase 1 NavMeshAgent behaviour).
        flowMotor = GetComponent<SquadFlowMotor>();
        if (flowMotor == null) flowMotor = gameObject.AddComponent<SquadFlowMotor>();
        flowMotor.Init(cfg, agent, FlowMotorWarpAuthority);
        if (flowMotor.Active)
        {
            flowMotor.OnFootstep += PlayFootstep;
            flowMotor.OnLand += PlayLanding;
            flowMotor.OnJumpPack += PlayFlowJumpPack;
            flowMotor.OnZip += PlayFlowZip;
        }

        // IRON STORM subsystems (ambush/strafe, mobility/ledge-drop, lane detour).
        InitIronStormCombat(cfg);
        InitIronStormTraversal(cfg);
        InitIronStormDetour(cfg);
        InitPhase5(cfg);
        EnsureHeadNode();
        ApplyAgentTuning();
        ApplyAgentSpeed();

        if (agent != null && agent.isOnNavMesh)
        {
            lastValidNavMeshPos = SelfNavPos;
            hasValidNavMeshPos = true;
        }
        lastFootstepPos = transform.position;
        hasLastFootstepPos = true;
        footstepAccum = 0f;
        if (manager != null && manager.PlayerTransform != null)
        {
            followAnchor = manager.PlayerTransform.position;
            hasFollowAnchor = true;
            lastPlayerPos = followAnchor;
            hasLastPlayerPos = true;
        }
        nextPickupScanTime = Time.time + Random.Range(0f, pickupScanInterval);
    }

    public void SetHeldWeapon(GameObject weapon)
    {
        heldWeapon = weapon;
    }

    public GameObject DetachWeaponForDrop()
    {
        GameObject w = heldWeapon;
        heldWeapon = null;
        return w;
    }

    public void SetSelected(bool selected)
    {
        isSelected = selected;
        if (bodyRenderer != null)
        {
            Color c = selected ? new Color(0.25f, 0.75f, 1f) : Color.white;
            bodyRenderer.material.color = c;
        }
    }

    public void ExecuteCommand(SquadCommand newCommand)
    {
        if (isDead) return;
        StopWandering();
        ClearPickupTarget();
        reactionTimer = -1f;
        isChasing = false;
        atOrderPost = false;
        // Phase 5: any new order cancels an in-flight rescue (timeout/cancel contract), and the
        // Rescue order itself starts a fresh recall episode.
        if (newCommand != SquadCommand.RescuePlayer && rescueActive)
        {
            rescueActive = false;
        }
        if (newCommand == SquadCommand.RescuePlayer)
        {
            BeginRescue();
        }
        // Phase 3 fix pass: a new order invalidates the ring slot lock and the transit stall clock.
        hasLockedRingSlot = false;
        ResetOrderStall();
        // Non-attack recall (Follow / HoldPosition) must immediately end the detached combat
        // state so the teammate re-anchors to the Player formation on the very next tick.
        // An explicit Attack order re-arms the Ambush Gate unlock instead.
        if (newCommand != SquadCommand.Attack)
        {
            ClearCombatEngagement();
            if (agent != null) agent.updateRotation = true;
        }
        else
        {
            ambushLocked = false;
            ambushUnlocked = true;
        }
        if (manager != null && manager.PlayerTransform != null)
        {
            followAnchor = manager.PlayerTransform.position;
            hasFollowAnchor = true;
        }
        command = newCommand;
        ResolveOrderAnchor(newCommand);
        if ((command == SquadCommand.HoldPosition || command == SquadCommand.Follow) && agent != null && agent.isOnNavMesh)
        {
            StopAgent();
        }
    }

    /// <summary>
    /// FR-04/FR-06/FR-08 anchor resolution: Rally and MoveToArea honour a live DesignatedPoint,
    /// every other order anchors on the Player. When Rally/MoveToArea run without a point, Rally
    /// falls back to the Player (SRS CMD-02) while MoveToArea is rejected by SquadManager before
    /// it ever reaches here.
    /// </summary>
    private void ResolveOrderAnchor(SquadCommand order)
    {
        bool wantsPoint = order == SquadCommand.MoveToArea ||
                          order == SquadCommand.Rally ||
                          order == SquadCommand.DefenseSquare;

        if (wantsPoint && SquadManager.HasDesignatedPoint)
        {
            orderAnchor = SquadManager.DesignatedPoint;
            hasOrderAnchor = true;
            orderAnchorFromPoint = true;
            orderAnchorVersion = SquadManager.DesignatedPointVersion;
            return;
        }

        Transform player = manager != null ? manager.PlayerTransform : null;
        orderAnchorFromPoint = false;
        orderAnchorVersion = SquadManager.DesignatedPointVersion;
        if (player != null)
        {
            orderAnchor = player.position;
            hasOrderAnchor = true;
        }
        else
        {
            hasOrderAnchor = false;
        }
    }

    public void TakeDamage(float amount)
    {
        if (isDead || amount <= 0f) return;
        health -= amount;
        if (health <= 0f) Die();
    }

    private void Die()
    {
        isDead = true;
        ClearPickupTarget();
        if (heldWeapon != null)
        {
            SquadWeaponInteract.DropWeapon(this, Vector3.up * 1.5f, false);
        }
        if (bodyRenderer != null) bodyRenderer.enabled = false;
        Collider col = GetComponent<Collider>();
        if (col != null) col.enabled = false;
        if (agent != null && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.ResetPath();
        }
        if (agent != null) agent.enabled = false;
        SquadManager.Unregister(this);
    }

    private void OnDestroy()
    {
        ClearPickupTarget();
        if (heldWeapon != null) SquadWeaponInteract.MarkSquadDropped(heldWeapon);
    }

    /// <summary>
    /// Phase 2 A/B seam (prototype only): re-read SquadConfig into the flow motor at runtime so
    /// the 1-NPC prototype can toggle useFlowMotor without editing the shipped asset.
    /// Unsubscribes before re-subscribing so repeated calls never double-fire audio events.
    /// </summary>
    public void RefreshFlowMotor()
    {
        if (flowMotor == null) return;

        flowMotor.OnFootstep -= PlayFootstep;
        flowMotor.OnLand -= PlayLanding;
        flowMotor.OnJumpPack -= PlayFlowJumpPack;
        flowMotor.OnZip -= PlayFlowZip;

        SquadConfig cfg = SquadConfig.Active;
        flowMotor.Init(cfg, agent, FlowMotorWarpAuthority);
        if (flowMotor.Active)
        {
            flowMotor.OnFootstep += PlayFootstep;
            flowMotor.OnLand += PlayLanding;
            flowMotor.OnJumpPack += PlayFlowJumpPack;
            flowMotor.OnZip += PlayFlowZip;
        }
    }

    private void Update()
    {
        if (isDead) return;
        if (agent == null) return;

        bool motorActive = flowMotor != null && flowMotor.Active;

        // Air/Zip: the motor owns transform.position and the agent is disabled, so none of the
        // Phase 1 follow/combat/traversal logic may run (it would fight the motor for the rig).
        if (motorActive && flowMotor.CurrentState != SquadFlowMotor.State.Ground)
        {
            flowMotor.Tick(Time.deltaTime);
            TickHeadGaze();
            return;
        }

        TickPhase1Update();

        if (motorActive) flowMotor.Tick(Time.deltaTime);
    }

    private void TickPhase1Update()
    {
        // Footsteps run on every mode (follow/combat/hold/yield) so the cadence always tracks
        // real movement and goes silent when stopped, jumping, ledge-dropping or freshly warped.
        // When the flow motor is active IT owns the cadence (OnFootstep event) — no double count.
        if (flowMotor == null || !flowMotor.Active) TickFootsteps();
        // Phase 5: head gaze is a pure presentation tick and runs in every mode.
        TickHeadGaze();

        // Ledge drop owns the transform while active; the agent is disabled during the drop.
        if (isLedgeDropping)
        {
            TickLedgeDrop();
            return;
        }

        // Jump owns the transform while active; the agent is disabled during the jump.
        if (isJumping)
        {
            TickJump();
            return;
        }

        if (agent.isOnNavMesh)
        {
            lastValidNavMeshPos = SelfNavPos;
            hasValidNavMeshPos = true;
        }

        // Yield keeps the highest priority across every mode (combat, hold, follow).
        if (enablePlayerYield && manager != null && manager.PlayerTransform != null &&
            TickYield(manager.PlayerTransform, manager.PlayerTransform.position))
        {
            return;
        }

        if (command == SquadCommand.Attack)
        {
            TickAttack();
            return;
        }

        // Phase 3 orders (FR-04..FR-08) pin the ally to a formation post.
        if (IsOrderedFormation)
        {
            TickOrderedUpdate();
            return;
        }

        // Phase 5 "Gọi giúp đỡ": high-priority recall/escort that overrides posts and scatter.
        if (command == SquadCommand.RescuePlayer)
        {
            TickRescue();
            return;
        }

        // Auto-spot: an enemy inside the Player's awareness leash switches us to combat.
        if (TickAutoSpot()) return;

        // Non-combat path: clear any combat flags left over from the previous frame so
        // observers (and the unarmed rule) never read a stale strafe/LOS state.
        isStrafing = false;
        hasAttackLos = false;
        TickMovement();
    }

    private void TickMovement()
    {
        if (manager == null) return;
        manager.ResolvePlayer();
        Transform player = manager.PlayerTransform;
        if (player == null) return;

        Vector3 playerPos = player.position;

        // Yield / step-back is handled once per frame in Update() (highest priority across every
        // mode). TickMovement can also be reached from the combat fallbacks, so it must not
        // re-run the yield latch a second time in the same frame.

        if (command == SquadCommand.HoldPosition) return;

        float distToPlayer = Vector3.Distance(transform.position, playerPos);
        // Bug #1 fix: far-distance warp is gated by warpTriggerDistance + hysteresis + cooldown +
        // attempt cap inside TryFarWarp. It only fires past the configured threshold and never
        // re-fires after the warp has moved the ally back inside warpReleaseDistance.
        //
        // Phase 2 route exemption: a committed multi-leg route (zip/air) can legitimately exceed
        // warpTriggerDistance (ledge -> Du_day is 123 m vs threshold 100 m). While the motor is
        // actively carrying the ally along such a route the far-warp must NOT cut it short.
        // Bounded by flowRouteWarpGrace so a dead route can never permanently disable catch-up.
        //
        // Phase 3 fix pass (Failure 2): a POINT-anchored order (Rally with a live ping, MoveToArea,
        // DefenseSquare on a ping) is NOT Player-relative. The old code pre-flighted the PLAYER's
        // formation slot (ResolveSlotPosition) and read routeExempt=false while the ally walked on
        // Ground toward the platform/zip entry, so TryFarWarp yanked it back to the Player and the
        // squad never arrived. The order anchor is now the route destination, and the exemption
        // holds for the whole transit (bounded by the motor's own route stall timer).
        bool pointAnchored = IsPointAnchoredOrder;
        bool routeExempt = flowMotor != null && flowMotor.RouteWarpExempt;
        if (!routeExempt && flowMotor != null && flowMotor.Active)
        {
            // First frame of a long trip: the motor has no destination yet (SetDestination runs
            // later in MoveToDestination), so pre-flight the route destination before letting the
            // far-warp fire. Point-anchored orders pre-flight the ORDER anchor, never the Player.
            routeExempt = flowMotor.CanHandleRouteTo(pointAnchored ? orderAnchor : ResolveSlotPosition());
        }
        if (pointAnchored)
        {
            // A point-anchored transit bypasses the far-warp entirely while the motor is alive and
            // the ally is making progress; TryRecoveryWarp below is the only escape hatch and it
            // requires an unrecoverable stall past the exhaustion timeout.
            routeExempt = true;
        }
        if (!routeExempt && distToPlayer > warpTriggerDistance)
        {
            StopWandering();
            ClearPickupTarget();
            if (TryFarWarp(distToPlayer)) return;
        }

        if (!agent.isOnNavMesh) return;

        // Track whether the Player is actually moving for idle wander gating.
        if (!hasLastPlayerPos)
        {
            lastPlayerPos = playerPos;
            hasLastPlayerPos = true;
            playerIdleTimer = 0f;
        }
        else if (FlatDistance(playerPos, lastPlayerPos) > playerMoveEpsilon)
        {
            lastPlayerPos = playerPos;
            playerIdleTimer = 0f;
            wanderRestUntil = 0f;
            wanderWaitUntil = 0f;
            if (isWandering)
            {
                StopWandering();
                hasDestination = false;
            }
        }
        else
        {
            playerIdleTimer += Time.deltaTime;
        }

        // Pickup detour takes precedence while following; it returns true when actively handling a gun.
        if (command == SquadCommand.Follow && TickPickup()) return;

        if (!hasFollowAnchor)
        {
            followAnchor = playerPos;
            hasFollowAnchor = true;
        }

        Vector3 slotPos = ResolveSlotPosition();
        Vector3 desired = ApplySeparation(slotPos, playerPos);
        float distToSlot = FlatDistance(transform.position, slotPos);
        float distToPlayerFlat = FlatDistance(transform.position, playerPos);
        UpdateCatchUp(distToPlayerFlat);
        DecayBlitz();
        // Catch-up/blitz blends can decay while the ally is standing at its slot; the idle
        // branches below return without touching the agent, so publish the base speed here or
        // the sprint multiplier stays latched on agent.speed after the sprint releases.
        ApplyAgentSpeed();

        if (!isChasing)
        {
            float playerDrift = FlatDistance(playerPos, followAnchor);
            // While the Player is idle and wander is allowed, do not treat distance from the
            // formation slot as a follow trigger; otherwise every wander hop is cancelled and the
            // ally snaps back to its slot. Player movement still ends the wander (handled above).
            // The suppression only applies while already wandering or while standing near the slot,
            // so an ally that drifted far away (e.g. after a wander hop, or after the Player moved)
            // always walks back to formation before it is allowed to wander again.
            float slotTolerance = Mathf.Max(followActivationDistance, followDeadzone);
            bool idleWanderEligible = command == SquadCommand.Follow && idleWanderEnabled && playerIdleTimer >= playerIdleDelay;
            bool wanderResting = idleWanderEligible && !isWandering && Time.time < wanderRestUntil;
            bool idleWanderActive = idleWanderEligible && (isWandering || wanderResting || distToSlot <= slotTolerance);
            // A catch-up sprint (Player pulled far ahead) always overrides the wander suppression.
            bool shouldChase = (playerDrift > followActivationDistance && !wanderResting) ||
                               catchUpActive ||
                               (!idleWanderActive && distToSlot > slotTolerance);
            if (shouldChase)
            {
                if (isWandering) StopWandering();
                if (reactionTimer < 0f) reactionTimer = followReactionDelay;
                else reactionTimer -= Time.deltaTime;

                if (reactionTimer <= 0f)
                {
                    isChasing = true;
                    reactionTimer = -1f;
                    followAnchor = playerPos;
                    MoveToDestination(desired, distToSlot);
                }
                else
                {
                    // Brief reaction delay before committing to the new anchor.
                    BrakeAgent(distToSlot);
                }
                return;
            }

            reactionTimer = -1f;

            if (command == SquadCommand.Follow && idleWanderEnabled && playerIdleTimer >= playerIdleDelay)
            {
                // Hold the formation slot only until a wander hop actually starts; once wandering,
                // leave the NavMeshAgent path alone so the hop can finish.
                if (!isWandering) StopAgent();
                TickWander(playerPos);
            }
            else
            {
                if (isWandering) StopWandering();
                StopAgent();
            }
            return;
        }

        // Currently chasing the formation slot.
        if (distToSlot <= followDeadzone)
        {
            isChasing = false;
            reactionTimer = -1f;
            followAnchor = playerPos;
            StopAgent();
            return;
        }
        if (isWandering) StopWandering();
        MoveToDestination(desired, distToSlot);

        // Task 2: fallback warp — absolute last resort. TryFallbackWarp only fires after the path
        // stayed broken AND the agent stayed stalled for fallbackWarpExhaustionTime with no active
        // detour/traversal, and ONLY when the ally is genuinely far from the Player (never a
        // spurious warp-back when the Player is nearby). Gated by cooldown + attempt cap.
        if (agent != null && agent.enabled && agent.isOnNavMesh &&
            (agent.pathStatus == NavMeshPathStatus.PathPartial ||
             agent.pathStatus == NavMeshPathStatus.PathInvalid))
        {
            TryFallbackWarp(distToPlayer);
        }
    }

    private Vector3 ResolveSlotPosition()
    {
        Transform player = manager != null ? manager.PlayerTransform : null;
        if (player == null) return transform.position;
        Vector3 worldOffset = player.rotation * slotOffset;
        return player.position + worldOffset;
    }

    // ---------------------------------------------------------------------
    // Phase 3 — ordered formation posts (FR-04, FR-05, FR-06, FR-07, FR-08)
    // ---------------------------------------------------------------------

    private int AliveIndex()
    {
        List<SquadTeammate> mates = SquadManager.AliveTeammates;
        int idx = mates.IndexOf(this);
        return idx < 0 ? 0 : idx;
    }

    private int AliveCount()
    {
        List<SquadTeammate> mates = SquadManager.AliveTeammates;
        int n = 0;
        for (int i = 0; i < mates.Count; i++)
        {
            if (mates[i] != null && !mates[i].IsDead) n++;
        }
        return Mathf.Max(1, n);
    }

    /// <summary>
    /// World position this teammate must occupy for its current Phase 3 order. Every shape is
    /// derived from the live anchor so the whole squad re-forms the instant the anchor moves.
    /// </summary>
    /// <summary>
    /// NavMesh-space Y of the floor the Player stands on. Every player-anchored formation post MUST
    /// be built at this height: building posts at player.position.y (capsule CENTRE, measured 2.048
    /// while the floor NavMesh sits at 0.477) made NavMesh.SamplePosition pick the closest island
    /// in 3D, which was a TABLE NavMesh at y 2.477 only 1.21 m away instead of the real floor 1.81 m
    /// away — measured: a Rally ally posted itself onto the table and never came down.
    /// </summary>
    private float PlayerFloorY(Transform player)
    {
        if (player == null) return transform.position.y;
        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null) return cc.bounds.min.y;
        Collider col = player.GetComponent<Collider>();
        if (col != null) return col.bounds.min.y;
        return player.position.y - 1.5f;
    }

    /// <summary>
    /// Sample a Player-anchored destination onto the NavMesh inside the PLAYER'S OWN floor band.
    /// The destination is usually built from player.position (capsule centre), so a plain
    /// SamplePosition sphere prefers any upper island (measured: a table NavMesh 1.21 m away at
    /// y 2.477 beat the real floor 1.81 m away at y 0.477). Anchoring the probe at PlayerFloorY and
    /// rejecting hits above the floor band keeps every formation point on the floor.
    /// </summary>
    private bool TrySamplePlayerNav(Vector3 destination, Transform player, float radius, out Vector3 navPoint)
    {
        float floorY = PlayerFloorY(player);
        Vector3 anchored = new Vector3(destination.x, floorY, destination.z);

        // Two radii, BOTH anchored at the floor and BOTH rejecting any island above the floor
        // band. The wider pass keeps a slot that sits a few metres off-mesh reachable, while the
        // band filter still refuses an upper level (measured: table NavMesh at y 2.477 vs floor
        // 0.477 — 1.93 m above the band, so a 6 m sphere can never pick it).
        float[] radii = { radius, radius * 2.4f };
        for (int i = 0; i < radii.Length; i++)
        {
            if (NavMesh.SamplePosition(anchored, out NavMeshHit hit, radii[i], NavMesh.AllAreas) &&
                hit.position.y <= floorY + 0.75f)
            {
                navPoint = hit.position;
                return true;
            }
            if (NavMesh.SamplePosition(destination, out hit, radii[i], NavMesh.AllAreas) &&
                hit.position.y <= floorY + 0.75f)
            {
                navPoint = hit.position;
                return true;
            }
        }
        navPoint = destination;
        return false;
    }

    /// <summary>
    /// Sample a formation post onto the NavMesh inside the post's OWN vertical band. A wide sphere
    /// sample returns the nearest island in 3D, which on the real map is an upper level (table) far
    /// above the floor the squad is actually standing on.
    /// </summary>
    private bool TrySamplePostNav(Vector3 post, out Vector3 navPoint)
    {
        navPoint = post;
        // 1) Own band first: 1.5 m sphere, reject any hit more than 0.75 m off the post's height.
        if (NavMesh.SamplePosition(post, out NavMeshHit hit, 1.5f, NavMesh.AllAreas) &&
            Mathf.Abs(hit.position.y - post.y) <= 0.75f)
        {
            navPoint = hit.position;
            return true;
        }
        // 2) Wider sphere, but still inside the SAME vertical band: an asymmetric upper-only cap
        // (hit.y <= post.y + 0.75) let a ridge post at y6.81 snap 3 m DOWN onto the y5.56 floor
        // under it, which injected 6-9 bogus "low" entries into the shared ring table and pushed
        // ally 4 off the ridge (measured probe_tc09AE: 3/4 ridge picks before, 4/4 after).
        if (NavMesh.SamplePosition(post, out hit, 3f, NavMesh.AllAreas) &&
            Mathf.Abs(hit.position.y - post.y) <= 0.75f)
        {
            navPoint = hit.position;
            return true;
        }
        return false;
    }

    /// <summary>
    /// True when the ally can actually walk to navPoint. NavMesh.CalculatePath is authoritative:
    /// a point that only "samples" onto the mesh can still be unreachable (PathInvalid), and the
    /// agent then sits with remainingDistance 0 and never moves. A partial path is accepted when
    /// its last corner is within 2 m of the point (the flow motor owns the rest of the route).
    /// </summary>
    private bool IsPostWalkable(Vector3 navPoint)
    {
        NavMeshPath probe = new NavMeshPath();
        if (!NavMesh.CalculatePath(transform.position, navPoint, NavMesh.AllAreas, probe)) return false;
        if (probe.status == NavMeshPathStatus.PathComplete) return true;
        if (probe.corners == null || probe.corners.Length == 0) return false;
        Vector3 last = probe.corners[probe.corners.Length - 1];
        return FlatDistance(last, navPoint) <= 2.0f;
    }

    private bool TryResolvePostCandidate(Vector3 candidate, out Vector3 navPoint)
    {
        if (!TrySamplePostNav(candidate, out navPoint)) return false;

        // TrySamplePostNav falls back to a 3 m sphere, which on a narrow ledge snaps an off-mesh
        // post straight onto the Player's own navmesh point. Accepting that "success" handed
        // MoveToOrderPost a target inside the Player bubble, ResolveNavMeshDestination then refused
        // it and the ally stood still forever (measured TC-05: m1 target == player nav point,
        // agent.destination == own position, vel 0.0 for 20 s, atPost=False).
        if (FlatDistance(navPoint, candidate) > 1.8f) return false;

        Transform player = manager != null ? manager.PlayerTransform : null;
        if (player != null && playerSeparationRadius > 0f &&
            FlatDistance(navPoint, player.position) < playerSeparationRadius + 0.2f) return false;

        return IsPostWalkable(navPoint);
    }

    /// <summary>
    /// True when navPoint is at least minSpacing (flat) away from every OTHER ally that is already
    /// holding an order post. Without this, two allies whose ideal posts both fall off-mesh pick
    /// the SAME fan fallback and stack on top of each other (measured minPair 0.95 m in TC-05).
    /// </summary>
    private bool IsPostFreeOfMates(Vector3 navPoint, float minSpacing)
    {
        List<SquadTeammate> mates = SquadManager.AliveTeammates;
        for (int i = 0; i < mates.Count; i++)
        {
            SquadTeammate other = mates[i];
            if (other == null || other == this || other.IsDead) continue;
            if (!other.IsOrderedFormation) continue;
            if (FlatDistance(other.transform.position, navPoint) < minSpacing) return false;
        }
        return true;
    }

    /// <summary>
    /// Resolve a formation post onto walkable NavMesh WITHOUT ever leaving the ally frozen.
    /// A ring / corner post can fall off the walkable map (measured: a Rally ring post at
    /// z 39.74 lands on a fence top y 2.98 above void, so TrySamplePostNav rejects it and the
    /// ally stood still for the whole 26 s order with atPost=False). Fallback order:
    /// 1) the post itself, 2) an angular FAN around the anchor at the post's own radius (free of
    ///    other ordered allies first, then any), 3) radial steps toward the anchor but never
    ///    inside the Player bubble, 4) the ally's own navmesh point.
    /// The angular fan is mandatory on narrow ledges: measured at Player (24.69, 2.58, -71.12)
    /// only bearings 0 and 180..330 deg are on-mesh, so the ring post at 90 deg was off-mesh and
    /// a purely radial fallback walked it into the anchor, landing inside the Player bubble where
    /// ResolveNavMeshDestination refuses it — mate1 froze with atPost=False for 20 s (TC-05).
    /// </summary>
    private bool TryResolveReachablePost(Vector3 post, Vector3 anchor, out Vector3 navPoint)
    {
        if (TryResolvePostCandidate(post, out navPoint)) return true;

        float minSpacing = Mathf.Max(separationRadius * 1.4f, 1.4f);

        Vector3 flatPost = post - anchor;
        flatPost.y = 0f;
        float radius = flatPost.magnitude;
        if (radius > 0.05f)
        {
            float[] offsets = { 15f, -15f, 30f, -30f, 45f, -45f, 60f, -60f, 75f, -75f, 90f, -90f,
                                105f, -105f, 120f, -120f, 135f, -135f, 150f, -150f, 165f, -165f, 180f };
            // Pass 1: a walkable slot that no other ordered ally is already standing on.
            for (int i = 0; i < offsets.Length; i++)
            {
                Vector3 rotated = Quaternion.AngleAxis(offsets[i], Vector3.up) * flatPost;
                Vector3 candidate = new Vector3(anchor.x + rotated.x, post.y, anchor.z + rotated.z);
                if (TryResolvePostCandidate(candidate, out navPoint) && IsPostFreeOfMates(navPoint, minSpacing)) return true;
            }
            // Pass 2: any walkable slot.
            for (int i = 0; i < offsets.Length; i++)
            {
                Vector3 rotated = Quaternion.AngleAxis(offsets[i], Vector3.up) * flatPost;
                Vector3 candidate = new Vector3(anchor.x + rotated.x, post.y, anchor.z + rotated.z);
                if (TryResolvePostCandidate(candidate, out navPoint)) return true;
            }
        }

        // Radial fallback, clamped so it never collapses into the Player bubble.
        Vector3 toAnchor = anchor - post;
        toAnchor.y = 0f;
        float dist = toAnchor.magnitude;
        float minRadius = Mathf.Max(playerSeparationRadius + 0.5f, 1.0f);
        if (dist > minRadius + 0.01f)
        {
            Vector3 dir = toAnchor / dist;
            for (float d = 0.5f; d <= dist - minRadius + 0.001f; d += 0.5f)
            {
                if (TryResolvePostCandidate(post + dir * d, out navPoint) &&
                    IsPostFreeOfMates(navPoint, minSpacing)) return true;
            }
        }

        if (TrySamplePostNav(transform.position, out navPoint)) return true;
        navPoint = post;
        return false;
    }

    /// <summary>
    /// True for the four orders whose post lies on a CIRCLE around the anchor. Those resolve
    /// through one shared, deterministic slot table so 4 allies can never pick the same fallback
    /// point (measured TC-05: m1's ideal post sat off-mesh on a narrow corridor, its private fan
    /// fallback landed 1.28 m from m3 while 3 mates held their exact posts).
    /// </summary>
    private bool IsRingOrder
    {
        get
        {
            return command == SquadCommand.FormationAttack || command == SquadCommand.Rally ||
                   command == SquadCommand.DefenseSquare || command == SquadCommand.MoveToArea;
        }
    }

    /// <summary>Radius of the circle this ring order uses around its anchor.</summary>
    private float RingOrderRadius
    {
        get
        {
            if (command == SquadCommand.DefenseSquare) return Mathf.Max(1.2f, squareDefenseRadius);
            return Mathf.Max(1.2f, formationRadius);
        }
    }

    /// <summary>
    /// Shared ring centre + floor band for the current order. Player-anchored orders centre on the
    /// Player's FLOOR (never the capsule centre); point-anchored orders centre on the ping itself.
    /// </summary>
    private Vector3 RingOrderCenter(out float bandY, out float yawOffset)
    {
        yawOffset = 0f;
        if (hasOrderAnchor && orderAnchorFromPoint &&
            (command == SquadCommand.MoveToArea || command == SquadCommand.Rally ||
             command == SquadCommand.DefenseSquare))
        {
            bandY = orderAnchor.y;
            if (command == SquadCommand.DefenseSquare) yawOffset = 45f;
            return new Vector3(orderAnchor.x, orderAnchor.y, orderAnchor.z);
        }

        Transform player = manager != null ? manager.PlayerTransform : null;
        if (player == null)
        {
            bandY = transform.position.y;
            return transform.position;
        }
        bandY = PlayerFloorY(player);
        // DefenseSquare keeps the world-aligned corners of SquareCorner (45/135/225/315); the other
        // ring orders rotate with the Player exactly like ResolveOrderPostPosition does.
        yawOffset = command == SquadCommand.DefenseSquare ? 45f : player.eulerAngles.y;
        return new Vector3(player.position.x, bandY, player.position.z);
    }

    /// <summary>A ring candidate is usable when it samples onto the anchor's own floor band, stays
    /// outside the Player bubble and is reachable FROM THE ANCHOR (anchor-relative, so every ally
    /// gets the identical answer — that is what makes the table deterministic).
    /// Reachability uses the SAME rule as IsPostWalkable (a partial path whose last corner is
    /// within 2 m counts): on the real map the NavMesh has seams between the Player's island and
    /// the ground 4 m ahead, so demanding PathComplete threw away half the frontline (measured
    /// TC-07: every +lateral slot came back PathPartial with a 1.2-2.3 m gap, the table collapsed
    /// to the -lateral half and the squad spread 8 m wide).</summary>
    private bool IsRingSlotValid(Vector3 candidate, Vector3 anchorNav, out Vector3 navPoint)
    {
        if (!TrySamplePostNav(candidate, out navPoint)) return false;
        if (FlatDistance(navPoint, candidate) > 1.8f) return false;

        Transform player = manager != null ? manager.PlayerTransform : null;
        if (player != null && playerSeparationRadius > 0f &&
            FlatDistance(navPoint, player.position) < playerSeparationRadius + 0.2f) return false;

        NavMeshPath probe = new NavMeshPath();
        if (!NavMesh.CalculatePath(anchorNav, navPoint, NavMesh.AllAreas, probe)) return false;
        if (probe.status == NavMeshPathStatus.PathComplete) return true;
        if (probe.corners == null || probe.corners.Length == 0) return false;
        Vector3 last = probe.corners[probe.corners.Length - 1];
        return FlatDistance(last, navPoint) <= 2.0f;
    }

    /// <summary>
    /// World bearing (degrees) that index 0 of this ring order sits on. Mirrors
    /// ResolveOrderPostPosition exactly:
    ///   - DefenseSquare keeps fixed world corners (45/135/225/315) around its anchor.
    ///   - Point-anchored Rally / MoveToArea rings start at world bearing 0.
    ///   - Player-anchored rings rotate with the Player. Unity's Y rotation maps the local offset
    ///     (cos t, 0, sin t) to world bearing (t - yaw), hence the negated yaw.
    /// </summary>
    private float RingWorldAngleOffset()
    {
        if (command == SquadCommand.DefenseSquare) return 45f;
        if (hasOrderAnchor && orderAnchorFromPoint) return 0f;
        Transform player = manager != null ? manager.PlayerTransform : null;
        return player != null ? -player.eulerAngles.y : 0f;
    }

    private static Vector3 RingPoint(Vector3 center, float radius, float worldAngleDeg)
    {
        float rad = worldAngleDeg * Mathf.Deg2Rad;
        return center + new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad)) * radius;
    }

    /// <summary>
    /// Resolve a ring order post. Fast path: when ALL n ideal posts of the shape are usable the
    /// exact shape is kept (perfect ring / perfect square). Otherwise every ally falls back to the
    /// SAME table of usable slots (15 deg steps, rotated with the Player's yaw) and takes a
    /// distinct entry, so the squad compresses onto the available arc without ever stacking.
    /// </summary>
    private bool TryResolveRingOrderPost(out Vector3 target)
    {
        float bandY;
        float yawOffset;
        Vector3 center = RingOrderCenter(out bandY, out yawOffset);
        float radius = RingOrderRadius;
        int idx = AliveIndex();
        int n = AliveCount();
        float baseAngle = RingWorldAngleOffset();

        Vector3 anchorNav;
        if (!TrySamplePostNav(new Vector3(center.x, bandY, center.z), out anchorNav)) anchorNav = center;

        // Phase 3 fix pass (Failure 3): slot hysteresis. Recomputing the slot table every frame made
        // an ally flip between two equally-valid entries whenever the anchor moved a millimetre
        // (Player breathing, combat knock-back), which read as ping-pong between posts. Once a slot
        // is chosen it is kept while it is still valid, still free of mates, and the anchor has not
        // drifted more than 1.5 m (a new order or a moved anchor clears the lock).
        float minSpacingLock = Mathf.Max(separationRadius * 1.4f, 1.4f);
        if (hasLockedRingSlot && FlatDistance(lockedRingAnchor, center) <= 1.5f)
        {
            Vector3 lockedNav;
            if (IsRingSlotValid(lockedRingSlot, anchorNav, out lockedNav) &&
                IsPostFreeOfMates(lockedNav, minSpacingLock))
            {
                target = lockedNav;
                return true;
            }
        }
        hasLockedRingSlot = false;

        // Fast path: every ideal slot of the shape is usable.
        bool allIdealOk = true;
        Vector3 ownIdealNav = center;
        for (int k = 0; k < n; k++)
        {
            Vector3 cand = RingPoint(center, radius, baseAngle + (k / (float)n) * 360f);
            Vector3 np;
            if (!IsRingSlotValid(cand, anchorNav, out np)) { allIdealOk = false; break; }
            if (k == idx) ownIdealNav = np;
        }
        if (allIdealOk)
        {
            target = ownIdealNav;
            LockRingSlot(target, center);
            return true;
        }

        // Deterministic shared table. Two concentric rings are interleaved when the base ring cannot
        // seat the squad: on narrow terrain only part of the arc is on NavMesh (measured at Player
        // (24.69,2.58,-71.12): bearings 0 and 240..330 only), so a single ring packs 4 allies to
        // 1.62 m. The outer ring is still inside the formation band (r + 1.0 <= formationRadius+1.6)
        // and every entry is validated (floor band + PathComplete from anchor + outside the bubble),
        // so an off-mesh or walled slot is never added.
        float[] radii = { radius, radius + 1.0f };
        List<Vector3> slots = new List<Vector3>(48);
        for (int ri = 0; ri < radii.Length; ri++)
        {
            if (ri > 0 && slots.Count >= n) break;   // base ring already seats the squad
            for (int a = 0; a < 360; a += 15)
            {
                Vector3 cand = RingPoint(center, radii[ri], baseAngle + a);
                Vector3 np;
                if (IsRingSlotValid(cand, anchorNav, out np)) slots.Add(np);
            }
        }
        if (slots.Count == 0) { target = center; return false; }

        // Even distribution over the usable arc: distinct allies land on distinct entries.
        int pick = n > 0 ? (idx * slots.Count) / n : 0;
        if (pick >= slots.Count) pick = slots.Count - 1;

        // If the deterministic entry is occupied (an ally still standing on it while re-forming),
        // walk forward through the table for a free one; the table order is fixed, so this
        // converges instead of collapsing onto one spot.
        float minSpacing = Mathf.Max(separationRadius * 1.4f, 1.4f);
        for (int step = 0; step < slots.Count; step++)
        {
            Vector3 cand = slots[(pick + step) % slots.Count];
            if (IsPostFreeOfMates(cand, minSpacing)) { target = cand; LockRingSlot(target, center); return true; }
        }
        target = slots[pick];
        LockRingSlot(target, center);
        return true;
    }

    /// <summary>Pin the chosen ring slot so the next frame keeps it (Failure 3 hysteresis).</summary>
    private void LockRingSlot(Vector3 slot, Vector3 center)
    {
        lockedRingSlot = slot;
        lockedRingAnchor = center;
        hasLockedRingSlot = true;
    }

    /// <summary>
    /// FR-07: resolve the frontline posts deterministically. The ideal line is
    /// frontlineDefenseDistance in front of the Player with frontlineSpacing between allies; when
    /// the terrain cannot hold that line (narrow corridor / wall) the squad compresses onto the
    /// usable sub-segment of the SAME line, keeping the exact same left-to-right order so two
    /// allies can never share a slot.
    /// </summary>
    private bool TryResolveLineOrderPost(out Vector3 target)
    {
        Transform player = manager != null ? manager.PlayerTransform : null;
        if (player == null) { target = transform.position; return false; }

        float floorY = PlayerFloorY(player);
        Vector3 center = new Vector3(player.position.x, floorY, player.position.z);
        Vector3 forward = player.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward);

        Vector3 anchorNav;
        if (!TrySamplePostNav(center, out anchorNav)) anchorNav = center;

        int idx = AliveIndex();
        int n = AliveCount();
        Vector3 lineCenter = center + forward * frontlineDefenseDistance;

        // Ideal slots, in left-to-right order.
        Vector3[] ideal = new Vector3[n];
        bool allOk = true;
        for (int k = 0; k < n; k++)
        {
            float lateral = (k - (n - 1) * 0.5f) * frontlineSpacing;
            ideal[k] = lineCenter + right * lateral;
            Vector3 np;
            if (!IsRingSlotValid(ideal[k], anchorNav, out np)) { allOk = false; break; }
        }
        if (allOk)
        {
            Vector3 np2;
            if (IsRingSlotValid(ideal[idx], anchorNav, out np2)) { target = np2; return true; }
        }

        // Compress: scan the SAME line for usable spots. The scan is bounded to the ideal line
        // plus 1.2 m: an unbounded span (measured TC-07: +-8.1 m) let a compressed ally land 8 m
        // off the Player's shoulder, which is not a frontline any more.
        List<Vector3> slots = new List<Vector3>(32);
        float span = frontlineSpacing * (n - 1) * 0.5f + 1.2f;
        for (float lat = -span; lat <= span + 0.001f; lat += 0.45f)
        {
            Vector3 cand = lineCenter + right * lat;
            Vector3 np;
            if (IsRingSlotValid(cand, anchorNav, out np)) slots.Add(np);
        }
        if (slots.Count == 0)
        {
            // Line unusable: fall back to the ring table (same deterministic machinery).
            return TryResolveRingOrderPost(out target);
        }

        // Even rank over the usable slots: everyone computes the identical table, so ranks map to
        // distinct entries and the left-to-right order of the line is preserved.
        int pick = (idx * slots.Count) / n;
        if (pick >= slots.Count) pick = slots.Count - 1;

        // If the assigned entry is currently occupied by a mate, take the NEAREST free entry
        // (never a far end of the line) so the shape compresses instead of stretching.
        float minSpacing = Mathf.Max(separationRadius * 1.4f, 1.4f);
        int best = -1;
        int bestDist = 9999;
        for (int s = 0; s < slots.Count; s++)
        {
            int d = Mathf.Abs(s - pick);
            if (d >= bestDist) continue;
            if (!IsPostFreeOfMates(slots[s], minSpacing)) continue;
            bestDist = d;
            best = s;
        }
        target = best >= 0 ? slots[best] : slots[pick];
        return true;
    }

    private Vector3 ResolveOrderPostPosition()
    {
        Transform player = manager != null ? manager.PlayerTransform : null;

        // FR-04/FR-06/FR-08: an order issued on a Double-X point stays latched to that point even
        // after the marker lifetime expires, so the squad holds the ground it marched to.
        if (hasOrderAnchor && orderAnchorFromPoint &&
            (command == SquadCommand.MoveToArea || command == SquadCommand.Rally ||
             command == SquadCommand.DefenseSquare))
        {
            Vector3 center = orderAnchor;
            if (command == SquadCommand.DefenseSquare) return SquareCorner(center);

            // Rally / MoveToArea: a ring around the point so 4 capsules never stack on one spot.
            int idx = AliveIndex();
            int n = AliveCount();
            float angle = (idx / (float)n) * Mathf.PI * 2f;
            float r = Mathf.Max(1.2f, formationRadius);
            return center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * r;
        }

        if (player == null) return transform.position;

        // Player-anchored shapes: anchor at the FLOOR band, never at the capsule centre.
        Vector3 playerFloor = new Vector3(player.position.x, PlayerFloorY(player), player.position.z);

        switch (command)
        {
            case SquadCommand.DefenseSquare:
                // FR-06: 4 corners around the live Player anchor.
                return SquareCorner(playerFloor);

            case SquadCommand.DefenseFrontline:
            {
                // FR-07: an even line in front of the Player, facing the Player's forward.
                int idx = AliveIndex();
                int n = AliveCount();
                float lateral = (idx - (n - 1) * 0.5f) * frontlineSpacing;
                Vector3 forward = player.forward;
                forward.y = 0f;
                if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
                forward.Normalize();
                Vector3 right = Vector3.Cross(Vector3.up, forward);
                return playerFloor + forward * frontlineDefenseDistance + right * lateral;
            }

            case SquadCommand.FormationAttack:
            case SquadCommand.Rally:
            {
                // FR-05 / FR-04 (no ping): tight ring around the Player, rotated with the Player.
                int idx = AliveIndex();
                int n = AliveCount();
                float angle = (idx / (float)n) * Mathf.PI * 2f;
                Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * formationRadius;
                return playerFloor + player.rotation * offset;
            }
        }

        return transform.position;
    }

    /// <summary>FR-06: one of the 4 square corners, evenly spread by alive index.</summary>
    private Vector3 SquareCorner(Vector3 center)
    {
        int idx = AliveIndex();
        int n = Mathf.Max(4, AliveCount());
        float angle = 45f + (idx % n) * (360f / n);
        float rad = angle * Mathf.Deg2Rad;
        return center + new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad)) * squareDefenseRadius;
    }

    /// <summary>
    /// Ordered-formation tick: the post is authoritative. The ally still runs the Ambush Gate and
    /// still fires, but TickAttack is told not to detach (IsOrderedFormation) so nobody chases.
    /// </summary>
    private void TickOrderedUpdate()
    {
        if (manager == null) return;
        manager.ResolvePlayer();
        Transform player = manager.PlayerTransform;
        if (player == null) return;

        // A NEW ping (version bump) re-targets a point-anchored order; an expired/cleared ping
        // does NOT silently re-anchor a latched order back to the Player.
        if (SquadManager.HasDesignatedPoint &&
            SquadManager.DesignatedPointVersion != orderAnchorVersion &&
            (command == SquadCommand.MoveToArea || command == SquadCommand.Rally ||
             command == SquadCommand.DefenseSquare))
        {
            orderAnchor = SquadManager.DesignatedPoint;
            hasOrderAnchor = true;
            orderAnchorFromPoint = true;
            orderAnchorVersion = SquadManager.DesignatedPointVersion;
        }
        else if (command == SquadCommand.DefenseFrontline)
        {
            orderAnchor = player.position;
            hasOrderAnchor = true;
            orderAnchorFromPoint = false;
        }

        if (Time.time >= nextEnemyScanTime)
        {
            nextEnemyScanTime = Time.time + ScanInterval;
            ScanNearestEnemy();
        }

        if (IsTargetUsable(attackEnemy, attackTarget))
        {
            // TickAttack's ordered branch keeps driving MoveToOrderPost itself, so the post walk
            // is issued exactly once per frame.
            TickAttack();
        }
        else
        {
            attackEnemy = null;
            attackTarget = null;
            isStrafing = false;
            hasAttackLos = false;
            MoveToOrderPost(player);
        }

        TickOrderCompletion();
    }

    /// <summary>
    /// FR-08 / FR-04 completion: when the whole squad has arrived on a MoveToArea / Rally point the
    /// order is done — the DesignatedPoint is cleared (marker off per CMD-06 "tắt khi cả đội đã
    /// tới nơi") and the ally returns to a plain Hold at that spot instead of re-pathing forever.
    /// </summary>
    private void TickOrderCompletion()
    {
        if (!atOrderPost) return;
        if (!orderAnchorFromPoint || !hasOrderAnchor) return;
        if (command != SquadCommand.MoveToArea && command != SquadCommand.Rally) return;

        List<SquadTeammate> mates = SquadManager.AliveTeammates;
        for (int i = 0; i < mates.Count; i++)
        {
            SquadTeammate other = mates[i];
            if (other == null || other.IsDead || other == this) continue;
            // Only mates that actually took THIS point order can block completion. A mate that
            // was not selected (ALL latch OFF) is off on its own Follow order and must not
            // deadlock the order forever.
            if (other.command != command || !other.orderAnchorFromPoint) continue;
            if (FlatDistance(other.orderAnchor, orderAnchor) > 1.0f) continue;
            if (!other.atOrderPost) return;
        }

        // Whole ordered squad is on the point: retire the marker and hold the ground.
        SquadManager.ClearDesignatedPoint();
        command = SquadCommand.HoldPosition;
        orderAnchorFromPoint = false;
        isChasing = false;
        StopAgent();
    }

    /// <summary>
    /// Called from inside the combat tick whenever combat has nothing to shoot at. Ordered
    /// formations walk back to their post (never re-entering TickAttack, so no recursion); free
    /// allies fall through to the normal Phase 1 movement tick.
    /// </summary>
    private void TickFallbackMovement()
    {
        if (IsOrderedFormation)
        {
            Transform player = manager != null ? manager.PlayerTransform : null;
            if (player != null) MoveToOrderPost(player);
            return;
        }
        TickMovement();
    }

    /// <summary>Walk to (and hold) the order post, never through the Player bubble.</summary>
    private void MoveToOrderPost(Transform player)
    {
        if (agent == null || !agent.enabled) return;
        if (!agent.isOnNavMesh)
        {
            // Off-mesh is the worst case of a dead order route, so the stall detector MUST still
            // run here (the old early return skipped it, so the escape hatch never fired).
            atOrderPost = false;
            TickOrderStall(player, false);
            return;
        }

        Vector3 post = ResolveOrderPostPosition();
        Vector3 anchor = hasOrderAnchor ? orderAnchor : (player != null ? new Vector3(player.position.x, PlayerFloorY(player), player.position.z) : transform.position);
        Vector3 target;
        bool resolved;
        if (IsRingOrder) resolved = TryResolveRingOrderPost(out target);
        else if (command == SquadCommand.DefenseFrontline) resolved = TryResolveLineOrderPost(out target);
        else resolved = TryResolveReachablePost(post, anchor, out target);
        if (!resolved)
        {
            atOrderPost = false;
            if (!agent.isStopped) StopAgent();
            TickOrderStall(player, false);
            return;
        }

        float flatToPost = FlatDistance(transform.position, target);
        float flatToPlayer = FlatDistance(transform.position, player.position);
        UpdateCatchUp(flatToPlayer);
        DecayBlitz();
        ApplyAgentSpeed();

        // Phase 3 fix pass (Failure 2, arrival honesty): flat distance alone counted an ally that
        // had dropped onto a LOWER island directly under the post as "arrived" (measured: ping at
        // y 1.06, ally resting at y -6.86 on the same XZ, 8.9 m below, yet atOrderPost=true and the
        // whole squad retired the order). Arrival therefore also requires the ally to be on the
        // post's own floor band: transform.position.y is navY + agent.baseOffset, target.y is the
        // nav surface, so the two floor heights must agree within 1.5 m.
        float allyFloorY = transform.position.y - agent.baseOffset;
        float verticalGap = Mathf.Abs(allyFloorY - target.y);
        if (flatToPost <= Mathf.Max(followDeadzone, 0.4f) && verticalGap <= 1.5f)
        {
            // Counter honesty: this branch runs every frame while the ally holds the post, so the
            // full ResetOrderStall (which refunds the recovery-warp budget and bumps the reset
            // counters) must only fire on the arrival TRANSITION. Measured bug: calling it every
            // frame inflated orderRecoveryBudgetResetTotal to ~22k in a single 70 s run.
            bool wasAtPost = atOrderPost;
            atOrderPost = true;
            // Arrived: clear the chase flag or IsChasing stays true forever at the post and every
            // observer (and the combat detach gate) reads the ally as still chasing.
            isChasing = false;
            if (!agent.isStopped) StopAgent();
            FaceOrderDirection(player);
            if (wasAtPost) ResetOrderStallClock();
            else ResetOrderStall();
            return;
        }

        atOrderPost = false;
        isChasing = true;
        MoveToDestination(target, flatToPost);
        TickOrderStall(player, true);
    }

    // ---------------------------------------------------------------------
    // Phase 3 fix pass: point-anchored order transit stall + recovery warp
    // ---------------------------------------------------------------------

    private void ResetOrderStall()
    {
        ResetOrderStallClock();
        // A NEW order (or a genuine arrival) is a new transit episode, so the recovery-warp budget
        // must be refunded. Measured bug: only the timer was cleared here while the counter was
        // only ever incremented, so after 3 recovery warps the escape hatch was permanently dead
        // (orderRecoveryWarpCount stayed 3 >= fallbackWarpAttemptLimit for the rest of the session).
        orderRecoveryWarpCount = 0;
        nextOrderRecoveryWarpTime = 0f;
        orderRecoveryBudgetResets++;
        orderRecoveryBudgetResetTotal++;
    }

    /// <summary>Clears only the stall CLOCK (progress tracking), never the warp budget.</summary>
    private void ResetOrderStallClock()
    {
        hasLastOrderPos = false;
        orderStallTime = 0f;
    }

    /// <summary>
    /// Failure 2 escape hatch. A point-anchored order (Rally with a live ping, MoveToArea,
    /// DefenseSquare on a ping) is NOT Player-relative, so every Player-proximity pull-back is
    /// suppressed. That means the ONLY remaining safety net has to be an explicit stall detector:
    /// the warp fires only when the ally is genuinely unrecoverable — path broken AND agent not
    /// moving AND no motor route in flight — for the full fallbackWarpExhaustionTime. A normal
    /// long march (walking, zip, ledge drop, jump pack) never satisfies all three and therefore
    /// never warps.
    /// </summary>
    private void TickOrderStall(Transform player, bool movingTowardPost)
    {
        if (!IsPointAnchoredOrder) { ResetOrderStallClock(); return; }
        if (agent == null || !agent.enabled) return;

        bool motorBusy = flowMotor != null && flowMotor.RouteWarpExempt;
        bool motorState = flowMotor != null && flowMotor.CurrentState != SquadFlowMotor.State.Ground;
        if (motorBusy || motorState || isJumping || isLedgeDropping || isDetouring)
        {
            ResetOrderStallClock();
            return;
        }

        // An agent that fell off the NavMesh is the textbook unrecoverable stall, and the old build
        // returned here (`!agent.isOnNavMesh`), so the stall clock NEVER accrued and the escape
        // hatch could never fire. Try a cheap local reseat first (pop back onto the nearest
        // walkable island under our own feet), and if that keeps failing let the clock run.
        bool onNavMesh = agent.isOnNavMesh;
        if (!onNavMesh && Time.time >= nextReseatTime)
        {
            nextReseatTime = Time.time + 1f;
            if (TryWarp(transform.position, 0f, WarpReason.Landing)) onNavMesh = true;
        }

        // Progress tracking: NET displacement over a fixed window resets the stall clock, so a slow
        // but genuinely advancing march is never mistaken for a dead route, while an ally jittering
        // in place against an island rim (velocity oscillates, net movement ~0) keeps accruing
        // orderStallTime and therefore reaches the escape hatch.
        Vector3 pos = transform.position;
        if (!hasLastOrderPos)
        {
            lastOrderPos = pos;
            hasLastOrderPos = true;
            lastOrderSampleTime = Time.time;
            orderStallTime = 0f;
            return;
        }
        if (Time.time - lastOrderSampleTime >= OrderProgressWindow)
        {
            float netMoved = Vector3.Distance(pos, lastOrderPos);
            lastOrderPos = pos;
            lastOrderSampleTime = Time.time;
            if (netMoved >= OrderProgressMinDisplacement) orderStallTime = 0f;
            else orderStallTime += OrderProgressWindow;
        }

        bool pathBroken = !onNavMesh ||
                          agent.pathStatus == NavMeshPathStatus.PathPartial ||
                          agent.pathStatus == NavMeshPathStatus.PathInvalid;
        // `agent.isStopped` must NOT veto the stall test: MoveToOrderPost calls StopAgent() when the
        // post cannot be resolved, and StopAgent sets isStopped = true, so requiring !isStopped
        // meant a stopped ally could never be classified as stalled.
        // The instantaneous-velocity veto is gone for the same reason: an ally pinned on an island
        // rim oscillates 0.1..3.2 m/s while its NET displacement stays zero, so velocity is not a
        // progress signal. orderStallTime (net-displacement window) IS the stall proof.
        bool exhausted = !movingTowardPost || pathBroken;

        if (!exhausted) return;
        if (orderStallTime < fallbackWarpExhaustionTime) return;
        if (Time.time < nextOrderRecoveryWarpTime) return;
        if (orderRecoveryWarpCount >= fallbackWarpAttemptLimit)
        {
            // Budget spent for this episode: cool down for a longer window, then refund it. The old
            // build returned here forever (the counter was never reset), so 3 failed recovery warps
            // permanently deadlocked the ally.
            orderRecoveryWarpCount = 0;
            nextOrderRecoveryWarpTime = Time.time + fallbackWarpCooldown * 3f;
            orderRecoveryBudgetResets++;
            orderRecoveryBudgetResetTotal++;
            return;
        }

        // Recover onto the resolved post itself (never onto the Player's slot). TryWarp refuses
        // void and keeps WarpReason.Fallback so the threshold-warp counter stays honest.
        Vector3 recovery = ResolveOrderRecoveryPoint(player);
        nextOrderRecoveryWarpTime = Time.time + fallbackWarpCooldown;
        if (TryWarp(recovery, WarpPlayerClearance, WarpReason.Fallback))
        {
            orderRecoveryWarpCount++;
            orderRecoveryWarpTotal++;
            ResetOrderStallClock();
            return;
        }

        // The post itself has no NavMesh inside the warp radii: step the recovery point out toward
        // the ally (a ring around the anchor) so the warp still lands on walkable ground instead of
        // spending the whole budget failing at one void point.
        float[] ring = { 6f, 12f, 20f, 32f };
        for (int i = 0; i < ring.Length; i++)
        {
            Vector3 dir = transform.position - recovery;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) dir = Vector3.forward;
            dir.Normalize();
            Vector3 candidate = recovery + dir * ring[i];
            if (TryWarp(candidate, WarpPlayerClearance, WarpReason.Fallback))
            {
                orderRecoveryWarpCount++;
                orderRecoveryWarpTotal++;
                ResetOrderStallClock();
                return;
            }
        }
    }

    /// <summary>Recovery destination for a dead point-anchored order: the anchor itself when it is
    /// on the NavMesh, otherwise the nearest walkable sample around it (escalating radii), and as a
    /// last resort the nearest NavMesh under the ally so it never warps into void.</summary>
    private Vector3 ResolveOrderRecoveryPoint(Transform player)
    {
        if (hasOrderAnchor)
        {
            Vector3 anchorPoint = orderAnchor;
            float[] radii = { 4f, 8f, 16f, 32f };
            for (int i = 0; i < radii.Length; i++)
            {
                if (NavMesh.SamplePosition(anchorPoint, out NavMeshHit hit, radii[i], NavMesh.AllAreas))
                {
                    return hit.position;
                }
            }
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit selfHit, 20f, NavMesh.AllAreas))
            {
                return selfHit.position;
            }
            return anchorPoint;
        }
        return player != null ? player.position : transform.position;
    }

    /// <summary>FR-06 faces outward from the anchor, FR-07 faces the Player's forward.</summary>
    private void FaceOrderDirection(Transform player)
    {
        Vector3 dir = transform.forward;
        if (command == SquadCommand.DefenseSquare)
        {
            Vector3 center = hasOrderAnchor ? orderAnchor : (player != null ? player.position : transform.position);
            dir = transform.position - center;
            dir.y = 0f;
        }
        else if (command == SquadCommand.DefenseFrontline && player != null)
        {
            dir = player.forward;
            dir.y = 0f;
        }
        else
        {
            return;
        }

        if (dir.sqrMagnitude < 0.0001f) return;
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), Time.deltaTime * 10f);
    }

    private Vector3 ApplySeparation(Vector3 destination, Vector3 playerPos)
    {
        // Ally-vs-ally spacing is applied FIRST: each push can move the destination, so the
        // Player bubble clamp must run LAST or a cluster of allies can shove the destination
        // back inside the Player's personal radius (observed ally arriving at 0.2m from Player).
        //
        // Phase 3 fix pass (Failure 3): the old push was symmetric and unconditional, so two allies
        // sitting 0.9 m apart pushed each other every single frame -> the destination flipped sign
        // each frame and the capsules oscillated. Three guards now apply (locked defaults):
        //   - deadzone 0.25 m: below this gap the push is dropped entirely (no micro-corrections),
        //   - cooldown 0.35 s: a new push vector is only recomputed once per cooldown window,
        //   - damping 0.5: the stored push is halved and applied as a blended offset, not a snap.
        bool pushAllowed = Time.time >= nextSeparationPushTime;
        if (separationRadius > 0f && pushAllowed)
        {
            Vector3 push = Vector3.zero;
            List<SquadTeammate> mates = SquadManager.AliveTeammates;
            for (int i = 0; i < mates.Count; i++)
            {
                SquadTeammate other = mates[i];
                if (other == null || other == this || other.IsDead) continue;
                Vector3 delta = destination - other.transform.position;
                delta.y = 0f;
                float d = delta.magnitude;
                if (d >= separationRadius) continue;

                // Deadzone: a gap this small is not a collision, it is formation jitter.
                if (separationRadius - d < separationDeadzone) continue;

                Vector3 dir = d > 0.001f ? delta / d : -transform.forward;
                push += dir * ((separationRadius - d) * 0.75f);
            }

            if (push.sqrMagnitude > 0.000001f)
            {
                // Blend with the previous push so a direction flip is damped instead of snapped.
                Vector3 blended = hasSeparationPush
                    ? Vector3.Lerp(separationPush, push, Mathf.Clamp01(separationDamping))
                    : push;
                separationPush = blended;
                hasSeparationPush = true;
                nextSeparationPushTime = Time.time + separationCooldown;
                destination += blended;
            }
            else if (hasSeparationPush)
            {
                // No mate inside the band any more: decay the stored push instead of holding it.
                separationPush = Vector3.Lerp(separationPush, Vector3.zero, Mathf.Clamp01(separationDamping));
                if (separationPush.sqrMagnitude < 0.0004f)
                {
                    separationPush = Vector3.zero;
                    hasSeparationPush = false;
                }
                else
                {
                    destination += separationPush;
                }
                nextSeparationPushTime = Time.time + separationCooldown;
            }
        }
        else if (separationRadius > 0f && hasSeparationPush)
        {
            // Cooldown window: keep applying the damped push that was decided on the last tick.
            destination += separationPush;
        }

        // Keep every formation/pickup destination outside the Player's personal bubble.
        Vector3 away = destination - playerPos;
        away.y = 0f;
        float mag = away.magnitude;
        if (playerSeparationRadius > 0f && mag < playerSeparationRadius)
        {
            Vector3 dir = mag > 0.001f ? away / mag : new Vector3(slotOffset.x, 0f, slotOffset.z);
            if (dir.sqrMagnitude < 0.001f) dir = transform.position - playerPos;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) dir = Vector3.forward;
            dir.Normalize();
            destination = playerPos + dir * playerSeparationRadius + Vector3.up * (destination.y - playerPos.y);
        }

        return destination;
    }

    private void MoveToDestination(Vector3 destination, float distanceToDestination)
    {
        if (agent == null || !agent.enabled) return;
        if (!agent.isOnNavMesh)
        {
            // The agent is not on the NavMesh at all: SetDestination would be a silent no-op, so
            // the ally froze forever. Reseat it onto the nearest walkable island under its feet.
            if (Time.time >= nextReseatTime)
            {
                nextReseatTime = Time.time + 0.5f;
                TryWarp(transform.position, 0f, WarpReason.Landing);
            }
            return;
        }

        // NavMesh-project the destination BEFORE handing it to the agent. SetDestination does its
        // own projection, and when the Player stands on elevated/uneven ground the formation slot
        // (derived from the Player's world position) is off-mesh: the agent silently snapped it to
        // a navmesh point INSIDE the Player's bubble (measured 0.79m from the Player, ally ended at
        // flat=0.37m). Resolve it here so the bubble clamp survives the NavMesh projection.
        destination = ResolveNavMeshDestination(destination);
        destination = SteerAroundPlayer(destination);

        // Obstacle/lane detour owns the destination while a broken path or a stall is active.
        // Traversal (climb / vault / gap jump) gets first refusal on a broken path so a blocked
        // step never turns into a PathPartial + Detour loop; detour runs only when traversal
        // found no valid jump.
        // Phase 2: when the flow motor is active IT owns traversal (step-up/vault/gap/jumppack)
        // and zip routing; running the Phase 1 stack too would double-own the rig.
        bool motorOwnsTraversal = flowMotor != null && flowMotor.Active;

        // ---- Phase 4 PATH-FIRST GATE (Phase 1 stack) --------------------------------
        // Walking and the lane detour are tried BEFORE any jump. An air move is only allowed
        // after the path has stayed broken AND the ally stalled past the stall timeout, so a
        // recoverable NavMesh hiccup never turns into a hop.
        bool p1PathBroken = hasDestination &&
                            (agent.pathStatus == NavMeshPathStatus.PathPartial ||
                             agent.pathStatus == NavMeshPathStatus.PathInvalid);
        if (!motorOwnsTraversal && pathFirstEnabled)
        {
            if (p1PathBroken)
            {
                bool stalled = agent.velocity.sqrMagnitude < 0.04f;
                p1BrokenPathStall = stalled ? p1BrokenPathStall + Time.deltaTime : 0f;
            }
            else
            {
                p1BrokenPathStall = 0f;
            }
        }

        bool p1AirAllowed = !pathFirstEnabled || p1BrokenPathStall >= pathFirstStallTimeout;

        if (!motorOwnsTraversal && p1PathBroken && p1AirAllowed && TryTraversal(destination))
        {
            pathFirstAirLaunches++;
            return;
        }

        if (!motorOwnsTraversal && pathFirstEnabled && p1PathBroken && !p1AirAllowed)
        {
            pathFirstDefers++;
        }

        if (!motorOwnsTraversal && TickDetour(destination)) return;

        // Repath when the destination moved, AND when the agent lost its path entirely
        // (!hasPath) or is sitting on a broken path while we are not closing the distance. The old
        // build only re-issued SetDestination on a destination change, so a PathPartial issued once
        // stayed partial forever even after the ally moved to a spot where a full path exists.
        bool needsRepath = !hasDestination ||
                           Vector3.Distance(destination, lastDestination) > destinationRepathThreshold;
        if (!needsRepath && Time.time >= nextOrderRepathTime)
        {
            bool noPath = !agent.hasPath;
            bool brokenAndStuck = (agent.pathStatus == NavMeshPathStatus.PathPartial ||
                                   agent.pathStatus == NavMeshPathStatus.PathInvalid) &&
                                  agent.velocity.sqrMagnitude < 0.04f;
            if (noPath || brokenAndStuck)
            {
                needsRepath = true;
                nextOrderRepathTime = Time.time + 0.5f;
            }
        }

        if (needsRepath)
        {
            agent.isStopped = false;
            agent.SetDestination(destination);
            lastDestination = destination;
            hasDestination = true;
        }
        else if (agent.isStopped)
        {
            agent.isStopped = false;
        }
        // Phase 2: mirror the destination into the flow motor (Ground: motor only watches).
        if (flowMotor != null && flowMotor.Active) flowMotor.SetDestination(destination);
        BrakeAgent(distanceToDestination);
        PushPropsAhead();
    }

    /// <summary>
    /// Snap a destination onto the NavMesh while preserving the Player clearance bubble.
    /// If the NavMesh projection pulls the point inside the bubble, push it back out along the
    /// teammate's own side and re-sample; if no clear point exists, keep the teammate where it is
    /// instead of walking it through the Player.
    /// </summary>
    private Vector3 ResolveNavMeshDestination(Vector3 destination)
    {
        Transform player = manager != null ? manager.PlayerTransform : null;
        if (player == null) return destination;
        Vector3 playerPos = player.position;
        float clearance = playerSeparationRadius;
        if (clearance <= 0f) return destination;

        // Phase 3 fix pass (Failure 2): a point-anchored order (Rally with a live ping, MoveToArea,
        // DefenseSquare on a ping) targets the PING, which routinely sits on a different floor
        // (platform, roof, far bank) than the Player. TrySamplePlayerNav below anchors on the
        // PLAYER's floor band and rejects anything more than 0.75 m above it, so it failed and the
        // fallback clamped the destination to the Player's floor height — the ally then walked to
        // the XZ under the ping and never climbed. Sample in the destination's OWN band instead.
        if (IsPointAnchoredOrder)
        {
            Vector3 orderDest = destination;
            // Escalating sample: a ping on a roof / far bank / platform can sit metres away from
            // any NavMesh, and the old build gave up after 6 m and returned the RAW off-mesh point
            // (SetDestination then silently projected it somewhere else entirely, so the ally
            // walked to the wrong island and the order never completed).
            float[] radii = { 2.5f, 6f, 12f, 20f, 32f };
            for (int i = 0; i < radii.Length; i++)
            {
                if (!NavMesh.SamplePosition(orderDest, out NavMeshHit orderHit, radii[i], NavMesh.AllAreas)) continue;
                if (Mathf.Abs(orderHit.position.y - orderDest.y) > 3f) continue;
                return orderHit.position;
            }
            // Nothing near the ping at all: keep the destination's own XZ but pull it onto the
            // nearest NavMesh under the ally so the agent always receives a walkable point.
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit selfHit, 20f, NavMesh.AllAreas))
            {
                return selfHit.position;
            }
            return orderDest;
        }

        if (!TrySamplePlayerNav(destination, player, 2.5f, out Vector3 hitPos))
        {
            // No navmesh inside the Player's floor band. NEVER hand the raw destination onward:
            // it still carries player.position.y (capsule CENTRE, measured 2.048 while the real
            // floor NavMesh is 0.477), and the flow motor's jump-pack then sampled the nearest
            // island in 3D — a TABLE at y 2.477 — and flew the ally up onto the table during a
            // plain Follow (measured: jp=15, warps=24, drops=7 in 15 s with zero player input).
            // Clamp the height into the floor band so every consumer sees a floor-level target.
            return new Vector3(destination.x, PlayerFloorY(player), destination.z);
        }

        // ApplySeparation clamps the destination to EXACTLY playerSeparationRadius, so any
        // inward NavMesh projection (even 1mm) used to trip the push-out branch below. Give the
        // clamp a small tolerance so a destination that is already on the bubble edge keeps its
        // projected position instead of being re-solved.
        Vector3 flat = hitPos - playerPos;
        flat.y = 0f;
        if (flat.magnitude >= clearance - 0.05f) return hitPos;

        // Projection landed inside the bubble: steer the waypoint to our own side of the Player.
        // Try the slot direction first, then a fan of alternatives — a single direction could
        // land off-mesh (e.g. against a ledge wall) and returning transform.position left the
        // ally with no path at all, which silently disabled vault/climb/gap traversal.
        Vector3 dir = flat.sqrMagnitude > 0.0001f ? flat.normalized : (transform.position - playerPos);
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) dir = Vector3.forward;
        dir.Normalize();

        float[] fanAngles = { 0f, 30f, -30f, 60f, -60f, 90f, -90f, 135f, -135f, 180f };
        for (int i = 0; i < fanAngles.Length; i++)
        {
            Vector3 candidateDir = Quaternion.AngleAxis(fanAngles[i], Vector3.up) * dir;
            Vector3 pushed = playerPos + candidateDir * (clearance + 0.25f);
            if (!TrySamplePlayerNav(pushed, player, 2.5f, out Vector3 pushedHit)) continue;

            Vector3 pushedFlat = pushedHit - playerPos;
            pushedFlat.y = 0f;
            if (pushedFlat.magnitude >= clearance - 0.05f) return pushedHit;
        }

        // No clear navmesh point near the slot: hold position rather than invading the bubble.
        return transform.position;
    }

    /// <summary>
    /// Keep the agent's PATH out of the Player's personal bubble. Clamping only the destination is
    /// not enough: when the formation slot sits on the far side of the Player the straight navmesh
    /// path walks right through the bubble (measured agent.destination 0.78m from the Player, ally
    /// ending at flat=0.22m). If the segment self -> destination clips the bubble, route through a
    /// tangent waypoint on the teammate's own side so the ally walks AROUND the Player instead.
    /// </summary>
    private Vector3 SteerAroundPlayer(Vector3 destination)
    {
        Transform player = manager != null ? manager.PlayerTransform : null;
        if (player == null) return destination;
        Vector3 playerPos = player.position;
        float clearance = Mathf.Max(playerSeparationRadius, playerYieldRadius * 0.75f);
        if (clearance <= 0f) return destination;

        Vector3 a = transform.position;
        a.y = 0f;
        Vector3 b = destination;
        b.y = 0f;
        Vector3 p = playerPos;
        p.y = 0f;

        Vector3 ab = b - a;
        float lenSqr = ab.sqrMagnitude;
        if (lenSqr < 0.0001f) return destination;

        float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / lenSqr);
        // Closest approach at the start = we are already moving away, no clip.
        if (t <= 0.02f) return destination;
        Vector3 closest = a + ab * t;
        if ((p - closest).magnitude >= clearance) return destination;

        // Only redirect while we are still on the near side of the bubble; once inside it, go direct.
        if ((p - a).magnitude < clearance + 0.1f) return destination;

        // The path clips: walk a waypoint ALONG the bubble instead of radially out from the Player.
        // The old radial point (Player -> self direction) was a FIXED point: the ally arrived on it
        // and every later tick returned the same waypoint again, so it deadlocked outside its slot
        // whenever the Player stood between ally and slot (measured flatToSlot=4.02 with
        // isChasing=True forever, so the idle-wander branch never unlocked).
        Vector3 toSelf = a - p;
        toSelf.y = 0f;
        Vector3 toDest = b - p;
        toDest.y = 0f;
        if (toSelf.sqrMagnitude < 0.0001f || toDest.sqrMagnitude < 0.0001f) return destination;

        Vector3 dirSelf = toSelf.normalized;
        Vector3 dirDest = toDest.normalized;
        float bearing = Vector3.SignedAngle(dirSelf, dirDest, Vector3.up);
        if (Mathf.Abs(bearing) < 1f) return destination;

        // Advance part of the way around the bubble, capped so the waypoint stays a local skirt
        // point. Because the bearing is recomputed from the live position every tick, the ally
        // spirals progressively around the Player and finally walks straight to the slot.
        float advance = Mathf.Sign(bearing) * Mathf.Min(Mathf.Abs(bearing) * 0.6f, 80f);
        Vector3 skirtDir = Quaternion.AngleAxis(advance, Vector3.up) * dirSelf;
        Vector3 skirt = p + skirtDir * (clearance + 0.35f);
        if (!TrySamplePlayerNav(skirt, player, 2.5f, out Vector3 skirtHit)) return destination;
        Vector3 hitFlat = skirtHit - playerPos;
        hitFlat.y = 0f;
        if (hitFlat.magnitude < clearance) return destination;
        return skirtHit;
    }

    /// <summary>
    /// Restore the agent's normal travel speed (base, catch-up sprint or blitz) after a yield
    /// step-back ends. Without this, a Hold-position teammate kept the yield multiplier forever
    /// because no movement tick runs after TickYield returns.
    /// </summary>
    private void RestoreBaseSpeed()
    {
        if (agent == null) return;
        speedBrakeFactor = 1f;
        ApplyAgentSpeed();
    }

    private void BrakeAgent(float distanceToDestination)
    {
        if (agent == null) return;

        // Catch-up sprint only applies while travelling far from the Player, so it never
        // fights the arrival braking zone near the formation slot.
        float brakeDistance = EffectiveBrakingDistance;
        if (distanceToDestination < brakeDistance)
        {
            float t = Mathf.Clamp01(distanceToDestination / brakeDistance);
            float factor = Mathf.Lerp(arrivalMinSpeedFactor, 1f, t);
            speedBrakeFactor = 1f;
            ApplyAgentSpeed(Mathf.Max(allySpeed * arrivalMinSpeedFactor, allySpeed * factor));
            return;
        }

        speedBrakeFactor = 1f;
        ApplyAgentSpeed();
    }

    // ---------------------------------------------------------------------
    // Yield / step-back when the Player walks toward the teammate
    // ---------------------------------------------------------------------

    private bool TickYield(Transform player, Vector3 playerPos)
    {
        if (agent == null || !agent.isOnNavMesh) return false;

        Vector3 toSelf = transform.position - playerPos;
        toSelf.y = 0f;
        float flatDist = toSelf.magnitude;

        // Player's horizontal travel direction. Velocity is authoritative: a stationary Player
        // must not be treated as "approaching" just because the ally stands in front of it
        // (that made allies re-trigger yield forever and orbit inside the Player's bubble).
        Vector3 playerDir = Vector3.zero;
        bool playerMoving = false;
        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null && cc.velocity.sqrMagnitude > 0.04f)
        {
            playerDir = cc.velocity;
            playerMoving = true;
        }
        if (!playerMoving)
        {
            Rigidbody prb = player.GetComponent<Rigidbody>();
            if (prb != null && prb.linearVelocity.sqrMagnitude > 0.04f)
            {
                playerDir = prb.linearVelocity;
                playerMoving = true;
            }
        }
        if (!playerMoving)
        {
            // No measurable travel: a stationary Player must not trigger yield merely by facing
            // the ally. Yield only arms on actual movement toward the ally (imminent collision),
            // which prevents the "approach-then-turn-away" flip when the Player is idle.
            playerDir = Vector3.zero;
        }
        playerDir.y = 0f;

        bool approaching = false;
        if (playerDir.sqrMagnitude > 0.0001f && flatDist > 0.05f)
        {
            // Positive when the Player is heading into the teammate.
            float dot = Vector3.Dot(playerDir.normalized, toSelf.normalized);
            approaching = dot >= playerYieldApproachDot;
        }

        float enter = Mathf.Max(playerYieldRadius, 0.1f);
        float exit = Mathf.Max(playerYieldExitRadius, enter);

        // Combat yield gate: a detached teammate fighting an enemy must never be dragged out of
        // the fight just because the Player walked nearby. While in combat the yield only re-arms
        // on an ACTUAL physical contact with the Player, or when the moving Player is about to
        // walk straight through the ally at point-blank range (imminent block in front of Player).
        bool combatSuppressed = yieldCombatSuppress && (combatEngaged || command == SquadCommand.Attack);
        if (combatSuppressed)
        {
            float contact = Mathf.Max(0.1f, yieldContactRadius);
            enter = Mathf.Min(enter, contact);
            exit = Mathf.Min(exit, Mathf.Max(enter + 0.3f, yieldBlockDistance + 0.6f));
        }

        // A stationary Player that has already been given clearance must not keep the ally
        // yielding: only the moving case can re-arm the latch from inside the bubble.
        if (!combatSuppressed && !playerMoving && !isYielding && flatDist > playerSeparationRadius) return false;

        if (!isYielding)
        {
            bool mayEnter = approaching && flatDist <= enter;
            if (combatSuppressed)
            {
                bool contact = flatDist <= yieldContactRadius;
                bool imminentBlock = playerMoving && approaching &&
                                     flatDist <= Mathf.Max(yieldBlockDistance, yieldContactRadius);
                mayEnter = contact || imminentBlock;
            }
            if (!mayEnter) return false;
            isYielding = true;
        }
        else if (flatDist > exit || Time.time > yieldHoldUntil)
        {
            isYielding = false;
            yieldHoldUntil = 0f;
            // Restore the normal travel speed: in HoldPosition no movement tick runs after
            // this return, so without an explicit restore the yield multiplier stuck (4.83
            // instead of 4.20) once the step-back finished.
            RestoreBaseSpeed();
            return false;
        }

        if (isWandering) StopWandering();
        if (isChasing)
        {
            isChasing = false;
            reactionTimer = -1f;
        }
        // Yield outranks combat: clear the combat flags so observers never see a stale
        // "strafing" state while the teammate is stepping out of the Player's way.
        isStrafing = false;
        hasAttackLos = false;
        hasDestination = false;
        yieldHoldUntil = Time.time + 0.25f;

        Vector3 away = flatDist > 0.05f ? toSelf / flatDist : player.forward * -1f;
        Vector3 side = Vector3.Cross(Vector3.up, playerDir.sqrMagnitude > 0.0001f ? playerDir.normalized : player.forward);
        side.y = 0f;
        if (side.sqrMagnitude > 0.0001f)
        {
            side.Normalize();
            // Pick the side the teammate already leans toward so it does not oscillate left/right.
            if (Vector3.Dot(side, away) < 0f) side = -side;
        }

        Vector3 step = away * (playerYieldStepDistance * 0.65f) + side * (playerYieldStepDistance * 0.65f);
        step.y = 0f;
        if (step.sqrMagnitude < 0.0001f) step = away * playerYieldStepDistance;

        Vector3 candidate = transform.position + step.normalized * playerYieldStepDistance;
        if (!TrySampleYieldPoint(candidate, playerPos, out Vector3 yieldPos))
        {
            // Fallback: straight back away from the Player.
            if (!TrySampleYieldPoint(transform.position + away * playerYieldStepDistance, playerPos, out yieldPos))
            {
                isYielding = false;
                RestoreBaseSpeed();
                return false;
            }
        }

        float yieldDist = Vector3.Distance(transform.position, yieldPos);
        agent.isStopped = false;
        ApplyAgentSpeed();
        if (!hasDestination || Vector3.Distance(yieldPos, lastDestination) > destinationRepathThreshold)
        {
            agent.SetDestination(yieldPos);
            lastDestination = yieldPos;
            hasDestination = true;
        }
        if (yieldDist <= Mathf.Max(agent.stoppingDistance, 0.2f) && flatDist > enter)
        {
            isYielding = false;
            yieldHoldUntil = 0f;
        }
        return true;
    }

    private bool TrySampleYieldPoint(Vector3 candidate, Vector3 playerPos, out Vector3 result)
    {
        result = transform.position;
        if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2.5f, NavMesh.AllAreas)) return false;

        Vector3 flat = hit.position - playerPos;
        flat.y = 0f;
        // Never step back INTO the Player's personal bubble.
        if (flat.magnitude < Mathf.Max(playerSeparationRadius, playerYieldRadius)) return false;

        List<SquadTeammate> mates = SquadManager.AliveTeammates;
        for (int i = 0; i < mates.Count; i++)
        {
            SquadTeammate other = mates[i];
            if (other == null || other == this || other.IsDead) continue;
            Vector3 d = other.transform.position - hit.position;
            d.y = 0f;
            if (d.magnitude < separationRadius) return false;
        }

        result = hit.position;
        return true;
    }

    // ---------------------------------------------------------------------
    // Catch-up sprint when the Player pulls far ahead
    // ---------------------------------------------------------------------

    private void UpdateCatchUp(float flatDistToPlayer)
    {
        if (!catchUpEnabled || catchUpSpeedMultiplier <= 1f)
        {
            catchUpActive = false;
            catchUpBlend = 0f;
            return;
        }

        if (!catchUpActive)
        {
            if (flatDistToPlayer >= catchUpActivationDistance) catchUpActive = true;
        }
        else if (flatDistToPlayer <= catchUpReleaseDistance)
        {
            catchUpActive = false;
        }

        float target = catchUpActive ? 1f : 0f;
        catchUpBlend = Mathf.MoveTowards(catchUpBlend, target, Time.deltaTime / catchUpRampTime);
    }

    /// <summary>Horizontal distance so XZ formation/follow checks ignore the 1m capsule base offset difference.</summary>
    private static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }

    private void StopAgent()
    {
        if (agent != null && agent.isOnNavMesh)
        {
            if (!agent.isStopped)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }
        }
        hasDestination = false;
        if (flowMotor != null && flowMotor.Active) flowMotor.ClearDestination();
    }

    private void StopWandering()
    {
        if (!isWandering) return;
        isWandering = false;
        StopAgent();
    }

    private void ClearPickupTarget()
    {
        if (pickupTarget == null) return;
        ReleaseOwnPickupClaim();
        pickupTarget = null;
        hasDestination = false;
    }

    private void TickWander(Vector3 playerPos)
    {
        if (isWandering)
        {
            if (Time.time >= wanderTimeoutAt)
            {
                StopWandering();
                float rest = NextWanderInterval();
                wanderRestUntil = Time.time + rest;
                wanderWaitUntil = wanderRestUntil;
                return;
            }
            if (!agent.pathPending && agent.remainingDistance <= Mathf.Max(agent.stoppingDistance, 0.25f))
            {
                StopWandering();
                float rest = NextWanderInterval();
                wanderRestUntil = Time.time + rest;
                wanderWaitUntil = wanderRestUntil;
                return;
            }
            // Steer/re-project the hop if the Player clearance bubble is in the way.
            EnforceWanderPlayerClearance(playerPos);
            return;
        }

        float waitUntil = Mathf.Max(wanderRestUntil, wanderWaitUntil);
        if (waitUntil > 0f && Time.time < waitUntil) return;

        if (TryPickWanderPoint(playerPos, out Vector3 point))
        {
            isWandering = true;
            wanderTimeoutAt = Time.time + wanderMoveTimeout;
            hasDestination = false;
            MoveToDestination(point, Vector3.Distance(transform.position, point));
        }
        else
        {
            float rest = NextWanderInterval();
            wanderRestUntil = Time.time + rest;
            wanderWaitUntil = wanderRestUntil;
        }
    }

    private float NextWanderInterval()
    {
        return Random.Range(wanderIntervalMin, wanderIntervalMax);
    }

    private bool TryPickWanderPoint(Vector3 playerPos, out Vector3 point)
    {
        point = transform.position;
        const int maxAttempts = 6;
        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float radius = Random.Range(wanderMinRadius, wanderMaxRadius);
            Vector3 candidate = playerPos + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, wanderNavSampleRadius, NavMesh.AllAreas)) continue;
            if (Mathf.Abs(hit.position.y - playerPos.y) > 2f) continue;

            Vector3 flatDelta = hit.position - playerPos;
            flatDelta.y = 0f;
            if (flatDelta.magnitude < Mathf.Max(playerSeparationRadius, wanderAvoidPlayerRadius)) continue;
            if (flatDelta.magnitude > wanderMaxRadius + wanderNavSampleRadius) continue;

            // Reject any waypoint whose approach path clips the Player's personal clearance
            // bubble, so a wander hop never walks straight through the Player.
            if (PathClipsPlayer(playerPos, hit.position, Mathf.Max(playerSeparationRadius, wanderAvoidPlayerRadius))) continue;

            bool tooCloseToAlly = false;
            List<SquadTeammate> mates = SquadManager.AliveTeammates;
            for (int i = 0; i < mates.Count; i++)
            {
                SquadTeammate other = mates[i];
                if (other == null || other == this || other.IsDead) continue;
                Vector3 d = other.transform.position - hit.position;
                d.y = 0f;
                if (d.magnitude < separationRadius * 0.8f)
                {
                    tooCloseToAlly = true;
                    break;
                }
            }
            if (tooCloseToAlly) continue;

            if (wanderRequireLos)
            {
                Vector3 from = playerPos + Vector3.up * wanderLosCheckHeight;
                Vector3 to = hit.position + Vector3.up * wanderLosCheckHeight;
                if (Physics.Linecast(from, to, wanderLosOutputMask(), QueryTriggerInteraction.Ignore))
                {
                    continue;
                }
            }

            point = hit.position;
            return true;
        }
        return false;
    }

    private int wanderLosOutputMask()
    {
        // Reuse pickup LOS mask: ignore Ally/Player/Weapon layers, hit world obstruction only.
        return pickupLosMask;
    }

    /// <summary>
    /// True when the straight segment self -> target passes through the Player's clearance radius.
    /// A hop whose closest approach is at its own start (t ~= 0) is moving AWAY from the Player and
    /// is NOT a clip — formation slots sit right at the clearance boundary, so counting t == 0 as a
    /// clip rejected every single wander candidate (verified: TryPickWanderPoint returned false).
    /// </summary>
    private bool PathClipsPlayer(Vector3 playerPos, Vector3 target, float clearance)
    {
        if (clearance <= 0f) return false;
        Vector3 a = transform.position;
        Vector3 b = target;
        a.y = 0f;
        b.y = 0f;
        Vector3 p = playerPos;
        p.y = 0f;

        Vector3 ab = b - a;
        float lenSqr = ab.sqrMagnitude;
        if (lenSqr < 0.0001f) return (p - a).magnitude < clearance;

        float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / lenSqr);
        if (t <= 0.02f) return false;
        Vector3 closest = a + ab * t;
        return (p - closest).magnitude < clearance;
    }

    /// <summary>If the current wander hop drifts inside the Player clearance, re-project the waypoint outward.</summary>
    private void EnforceWanderPlayerClearance(Vector3 playerPos)
    {
        float clearance = Mathf.Max(playerSeparationRadius, wanderAvoidPlayerRadius);
        if (clearance <= 0f) return;
        if (!PathClipsPlayer(playerPos, lastDestination, clearance)) return;

        // The hop would walk through the Player's bubble. Pushing the waypoint "outward" along
        // (destination - player) is NOT enough: when the waypoint sits on the far side of the
        // Player the segment still crosses the bubble (verified: seg clearance stayed 0.00).
        // So pick a fresh wander point whose approach path is clear; if none is available, fall
        // back to a point on OUR side of the bubble so the hop can never pass through the Player.
        if (TryPickWanderPoint(playerPos, out Vector3 alt))
        {
            hasDestination = false;
            wanderTimeoutAt = Time.time + wanderMoveTimeout;
            MoveToDestination(alt, Vector3.Distance(transform.position, alt));
            return;
        }

        Vector3 ownSide = transform.position - playerPos;
        ownSide.y = 0f;
        if (ownSide.sqrMagnitude < 0.0001f) ownSide = playerPos - lastDestination;
        ownSide.y = 0f;
        if (ownSide.sqrMagnitude < 0.0001f) ownSide = Vector3.forward;
        ownSide.Normalize();

        Vector3 reprojected = playerPos + ownSide * (clearance + 0.25f);
        if (!NavMesh.SamplePosition(reprojected, out NavMeshHit hit, wanderNavSampleRadius, NavMesh.AllAreas)) return;

        Vector3 flat = hit.position - playerPos;
        flat.y = 0f;
        if (flat.magnitude < clearance) return;
        // Only accept the fallback if it actually removes the clip (ally must be outside the bubble).
        if (PathClipsPlayer(playerPos, hit.position, clearance)) return;

        hasDestination = false;
        MoveToDestination(hit.position, Vector3.Distance(transform.position, hit.position));
    }

    private bool TickPickup()
    {
        if (pickupOnlyWhenUnarmed && HasWeapon) return false;
        if (pickupDetectRadius <= 0f) return false;

        if (Time.time >= nextPickupScanTime)
        {
            nextPickupScanTime = Time.time + pickupScanInterval;
            RefreshPickupTarget();
        }

        if (pickupTarget == null) return false;

        if (Time.time >= pickupDeadline || !SquadWeaponInteract.IsPickupAvailable(pickupTarget, this, pickupOnlyWhenUnarmed))
        {
            ClearPickupTarget();
            return false;
        }

        Vector3 weaponPos = pickupTarget.transform.position;
        Vector3 flatDelta = weaponPos - transform.position;
        flatDelta.y = 0f;
        float horizontal = flatDelta.magnitude;
        float vertical = Mathf.Abs(weaponPos.y - transform.position.y);

        if (horizontal <= pickupReachRadius && vertical <= pickupReachHeight && HasPickupLineOfSight(weaponPos))
        {
            GameObject target = pickupTarget;
            ClearPickupTarget();
            if (SquadWeaponInteract.TryPickupWeapon(this, target, pickupOnlyWhenUnarmed))
            {
                reactionTimer = -1f;
                isChasing = false;
                if (manager != null && manager.PlayerTransform != null) followAnchor = manager.PlayerTransform.position;
            }
            else
            {
                ReleasePickupClaim(target);
            }
            return false;
        }

        if (!agent.isOnNavMesh)
        {
            ClearPickupTarget();
            return false;
        }
        MoveToDestination(pickupDestination, Vector3.Distance(transform.position, pickupDestination));
        return true;
    }

    private void RefreshPickupTarget()
    {
        ClearPickupTarget();
        Vector3 from = transform.position;
        float bestSqr = pickupDetectRadius * pickupDetectRadius;
        GameObject best = null;
        Vector3 bestDestination = from;

        // Only physical world guns: unheld primary/secondary weapons (skip grenades, ammo, utility clutter).
        WeaponClassifier[] classifiers = FindObjectsByType<WeaponClassifier>(FindObjectsSortMode.None);
        for (int i = 0; i < classifiers.Length; i++)
        {
            WeaponClassifier cl = classifiers[i];
            if (cl == null) continue;
            GameObject candidate = cl.gameObject;
            WeaponCategory cat = cl.Category;
            if (cat != WeaponCategory.PrimaryWeapon && cat != WeaponCategory.SecondaryWeapon) continue;
            if (!SquadWeaponInteract.IsPickupAvailable(candidate, this, pickupOnlyWhenUnarmed)) continue;

            Vector3 weaponPos = cl.transform.position;
            float sqr = (weaponPos - from).sqrMagnitude;
            if (sqr > bestSqr) continue;

            Vector3 destination;
            if (NavMesh.SamplePosition(weaponPos, out NavMeshHit hit, pickupNavSampleRadius, NavMesh.AllAreas))
            {
                destination = hit.position;
            }
            else if (NavMesh.SamplePosition(weaponPos, out hit, pickupNavSampleExpandedRadius, NavMesh.AllAreas))
            {
                destination = hit.position;
            }
            else
            {
                continue;
            }

            // Reject a candidate the ally cannot actually reach. A gun resting on a table/prop
            // often samples onto a DISCONNECTED navmesh island; the agent then reports
            // PathPartial, TickDetour keeps redirecting it, and the ally loops on detour lanes
            // forever instead of returning to its formation slot (measured: ally stuck 5-12m
            // away with isDetouring=true and never reaching the idle-wander branch).
            NavMeshPath reachPath = new NavMeshPath();
            if (!NavMesh.CalculatePath(from, destination, NavMesh.AllAreas, reachPath)) continue;
            if (reachPath.status != NavMeshPathStatus.PathComplete) continue;

            if (!TryClaimPickup(candidate)) continue;

            bestSqr = sqr;
            best = candidate;
            bestDestination = destination;
        }

        if (best != null)
        {
            pickupTarget = best;
            pickupDestination = bestDestination;
            float travel = Vector3.Distance(from, bestDestination);
            pickupDeadline = Time.time + Mathf.Max(3f, (travel / Mathf.Max(0.1f, allySpeed)) * 2.5f + 2f);
        }
    }

    private bool HasPickupLineOfSight(Vector3 weaponPos)
    {
        Vector3 start = transform.position + Vector3.up * pickupLineOfSightHeight;
        // For guns on tables/props above shoulder height, trace horizontally at gun height so the
        // supporting surface itself does not count as an obstruction.
        if (weaponPos.y > start.y) start.y = weaponPos.y + 0.1f;
        Vector3 delta = weaponPos - start;
        float dist = delta.magnitude;
        if (dist < 0.05f) return true;
        if (Physics.Raycast(start, delta / dist, out RaycastHit hit, dist, pickupLosMask, QueryTriggerInteraction.Ignore))
        {
            if (pickupTarget != null && hit.collider != null && hit.collider.transform.IsChildOf(pickupTarget.transform)) return true;
            return false;
        }
        return true;
    }

    /// <summary>
    /// L4D2-style warp with expanding NavMesh sample radius. On failure stays at last valid
    /// NavMesh position and logs a warning (never warps into void). Optional
    /// <paramref name="minPlayerClearance"/> rejects any sampled point inside the Player bubble so
    /// a warp can never land on top of the Player. Resets traversal/detour state after success.
    /// Back-compat overload: untagged callers count as WarpReason.Landing (never Threshold).
    /// </summary>
    public bool TryWarp(Vector3 destination, float minPlayerClearance = 0f)
    {
        return TryWarp(destination, minPlayerClearance, WarpReason.Landing);
    }

    /// <summary>
    /// Single warp authority. Every warp in the squad funnels through here with an explicit
    /// reason so counters stay honest: a landing (zip exit / jump land) or fallback warp can
    /// never be reported as a distance-threshold warp.
    /// </summary>
    public bool TryWarp(Vector3 destination, float minPlayerClearance, WarpReason reason)
    {
        if (isDead || agent == null || !agent.enabled) return false;

        Transform player = manager != null ? manager.PlayerTransform : null;

        // Two passes: pass 0 rejects any sampled island more than 2 m off the requested height
        // (a 6 m sphere happily returns a table/upper floor instead of the landing spot the caller
        // asked for — measured: landing warps climbed 2 m back onto a table). Pass 1 keeps the old
        // unbanded behaviour so an exotic destination can never become unreachable.
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < WarpRadii.Length; i++)
            {
                if (!NavMesh.SamplePosition(destination, out NavMeshHit hit, WarpRadii[i], NavMesh.AllAreas)) continue;
                if (pass == 0 && Mathf.Abs(hit.position.y - destination.y) > 2.0f) continue;

                if (minPlayerClearance > 0f && player != null)
                {
                    Vector3 flat = hit.position - player.position;
                    flat.y = 0f;
                    if (flat.magnitude < minPlayerClearance) continue;
                }

                if (agent.Warp(hit.position))
                {
                    lastValidNavMeshPos = hit.position;
                    hasValidNavMeshPos = true;
                    hasDestination = false;
                    warpCount++;
                    lastWarpTime = Time.time;
                    lastWarpReason = reason;
                    if (reason == WarpReason.Threshold) thresholdWarpCount++;
                    else if (reason == WarpReason.Fallback) fallbackWarpCount++;
                    else landingWarpCount++;
                    NotifyWarped();
                    ResetPostWarpState();
                    return true;
                }
            }
        }

        if (Time.time >= lastWarpWarningTime)
        {
            lastWarpWarningTime = Time.time + 2f;
            Debug.LogWarning("[Squad] Warp that bai sau khi mo rong ban kinh SamplePosition; giu teammate tai vi tri NavMesh hop le cuoi cung.");
        }

        if (hasValidNavMeshPos)
        {
            agent.Warp(lastValidNavMeshPos);
        }
        return false;
    }

    /// <summary>Clean state reset after a warp so no stale path/detour/traversal state survives.</summary>
    private void ResetPostWarpState()
    {
        isDetouring = false;
        detourStallTimer = 0f;
        detourAnchorPos = transform.position;
        nextDetourScanTime = 0f;
        brokenPathStallTime = 0f;
        nextJumpTime = 0f;
        nextLedgeDropTime = 0f;
        reactionTimer = -1f;
        isChasing = false;
        isStrafing = false;
        speedBrakeFactor = 1f;
    }
}
