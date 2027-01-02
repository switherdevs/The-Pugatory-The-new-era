using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// IRON STORM combat half of <see cref="SquadTeammate"/>:
/// Ambush Gate (no pre-emptive fire until the enemy reveals the Player / Player attacks /
/// Player walks in / ATTACK order / self-defense), Strafe-Shoot orbit inside the ranged band,
/// hard ~2.0m melee lunge, LOS raycast before firing, real Bullet-prefab projectiles with
/// strict friendly-fire guards and a strict "unarmed = 0 attacks" rule.
/// Once unlocked and engaged the teammate DETACHES from follow/formation and hunts on its own,
/// only returning to the Player when no valid enemy remains (or a non-attack order arrives).
/// </summary>
public partial class SquadTeammate
{
    // Ambush Gate
    private bool ambushGateEnabled = true;
    private float ambushAwarenessRadius = 15f;
    private float playerAttackSignalWindow = 3f;
    private float playerApproachUnlockDistance = 10f;
    private float playerApproachDot = 0.5f;
    private float allyThreatUnlockRange = 18f;

    // Strafe-Shoot
    private float meleeSwitchDistance = 2f;
    private float rangedBandMin = 4f;
    private float rangedBandMax = 14f;
    private float strafeSpeed = 2.4f;
    private float strafeFlipInterval = 1.6f;
    private float strafeOrbitStep = 3.2f;
    private float attackLosHeight = 1.2f;
    private float attackLosTargetHeight = 1f;
    private float rangedFireRange = 24f;

    // Combat commitment / detach (new)
    private float combatCommitDuration = 2f;
    private float combatRepathInterval = 0.35f;
    private float combatRepathThreshold = 0.6f;
    private float meleeLungeDistance = 2f;
    private float meleeLungeBand = 1.6f;
    private float meleeLungeSpeed = 6.5f;
    private int combatBurstSize = 3;
    private float combatBurstPause = 0.45f;
    private bool combatDetachEnabled = true;
    private float combatEngagementRadius = 38f;
    private float combatClearTimeout = 1.5f;

    // Ally bullet wiring (new)
    private GameObject allyBulletPrefab;
    private float allyBulletDamage = 10f;
    private float allyBulletFireHeight = 1.15f;
    private bool allyBulletOwnerGuard = true;

    // Yield gate (new)
    private bool yieldCombatSuppress = true;
    private float yieldBlockDistance = 1f;
    private float yieldContactRadius = 0.9f;

    // Runtime combat state
    private EnemyAI attackEnemy;
    private HealthSystem attackTarget;
    private float nextAttackTime;
    private float nextEnemyScanTime;
    private float nextStrafeFlipTime;
    private int strafeSide = 1;
    private bool ambushLocked;
    private bool ambushUnlocked;
    private bool hasAttackLos;
    private bool isStrafing;

    // Commitment / detachment state
    private bool combatEngaged;
    private float combatEngageStartTime;
    private float targetLockUntil;
    private Vector3 combatAnchor;
    private float nextCombatRepathTime;
    private float combatClearTimer;
    private int burstShotsLeft = 1;
    private int combatRepathCount;
    private int bulletsFired;
    private GameObject lastBulletInstance;

    // Phase 5 smarter targeting weights (cfg-driven in InitIronStormCombat).
    private float targetLosBonus = 6f;
    private float targetThreatBonus = 8f;
    private float targetClaimPenalty = 9f;
    private float scatterCombatRadius = 7f;
    private float scatterCombatCohesiveRadius = 2.2f;
    private float scatterCombatStickyDuration = 2.5f;

    private const float ScanInterval = 0.4f;

    // Static caches (reset on SubsystemRegistration so domain reload disabled builds stay clean).
    private static GameObject s_resolvedBulletPrefab;
    private static GameObject s_runtimeBulletTemplate;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCombatStatics()
    {
        s_resolvedBulletPrefab = null;
        s_runtimeBulletTemplate = null;
    }

    public bool IsAmbushLocked => ambushLocked;
    public bool IsAmbushUnlocked => ambushUnlocked;
    public bool HasAttackLineOfSight => hasAttackLos;
    public bool IsStrafing => isStrafing;
    public EnemyAI AttackEnemy => attackEnemy;
    public float MeleeSwitchDistance => meleeSwitchDistance;
    public float RangedBandMin => rangedBandMin;
    public float RangedBandMax => rangedBandMax;

    // New observability for verification harnesses.
    public bool IsCombatEngaged => combatEngaged;
    public bool IsTargetLocked => Time.time < targetLockUntil;
    public float TargetLockUntil => targetLockUntil;
    public Vector3 CombatAnchor => combatAnchor;
    public int CombatRepathCount => combatRepathCount;
    public int BulletsFired => bulletsFired;
    public GameObject LastBulletInstance => lastBulletInstance;
    public float CombatClearTimer => combatClearTimer;

    private void InitIronStormCombat(SquadConfig cfg)
    {
        ambushGateEnabled = cfg.ambushGateEnabled;
        ambushAwarenessRadius = Mathf.Max(0f, cfg.ambushAwarenessRadius);
        playerAttackSignalWindow = Mathf.Max(0.1f, cfg.playerAttackSignalWindow);
        playerApproachUnlockDistance = Mathf.Max(0f, cfg.playerApproachUnlockDistance);
        playerApproachDot = Mathf.Clamp01(cfg.playerApproachDot);
        allyThreatUnlockRange = Mathf.Max(0f, cfg.allyThreatUnlockRange);

        meleeSwitchDistance = Mathf.Max(0.2f, cfg.meleeSwitchDistance);
        rangedBandMin = Mathf.Max(meleeSwitchDistance, cfg.rangedBandMin);
        rangedBandMax = cfg.rangedBandMax > 0f
            ? Mathf.Max(rangedBandMin, cfg.rangedBandMax)
            : Mathf.Max(rangedBandMin, maxRangedRange);
        strafeSpeed = Mathf.Max(0.1f, cfg.strafeSpeed);
        strafeFlipInterval = Mathf.Max(0.2f, cfg.strafeFlipInterval);
        strafeOrbitStep = Mathf.Max(0.5f, cfg.strafeOrbitStep);
        attackLosHeight = cfg.attackLosHeight;
        attackLosTargetHeight = cfg.attackLosTargetHeight;
        rangedFireRange = Mathf.Max(meleeSwitchDistance, cfg.rangedFireRange);

        // Commitment / detach
        combatCommitDuration = Mathf.Max(0f, cfg.combatCommitDuration);
        combatRepathInterval = Mathf.Max(0f, cfg.combatRepathInterval);
        combatRepathThreshold = Mathf.Max(0.05f, cfg.combatRepathThreshold);
        meleeLungeDistance = Mathf.Max(meleeSwitchDistance, cfg.meleeLungeDistance);
        meleeLungeBand = Mathf.Max(0f, cfg.meleeLungeBand);
        meleeLungeSpeed = Mathf.Max(0.5f, cfg.meleeLungeSpeed);
        combatBurstSize = Mathf.Max(1, cfg.combatBurstSize);
        combatBurstPause = Mathf.Max(0f, cfg.combatBurstPause);
        combatDetachEnabled = cfg.combatDetachEnabled;
        combatEngagementRadius = Mathf.Max(rangedFireRange, cfg.combatEngagementRadius);
        combatClearTimeout = Mathf.Max(0.1f, cfg.combatClearTimeout);

        // Phase 5 targeting + scatter latch weights.
        targetLosBonus = Mathf.Max(0f, cfg.targetLosBonus);
        targetThreatBonus = Mathf.Max(0f, cfg.targetThreatBonus);
        targetClaimPenalty = Mathf.Max(0f, cfg.targetClaimPenalty);
        scatterCombatRadius = Mathf.Max(1f, cfg.scatterCombatRadius);
        scatterCombatCohesiveRadius = Mathf.Max(0.5f, cfg.scatterCombatCohesiveRadius);
        scatterCombatStickyDuration = Mathf.Max(0.25f, cfg.scatterCombatStickyDuration);

        // Bullet wiring
        allyBulletPrefab = cfg.allyBulletPrefab;
        allyBulletDamage = cfg.allyBulletDamage;
        allyBulletFireHeight = cfg.allyBulletFireHeight;
        allyBulletOwnerGuard = cfg.allyBulletOwnerGuard;

        // Yield gate values are owned by SquadTeammate.Init (single write site, cfg-driven);
        // the old duplicate hardcoded writes here were a no-op that hid the declared defaults.

        strafeSide = UnityEngine.Random.value < 0.5f ? -1 : 1;
        nextStrafeFlipTime = Time.time + strafeFlipInterval;
        ambushLocked = ambushGateEnabled;
        ambushUnlocked = false;
        burstShotsLeft = combatBurstSize;
    }

    /// <summary>
    /// Auto-spot during Follow/Hold: while an enemy sits inside the Player's awareness leash the
    /// teammate switches to the combat tick (Ambush Gate still decides whether it may fire).
    /// Once the fight is joined the leash no longer applies: the ally stays detached and hunts.
    /// </summary>
    private bool TickAutoSpot()
    {
        if (manager == null) return false;

        // Detached combat: no Player leash, no formation pull — keep fighting until cleared.
        if (combatEngaged)
        {
            TickAttack();
            return true;
        }

        Transform player = manager.PlayerTransform;
        if (player == null) return false;
        if (ambushAwarenessRadius <= 0f) return false;

        if (Time.time >= nextEnemyScanTime)
        {
            nextEnemyScanTime = Time.time + ScanInterval;
            ScanNearestEnemy();
        }

        if (!IsTargetUsable(attackEnemy, attackTarget)) return false;
        if (FlatDistance(player.position, attackEnemy.transform.position) > ambushAwarenessRadius) return false;

        TickAttack();
        return true;
    }

    private void TickAttack()
    {
        // TickYield is already the highest-priority gate in Update(); no need to re-run it here.

        if (Time.time >= nextEnemyScanTime)
        {
            nextEnemyScanTime = Time.time + ScanInterval;
            ScanNearestEnemy();
        }

        if (!IsTargetUsable(attackEnemy, attackTarget))
        {
            attackEnemy = null;
            attackTarget = null;
            isStrafing = false;
            hasAttackLos = false;

            if (combatEngaged)
            {
                // Detached: hold the ground instead of being pulled back to formation while
                // waiting for the clear timeout (post-clear return).
                combatClearTimer += Time.deltaTime;
                if (agent != null && agent.isOnNavMesh) StopAgent();
                if (combatClearTimer >= combatClearTimeout)
                {
                    ClearCombatEngagement();
                    TickFallbackMovement();
                }
                return;
            }

            ambushLocked = ambushGateEnabled && !ambushUnlocked;
            TickFallbackMovement();
            return;
        }

        combatClearTimer = 0f;

        Vector3 targetPos = attackTarget.transform.position;
        float dist = Vector3.Distance(transform.position, targetPos);

        // Rotation is driven by the agent except in the melee branch (where it is stopped).
        if (agent != null) agent.updateRotation = true;

        // Ambush Gate latch: once unlocked the squad stays unlocked for this fight.
        if (ambushGateEnabled && !ambushUnlocked && EvaluateAmbushUnlock(attackEnemy, targetPos, dist))
        {
            ambushUnlocked = true;
        }
        ambushLocked = ambushGateEnabled && !ambushUnlocked;

        // Ambush Gate: no pre-emptive shot and no charge while the enemy has not revealed itself.
        if (ambushLocked)
        {
            isStrafing = false;
            hasAttackLos = false;
            TickFallbackMovement();
            return;
        }

        // Unarmed rule: a teammate without a weapon never attacks (0 shots / 0 swings).
        if (!HasWeapon)
        {
            isStrafing = false;
            hasAttackLos = false;
            if (combatEngaged) ClearCombatEngagement();
            ambushUnlocked = false;
            TickFallbackMovement();
            return;
        }

        // Detach from follow/formation/pickup/wander as soon as the fight is real.
        // FR-05/FR-06/FR-07: an ordered formation NEVER detaches — the post is authoritative.
        if (combatDetachEnabled && !combatEngaged && !IsOrderedFormation)
        {
            combatEngaged = true;
            combatEngageStartTime = Time.time;
            combatAnchor = transform.position;
            combatClearTimer = 0f;
            if (isWandering) StopWandering();
            ClearPickupTarget();
            isChasing = false;
            reactionTimer = -1f;
        }

        hasAttackLos = CheckAttackLineOfSight(attackTarget.transform, targetPos);

        // FR-05/FR-06/FR-07: ordered formation — hold the post, face the assigned direction, fire
        // from where we stand. No lunge, no strafe orbit, no chase (the post is authoritative).
        if (IsOrderedFormation)
        {
            isStrafing = false;
            DecayBlitz();
            // Keep marching to the post while firing (FR-08: transit must not freeze on contact).
            Transform orderedPlayer = manager != null ? manager.PlayerTransform : null;
            if (orderedPlayer != null) MoveToOrderPost(orderedPlayer);
            // At the post the facing is scripted; while walking the agent steers rotation.
            if (agent != null) agent.updateRotation = !atOrderPost;

            if (dist <= rangedFireRange && hasAttackLos && Time.time >= nextAttackTime)
            {
                FireAllyBullet(targetPos);
                burstShotsLeft--;
                if (burstShotsLeft <= 0)
                {
                    burstShotsLeft = Mathf.Max(1, combatBurstSize);
                    nextAttackTime = Time.time + combatBurstPause;
                }
                else
                {
                    nextAttackTime = Time.time + rangedCooldown;
                }
            }
            return;
        }

        // Close-combat switch at the hard ~2.0m threshold.
        if (dist <= meleeSwitchDistance)
        {
            isStrafing = false;
            DecayBlitz();
            if (agent != null && agent.isOnNavMesh)
            {
                StopAgent();
                agent.updateRotation = false;
            }
            FaceTarget(targetPos);
            if (hasAttackLos && Time.time >= nextAttackTime)
            {
                attackTarget.TakeDamage(meleeDamage);
                nextAttackTime = Time.time + meleeCooldown;
            }
            return;
        }

        // Ledge drop: target is clearly below us and the path is blocked -> controlled drop.
        // Phase 2: when the flow motor is active IT owns traversal (ledge drop / step-up / vault /
        // gap jump / jumppack); the Phase 1 stack must stay off or both would own the rig.
        bool motorOwnsTraversal = flowMotor != null && flowMotor.Active;

        // Phase 4 path-first: in combat too, walking/detour comes first. An air move is only
        // allowed once the path has stayed broken AND the ally stalled past the stall timeout.
        bool combatPathBroken = agent != null && agent.isOnNavMesh &&
                                (agent.pathStatus == NavMeshPathStatus.PathPartial ||
                                 agent.pathStatus == NavMeshPathStatus.PathInvalid);
        bool combatAirAllowed = !pathFirstEnabled ||
                                (combatPathBroken && p1BrokenPathStall >= pathFirstStallTimeout);

        if (!motorOwnsTraversal && combatAirAllowed && TryLedgeDrop(targetPos))
        {
            isStrafing = false;
            pathFirstAirLaunches++;
            return;
        }

        // Vault / climb / gap jump when the combat path is broken (same traversal authority as follow).
        if (!motorOwnsTraversal && combatAirAllowed && combatPathBroken && TryTraversal(targetPos))
        {
            isStrafing = false;
            pathFirstAirLaunches++;
            return;
        }

        bool lunging = dist <= Mathf.Max(meleeLungeDistance, meleeSwitchDistance) + meleeLungeBand;

        if (agent != null && agent.isOnNavMesh)
        {
            if (lunging)
            {
                // Decisive melee lunge: charge straight to the ~2.0m switch instead of hovering.
                isStrafing = false;
                MoveCombatToward(targetPos, dist, meleeLungeSpeed);
            }
            else if (dist > rangedBandMax || dist < rangedBandMin)
            {
                // Outside the firing band (too far or too close to the 2.0m switch): reposition.
                // FR-01: a free ally approaches its OWN flank wedge, never the enemy's feet, so
                // the 4 capsules fan out on the way in instead of converging on one point.
                isStrafing = false;
                Vector3 approach = IsOrderedFormation ? targetPos : ResolveScatterPoint(targetPos, dist);
                MoveCombatToward(approach, dist, -1f);
            }
            else
            {
                // Inside the band: orbit/reposition while firing.
                TickStrafe(targetPos, dist);
            }
        }

        if (dist > rangedFireRange) return;
        if (!hasAttackLos) return;
        if (Time.time < nextAttackTime) return;

        // Real Bullet-prefab projectile from the project weapon pipeline.
        FireAllyBullet(targetPos);

        // Burst cadence: combatBurstSize shots spaced by rangedCooldown, then a short pause.
        burstShotsLeft--;
        if (burstShotsLeft <= 0)
        {
            burstShotsLeft = Mathf.Max(1, combatBurstSize);
            nextAttackTime = Time.time + combatBurstPause;
        }
        else
        {
            nextAttackTime = Time.time + rangedCooldown;
        }
    }

    // ---------------------------------------------------------------------
    // Ambush Gate
    // ---------------------------------------------------------------------

    private bool EvaluateAmbushUnlock(EnemyAI enemy, Vector3 targetPos, float distToEnemy)
    {
        // (3) Explicit Wheel Chat ATTACK order.
        if (command == SquadCommand.Attack) return true;

        // (1) The Player just landed a weapon/melee hit.
        if (PlayerAttackSignal.WasRaisedWithin(playerAttackSignalWindow)) return true;

        Transform player = manager != null ? manager.PlayerTransform : null;
        if (player == null) return false;
        Vector3 playerPos = player.position;

        EnemyTargetSensor sensor = enemy.Sensor;

        // The enemy's sensor has actually detected the Player (not merely any ally).
        if (sensor != null && sensor.CurrentTarget == player) return true;

        // (2) The Player is walking toward the enemy inside the approach radius.
        if (playerApproachUnlockDistance > 0f)
        {
            Vector3 toEnemy = targetPos - playerPos;
            toEnemy.y = 0f;
            float flat = toEnemy.magnitude;
            if (flat > 0.05f && flat <= playerApproachUnlockDistance)
            {
                Vector3 playerVel = ReadPlayerVelocity(player);
                playerVel.y = 0f;
                if (playerVel.sqrMagnitude > 0.04f &&
                    Vector3.Dot(playerVel.normalized, toEnemy / flat) >= playerApproachDot)
                {
                    return true;
                }
            }
        }

        // Self-defense: the enemy is targeting an ally (not the Player).
        if (sensor != null && sensor.CurrentTarget != null && sensor.CurrentTarget != player)
        {
            SquadTeammate targeted = sensor.CurrentTarget.GetComponent<SquadTeammate>();
            if (targeted == null) targeted = sensor.CurrentTarget.GetComponentInParent<SquadTeammate>();
            if (targeted != null && !targeted.IsDead) return true;
        }

        // Self-defense fallback: the enemy is already in Attack state next to the squad.
        if (allyThreatUnlockRange > 0f && distToEnemy <= allyThreatUnlockRange &&
            enemy.CurrentState == EnemyState.Attack)
        {
            return true;
        }

        return false;
    }

    private static Vector3 ReadPlayerVelocity(Transform player)
    {
        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null && cc.velocity.sqrMagnitude > 0.04f) return cc.velocity;
        Rigidbody rb = player.GetComponent<Rigidbody>();
        if (rb != null && rb.linearVelocity.sqrMagnitude > 0.04f) return rb.linearVelocity;
        return Vector3.zero;
    }

    // ---------------------------------------------------------------------
    // Targeting / LOS
    // ---------------------------------------------------------------------

    private static bool IsTargetUsable(EnemyAI enemy, HealthSystem hp)
    {
        if (enemy == null || enemy.IsDead) return false;
        if (hp == null || hp.DaChet) return false;
        if (!enemy.gameObject.activeInHierarchy) return false;
        return true;
    }

    private void ScanNearestEnemy()
    {
        // Commitment window: never swap a live, locked target mid-fight (no hesitation).
        if (IsTargetUsable(attackEnemy, attackTarget) && Time.time < targetLockUntil)
        {
            return;
        }

        // Decision H: the extended leash is only unlocked by the three combat formations; every
        // other state (Follow, Rally, MoveToArea transit) keeps the default scatter leash.
        float scanRadius;
        if (HasExtendedLeash)
        {
            scanRadius = Mathf.Max(combatEngagementRadiusOrdered, rangedFireRange);
        }
        else
        {
            scanRadius = combatEngaged ? Mathf.Max(combatEngagementRadius, rangedFireRange) : rangedFireRange;
        }

        // Phase 5 smarter targeting: score instead of pure nearest.
        //   score = distance
        //         - LOS bonus        (a target we can actually shoot right now is worth more)
        //         - threat bonus     (the enemy is currently engaging the Player / an ally)
        //         + claim penalty    (another ally already claimed this enemy -> less overkill)
        // Lower score wins. Distance stays the dominant term so behaviour degrades gracefully.
        EnemyAI best = null;
        HealthSystem bestHp = null;
        float bestScore = float.MaxValue;
        float scanSqr = scanRadius * scanRadius;
        Transform player = manager != null ? manager.PlayerTransform : null;

        var all = EnemyAI.AllEnemies;
        for (int i = 0; i < all.Count; i++)
        {
            EnemyAI enemy = all[i];
            if (enemy == null || enemy.IsDead) continue;
            if (!enemy.gameObject.activeInHierarchy) continue;

            float sqr = (enemy.transform.position - transform.position).sqrMagnitude;
            if (sqr > scanSqr) continue;

            HealthSystem hp = enemy.GetComponent<HealthSystem>();
            if (hp == null) hp = enemy.GetComponentInParent<HealthSystem>();
            if (hp == null || hp.DaChet) continue;

            float score = Mathf.Sqrt(sqr);

            // Grapple rescue priority (approved scope-lock exception): an enemy holding the Player
            // in a QTE is always the primary target, whatever the distance/claim penalties say.
            if (EnemyGrappleController.ActiveGrappler != null
                && enemy.transform == EnemyGrappleController.ActiveGrappler)
            {
                score -= 100f;
            }

            // LOS bonus: no friendly/geometry blocker between us and the enemy.
            if (CheckAttackLineOfSight(enemy.transform, enemy.transform.position))
            {
                score -= targetLosBonus;
            }

            // Threat bonus: this enemy is already engaging the Player or a squad member.
            EnemyTargetSensor sensor = enemy.Sensor;
            if (sensor != null && sensor.CurrentTarget != null)
            {
                if (player != null && sensor.CurrentTarget == player) score -= targetThreatBonus;
                else if (sensor.CurrentTarget.GetComponentInParent<SquadTeammate>() != null) score -= targetThreatBonus * 0.75f;
            }
            else if (enemy.CurrentState == EnemyState.Attack)
            {
                score -= targetThreatBonus * 0.5f;
            }

            // Overkill de-stacking: every other ally already locked on this enemy costs us.
            score += CountOtherClaimants(enemy) * targetClaimPenalty;

            if (score < bestScore)
            {
                bestScore = score;
                best = enemy;
                bestHp = hp;
            }
        }

        attackEnemy = best;
        attackTarget = bestHp;
        if (best != null)
        {
            targetLockUntil = Time.time + combatCommitDuration;
            if (!combatEngaged) combatAnchor = best.transform.position;
        }
    }

    /// <summary>How many OTHER living allies currently have this enemy as their combat target.</summary>
    private int CountOtherClaimants(EnemyAI enemy)
    {
        if (enemy == null) return 0;
        int count = 0;
        var mates = SquadManager.AliveTeammates;
        for (int i = 0; i < mates.Count; i++)
        {
            SquadTeammate other = mates[i];
            if (other == null || other == this || other.IsDead) continue;
            if (other.AttackEnemy == enemy) count++;
        }
        return count;
    }

    private bool CheckAttackLineOfSight(Transform target, Vector3 targetPos)
    {
        Vector3 from = transform.position + Vector3.up * attackLosHeight;
        Vector3 to = targetPos + Vector3.up * attackLosTargetHeight;
        Vector3 delta = to - from;
        float dist = delta.magnitude;
        if (dist < 0.05f) return true;

        if (!Physics.Raycast(from, delta / dist, out RaycastHit hit, dist, pickupLosMask, QueryTriggerInteraction.Ignore))
        {
            return true;
        }

        // Hitting the target's own body counts as clear LOS.
        if (target != null && hit.collider != null)
        {
            Transform ht = hit.collider.transform;
            if (ht == target || ht.IsChildOf(target)) return true;
        }
        return false;
    }

    // ---------------------------------------------------------------------
    // Strafe-Shoot / decisive movement
    // ---------------------------------------------------------------------

    /// <summary>
    /// Decisive approach/charge. Destination is only re-issued once per
    /// <see cref="combatRepathInterval"/> AND only when the target drifted past
    /// <see cref="combatRepathThreshold"/>, which kills the per-frame SetDestination thrash.
    /// </summary>
    private void MoveCombatToward(Vector3 targetPos, float dist, float speedOverride)
    {
        if (agent == null || !agent.isOnNavMesh) return;

        speedBrakeFactor = 1f;
        if (speedOverride > 0f)
        {
            DecayBlitz();
        }
        else
        {
            UpdateBlitz(dist, chasing: true);
        }

        agent.isStopped = false;

        if (Time.time >= nextCombatRepathTime &&
            (!hasDestination || Vector3.Distance(targetPos, lastDestination) > combatRepathThreshold))
        {
            agent.SetDestination(targetPos);
            lastDestination = targetPos;
            hasDestination = true;
            nextCombatRepathTime = Time.time + combatRepathInterval;
            combatRepathCount++;
        }

        if (speedOverride > 0f) ApplyAgentSpeed(speedOverride);
        else ApplyAgentSpeed();
    }

    private void TickStrafe(Vector3 targetPos, float dist)
    {
        if (agent == null || !agent.isOnNavMesh) return;

        isStrafing = true;
        DecayBlitz();
        speedBrakeFactor = 1f;
        agent.isStopped = false;

        if (Time.time >= nextStrafeFlipTime)
        {
            nextStrafeFlipTime = Time.time + strafeFlipInterval;
            strafeSide = -strafeSide;
        }

        // Repath throttle: the orbit waypoint is recomputed from the live position, so without
        // this gate SetDestination ran every single frame (the old thrash).
        if (Time.time < nextCombatRepathTime)
        {
            ApplyAgentSpeed(strafeSpeed);
            return;
        }

        Vector3 toSelf = transform.position - targetPos;
        toSelf.y = 0f;
        if (toSelf.sqrMagnitude < 0.0001f) toSelf = -transform.forward;
        toSelf.Normalize();

        float desiredRadius = Mathf.Clamp(dist, rangedBandMin + 0.4f, Mathf.Max(rangedBandMin + 0.5f, rangedBandMax - 0.4f));

        // FR-01 scatter hunt: with no formation order active each ally owns its own wedge around
        // the target (bearing derived from the alive index) so 4 capsules fan out instead of
        // clumping on one side. The wedge never exceeds scatterFlankRadius from the target.
        if (scatterFlankRadius > 0f && !IsOrderedFormation)
        {
            Vector3 scatterPoint = ResolveScatterPoint(targetPos, dist);
            ApplyCombatAvoidance(ref scatterPoint);
            if (!hasDestination || Vector3.Distance(scatterPoint, lastDestination) > combatRepathThreshold)
            {
                // The wedge point is the destination itself. It MUST NOT be lerped toward the ally's
                // current position: a per-frame Lerp (deltaTime * combatManeuverSmoothing) put the
                // destination ~0.4 m ahead, which is below agent.stoppingDistance (0.5 m), so the
                // agent never moved and all 4 allies froze on the spot (measured: dest == own
                // position, vel 0.0 for 18 s, minPair 0.70 m). Repath thrash is already prevented
                // by the nextCombatRepathTime throttle above plus combatRepathThreshold.
                agent.SetDestination(scatterPoint);
                lastDestination = scatterPoint;
                hasDestination = true;
                combatRepathCount++;
            }
            nextCombatRepathTime = Time.time + combatRepathInterval;
            ApplyAgentSpeed(strafeSpeed);
            return;
        }

        // Orbit around the target on a fixed angular step; radial bias keeps it inside the band.
        float orbitAngle = Mathf.Clamp(strafeOrbitStep * 9f, 22f, 55f) * strafeSide;
        Vector3 orbitDir = Quaternion.AngleAxis(orbitAngle, Vector3.up) * toSelf;

        Vector3 candidate = targetPos + orbitDir * desiredRadius;

        if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2f, NavMesh.AllAreas))
        {
            candidate = hit.position;
        }
        else
        {
            candidate = transform.position + orbitDir * (strafeOrbitStep * 0.5f);
            if (!NavMesh.SamplePosition(candidate, out hit, 2f, NavMesh.AllAreas))
            {
                ApplyAgentSpeed(strafeSpeed);
                return;
            }
            candidate = hit.position;
        }

        // Apply combat collision avoidance (allies + enemies) and maneuver smoothing
        ApplyCombatAvoidance(ref candidate);

        if (!hasDestination || Vector3.Distance(candidate, lastDestination) > combatRepathThreshold)
        {
            Vector3 smoothedCandidate = Vector3.Lerp(transform.position, candidate, Time.deltaTime * combatManeuverSmoothing);
            agent.SetDestination(smoothedCandidate);
            lastDestination = smoothedCandidate;
            hasDestination = true;
            combatRepathCount++;
        }
        nextCombatRepathTime = Time.time + combatRepathInterval;

        ApplyAgentSpeed(strafeSpeed);
    }

    /// <summary>
    /// FR-01: personal flank wedge around the target. The bearing is derived from the ally's own
    /// slot bearing so the 4 capsules fan out to 4 different quadrants and never stack.
    /// Phase 5: the wedge radius is driven by the "Phân tán chiến đấu" latch — ON = wide spread
    /// (scatterCombatRadius), OFF = cohesive combat spacing (scatterCombatCohesiveRadius). The
    /// resolved point is cached for scatterCombatStickyDuration so the anchor is STICKY and the
    /// ally never ping-pongs between two re-resolved points. Falls back to the plain target when
    /// no NavMesh point exists on the wedge (never returns an off-mesh destination).
    /// </summary>
    private Vector3 ResolveScatterPoint(Vector3 targetPos, float dist)
    {
        if (scatterFlankRadius <= 0f) return targetPos;

        int targetId = attackTarget != null ? attackTarget.GetInstanceID() : 0;
        bool latchOn = SquadManager.ScatterCombat;
        bool cacheValid = scatterCacheTargetId == targetId &&
                          scatterCacheLatch == latchOn &&
                          Time.time < scatterCacheUntil &&
                          scatterPointCache != Vector3.zero;
        if (cacheValid)
        {
            return scatterPointCache;
        }

        // Bearing seeded from the formation slot angle so the wedge is stable across the fight
        // and distinct per ally (slots are 90 deg apart for 4 teammates).
        float slotBearing = Mathf.Atan2(slotOffset.x, slotOffset.z) * Mathf.Rad2Deg;
        float personalAngle = slotBearing + strafeSide * 18f;
        Vector3 wedge = Quaternion.Euler(0f, personalAngle, 0f) * Vector3.forward;

        // Phase 5 latch: ON spreads wide, OFF keeps cohesive spacing. Both stay inside the
        // ranged band floor so a cohesive ally still fires instead of hugging the target.
        float bandFloor = rangedBandMin + 0.5f;
        float flankCeil = Mathf.Max(bandFloor, scatterFlankRadius);
        float wedgeRadius;
        if (SquadManager.ScatterCombat)
        {
            // "Phân tán chiến đấu" ON: the wedge radius is the wide scatter radius itself, so the
            // squad actually spreads out to scatterCombatRadius instead of hugging its current
            // distance (a Min(dist, radius) clamp made ON and OFF indistinguishable at close range).
            wedgeRadius = Mathf.Clamp(scatterCombatRadius, bandFloor, flankCeil);
        }
        else
        {
            // OFF: cohesive - never push further out than the ally already is, floored at the
            // ranged band floor so it still has a firing lane.
            float cohesiveRadius = Mathf.Clamp(scatterCombatCohesiveRadius, bandFloor, flankCeil);
            wedgeRadius = Mathf.Clamp(Mathf.Min(dist, cohesiveRadius), bandFloor, flankCeil);
        }

        Vector3 scatterPoint = targetPos + wedge * wedgeRadius;
        Vector3 resolved = targetPos;
        if (NavMesh.SamplePosition(scatterPoint, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
        {
            resolved = hit.position;
        }

        scatterPointCache = resolved;
        scatterCacheTargetId = targetId;
        scatterCacheLatch = latchOn;
        scatterCacheUntil = Time.time + scatterCombatStickyDuration;
        return resolved;
    }

    private void ApplyCombatAvoidance(ref Vector3 dest)
    {
        Vector3 pos = transform.position;
        Vector3 avoidance = Vector3.zero;

        // 1. Avoid other teammates
        var mates = SquadManager.AliveTeammates;
        for (int i = 0; i < mates.Count; i++)
        {
            SquadTeammate other = mates[i];
            if (other == null || other == this) continue;
            Vector3 diff = pos - other.transform.position;
            diff.y = 0f;
            float d = diff.magnitude;
            if (d > 0.001f && d < combatAllyAvoidRadius)
            {
                avoidance += (diff / d) * (combatAllyAvoidRadius - d) * combatAllyAvoidWeight;
            }
        }

        // 2. Avoid enemies (prevent nose-stacking while maintaining engagement distance)
        var allEnemies = EnemyAI.AllEnemies;
        for (int i = 0; i < allEnemies.Count; i++)
        {
            EnemyAI enemy = allEnemies[i];
            if (enemy == null || enemy.IsDead) continue;
            Vector3 diff = pos - enemy.transform.position;
            diff.y = 0f;
            float d = diff.magnitude;
            if (d > 0.001f && d < combatEnemyAvoidRadius)
            {
                avoidance += (diff / d) * (combatEnemyAvoidRadius - d) * combatEnemyAvoidWeight;
            }
        }

        if (avoidance.sqrMagnitude > 0.001f)
        {
            dest += avoidance;
            if (NavMesh.SamplePosition(dest, out NavMeshHit hit, 2f, NavMesh.AllAreas))
            {
                dest = hit.position;
            }
        }
    }

    private void FaceTarget(Vector3 targetPos)
    {
        Vector3 dir = targetPos - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) return;
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), Time.deltaTime * 12f);
    }

    // ---------------------------------------------------------------------
    // Detach / post-clear return
    // ---------------------------------------------------------------------

    private void ClearCombatEngagement()
    {
        combatEngaged = false;
        combatClearTimer = 0f;
        combatEngageStartTime = 0f;
        attackEnemy = null;
        attackTarget = null;
        targetLockUntil = 0f;
        ambushUnlocked = false;
        ambushLocked = ambushGateEnabled;
        isStrafing = false;
        hasAttackLos = false;
        hasDestination = false;
        nextCombatRepathTime = 0f;
        burstShotsLeft = Mathf.Max(1, combatBurstSize);
    }

    // ---------------------------------------------------------------------
    // Real Bullet prefab firing
    // ---------------------------------------------------------------------

    private void FireAllyBullet(Vector3 targetPos)
    {
        Vector3 flatDir = targetPos - transform.position;
        flatDir.y = 0f;
        if (flatDir.sqrMagnitude < 0.0001f) flatDir = transform.forward;
        flatDir.Normalize();

        Vector3 muzzle = transform.position + Vector3.up * allyBulletFireHeight + flatDir * 0.55f;
        Vector3 aim = targetPos + Vector3.up * attackLosTargetHeight;
        Vector3 shootDir = aim - muzzle;
        if (shootDir.sqrMagnitude < 0.0001f) shootDir = flatDir;
        shootDir.Normalize();

        Quaternion shootRot = Quaternion.LookRotation(shootDir, Vector3.up);

        GameObject prefab = ResolveAllyBulletPrefab();
        GameObject bulletGo = null;
        if (prefab != null)
        {
            bulletGo = Instantiate(prefab, muzzle, shootRot);
        }
        else
        {
            GameObject template = GetRuntimeBulletTemplate();
            if (template != null)
            {
                bulletGo = Instantiate(template, muzzle, shootRot);
                bulletGo.SetActive(true);
            }
        }
        if (bulletGo == null) return;

        Bullet bullet = bulletGo.GetComponent<Bullet>();
        if (bullet != null)
        {
            if (allyBulletDamage > 0f) bullet.SetDamage(allyBulletDamage);
            if (allyBulletOwnerGuard)
            {
                bullet.SetOwner(transform);
                GuardAllyBulletCollisions(bulletGo);
            }
            bullet.Initialize(shootDir);
        }

        bulletsFired++;
        lastBulletInstance = bulletGo;
    }

    /// <summary>
    /// Strict friendly-fire guard: an ally bullet must never be able to touch the Player or any
    /// squadmate. Colliders are paired out explicitly in addition to the Bullet-side guard.
    /// </summary>
    private void GuardAllyBulletCollisions(GameObject bulletGo)
    {
        Collider bulletCol = bulletGo.GetComponent<Collider>();
        if (bulletCol == null) return;

        Transform player = manager != null ? manager.PlayerTransform : null;
        if (player == null)
        {
            GameObject found = GameObject.FindGameObjectWithTag("Player");
            if (found != null) player = found.transform;
        }
        if (player != null)
        {
            IgnoreColliderPairs(bulletCol, player.GetComponentsInChildren<Collider>(true));
        }

        List<SquadTeammate> mates = SquadManager.AliveTeammates;
        for (int i = 0; i < mates.Count; i++)
        {
            if (mates[i] == null) continue;
            IgnoreColliderPairs(bulletCol, mates[i].GetComponentsInChildren<Collider>(true));
        }
    }

    private static void IgnoreColliderPairs(Collider bulletCol, Collider[] others)
    {
        if (bulletCol == null || others == null) return;
        for (int i = 0; i < others.Length; i++)
        {
            if (others[i] == null) continue;
            Physics.IgnoreCollision(bulletCol, others[i], true);
        }
    }

    private GameObject ResolveAllyBulletPrefab()
    {
        if (allyBulletPrefab != null) return allyBulletPrefab;

        if (heldWeapon != null)
        {
            GameObject fromHeld = ExtractBulletPrefab(heldWeapon);
            if (fromHeld != null) return fromHeld;
        }

        if (s_resolvedBulletPrefab != null) return s_resolvedBulletPrefab;

        // 1) Reuse the bullet prefab of the Player's CURRENT weapon (true Player-bullet reuse).
        WeaponSwitcher switcher = FindFirstObjectByType<WeaponSwitcher>();
        if (switcher != null)
        {
            GameObject fromPlayerWeapon = ExtractBulletPrefab(switcher.CurrentWeaponObject);
            if (fromPlayerWeapon != null)
            {
                s_resolvedBulletPrefab = fromPlayerWeapon;
                return fromPlayerWeapon;
            }
        }

        // 2) Any weapon owned by the Player hierarchy.
        Transform player = manager != null ? manager.PlayerTransform : null;
        if (player != null)
        {
            MonoBehaviour[] playerComps = player.GetComponentsInChildren<MonoBehaviour>(true);
            GameObject fromPlayer = ExtractBulletPrefabFrom(playerComps);
            if (fromPlayer != null)
            {
                s_resolvedBulletPrefab = fromPlayer;
                return fromPlayer;
            }
        }

        // 3) Scene-wide fallback, preferring the canonical Player bullet prefab by name.
        WeaponClassifier[] classifiers = FindObjectsByType<WeaponClassifier>(FindObjectsSortMode.None);
        GameObject fallback = null;
        for (int i = 0; i < classifiers.Length; i++)
        {
            WeaponClassifier cl = classifiers[i];
            if (cl == null) continue;
            GameObject prefab = ExtractBulletPrefab(cl.gameObject);
            if (prefab == null) continue;
            if (prefab.name == "Dan_player")
            {
                s_resolvedBulletPrefab = prefab;
                return prefab;
            }
            if (fallback == null) fallback = prefab;
        }
        if (fallback != null) s_resolvedBulletPrefab = fallback;
        return fallback;
    }

    private static GameObject ExtractBulletPrefab(GameObject weapon)
    {
        if (weapon == null) return null;
        return ExtractBulletPrefabFrom(weapon.GetComponentsInChildren<MonoBehaviour>(true));
    }

    private static GameObject ExtractBulletPrefabFrom(MonoBehaviour[] comps)
    {
        if (comps == null) return null;
        for (int i = 0; i < comps.Length; i++)
        {
            MonoBehaviour mb = comps[i];
            if (mb == null) continue;
            FieldInfo field = mb.GetType().GetField(
                "bulletPrefab",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field == null) continue;
            GameObject prefab = field.GetValue(mb) as GameObject;
            if (prefab != null) return prefab;
        }
        return null;
    }

    private static GameObject GetRuntimeBulletTemplate()
    {
        if (s_runtimeBulletTemplate != null) return s_runtimeBulletTemplate;

        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "SquadBulletTemplate";
        go.transform.localScale = new Vector3(0.1f, 0.1f, 0.28f);
        Rigidbody rb = go.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        go.AddComponent<Bullet>();
        go.SetActive(false);
        s_runtimeBulletTemplate = go;
        return go;
    }
}
