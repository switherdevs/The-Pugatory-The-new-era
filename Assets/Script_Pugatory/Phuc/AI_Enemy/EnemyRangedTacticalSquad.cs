using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Singleton coordinator for ranged squad tactics. It never lives on an enemy prefab: it
/// bootstraps itself once per play session and attaches a per-frame hook
/// (<see cref="EnemyAI.TacticalTick"/>) to every ranged enemy in the scene, so EnemyAI itself
/// stays a thin orchestrator with no squad state machine inside it.
///
/// Squad rules:
///  * A ranged enemy is "in a squad" while at least minRangedForSquad ranged enemies (alive,
///    enabled, EnemyRangedAttack present) sit inside its EnemyTargetSensor detection radius.
///    The count is re-evaluated every frame, so a squad disbands the instant it drops below the
///    threshold (no hysteresis band).
///  * Each squad gets exactly one flanker: own movement speed, own fire cooldown, a detour route
///    around the player, and a hard fallback to plain EnemyAI behaviour when no flank route
///    exists.
///  * The rest is split into relay groups of three: two fire while one repositions using
///    chaseSpeed with firing explicitly paused. Roles rotate after 30 successful shots or a
///    safety timeout, whichever comes first.
///  * Leftover members (fewer than three left to form a relay group) keep the normal cover/fire
///    behaviour: the hook returns false and EnemyAI + EnemyCoverController drive them.
/// </summary>
[DisallowMultipleComponent]
public class EnemyRangedTacticalSquad : MonoBehaviour
{
    private enum SquadRole { None, Firing, Moving, Flanker, Support }

    private const int RelayGroupSize = 3;

    [Header("Kich hoat Squad")]
    [Tooltip("So luong ranged active toi thieu trong detection radius cua EnemyTargetSensor de bat squad tactics.")]
    [SerializeField] private int minRangedForSquad = 4;
    [Tooltip("Chu ky quet lai danh sach thanh vien va chia vai tro (giay).")]
    [SerializeField] private float roleScanInterval = 0.5f;

    [Header("Relay (2 ban / 1 di chuyen)")]
    [Tooltip("So phat ban thanh cong toi da moi luot truoc khi xoay vong vai tro.")]
    [SerializeField] private int relayQuotaShots = 30;
    [Tooltip("Timeout an toan (giay) cho moi luot, phong khi khong ban duoc phat nao.")]
    [SerializeField] private float relayTurnTimeout = 25f;
    [SerializeField] private float relayRepositionMinDistance = 8f;
    [SerializeField] private float relayRepositionMaxDistance = 24f;
    [SerializeField] private int relayRepositionAttempts = 8;
    [SerializeField] private float relayStoppingDistance = 0.4f;
    [Tooltip("Sau bao nhieu giay mat line of sight thi nhuong lai cho cover controller tim goc ban.")]
    [SerializeField] private float firingNoLosHandoffTime = 1.5f;

    [Header("Flanker")]
    [SerializeField] private float flankerSpeedMultiplier = 1.35f;
    [SerializeField] private float flankerCooldownMultiplier = 0.7f;
    [Tooltip("Khoang cach diem flank tinh theo ti le cua preferredMaxDistance.")]
    [SerializeField] private float flankerDistanceFactor = 0.65f;
    [Tooltip("Chu ky thu lai (giay) khi khong tim duoc duong flank.")]
    [SerializeField] private float flankerRetryInterval = 1.5f;
    [Tooltip("Ti le do dai duong di / duong chim toi da con chap nhan duoc cho mot duong flank.")]
    [SerializeField] private float flankerMaxDetourRatio = 2.2f;
    [Tooltip("Ti le toi da chieu dai duong di lo thien truoc Player (0-1) khi di chuyen.")]
    [SerializeField] private float safePathMaxExposedRatio = 0.35f;
    [Tooltip("Doan cuoi duong flank duoc phep lo thien de ban (m).")]
    [SerializeField] private float flankerExposedTailAllowance = 1.5f;

    [Header("Debug")]
    [SerializeField] private bool logSquadEvents = false;

    private static EnemyRangedTacticalSquad s_instance;
    private static readonly System.Func<EnemyAI, Transform, bool> s_tickDelegate = TickStatic;
    private static readonly System.Comparison<Member> s_compareByInstanceId = CompareMembers;

    private readonly List<Member> members = new List<Member>();
    private readonly Dictionary<EnemyAI, Member> memberByAI = new Dictionary<EnemyAI, Member>();
    private readonly List<RelayGroupState> relayGroups = new List<RelayGroupState>();
    private readonly Dictionary<int, RelayGroupState> relayGroupByKey = new Dictionary<int, RelayGroupState>();
    private readonly List<Member> clusterPool = new List<Member>();
    private readonly List<Member> clusterGroup = new List<Member>();
    private readonly List<Member> relaySlice = new List<Member>();
    private NavMeshPath pathScratch;
    private readonly Vector3[] cornerScratch = new Vector3[16];

    private float nextRoleScanTime;
    private bool rolesDirty;

    public static EnemyRangedTacticalSquad Instance
    {
        get
        {
            if (s_instance == null && Application.isPlaying)
            {
                EnsureInstance();
            }
            return s_instance;
        }
    }

    /// <summary>Number of ranged enemies currently flagged as squad members (debug / tests).</summary>
    public int MemberCount => members.Count;

    /// <summary>Number of ranged enemies currently flagged "in squad" (debug / tests).</summary>
    public int InSquadCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < members.Count; i++)
            {
                if (members[i].inSquad)
                {
                    count++;
                }
            }
            return count;
        }
    }

    /// <summary>Human-readable snapshot of role assignment, used by the manual PlayMode
    /// verification pass (and safe to call from the editor console).</summary>
    public string DescribeState()
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        sb.Append("members=").Append(members.Count).Append(" inSquad=").Append(InSquadCount)
          .Append(" relayGroups=").Append(relayGroups.Count).Append('\n');

        for (int i = 0; i < members.Count; i++)
        {
            Member m = members[i];
            sb.Append("  ").Append(m.ai != null ? m.ai.name : "?")
              .Append(" role=").Append(m.role)
              .Append(" inSquad=").Append(m.inSquad)
              .Append(" fireAllowed=").Append(m.ranged != null && m.ranged.FireAllowed)
              .Append(" shots=").Append(m.ranged != null ? m.ranged.TotalShotsFired : -1);
            if (m.group != null)
            {
                sb.Append(" group(mover=").Append(m.group.moverIndex)
                  .Append(" quota=").Append(m.group.quotaShots).Append(')');
            }
            sb.Append('\n');
        }

        return sb.ToString();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        s_instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        EnsureInstance();
    }

    private static void EnsureInstance()
    {
        if (s_instance != null || !Application.isPlaying)
        {
            return;
        }

        EnemyRangedTacticalSquad existing = FindFirstObjectByType<EnemyRangedTacticalSquad>();
        if (existing != null)
        {
            s_instance = existing;
            return;
        }

        GameObject host = new GameObject("EnemyRangedTacticalSquad (Auto)");
        s_instance = host.AddComponent<EnemyRangedTacticalSquad>();
        DontDestroyOnLoad(host);
    }

    private void Awake()
    {
        if (s_instance == null)
        {
            s_instance = this;
        }
        pathScratch = new NavMeshPath();
        rolesDirty = true;
    }

    private void OnDestroy()
    {
        if (s_instance == this)
        {
            s_instance = null;
        }
    }

    private void Update()
    {
        if (Time.time >= nextRoleScanTime)
        {
            nextRoleScanTime = Time.time + Mathf.Max(0.1f, roleScanInterval);
            if (RefreshMembers())
            {
                rolesDirty = true;
            }
        }

        if (UpdateMembershipCounts())
        {
            rolesDirty = true;
        }

        if (rolesDirty)
        {
            rolesDirty = false;
            RebuildRoles();
        }

        TickRelayRotations();
    }

    // ---------------------------------------------------------------------------------------
    // Member bookkeeping
    // ---------------------------------------------------------------------------------------

    private bool RefreshMembers()
    {
        bool changed = false;

        for (int i = members.Count - 1; i >= 0; i--)
        {
            Member m = members[i];
            bool stillValid = m.ai != null && m.ai.isActiveAndEnabled && !m.ai.IsDead && !m.ai.IsMedic && m.ai.RangedAttack != null;
            if (stillValid)
            {
                continue;
            }

            if (m.ai != null && m.ai.TacticalTick == s_tickDelegate)
            {
                m.ai.TacticalTick = null;
            }
            SetRole(m, SquadRole.None);
            if (m.ai != null)
            {
                memberByAI.Remove(m.ai);
            }
            members.RemoveAt(i);
            changed = true;
        }

        IReadOnlyList<EnemyAI> all = EnemyAI.AllEnemies;
        for (int i = 0; i < all.Count; i++)
        {
            EnemyAI ai = all[i];
            if (ai == null || !ai.isActiveAndEnabled || ai.IsDead || ai.IsMedic)
            {
                continue;
            }
            if (ai.RangedAttack == null)
            {
                continue;
            }
            if (memberByAI.ContainsKey(ai))
            {
                continue;
            }

            Member created = CreateMember(ai);
            if (created == null)
            {
                continue;
            }

            members.Add(created);
            memberByAI[ai] = created;
            changed = true;
        }

        return changed;
    }

    private Member CreateMember(EnemyAI ai)
    {
        EnemyTargetSensor sensor = ai.Sensor;
        EnemyNavMover mover = ai.Mover;
        EnemyRangedAttack ranged = ai.RangedAttack;
        if (sensor == null || mover == null || ranged == null || ai.IsMedic)
        {
            return null;
        }

        Member m = new Member
        {
            ai = ai,
            sensor = sensor,
            mover = mover,
            ranged = ranged,
            lastShotCount = ranged.TotalShotsFired
        };

        ai.TacticalTick = s_tickDelegate;
        return m;
    }

    /// <summary>
    /// Counts, for every member, how many active ranged enemies sit inside its own
    /// EnemyTargetSensor detection radius (itself included). Returns true when any member's
    /// squad flag flipped, so the caller can immediately rebuild roles.
    /// </summary>
    private bool UpdateMembershipCounts()
    {
        bool changed = false;
        int threshold = Mathf.Max(2, minRangedForSquad);

        for (int i = 0; i < members.Count; i++)
        {
            Member m = members[i];
            if (m.ai == null || m.sensor == null)
            {
                continue;
            }

            float range = Mathf.Max(0.1f, m.sensor.DetectionRange);
            float rangeSqr = range * range;
            int count = 0;

            for (int j = 0; j < members.Count; j++)
            {
                Member other = members[j];
                if (other.ai == null || !other.ai.isActiveAndEnabled || other.ai.IsDead)
                {
                    continue;
                }

                Vector3 delta = other.ai.transform.position - m.ai.transform.position;
                if (delta.sqrMagnitude <= rangeSqr)
                {
                    count++;
                }
            }

            bool inSquad = count >= threshold;
            if (inSquad != m.inSquad)
            {
                m.inSquad = inSquad;
                changed = true;
            }
        }

        return changed;
    }

    // ---------------------------------------------------------------------------------------
    // Role assignment
    // ---------------------------------------------------------------------------------------

    private void RebuildRoles()
    {
        for (int i = 0; i < relayGroups.Count; i++)
        {
            relayGroups[i].active = false;
        }

        clusterPool.Clear();
        for (int i = 0; i < members.Count; i++)
        {
            Member m = members[i];
            m.visited = false;
            if (!m.inSquad)
            {
                SetRole(m, SquadRole.None);
                continue;
            }
            clusterPool.Add(m);
        }

        // Group squad members into proximity clusters so two separate squads in the same scene
        // each get their own flanker and relay groups.
        for (int i = 0; i < clusterPool.Count; i++)
        {
            if (clusterPool[i].visited)
            {
                continue;
            }

            clusterGroup.Clear();
            clusterPool[i].visited = true;
            clusterGroup.Add(clusterPool[i]);

            for (int q = 0; q < clusterGroup.Count; q++)
            {
                Member cur = clusterGroup[q];
                float curRange = cur.sensor != null ? cur.sensor.DetectionRange : 0f;

                for (int k = 0; k < clusterPool.Count; k++)
                {
                    Member other = clusterPool[k];
                    if (other.visited)
                    {
                        continue;
                    }

                    float otherRange = other.sensor != null ? other.sensor.DetectionRange : 0f;
                    float range = Mathf.Max(curRange, otherRange);
                    if (range <= 0.01f)
                    {
                        continue;
                    }

                    if ((other.ai.transform.position - cur.ai.transform.position).sqrMagnitude <= range * range)
                    {
                        other.visited = true;
                        clusterGroup.Add(other);
                    }
                }
            }

            AssignClusterRoles(clusterGroup);
        }

        for (int i = relayGroups.Count - 1; i >= 0; i--)
        {
            if (!relayGroups[i].active)
            {
                relayGroupByKey.Remove(relayGroups[i].key);
                relayGroups.RemoveAt(i);
            }
        }
    }

    private void AssignClusterRoles(List<Member> group)
    {
        int threshold = Mathf.Max(2, minRangedForSquad);
        if (group.Count < threshold)
        {
            for (int i = 0; i < group.Count; i++)
            {
                SetRole(group[i], SquadRole.None);
            }
            return;
        }

        group.Sort(s_compareByInstanceId);

        // Keep the current flanker while it is still part of the cluster so a rescan does not
        // make two different units run the flank route back to back. A crippled unit cannot run
        // the flank route, so it is never chosen.
        Member flanker = null;
        for (int i = 0; i < group.Count; i++)
        {
            if (group[i].role == SquadRole.Flanker && !IsCrippled(group[i]))
            {
                flanker = group[i];
                break;
            }
        }
        if (flanker == null)
        {
            for (int i = 0; i < group.Count; i++)
            {
                if (!IsCrippled(group[i]))
                {
                    flanker = group[i];
                    break;
                }
            }
        }
        if (flanker != null)
        {
            SetRole(flanker, SquadRole.Flanker);
        }

        relaySlice.Clear();
        for (int i = 0; i < group.Count; i++)
        {
            if (group[i] != flanker)
            {
                relaySlice.Add(group[i]);
            }
        }

        int fullGroups = relaySlice.Count / RelayGroupSize;
        int assigned = fullGroups * RelayGroupSize;

        for (int g = 0; g < fullGroups; g++)
        {
            int start = g * RelayGroupSize;
            int key = relaySlice[start].ai.GetInstanceID();

            RelayGroupState state;
            if (!relayGroupByKey.TryGetValue(key, out state))
            {
                state = new RelayGroupState
                {
                    key = key,
                    moverIndex = 0,
                    turnStartTime = Time.time
                };
                relayGroupByKey[key] = state;
                relayGroups.Add(state);
            }

            state.active = true;
            state.members.Clear();
            for (int s = 0; s < RelayGroupSize; s++)
            {
                state.members.Add(relaySlice[start + s]);
            }
            state.moverIndex = state.moverIndex % RelayGroupSize;

            ApplyRelayRoles(state);
        }

        // Leftover units keep the normal cover/fire behaviour (hook returns false for them).
        for (int i = assigned; i < relaySlice.Count; i++)
        {
            SetRole(relaySlice[i], SquadRole.Support);
        }
    }

    private void ApplyRelayRoles(RelayGroupState state)
    {
        // A crippled unit cannot reposition, so the moving slot falls to a healthy member; if the
        // whole group is crippled everyone just fires (weakened, via EnemyRangedAttack).
        int moverSlot = state.moverIndex;
        if (moverSlot < 0 || moverSlot >= state.members.Count || IsCrippled(state.members[moverSlot]))
        {
            moverSlot = -1;
            for (int i = 0; i < state.members.Count; i++)
            {
                if (!IsCrippled(state.members[i]))
                {
                    moverSlot = i;
                    break;
                }
            }
        }

        for (int i = 0; i < state.members.Count; i++)
        {
            Member m = state.members[i];
            SetRole(m, i == moverSlot ? SquadRole.Moving : SquadRole.Firing);
            m.group = state;
        }
    }

    private static bool IsCrippled(Member m)
    {
        return m != null && m.ai != null && m.ai.IsCrippled;
    }

    private void TickRelayRotations()
    {
        for (int i = 0; i < relayGroups.Count; i++)
        {
            RelayGroupState state = relayGroups[i];
            if (!state.active || state.members.Count < RelayGroupSize)
            {
                continue;
            }

            bool quotaReached = state.quotaShots >= Mathf.Max(1, relayQuotaShots);
            bool timedOut = Time.time - state.turnStartTime >= Mathf.Max(1f, relayTurnTimeout);
            if (!quotaReached && !timedOut)
            {
                continue;
            }

            state.moverIndex = (state.moverIndex + 1) % state.members.Count;
            state.quotaShots = 0;
            state.turnStartTime = Time.time;
            ApplyRelayRoles(state);

            if (logSquadEvents)
            {
                Debug.Log("[Squad] Relay rotate -> mover slot " + state.moverIndex
                    + " (quota=" + (quotaReached ? "shots" : "timeout") + ")");
            }
        }
    }

    private void SetRole(Member m, SquadRole role)
    {
        if (m == null || m.role == role)
        {
            return;
        }

        m.role = role;
        m.group = null;
        m.hasFlankPoint = false;
        m.hasMoveTarget = false;
        m.noLosTimer = 0f;
        if (m.mover != null)
        {
            m.mover.ClearDestination();
        }

        // Squad roles drive movement themselves, so any stale cover claim must be dropped or the
        // cover controller would resume hiding the unit the moment it is handed a frame back.
        if (role != SquadRole.None && role != SquadRole.Support && m.ai != null)
        {
            EnemyCoverController cover = m.ai.CoverController;
            if (cover != null)
            {
                cover.AbandonCover();
            }
        }

        if (m.ranged != null)
        {
            m.ranged.ResetModifiers();
            m.lastShotCount = m.ranged.TotalShotsFired;
        }

        if (logSquadEvents && role != SquadRole.None)
        {
            Debug.Log("[Squad] " + (m.ai != null ? m.ai.name : "?") + " -> " + role);
        }
    }

    // ---------------------------------------------------------------------------------------
    // Per-frame hook (called from EnemyAI.Update through TacticalTick)
    // ---------------------------------------------------------------------------------------

    private static bool TickStatic(EnemyAI ai, Transform target)
    {
        EnemyRangedTacticalSquad squad = s_instance;
        if (squad == null)
        {
            return false;
        }
        return squad.TickMember(ai, target);
    }

    private bool TickMember(EnemyAI ai, Transform target)
    {
        if (ai == null || target == null || ai.IsMedic)
        {
            return false;
        }

        Member m;
        if (!memberByAI.TryGetValue(ai, out m))
        {
            return false;
        }

        if (!m.inSquad)
        {
            return false;
        }

        // Gay chan vinh vien = khoa di chuyen: nha quyen lai cho EnemyAI (HandleCrippledHold:
        // dung yen, xoay ve muc tieu, ban/da tu ve). Cac role Moving/Flanker khong duoc chay.
        if (ai.IsCrippled)
        {
            m.hasMoveTarget = false;
            m.hasFlankPoint = false;
            m.noLosTimer = 0f;
            if (m.mover != null)
            {
                m.mover.ClearDestination();
                m.mover.Stop();
            }
            if (m.ranged != null)
            {
                m.ranged.ResetModifiers();
            }
            return false;
        }

        switch (m.role)
        {
            case SquadRole.Firing:
                return TickFiring(m, target);
            case SquadRole.Moving:
                return TickMoving(m, target);
            case SquadRole.Flanker:
                return TickFlanker(m, target);
            default:
                return false;
        }
    }

    private bool TickFiring(Member m, Transform target)
    {
        if (m.ranged == null || m.mover == null || m.sensor == null)
        {
            return false;
        }

        if (m.sensor.DistanceToPlayer > m.ranged.PreferredMaxDistance)
        {
            return false; // out of the engagement envelope: EnemyAI chases instead
        }

        if (!m.sensor.HasLineOfSight)
        {
            m.noLosTimer += Time.deltaTime;
            if (m.noLosTimer >= Mathf.Max(0.1f, firingNoLosHandoffTime))
            {
                // No firing angle from here for a while: release the frame so EnemyAI and the
                // cover controller can reposition this unit. Touching the agent here would
                // fight them every frame.
                return false;
            }

            // Short grace window: hold position (still owning the frame) instead of firing.
            HoldPosition(m, target);
            return true;
        }

        m.noLosTimer = 0f;

        m.ranged.SetCooldownMultiplier(1f);
        m.ranged.SetFireAllowed(true);

        HoldPosition(m, target);
        m.ranged.TryAttack(target);

        TrackQuotaShots(m);
        return true;
    }

    private void HoldPosition(Member m, Transform target)
    {
        if (m.mover.Agent != null && m.mover.Agent.isOnNavMesh)
        {
            m.mover.SetStoppingDistance(relayStoppingDistance);
            m.mover.Stop();
        }

        SetAgentSpeed(m, m.ai.ChaseSpeed);
        FaceTarget(m, target);
    }

    private bool TickMoving(Member m, Transform target)
    {
        if (m.ranged == null || m.mover == null || m.sensor == null)
        {
            return false;
        }

        // Defense in depth: a crippled unit can never be driven to reposition, even if its role
        // changed this frame before the relay rotation ran.
        if (IsCrippled(m))
        {
            return false;
        }

        if (m.sensor.DistanceToPlayer > m.ranged.PreferredMaxDistance * 1.5f)
        {
            return false;
        }

        // Firing is paused for the whole repositioning turn.
        m.ranged.SetFireAllowed(false);
        m.ranged.SetCooldownMultiplier(1f);
        m.lastShotCount = m.ranged.TotalShotsFired;

        if (m.mover.Agent == null || !m.mover.Agent.isOnNavMesh)
        {
            return false;
        }

        if (!m.hasMoveTarget)
        {
            Vector3 destination;
            if (!TryPickRelayMovePoint(m, target, out destination))
            {
                m.mover.Stop();
                return true;
            }
            m.moveTarget = destination;
            m.hasMoveTarget = true;
            m.moveStartTime = Time.time;
            m.mover.ClearDestination();
        }

        m.mover.SetStoppingDistance(relayStoppingDistance);
        SetAgentSpeed(m, m.ai.ChaseSpeed);
        FaceTarget(m, target);

        if (!m.mover.MoveTo(m.moveTarget))
        {
            m.hasMoveTarget = false;
            m.mover.Stop();
            return true;
        }

        if (m.mover.ReachedDestination && Time.time - m.moveStartTime > 0.25f)
        {
            // Arrived: hold the new position (still not firing) until the turn rotates.
            m.mover.Stop();
        }

        return true;
    }

    private bool TickFlanker(Member m, Transform target)
    {
        if (m.ranged == null || m.mover == null || m.sensor == null)
        {
            return false;
        }

        // Defense in depth: a crippled flanker falls back to holding position and shooting.
        if (IsCrippled(m))
        {
            return HoldFlankFallback(m, target);
        }

        if (m.sensor.DistanceToPlayer > m.ranged.PreferredMaxDistance)
        {
            return false;
        }

        if (m.mover.Agent == null || !m.mover.Agent.isOnNavMesh)
        {
            return false;
        }

        m.ranged.SetFireAllowed(true);
        m.ranged.SetCooldownMultiplier(flankerCooldownMultiplier);
        SetAgentSpeed(m, m.ai.ChaseSpeed * Mathf.Max(1f, flankerSpeedMultiplier));

        bool needsNewFlankPoint = !m.hasFlankPoint
            || (m.mover.ReachedDestination && !m.sensor.HasLineOfSight);

        if (needsNewFlankPoint)
        {
            if (Time.time < m.nextFlankPickTime)
            {
                return HoldFlankFallback(m, target); // waiting for the retry window: hold safe
            }

            m.nextFlankPickTime = Time.time + Mathf.Max(0.25f, flankerRetryInterval);

            Vector3 flankPoint;
            if (!TryPickFlankPoint(m, target, out flankPoint))
            {
                // No safe flank route: hold and shoot from here instead of charging into the open.
                return HoldFlankFallback(m, target);
            }

            m.flankPoint = flankPoint;
            m.hasFlankPoint = true;
            m.mover.ClearDestination();
        }

        m.mover.SetStoppingDistance(relayStoppingDistance);
        if (!m.mover.MoveTo(m.flankPoint))
        {
            m.hasFlankPoint = false;
            m.ranged.ResetModifiers();
            return HoldFlankFallback(m, target);
        }

        FaceTarget(m, target);

        if (m.sensor.HasLineOfSight
            && m.sensor.DistanceToPlayer >= m.ranged.PreferredMinDistance
            && m.sensor.DistanceToPlayer <= m.ranged.PreferredMaxDistance)
        {
            m.ranged.TryAttack(target);
        }

        return true;
    }

    private bool HoldFlankFallback(Member m, Transform target)
    {
        m.ranged.ResetModifiers();
        HoldPosition(m, target);
        if (m.sensor.HasLineOfSight
            && m.sensor.DistanceToPlayer >= m.ranged.PreferredMinDistance
            && m.sensor.DistanceToPlayer <= m.ranged.PreferredMaxDistance)
        {
            m.ranged.TryAttack(target);
        }
        return true;
    }

    private void TrackQuotaShots(Member m)
    {
        if (m.ranged == null)
        {
            return;
        }

        int shots = m.ranged.TotalShotsFired;
        int delta = shots - m.lastShotCount;
        m.lastShotCount = shots;

        if (delta > 0 && m.group != null)
        {
            m.group.quotaShots += delta;
        }
    }

    // ---------------------------------------------------------------------------------------
    // Spatial helpers
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// Flank destination: a point to either side of the player at the weapon's preferred
    /// distance, reachable through a sane NavMesh route. Returns false when neither side has a
    /// usable route (the caller then falls back to normal AI behaviour).
    /// </summary>
    private bool TryPickFlankPoint(Member m, Transform target, out Vector3 result)
    {
        result = default;

        float distance = Mathf.Clamp(
            m.ranged.PreferredMaxDistance * Mathf.Max(0.2f, flankerDistanceFactor),
            m.ranged.PreferredMinDistance + 1f,
            m.ranged.PreferredMaxDistance);

        Vector3 playerPos = target.position;
        Vector3 fromPlayer = m.ai.transform.position - playerPos;
        fromPlayer.y = 0f;
        if (fromPlayer.sqrMagnitude < 0.01f)
        {
            fromPlayer = Vector3.forward;
        }
        fromPlayer.Normalize();

        Vector3 side = Vector3.Cross(Vector3.up, fromPlayer);
        if (side.sqrMagnitude < 0.01f)
        {
            side = Vector3.right;
        }
        side.Normalize();

        // Two flank sides, each tried at a couple of ranges: a flank point is only useful if the
        // agent can actually shoot from it, so line of sight is required before accepting it.
        for (int attempt = 0; attempt < 4; attempt++)
        {
            Vector3 dir = (attempt % 2 == 0) ? side : -side;
            float range = distance * (attempt < 2 ? 1f : 0.75f);
            Vector3 candidate = playerPos + dir * range;

            NavMeshHit hit;
            if (!NavMesh.SamplePosition(candidate, out hit, 4f, NavMesh.AllAreas))
            {
                continue;
            }

            Vector3 point = hit.position;
            float straight = Vector3.Distance(m.ai.transform.position, point);
            if (straight < 1f)
            {
                continue; // already there: not a flank move
            }

            if (!HasLineOfSightFromPoint(m, point, target))
            {
                continue; // no firing angle there, so flanking there is pointless
            }

            float pathLength;
            if (!TryGetPathLength(m.ai.transform.position, point, out pathLength))
            {
                continue;
            }

            if (pathLength > straight * Mathf.Max(1.1f, flankerMaxDetourRatio))
            {
                continue; // route is blocked / absurdly long: not a useful flank
            }

            if (!IsRouteSafelyOccluded(m, m.ai.transform.position, point, target, flankerExposedTailAllowance, safePathMaxExposedRatio))
            {
                continue; // route crosses the player's open sightline before reaching the flank
            }

            result = point;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Relay reposition destination for the "moving" unit: somewhere around the player at a
    /// sensible firing distance, reachable, and with a clear line of sight so the next turn can
    /// actually shoot from there.
    /// </summary>
    private bool TryPickRelayMovePoint(Member m, Transform target, out Vector3 result)
    {
        result = default;

        float minDist = Mathf.Max(m.ranged.PreferredMinDistance + 1f, relayRepositionMinDistance);
        float maxDist = Mathf.Min(m.ranged.PreferredMaxDistance - 1f, relayRepositionMaxDistance);
        if (maxDist <= minDist)
        {
            maxDist = Mathf.Max(minDist + 0.5f, m.ranged.PreferredMaxDistance - 1f);
        }

        int attempts = Mathf.Max(1, relayRepositionAttempts);
        Vector3 origin = m.ai.transform.position;

        for (int i = 0; i < attempts; i++)
        {
            float angle = Random.Range(0f, 360f);
            float dist = Random.Range(minDist, maxDist);
            Vector3 dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            Vector3 candidate = target.position + dir * dist;

            NavMeshHit hit;
            if (!NavMesh.SamplePosition(candidate, out hit, 4f, NavMesh.AllAreas))
            {
                continue;
            }

            Vector3 point = hit.position;
            if (Vector3.Distance(origin, point) < 3f)
            {
                continue; // too small a hop to count as a reposition
            }

            if (HasLineOfSightFromPoint(m, point, target))
            {
                continue; // exposed to the player: relay movers must move into real cover
            }

            if (!IsRouteSafelyOccluded(m, origin, point, target, 0f, safePathMaxExposedRatio))
            {
                continue; // route itself sprints through open sightline: unsafe detour
            }

            float pathLength;
            if (!TryGetPathLength(origin, point, out pathLength))
            {
                continue;
            }

            result = point;
            return true;
        }

        return false;
    }

    /// <summary>
    /// True when at most <paramref name="maxExposedRatio"/> of the NavMesh route (ignoring the
    /// last <paramref name="exposedTailAllowance"/> meters) has a clear line to the player.
    /// Uses the same eye-height ray as EnemyTargetSensor so it matches actual visibility.
    /// </summary>
    private bool IsRouteSafelyOccluded(Member m, Vector3 from, Vector3 to, Transform target, float exposedTailAllowance, float maxExposedRatio)
    {
        if (pathScratch == null)
        {
            pathScratch = new NavMeshPath();
        }

        if (!NavMesh.CalculatePath(from, to, NavMesh.AllAreas, pathScratch)
            || pathScratch.status != NavMeshPathStatus.PathComplete)
        {
            return false;
        }

        int cornerCount = pathScratch.GetCornersNonAlloc(cornerScratch);
        if (cornerCount < 2)
        {
            return false;
        }

        float totalLength = 0f;
        for (int i = 1; i < cornerCount; i++)
        {
            totalLength += Vector3.Distance(cornerScratch[i - 1], cornerScratch[i]);
        }

        float safeLength = Mathf.Max(0f, totalLength - Mathf.Max(0f, exposedTailAllowance));
        if (safeLength <= 0.5f)
        {
            return true;
        }

        const float sampleStep = 1f;
        float exposedLength = 0f;
        float traveled = 0f;
        for (int i = 1; i < cornerCount; i++)
        {
            Vector3 a = cornerScratch[i - 1];
            Vector3 b = cornerScratch[i];
            float segLength = Vector3.Distance(a, b);
            if (segLength <= 0.01f)
            {
                continue;
            }

            int samples = Mathf.Max(1, Mathf.CeilToInt(segLength / sampleStep));
            float sampleLen = segLength / samples;
            for (int s = 1; s <= samples; s++)
            {
                float t = traveled + sampleLen * s;
                if (t > safeLength)
                {
                    break;
                }
                Vector3 p = Vector3.Lerp(a, b, (float)s / samples);
                if (HasLineOfSightFromPoint(m, p, target))
                {
                    exposedLength += sampleLen;
                }
            }
            traveled += segLength;
        }

        return exposedLength <= safeLength * Mathf.Clamp01(maxExposedRatio);
    }

    private bool HasLineOfSightFromPoint(Member m, Vector3 fromGround, Transform target)
    {
        float eye = m.sensor.EyeHeight;
        Vector3 origin = fromGround + Vector3.up * eye;
        Vector3 targetPoint = target.position + Vector3.up * (eye * 0.5f);
        Vector3 toTarget = targetPoint - origin;
        float dist = toTarget.magnitude;
        if (dist <= 0.05f)
        {
            return true;
        }

        return !Physics.Raycast(origin, toTarget / dist, dist, m.sensor.ObstacleMask, QueryTriggerInteraction.Ignore);
    }

    private bool TryGetPathLength(Vector3 from, Vector3 to, out float length)
    {
        length = 0f;

        if (pathScratch == null)
        {
            pathScratch = new NavMeshPath();
        }

        if (!NavMesh.CalculatePath(from, to, NavMesh.AllAreas, pathScratch))
        {
            return false;
        }

        if (pathScratch.status != NavMeshPathStatus.PathComplete)
        {
            return false;
        }

        int cornerCount = pathScratch.GetCornersNonAlloc(cornerScratch);
        if (cornerCount < 2)
        {
            return false;
        }

        for (int i = 1; i < cornerCount; i++)
        {
            length += Vector3.Distance(cornerScratch[i - 1], cornerScratch[i]);
        }

        return length > 0.01f;
    }

    private static void SetAgentSpeed(Member m, float speed)
    {
        NavMeshAgent agent = m.mover != null ? m.mover.Agent : null;
        if (agent == null || !agent.isOnNavMesh)
        {
            return;
        }

        // Gay chan = khoa di chuyen: khong bao gio ghi speed khac 0.
        if (IsCrippled(m))
        {
            EnemyBodyStatusEffect crippledBody = m.ai != null ? m.ai.BodyStatus : null;
            if (crippledBody != null)
            {
                crippledBody.DatTocDoMongMuon(0f);
            }
            else if (agent.speed > 0.001f)
            {
                agent.speed = 0f;
            }
            return;
        }

        if (speed <= 0.01f)
        {
            return;
        }

        // Route through the single authority so leg slow / cripple factors are never erased by
        // the squad's own speed writes.
        EnemyBodyStatusEffect bodyStatus = m.ai != null ? m.ai.BodyStatus : null;
        if (bodyStatus != null)
        {
            bodyStatus.DatTocDoMongMuon(speed);
            return;
        }

        if (!Mathf.Approximately(agent.speed, speed))
        {
            agent.speed = speed;
        }
    }

    private static void FaceTarget(Member m, Transform target)
    {
        if (m.ai == null || target == null)
        {
            return;
        }

        Vector3 dir = target.position - m.ai.transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f)
        {
            return;
        }

        Quaternion look = Quaternion.LookRotation(dir);
        m.ai.transform.rotation = Quaternion.Slerp(m.ai.transform.rotation, look, 10f * Time.deltaTime);
    }

    private static int CompareMembers(Member a, Member b)
    {
        int idA = a.ai != null ? a.ai.GetInstanceID() : 0;
        int idB = b.ai != null ? b.ai.GetInstanceID() : 0;
        return idA.CompareTo(idB);
    }

    private sealed class Member
    {
        public EnemyAI ai;
        public EnemyTargetSensor sensor;
        public EnemyNavMover mover;
        public EnemyRangedAttack ranged;

        public bool inSquad;
        public bool visited;
        public SquadRole role = SquadRole.None;

        public int lastShotCount;
        public float noLosTimer;
        public float nextFlankPickTime;
        public Vector3 flankPoint;
        public bool hasFlankPoint;
        public Vector3 moveTarget;
        public bool hasMoveTarget;
        public float moveStartTime;

        public RelayGroupState group;
    }

    private sealed class RelayGroupState
    {
        public int key;
        public bool active;
        public int moverIndex;
        public int quotaShots;
        public float turnStartTime;
        public readonly List<Member> members = new List<Member>(RelayGroupSize);
    }
}
