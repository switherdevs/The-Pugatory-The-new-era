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

    private static readonly System.Collections.Generic.HashSet<int> s_claimedPickupIds = new System.Collections.Generic.HashSet<int>();
    private static readonly float[] WarpRadii = { 6f, 12f, 20f };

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
    public bool IsWandering => isWandering;
    public bool IsChasing => isChasing;
    public bool IsPickingUp => pickupTarget != null;
    public bool IsReactionPending => reactionTimer >= 0f;
    public bool IsYielding => isYielding;
    public bool IsCatchUpSprinting => catchUpActive;
    public float CatchUpBlend => catchUpBlend;
    public float CurrentSpeedSetting => agent != null ? agent.speed : allySpeed;
    public Vector3 FollowAnchor => followAnchor;

    public void Init(SquadManager owner, Vector3 formationOffset)
    {
        manager = owner;
        slotOffset = formationOffset;
        SquadConfig cfg = SquadConfig.Active;
        rangedMeleeThreshold = Mathf.Max(0f, cfg.rangedMeleeThreshold);
        maxRangedRange = Mathf.Max(0.1f, cfg.maxRangedRange);
        warpTriggerDistance = Mathf.Max(30f, cfg.warpTriggerDistance);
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
        yieldCombatSuppress = true;
        yieldBlockDistance = Mathf.Max(0.1f, 1.2f);
        yieldContactRadius = Mathf.Max(0.1f, 0.75f);

        catchUpEnabled = cfg.catchUpEnabled;
        catchUpActivationDistance = Mathf.Max(0f, cfg.catchUpActivationDistance);
        catchUpReleaseDistance = Mathf.Clamp(cfg.catchUpReleaseDistance, 0f, catchUpActivationDistance);
        catchUpSpeedMultiplier = Mathf.Max(1f, cfg.catchUpSpeedMultiplier);
        catchUpRampTime = Mathf.Max(0.01f, cfg.catchUpRampTime);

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

        // IRON STORM subsystems (ambush/strafe, mobility/ledge-drop, lane detour).
        InitIronStormCombat(cfg);
        InitIronStormTraversal(cfg);
        InitIronStormDetour(cfg);
        ApplyAgentTuning();
        ApplyAgentSpeed();

        if (agent != null && agent.isOnNavMesh)
        {
            lastValidNavMeshPos = transform.position;
            hasValidNavMeshPos = true;
        }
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
        if ((command == SquadCommand.HoldPosition || command == SquadCommand.Follow) && agent != null && agent.isOnNavMesh)
        {
            StopAgent();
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

    private void Update()
    {
        if (isDead) return;
        if (agent == null) return;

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
            lastValidNavMeshPos = transform.position;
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
        if (distToPlayer > warpTriggerDistance)
        {
            StopWandering();
            ClearPickupTarget();
            TryWarp(ResolveSlotPosition());
            return;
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

        // Task 2: fallback warp — last resort when pathing, detour, and traversal are all
        // exhausted and the agent is stuck on a broken path chasing the slot. Warps only to a
        // valid NavMesh point near the Player, never into void. Gated by fallbackWarpCooldown.
        if (agent != null && agent.isOnNavMesh && !agent.isStopped &&
            agent.velocity.sqrMagnitude < 0.04f &&
            (agent.pathStatus == NavMeshPathStatus.PathPartial ||
             agent.pathStatus == NavMeshPathStatus.PathInvalid))
        {
            TryFallbackWarp(playerPos);
        }
    }

    private Vector3 ResolveSlotPosition()
    {
        Transform player = manager != null ? manager.PlayerTransform : null;
        if (player == null) return transform.position;
        Vector3 worldOffset = player.rotation * slotOffset;
        return player.position + worldOffset;
    }

    private Vector3 ApplySeparation(Vector3 destination, Vector3 playerPos)
    {
        // Ally-vs-ally spacing is applied FIRST: each push can move the destination, so the
        // Player bubble clamp must run LAST or a cluster of allies can shove the destination
        // back inside the Player's personal radius (observed ally arriving at 0.2m from Player).
        if (separationRadius > 0f)
        {
            List<SquadTeammate> mates = SquadManager.AliveTeammates;
            for (int i = 0; i < mates.Count; i++)
            {
                SquadTeammate other = mates[i];
                if (other == null || other == this || other.IsDead) continue;
                Vector3 delta = destination - other.transform.position;
                delta.y = 0f;
                float d = delta.magnitude;
                if (d < separationRadius)
                {
                    Vector3 dir = d > 0.001f ? delta / d : -transform.forward;
                    destination += dir * ((separationRadius - d) * 0.75f);
                }
            }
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
        if (agent == null || !agent.isOnNavMesh) return;

        // NavMesh-project the destination BEFORE handing it to the agent. SetDestination does its
        // own projection, and when the Player stands on elevated/uneven ground the formation slot
        // (derived from the Player's world position) is off-mesh: the agent silently snapped it to
        // a navmesh point INSIDE the Player's bubble (measured 0.79m from the Player, ally ended at
        // flat=0.37m). Resolve it here so the bubble clamp survives the NavMesh projection.
        destination = ResolveNavMeshDestination(destination);
        destination = SteerAroundPlayer(destination);

        // Obstacle/lane detour owns the destination while a broken path or a stall is active.
        if (TickDetour(destination)) return;

        // Task 2: traversal (jump up / gap jump) when we have an active destination whose
        // NavMesh path is broken and detour found no lane. Never short-circuits a valid route.
        if (hasDestination &&
            (agent.pathStatus == NavMeshPathStatus.PathPartial ||
             agent.pathStatus == NavMeshPathStatus.PathInvalid) &&
            TryTraversal(destination))
        {
            return;
        }

        if (!hasDestination || Vector3.Distance(destination, lastDestination) > destinationRepathThreshold)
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

        if (!NavMesh.SamplePosition(destination, out NavMeshHit hit, 3f, NavMesh.AllAreas))
        {
            return destination;
        }

        Vector3 flat = hit.position - playerPos;
        flat.y = 0f;
        if (flat.magnitude >= clearance) return hit.position;

        // Projection landed inside the bubble: steer the waypoint to our own side of the Player.
        Vector3 dir = flat.sqrMagnitude > 0.0001f ? flat.normalized : (transform.position - playerPos);
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) dir = Vector3.forward;
        dir.Normalize();

        Vector3 pushed = playerPos + dir * (clearance + 0.25f);
        if (NavMesh.SamplePosition(pushed, out NavMeshHit pushedHit, 3f, NavMesh.AllAreas))
        {
            Vector3 pushedFlat = pushedHit.position - playerPos;
            pushedFlat.y = 0f;
            if (pushedFlat.magnitude >= clearance) return pushedHit.position;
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
        if (!NavMesh.SamplePosition(skirt, out NavMeshHit hit, 2.5f, NavMesh.AllAreas)) return destination;
        Vector3 hitFlat = hit.position - playerPos;
        hitFlat.y = 0f;
        if (hitFlat.magnitude < clearance) return destination;
        return hit.position;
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
    /// NavMesh position and logs a warning (never warps into void).
    /// </summary>
    public bool TryWarp(Vector3 destination)
    {
        if (isDead || agent == null) return false;

        for (int i = 0; i < WarpRadii.Length; i++)
        {
            if (NavMesh.SamplePosition(destination, out NavMeshHit hit, WarpRadii[i], NavMesh.AllAreas))
            {
                bool ok = agent.enabled && agent.Warp(hit.position);
                if (ok)
                {
                    lastValidNavMeshPos = hit.position;
                    hasValidNavMeshPos = true;
                    hasDestination = false;
                    return true;
                }
            }
        }

        if (Time.time >= lastWarpWarningTime)
        {
            lastWarpWarningTime = Time.time + 2f;
            Debug.LogWarning("[Squad] Warp that bai sau khi mo rong ban kinh SamplePosition; giu teammate tai vi tri NavMesh hop le cuoi cung.");
        }

        if (hasValidNavMeshPos && agent.enabled)
        {
            agent.Warp(lastValidNavMeshPos);
        }
        return false;
    }
}
