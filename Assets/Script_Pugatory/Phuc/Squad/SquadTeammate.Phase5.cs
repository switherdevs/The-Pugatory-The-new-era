using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// IRON STORM Phase 5 half of <see cref="SquadTeammate"/>:
///   * dedicated head/visor child node (never touches the NavMeshAgent or the HUD anchor),
///   * damped, clamped head gaze with a strict priority chain
///     combat target -> rescue/order direction -> travel velocity -> Player gaze,
///   * "Gọi giúp đỡ" (Rescue Player) high-priority recall/escort that overrides routine posts
///     and scatter until arrival, timeout or a new order.
/// </summary>
public partial class SquadTeammate
{
    // ---- Head / gaze ----
    // The ally body mesh is a 2 m capsule spanning local y -1..+1, so the head pivot sits just
    // above the hull at +1.20 (head sphere half-height 0.18 -> head bottom 1.02 > hull top 1.00).
    // The earlier +0.72 buried the head + visor INSIDE the body and made them invisible in game —
    // caught by the screenshot pass.
    public const float HeadLocalOffset = 1.20f;
    private Transform headPivot;
    private Transform headVisor;
    private float headYawDeg;
    private float headPitchDeg;
    private float headTurnSpeedDeg = 420f;
    private float headYawLimitDeg = 75f;
    private float headPitchLimitDeg = 32f;
    private float headPlayerGazeRange = 30f;
    private int headGazeSource;

    // ---- Rescue Player ----
    private bool rescueActive;
    private float rescueStartTime;
    private float rescueTimeout = 8f;
    private float rescueArriveRadius = 2.4f;
    private float rescueSlotRadius = 1.6f;
    private float rescueSpeedMultiplier = 1.4f;
    private int rescueStartCount;
    private int rescueArriveCount;
    private int rescueTimeoutCount;

    /// <summary>Gaze source codes: 0 = idle/rest, 1 = combat target, 2 = rescue/order, 3 = velocity, 4 = Player.</summary>
    public int HeadGazeSource => headGazeSource;
    public bool HasHeadNode => headPivot != null;
    public float HeadYawDegrees => headYawDeg;
    public float HeadPitchDegrees => headPitchDeg;
    public Vector3 HeadWorldPosition => headPivot != null ? headPivot.position : transform.position + Vector3.up * HeadLocalOffset;
    public Vector3 HeadForward => headPivot != null ? headPivot.forward : transform.forward;
    public bool IsRescuing => rescueActive;
    public int RescueStartCount => rescueStartCount;
    public int RescueArriveCount => rescueArriveCount;
    public int RescueTimeoutCount => rescueTimeoutCount;

    private void InitPhase5(SquadConfig cfg)
    {
        headTurnSpeedDeg = Mathf.Max(30f, cfg.headTurnSpeedDeg);
        headYawLimitDeg = Mathf.Clamp(cfg.headYawLimitDeg, 5f, 120f);
        headPitchLimitDeg = Mathf.Clamp(cfg.headPitchLimitDeg, 5f, 60f);
        headPlayerGazeRange = Mathf.Max(0f, cfg.headPlayerGazeRange);

        rescueArriveRadius = Mathf.Max(0.5f, cfg.rescueArriveRadius);
        rescueTimeout = Mathf.Max(0.5f, cfg.rescueTimeout);
        rescueSlotRadius = Mathf.Max(0.5f, cfg.rescueSlotRadius);
        rescueSpeedMultiplier = Mathf.Max(1f, cfg.rescueSpeedMultiplier);
    }

    /// <summary>
    /// Builds the dedicated head/visor child node. The NavMeshAgent stays on the ally ROOT and the
    /// overhead HUD anchor (transform.position + up * 2.15) is untouched: the head only ever rotates
    /// its own local transform, so agent ownership and HUD placement can never be broken.
    /// Colliders are stripped so the head can never block a LOS raycast.
    /// The pivot sits at the TOP of the body capsule (the ally mesh spans local -1..+1), so the head
    /// and visor actually read above the shoulders instead of being buried inside the body hull.
    /// </summary>
    private void EnsureHeadNode()
    {
        if (headPivot != null) return;

        int allyLayer = LayerMask.NameToLayer("Ally");

        GameObject prefab = SquadConfig.Active.allyHeadPrefab;
        if (prefab != null)
        {
            GameObject inst = Object.Instantiate(prefab, transform);
            inst.name = "HeadPivot";
            inst.transform.localPosition = new Vector3(0f, HeadLocalOffset, 0f);
            inst.transform.localRotation = Quaternion.identity;
            Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++) Object.DestroyImmediate(cols[i]);
            if (allyLayer >= 0)
            {
                Transform[] all = inst.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < all.Length; i++) all[i].gameObject.layer = allyLayer;
            }
            headPivot = inst.transform;
            headVisor = headPivot.Find("Visor");
            if (headVisor == null) headVisor = headPivot;
            return;
        }

        GameObject pivotGo = new GameObject("HeadPivot");
        pivotGo.transform.SetParent(transform, false);
        pivotGo.transform.localPosition = new Vector3(0f, HeadLocalOffset, 0f);
        pivotGo.transform.localRotation = Quaternion.identity;
        if (allyLayer >= 0) pivotGo.layer = allyLayer;
        headPivot = pivotGo.transform;

        GameObject headGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        headGo.name = "Head";
        headGo.transform.SetParent(headPivot, false);
        headGo.transform.localPosition = Vector3.zero;
        headGo.transform.localScale = new Vector3(0.30f, 0.26f, 0.30f);
        if (allyLayer >= 0) headGo.layer = allyLayer;
        Collider headCol = headGo.GetComponent<Collider>();
        if (headCol != null) Object.DestroyImmediate(headCol);
        Renderer headR = headGo.GetComponent<Renderer>();
        if (headR != null) headR.material.color = new Color(0.24f, 0.26f, 0.30f, 1f);

        GameObject visorGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
        visorGo.name = "Visor";
        visorGo.transform.SetParent(headPivot, false);
        visorGo.transform.localPosition = new Vector3(0f, 0.02f, 0.16f);
        visorGo.transform.localScale = new Vector3(0.22f, 0.075f, 0.07f);
        if (allyLayer >= 0) visorGo.layer = allyLayer;
        Collider visorCol = visorGo.GetComponent<Collider>();
        if (visorCol != null) Object.DestroyImmediate(visorCol);
        Renderer visorR = visorGo.GetComponent<Renderer>();
        if (visorR != null) visorR.material.color = new Color(0.792f, 0.639f, 0.278f, 1f);
        headVisor = visorGo.transform;
    }

    private void HideHeadNode()
    {
        if (headPivot != null) headPivot.gameObject.SetActive(false);
    }

    /// <summary>
    /// Head gaze tick. Priority: active combat target -> rescue/order direction -> own travel
    /// velocity -> Player gaze. Yaw/pitch are clamped to the configured cone and exponentially
    /// damped, so the head never snaps and never spins past its limit.
    /// </summary>
    private void TickHeadGaze()
    {
        if (isDead)
        {
            HideHeadNode();
            return;
        }
        EnsureHeadNode();
        if (headPivot == null) return;

        Vector3 origin = headPivot.position;
        Vector3 aim = Vector3.zero;
        int src = 0;

        // 1) Active combat target.
        if (attackEnemy != null && attackTarget != null && !attackEnemy.IsDead && !attackTarget.DaChet &&
            attackEnemy.gameObject.activeInHierarchy)
        {
            aim = attackTarget.transform.position + Vector3.up * Mathf.Max(0.4f, attackLosTargetHeight);
            src = 1;
        }

        // 2) Rescue / order direction.
        if (src == 0 && command == SquadCommand.RescuePlayer)
        {
            Transform rp = manager != null ? manager.PlayerTransform : null;
            if (rp != null)
            {
                aim = rp.position + Vector3.up * 1.4f;
                src = 2;
            }
        }
        if (src == 0 && IsOrderedFormation && hasOrderAnchor)
        {
            aim = orderAnchor + Vector3.up * 1.2f;
            src = 2;
        }

        // 3) Own travel velocity.
        if (src == 0 && agent != null && agent.velocity.sqrMagnitude > 0.25f)
        {
            aim = origin + agent.velocity.normalized * 3f;
            src = 3;
        }

        // 4) Player gaze (only inside the configured range).
        if (src == 0 && manager != null && manager.PlayerTransform != null && headPlayerGazeRange > 0f)
        {
            Transform pl = manager.PlayerTransform;
            if (FlatDistance(transform.position, pl.position) <= headPlayerGazeRange)
            {
                aim = pl.position + Vector3.up * 1.4f;
                src = 4;
            }
        }

        float targetYaw = 0f;
        float targetPitch = 0f;
        if (src != 0)
        {
            Vector3 localDir = transform.InverseTransformDirection(aim - origin);
            if (localDir.sqrMagnitude > 0.0001f)
            {
                localDir.Normalize();
                targetYaw = Mathf.Clamp(Mathf.Atan2(localDir.x, localDir.z) * Mathf.Rad2Deg,
                                        -headYawLimitDeg, headYawLimitDeg);
                targetPitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(localDir.y, -1f, 1f)) * Mathf.Rad2Deg,
                                          -headPitchLimitDeg, headPitchLimitDeg);
            }
        }

        float rate = 1f - Mathf.Exp(-(headTurnSpeedDeg / 30f) * Time.deltaTime);
        headYawDeg = Mathf.LerpAngle(headYawDeg, targetYaw, rate);
        headPitchDeg = Mathf.Lerp(headPitchDeg, targetPitch, rate);
        headPivot.localRotation = Quaternion.Euler(headPitchDeg, headYawDeg, 0f);
        headGazeSource = src;
    }

    // ---------------------------------------------------------------------
    // Rescue Player ("Gọi giúp đỡ")
    // ---------------------------------------------------------------------

    private void BeginRescue()
    {
        rescueActive = true;
        rescueStartTime = Time.time;
        rescueStartCount++;
    }

    private void EndRescue(bool arrived)
    {
        if (!rescueActive) return;
        rescueActive = false;
        if (arrived) rescueArriveCount++;
        else rescueTimeoutCount++;
    }

    /// <summary>
    /// High-priority recall/escort: run to a personal ring slot around the Player, overriding the
    /// current post / scatter behaviour. Ends on arrival (returns to Follow), on timeout, or as
    /// soon as another order arrives (ExecuteCommand clears rescueActive). The Ambush Gate is
    /// still honoured, so an escort only fires once the fight is genuinely revealed.
    /// </summary>
    private void TickRescue()
    {
        if (!rescueActive) BeginRescue();

        Transform player = manager != null ? manager.PlayerTransform : null;
        if (player == null)
        {
            EndRescue(false);
            return;
        }

        float flatToPlayer = FlatDistance(transform.position, player.position);
        if (flatToPlayer <= rescueArriveRadius)
        {
            EndRescue(true);
            command = SquadCommand.Follow;
            atOrderPost = false;
            return;
        }
        if (Time.time - rescueStartTime >= rescueTimeout)
        {
            EndRescue(false);
            command = SquadCommand.Follow;
            atOrderPost = false;
            return;
        }

        if (agent == null || !agent.isOnNavMesh) return;

        // Personal escort slot on a ring around the Player so 4 rescuers never stack on one point.
        float ang = (Mathf.Max(1, squadIndex) - 1) * 90f + 45f;
        Vector3 slot = player.position + Quaternion.Euler(0f, ang, 0f) * Vector3.forward * rescueSlotRadius;
        Vector3 target = ResolveNavMeshDestination(slot);
        target = SteerAroundPlayer(target);

        agent.isStopped = false;
        if (!hasDestination || Vector3.Distance(target, lastDestination) > destinationRepathThreshold)
        {
            agent.SetDestination(target);
            lastDestination = target;
            hasDestination = true;
        }
        if (flowMotor != null && flowMotor.Active) flowMotor.SetDestination(target);

        isChasing = true;
        DecayBlitz();
        ApplyAgentSpeed();
        PushPropsAhead();

        // Fire on the move while escorting (Ambush Gate respected: no shot while locked).
        if (Time.time >= nextEnemyScanTime)
        {
            nextEnemyScanTime = Time.time + ScanInterval;
            ScanNearestEnemy();
        }
        if (HasWeapon && !ambushLocked && IsTargetUsable(attackEnemy, attackTarget))
        {
            Vector3 tp = attackTarget.transform.position;
            float d = Vector3.Distance(transform.position, tp);
            bool los = CheckAttackLineOfSight(attackTarget.transform, tp);
            hasAttackLos = los;
            if (d <= rangedFireRange && los && Time.time >= nextAttackTime)
            {
                FireAllyBullet(tp);
                nextAttackTime = Time.time + rangedCooldown;
            }
        }
        else
        {
            hasAttackLos = false;
        }
    }
}
