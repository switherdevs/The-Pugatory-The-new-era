using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Cho quái leo lên tường khi đang đuổi Player và không còn đường đi vòng hợp lý.
/// Chỉ đọc EnemyAI, EnemyNavMover, EnemyTargetSensor, HealthSystem; chỉ ghi vào
/// enemyAI.enabled và mover.Agent (tạm khóa trong lúc leo). Không sửa script gốc.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(EnemyAI))]
[RequireComponent(typeof(EnemyNavMover))]
[RequireComponent(typeof(EnemyTargetSensor))]
public class EnemyWallClimber : MonoBehaviour
{
    private enum ClimbPhase { None, Approach, Climb, Return }

    [Header("Kích hoạt")]
    [Tooltip("Thời gian giữa 2 lần kiểm tra. Tăng để giảm tải khi có nhiều quái.")]
    [SerializeField] private float checkInterval = 0.4f;

    [Tooltip("Chỉ leo khi Player ở trong khoảng cách này.")]
    [SerializeField] private float maxChaseDistance = 25f;

    [Tooltip("Đường vòng dài hơn đường thẳng bấy nhiêu lần thì coi là không còn đường khác.")]
    [SerializeField] private float detourRatio = 2.5f;

    [Tooltip("Cộng thêm bao nhiêu mét vào đường thẳng trước khi so với đường vòng.")]
    [SerializeField] private float detourExtra = 8f;

    [Tooltip("Nghỉ bao lâu sau khi leo xong.")]
    [SerializeField] private float cooldownAfterClimb = 4f;

    [Tooltip("Nghỉ bao lâu sau khi hủy leo.")]
    [SerializeField] private float cooldownAfterFail = 2f;

    [Header("Tường & chiều cao")]
    [Tooltip("Tia dò tường đi bao xa về phía Player.")]
    [SerializeField] private float probeDistance = 2.2f;

    [Tooltip("Độ cao tia dò, ngang ngực quái.")]
    [SerializeField] private float probeHeight = 0.9f;

    [Tooltip("Bề mặt có |normal.y| nhỏ hơn giá trị này mới là tường đứng.")]
    [Range(0f, 0.6f)]
    [SerializeField] private float maxWallNormalY = 0.3f;

    [Tooltip("Tường thấp hơn mức này thì không leo, quái đi bình thường.")]
    [SerializeField] private float minClimbHeight = 0.9f;

    [Tooltip("Chiều cao tối đa leo được (mét). Đặt 100 nếu muốn gần như không giới hạn.")]
    [SerializeField] private float maxClimbHeight = 25f;

    [Tooltip("Bán kính thân quái, dùng để chừa khoảng cách với tường và kiểm tra trần.")]
    [SerializeField] private float bodyRadius = 0.35f;

    [Tooltip("Chiều cao thân quái, dùng để kiểm tra trần ở đỉnh tường.")]
    [SerializeField] private float bodyHeight = 1.8f;

    [Tooltip("Bán kính tìm điểm đứng trên NavMesh quanh đỉnh tường.")]
    [SerializeField] private float landingSearchRadius = 1.2f;

    [Header("Di chuyển")]
    [SerializeField] private float climbSpeed = 2.5f;
    [SerializeField] private float moveOverSpeed = 3.5f;

    [Tooltip("Thời gian tối đa để đi tới chân tường.")]
    [SerializeField] private float approachTimeout = 6f;

    [Tooltip("Cứ sau bấy nhiêu giây phải tiến được ít nhất stuckMinProgress mét, nếu không coi là kẹt.")]
    [SerializeField] private float stuckTime = 1f;

    [SerializeField] private float stuckMinProgress = 0.2f;

    [Header("Gizmos (chỉ Scene view, ẩn khi Play)")]
    [SerializeField] private bool showGizmos = true;

    private static readonly RaycastHit[] s_hits = new RaycastHit[16];
    private static readonly float[] s_topSampleDepths = { 0.2f, 0.6f, 1.0f, 1.5f, 2.0f, 2.8f };

    private EnemyAI enemyAI;
    private EnemyNavMover mover;
    private EnemyTargetSensor sensor;
    private HealthSystem healthSystem;
    private NavMeshPath path;

    private ClimbPhase phase = ClimbPhase.None;
    private float nextCheckTime;
    private float cooldownUntil;
    private float phaseStartTime;

    private readonly Vector3[] waypoints = new Vector3[4];
    private int waypointCount;
    private int waypointIndex;
    private Vector3 basePos;
    private Vector3 wallTopPos;
    private Vector3 landingPos;
    private Vector3 returnPos;
    private Collider climbedWall;
    private float stuckTimer;
    private float stuckRefDistance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AttachToEnemiesInScene()
    {
        EnemyAI[] enemies = FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < enemies.Length; i++)
        {
            if (!enemies[i].TryGetComponent<EnemyWallClimber>(out _))
            {
                enemies[i].gameObject.AddComponent<EnemyWallClimber>();
            }
        }
    }

    private void Awake()
    {
        ResolveRefs();
        if (path == null)
        {
            path = new NavMeshPath();
        }
    }

    /// <summary>
    /// Resolves the cached component references. Awake assigns them once, but the component can
    /// also be added at runtime to an object whose Awake never ran (the scene-attach helper uses
    /// FindObjectsInactive.Include), leaving every field null and every dereference a
    /// NullReferenceException. Re-resolving lazily makes that impossible.
    /// </summary>
    private void ResolveRefs()
    {
        if (enemyAI == null) enemyAI = GetComponent<EnemyAI>();
        if (mover == null) mover = GetComponent<EnemyNavMover>();
        if (sensor == null) sensor = GetComponent<EnemyTargetSensor>();
        if (healthSystem == null) healthSystem = GetComponent<HealthSystem>();
    }

    private void OnDisable()
    {
        if (phase == ClimbPhase.None || mover == null || mover.Agent == null)
        {
            return;
        }

        if (!mover.Agent.enabled)
        {
            Vector3 p = transform.position;
            if (NavMesh.SamplePosition(p, out NavMeshHit hit, 4f, NavMesh.AllAreas))
            {
                p = hit.position;
            }
            transform.position = p;
            mover.Agent.enabled = true;
            mover.Agent.Warp(p);
        }

        phase = ClimbPhase.None;
        if (enemyAI != null && !enemyAI.enabled && !IsDead())
        {
            enemyAI.enabled = true;
        }
    }

    private void Update()
    {
        ResolveRefs();

        if (IsDead())
        {
            phase = ClimbPhase.None;
            enabled = false;
            return;
        }

        // Gay chan vinh vien = khoa di chuyen. Neu dang leo do thi huy leo va tra quai ve san
        // (khong duoc tiep tuc di chuyen transform truc tiep).
        if (IsCrippled())
        {
            if (phase != ClimbPhase.None)
            {
                AbortClimb();
            }
            return;
        }

        // Rescue role (Runner/Dragger) owns movement and the AI switch until the call ends.
        // Climbing must yield: otherwise it drives mover.MoveTo/transform.position and disables
        // enemyAI, which stops EnemyAI.Update from running the RescueTick hook at all.
        if (IsRescueBusy())
        {
            if (phase != ClimbPhase.None)
            {
                AbortClimb();
            }
            return;
        }

        switch (phase)
        {
            case ClimbPhase.None: TryStartClimb(); break;
            case ClimbPhase.Approach: TickApproach(); break;
            case ClimbPhase.Climb: TickClimb(); break;
            case ClimbPhase.Return: TickReturn(); break;
        }
    }

    private bool IsDead() => healthSystem != null && healthSystem.DaChet;

    private bool IsCrippled()
    {
        if (enemyAI == null)
        {
            return false;
        }
        return enemyAI.IsCrippled;
    }

    /// <summary>
    /// True while a rescue role (Dragger / Runner) or a medic channel owns this unit. The climber
    /// must not start or continue a climb then: it would drive mover.MoveTo and transform.position
    /// and disable enemyAI, which stops EnemyAI.Update from ever reaching the RescueTick hook.
    /// </summary>
    private bool IsRescueBusy()
    {
        if (enemyAI == null)
        {
            return false;
        }
        return enemyAI.RescueBusy || enemyAI.RescueTick != null;
    }

    /// <summary>Huy leo giua chung: dat quai ve diem NavMesh an toan gan nhat, tra quyen lai cho
    /// EnemyAI (EnemyAI se tu khoa di chuyen vi gay chan).</summary>
    private void AbortClimb()
    {
        Vector3 p = transform.position;
        if (NavMesh.SamplePosition(p, out NavMeshHit hit, 4f, NavMesh.AllAreas))
        {
            p = hit.position;
        }

        if (mover != null && mover.Agent != null)
        {
            if (!mover.Agent.enabled)
            {
                mover.Agent.enabled = true;
            }
            if (mover.Agent.isOnNavMesh)
            {
                mover.Agent.Warp(p);
            }
            transform.position = p;
        }

        phase = ClimbPhase.None;
        cooldownUntil = Time.time + cooldownAfterFail;
        nextCheckTime = Time.time + checkInterval;
        climbedWall = null;

        if (enemyAI != null && !enemyAI.enabled && !IsDead())
        {
            enemyAI.enabled = true;
        }
    }

    private void TryStartClimb()
    {
        ResolveRefs();
        if (enemyAI == null || sensor == null || mover == null || mover.Agent == null)
        {
            return;
        }

        if (Time.time < nextCheckTime || Time.time < cooldownUntil)
        {
            return;
        }
        nextCheckTime = Time.time + checkInterval;

        // Chỉ leo khi đang đuổi (Chase), không leo khi đang đứng bắn (Attack).
        if (!enemyAI.enabled || enemyAI.CurrentState != EnemyState.Chase)
        {
            return;
        }

        // Gay chan vinh vien: khong the leo tuong.
        if (IsCrippled())
        {
            return;
        }

        // Rescue role owns this unit: do not start a climb while running a Medic call / drag.
        if (IsRescueBusy())
        {
            return;
        }

        Transform target = sensor.CurrentTarget;
        if (target == null || !mover.Agent.isOnNavMesh)
        {
            return;
        }

        Vector3 toTarget = target.position - transform.position;
        toTarget.y = 0f;
        float straight = toTarget.magnitude;
        if (straight < 0.01f || straight > maxChaseDistance)
        {
            return;
        }

        // Rẻ trước: chỉ khi có tường ngay phía trước mới tính đường đi (tốn hơn).
        if (!TryFindWallAhead(toTarget / straight, out RaycastHit wall))
        {
            return;
        }

        if (!IsRouteBlocked(target.position, straight))
        {
            return;
        }

        if (!BuildClimbPlan(wall))
        {
            cooldownUntil = Time.time + cooldownAfterFail;
            return;
        }

        phase = ClimbPhase.Approach;
        phaseStartTime = Time.time;
        enemyAI.enabled = false;
    }

    private bool TryFindWallAhead(Vector3 dir, out RaycastHit wall)
    {
        Vector3 origin = transform.position + Vector3.up * probeHeight;
        if (Physics.Raycast(origin, dir, out wall, probeDistance, sensor.ObstacleMask, QueryTriggerInteraction.Ignore))
        {
            return Mathf.Abs(wall.normal.y) <= maxWallNormalY
                && wall.collider.GetComponentInParent<EnemyAI>() == null;
        }
        return false;
    }

    private bool IsRouteBlocked(Vector3 targetPos, float straight)
    {
        if (path == null)
        {
            path = new NavMeshPath();
        }

        if (!mover.Agent.CalculatePath(targetPos, path) || path.status != NavMeshPathStatus.PathComplete)
        {
            return true;
        }

        Vector3[] corners = path.corners;
        float length = 0f;
        for (int i = 1; i < corners.Length; i++)
        {
            length += Vector3.Distance(corners[i - 1], corners[i]);
        }
        return length > straight * detourRatio + detourExtra;
    }

    private bool BuildClimbPlan(RaycastHit wall)
    {
        Vector3 n = wall.normal;
        n.y = 0f;
        if (n.sqrMagnitude < 0.0001f)
        {
            return false;
        }
        n.Normalize(); // hướng từ tường về phía quái

        climbedWall = wall.collider;

        // Chân tường: điểm NavMesh gần chỗ quái đứng, cách mặt tường một khoảng an toàn.
        float standoff = bodyRadius + 0.15f;
        Vector3 groundGuess = new Vector3(
            wall.point.x + n.x * standoff,
            transform.position.y,
            wall.point.z + n.z * standoff);

        if (!NavMesh.SamplePosition(groundGuess, out NavMeshHit baseHit, 1.2f, NavMesh.AllAreas))
        {
            return false;
        }
        basePos = baseHit.position;

        // Tìm đỉnh tường: lấy mặt trên cao nhất trong các điểm dò sâu vào thân tường.
        float topY = float.MinValue;
        Vector3 topPoint = default;
        float rayStartY = basePos.y + maxClimbHeight + 0.5f;

        for (int i = 0; i < s_topSampleDepths.Length; i++)
        {
            float depth = s_topSampleDepths[i];
            Vector3 o = new Vector3(wall.point.x - n.x * depth, rayStartY, wall.point.z - n.z * depth);
            if (Physics.Raycast(o, Vector3.down, out RaycastHit top, maxClimbHeight + 1f, sensor.ObstacleMask, QueryTriggerInteraction.Ignore)
                && top.normal.y >= 0.7f && top.point.y > topY)
            {
                topY = top.point.y;
                topPoint = top.point;
            }
        }

        if (topY == float.MinValue)
        {
            return false;
        }

        float rise = topY - basePos.y;
        if (rise < minClimbHeight || rise > maxClimbHeight)
        {
            return false;
        }

        // Điểm đứng trên đỉnh: nằm sau mép tường, phải có NavMesh.
        Vector3 landProbe = new Vector3(topPoint.x - n.x * 1f, topY + 0.5f, topPoint.z - n.z * 1f);
        if (!Physics.Raycast(landProbe, Vector3.down, out RaycastHit landHit, 1.5f, sensor.ObstacleMask, QueryTriggerInteraction.Ignore)
            || Mathf.Abs(landHit.point.y - topY) > 0.3f)
        {
            return false;
        }

        if (!NavMesh.SamplePosition(landHit.point, out NavMeshHit landNav, landingSearchRadius, NavMesh.AllAreas))
        {
            return false;
        }
        landingPos = landNav.position;
        wallTopPos = new Vector3(basePos.x, topY + 0.05f, basePos.z);

        // Kiểm tra trần: cột leo và chỗ đứng trên đỉnh không được bị vật khác chặn.
        if (IsBlockedExceptWall(basePos + Vector3.up * 0.2f, rise + bodyHeight))
        {
            return false;
        }
        if (IsBlockedExceptWall(landingPos + Vector3.up * 0.1f, bodyHeight))
        {
            return false;
        }

        return true;
    }

    private bool IsBlockedExceptWall(Vector3 origin, float distance)
    {
        int count = Physics.SphereCastNonAlloc(origin, bodyRadius * 0.8f, Vector3.up, s_hits, distance,
            sensor.ObstacleMask, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            if (s_hits[i].collider != climbedWall)
            {
                return true;
            }
        }
        return false;
    }

    private void TickApproach()
    {
        if (enemyAI.enabled)
        {
            enemyAI.enabled = false;
        }

        if (Time.time - phaseStartTime > approachTimeout || !mover.MoveTo(basePos))
        {
            EndClimb(cooldownAfterFail);
            return;
        }

        Vector3 d = basePos - transform.position;
        d.y = 0f;
        if (d.sqrMagnitude <= 0.16f)
        {
            BeginClimbMotion();
        }
    }

    private void BeginClimbMotion()
    {
        mover.Stop();
        mover.Agent.enabled = false;

        waypoints[0] = transform.position;
        waypoints[1] = basePos;
        waypoints[2] = wallTopPos;
        waypoints[3] = landingPos;
        waypointCount = 4;
        waypointIndex = 1;
        ResetStuck();

        phase = ClimbPhase.Climb;
    }

    private void TickClimb()
    {
        if (enemyAI.enabled)
        {
            enemyAI.enabled = false; // khóa AI trong lúc leo: không đi, không bắn
        }

        bool onWallFace = waypointIndex <= 2;

        if (IsBlockedExceptWall(transform.position + Vector3.up * 0.2f, 0.5f))
        {
            if (onWallFace) BeginReturn();
            else ForceToNearestNavMesh();
            return;
        }

        if (IsStuck())
        {
            if (onWallFace) BeginReturn();
            else ForceToNearestNavMesh();
            return;
        }

        if (MoveAlongWaypoints())
        {
            RestoreAgent(landingPos);
            EndClimb(cooldownAfterClimb);
        }
    }

    private void BeginReturn()
    {
        Vector3 start = transform.position;
        Vector3 groundTarget = basePos;
        Vector3 column = new Vector3(start.x, basePos.y, start.z);
        if (NavMesh.SamplePosition(column, out NavMeshHit hit, 1f, NavMesh.AllAreas))
        {
            groundTarget = hit.position;
        }

        waypoints[0] = start;
        waypoints[1] = groundTarget;
        waypointCount = 2;
        waypointIndex = 1;
        returnPos = groundTarget;
        ResetStuck();

        phase = ClimbPhase.Return;
    }

    private void TickReturn()
    {
        if (enemyAI.enabled)
        {
            enemyAI.enabled = false;
        }

        if (IsStuck())
        {
            ForceToNearestNavMesh();
            return;
        }

        if (MoveAlongWaypoints())
        {
            RestoreAgent(returnPos);
            EndClimb(cooldownAfterFail);
        }
    }

    private void ForceToNearestNavMesh()
    {
        Vector3 p = transform.position;
        if (NavMesh.SamplePosition(p, out NavMeshHit hit, 4f, NavMesh.AllAreas))
        {
            p = hit.position;
        }
        RestoreAgent(p);
        EndClimb(cooldownAfterFail);
    }

    private bool MoveAlongWaypoints()
    {
        Vector3 target = waypoints[waypointIndex];
        Vector3 pos = transform.position;

        Vector3 flat = target - pos;
        flat.y = 0f;
        float speed = Mathf.Abs(target.y - pos.y) > flat.magnitude ? climbSpeed : moveOverSpeed;

        transform.position = Vector3.MoveTowards(pos, target, speed * Time.deltaTime);
        if (flat.sqrMagnitude > 0.0001f)
        {
            transform.rotation = Quaternion.LookRotation(flat.normalized, Vector3.up);
        }

        if ((transform.position - target).sqrMagnitude <= 0.0025f)
        {
            waypointIndex++;
            if (waypointIndex >= waypointCount)
            {
                return true;
            }
            ResetStuck();
        }
        return false;
    }

    private void ResetStuck()
    {
        stuckTimer = 0f;
        stuckRefDistance = Vector3.Distance(transform.position, waypoints[waypointIndex]);
    }

    private bool IsStuck()
    {
        stuckTimer += Time.deltaTime;
        if (stuckTimer < stuckTime)
        {
            return false;
        }

        float dist = Vector3.Distance(transform.position, waypoints[waypointIndex]);
        bool stuck = dist > stuckRefDistance - stuckMinProgress;
        stuckTimer = 0f;
        stuckRefDistance = dist;
        return stuck;
    }

    private void RestoreAgent(Vector3 p)
    {
        transform.position = p;
        mover.Agent.enabled = true;
        mover.Agent.Warp(p);
    }

    private void EndClimb(float cooldown)
    {
        phase = ClimbPhase.None;
        cooldownUntil = Time.time + cooldown;
        nextCheckTime = Time.time + checkInterval;
        climbedWall = null;

        if (enemyAI != null && !enemyAI.enabled && !IsDead())
        {
            enemyAI.enabled = true;
        }
    }

    private void OnDrawGizmos()
    {
        if (!showGizmos || Application.isPlaying)
        {
            return;
        }

        Vector3 origin = transform.position + Vector3.up * probeHeight;
        Vector3 fwd = transform.forward;
        fwd.y = 0f;

        Gizmos.color = new Color(1f, 0.9f, 0.1f, 0.9f);
        Gizmos.DrawLine(origin, origin + fwd * probeDistance);

        Vector3 barBase = transform.position + fwd * probeDistance;
        Gizmos.color = new Color(0.2f, 1f, 0.3f, 0.9f);
        Gizmos.DrawLine(barBase, barBase + Vector3.up * minClimbHeight);

        Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.9f);
        Gizmos.DrawLine(barBase, barBase + Vector3.up * maxClimbHeight);

        DrawCircle(transform.position, bodyRadius, new Color(0.2f, 0.9f, 1f, 0.9f));
        DrawCircle(transform.position, maxChaseDistance, new Color(0.3f, 0.5f, 1f, 0.25f));
    }

    private static void DrawCircle(Vector3 center, float radius, Color color)
    {
        if (radius <= 0.01f)
        {
            return;
        }

        Color prev = Gizmos.color;
        Gizmos.color = color;

        const int segments = 48;
        float step = Mathf.PI * 2f / segments;
        Vector3 c = center + Vector3.up * 0.07f;
        Vector3 prevPoint = c + new Vector3(radius, 0f, 0f);
        for (int i = 1; i <= segments; i++)
        {
            float a = i * step;
            Vector3 next = c + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
            Gizmos.DrawLine(prevPoint, next);
            prevPoint = next;
        }

        Gizmos.color = prev;
    }
}