using System;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(EnemyAIBase))]
public class EnemyWallPathFinder : MonoBehaviour
{
    private enum ActivePathMode
    {
        None,
        Patrol,
        Chase
    }

    [Header("Basic Wall & Cliff")]
    [Tooltip("Khoảng cách quét tường phía trước (mét).")]
    [SerializeField] private float wallCheckDistance = 2.5f;

    [Tooltip("Góc quét né tường sang mỗi bên (độ).")]
    [SerializeField] private float avoidAngleStep = 35f;

    [Tooltip("Độ sâu tối đa kiểm tra vực sâu phía trước (mét).")]
    [SerializeField] private float cliffCheckDepth = 2.0f;

    [Header("Player & Drop Down")]
    [Tooltip("Khoảng cách giữ cơ bản với Player (mét).")]
    [SerializeField] private float keepPlayerDistance = 3.5f;

    [Tooltip("Độ sâu tối đa quét xuống dưới để tìm mặt đất và Player khi đuổi theo (mét).")]
    [SerializeField] private float dropDownCheckDepth = 6.0f;

    [Header("View & Test")]
    [Tooltip("Hiển thị tia raycast, đường đi màu đỏ và vòng khoảng cách trên Gizmos/Scene.")]
    [SerializeField] private bool showRays = true;

    [Tooltip("Bật/tắt nhanh toàn bộ hệ thống khi test trên Inspector.")]
    [SerializeField] private bool testEnabled = true;

    private const float RayHeightOffset = 0.85f;
    private const float ForwardProbeDistance = 1.3f;
    private const int MaxAvoidSteps = 6;
    private const float SmoothSpeed = 12f;
    private const float PathLineHeight = 0.25f;
    private const float PathLineSpread = 0.14f;
    private const float PathTargetRingRadius = 0.75f;
    private const float NavBoundaryMargin = 0.22f;
    private const float NavSampleTolerance = 0.45f;

    private EnemyAIBase enemyAI;
    private NavMeshAgent agent;
    private EnemyJumpMover jumpMover;
    private Rigidbody rb;
    private Vector3 smoothMoveDir;
    private int preferredSide; // -1: trái, +1: phải, 0: chưa khóa
    private Vector3 lastSamplePos;
    private float stuckTimer;

    private ActivePathMode activePathMode = ActivePathMode.None;
    private Vector3 currentPathTarget;
    private bool hasActivePathTarget;

    public bool IsTestEnabled => testEnabled;

    private void Awake()
    {
        enemyAI = GetComponent<EnemyAIBase>();
        agent = GetComponent<NavMeshAgent>();
        rb = GetComponent<Rigidbody>();
        jumpMover = GetComponent<EnemyJumpMover>();
        if (jumpMover == null)
        {
            jumpMover = GetComponentInParent<EnemyJumpMover>();
        }

        Vector3 flatFwd = new Vector3(transform.forward.x, 0f, transform.forward.z);
        smoothMoveDir = flatFwd.sqrMagnitude > 0.001f ? flatFwd.normalized : Vector3.forward;
        lastSamplePos = transform.position;
    }

    private void Update()
    {
        if (testEnabled && showRays && hasActivePathTarget)
        {
            DrawRuntimeRedPath();
        }
    }

    private void RecordPathTarget(ActivePathMode mode, Vector3 target)
    {
        activePathMode = mode;
        currentPathTarget = target;
        hasActivePathTarget = true;
    }

    private static void DrawThickRedSegment(Vector3 start, Vector3 end, bool useDebugLine)
    {
        Vector3 dir = end - start;
        dir.y = 0f;
        Vector3 side = dir.sqrMagnitude > 0.0001f
            ? Vector3.Cross(Vector3.up, dir.normalized).normalized * PathLineSpread
            : Vector3.right * PathLineSpread;
        Vector3 upLift = Vector3.up * PathLineSpread;

        Vector3[] offsets =
        {
            Vector3.zero,
            side,
            -side,
            upLift,
            side + upLift,
            -side + upLift
        };

        for (int i = 0; i < offsets.Length; i++)
        {
            if (useDebugLine)
            {
                Debug.DrawLine(start + offsets[i], end + offsets[i], Color.red);
            }
            else
            {
                Gizmos.DrawLine(start + offsets[i], end + offsets[i]);
            }
        }
    }

    private void DrawRuntimeRedPath()
    {
        Vector3 start = transform.position + Vector3.up * PathLineHeight;
        Vector3 end = new Vector3(currentPathTarget.x, currentPathTarget.y + PathLineHeight, currentPathTarget.z);

        if (activePathMode == ActivePathMode.Chase && agent != null && agent.enabled && agent.isOnNavMesh &&
            agent.hasPath && agent.path.corners.Length >= 2)
        {
            Vector3[] corners = agent.path.corners;
            for (int i = 0; i < corners.Length - 1; i++)
            {
                Vector3 a = corners[i] + Vector3.up * PathLineHeight;
                Vector3 b = corners[i + 1] + Vector3.up * PathLineHeight;
                DrawThickRedSegment(a, b, useDebugLine: true);
            }
            DrawThickRedSegment(corners[corners.Length - 1] + Vector3.up * PathLineHeight, end, useDebugLine: true);
        }
        else
        {
            DrawThickRedSegment(start, end, useDebugLine: true);
        }
    }

    /// <summary>
    /// So khớp tag không phân biệt hoa/thường và hỗ trợ từ gần đúng (chứa từ khóa hoặc gần giống nhau).
    /// </summary>
    private static bool IsNearTagMatch(string actualTag, string expectedTag)
    {
        if (string.IsNullOrWhiteSpace(expectedTag) || string.IsNullOrWhiteSpace(actualTag))
        {
            return false;
        }

        string a = actualTag.Trim();
        string b = expectedTag.Trim();

        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (a.IndexOf(b, StringComparison.OrdinalIgnoreCase) >= 0 ||
            b.IndexOf(a, StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return true;
        }

        int maxLen = Mathf.Max(a.Length, b.Length);
        if (maxLen >= 3)
        {
            int dist = ComputeLevenshteinDistance(a.ToLowerInvariant(), b.ToLowerInvariant());
            int allowedDiff = Mathf.Max(1, maxLen / 3);
            if (dist <= allowedDiff)
            {
                return true;
            }
        }

        return false;
    }

    private static int ComputeLevenshteinDistance(string s, string t)
    {
        int n = s.Length;
        int m = t.Length;
        int[,] dp = new int[n + 1, m + 1];

        for (int i = 0; i <= n; i++) dp[i, 0] = i;
        for (int j = 0; j <= m; j++) dp[0, j] = j;

        for (int i = 1; i <= n; i++)
        {
            for (int j = 1; j <= m; j++)
            {
                int cost = s[i - 1] == t[j - 1] ? 0 : 1;
                int del = dp[i - 1, j] + 1;
                int ins = dp[i, j - 1] + 1;
                int sub = dp[i - 1, j - 1] + cost;
                dp[i, j] = Mathf.Min(del, Mathf.Min(ins, sub));
            }
        }

        return dp[n, m];
    }

    /// <summary>
    /// Kiểm tra hướng/điểm có nằm trong ranh giới NavMesh đã bake không và trả về điểm an toàn bám sát biên giới.
    /// </summary>
    private Vector3 ClampToBakedNavMeshBoundary(Vector3 desiredPoint, out bool hitBoundary)
    {
        hitBoundary = false;

        Vector3 startPos = transform.position;
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            startPos = agent.transform.position;
        }

        if (!NavMesh.SamplePosition(startPos, out NavMeshHit startHit, 1.5f, NavMesh.AllAreas))
        {
            return desiredPoint;
        }

        Vector3 flatDelta = desiredPoint - startHit.position;
        flatDelta.y = 0f;
        float dist = flatDelta.magnitude;
        if (dist < 0.001f)
        {
            return startHit.position;
        }

        Vector3 dir = flatDelta / dist;
        Vector3 rayTarget = startHit.position + dir * dist;

        // Dò ranh giới/mép NavMesh đã bake bằng NavMesh.Raycast
        if (NavMesh.Raycast(startHit.position, rayTarget, out NavMeshHit edgeHit, NavMesh.AllAreas))
        {
            hitBoundary = true;
            float safeDist = Mathf.Max(0.15f, edgeHit.distance - NavBoundaryMargin);
            Vector3 clamped = startHit.position + dir * safeDist;

            // Trượt dọc theo pháp tuyến biên giới NavMesh để bám sát biên mượt mà, tránh đứng khựng hoặc rung
            Vector3 edgeNormalFlat = new Vector3(edgeHit.normal.x, 0f, edgeHit.normal.z);
            if (edgeNormalFlat.sqrMagnitude > 0.0001f)
            {
                edgeNormalFlat.Normalize();
                Vector3 tangent = Vector3.Cross(Vector3.up, edgeNormalFlat);
                if (tangent.sqrMagnitude > 0.0001f)
                {
                    tangent.Normalize();
                    float slideSign = Vector3.Dot(dir, tangent) >= 0f ? 1f : -1f;
                    Vector3 slideCandidate = clamped + tangent * (slideSign * 0.65f);
                    if (NavMesh.SamplePosition(slideCandidate, out NavMeshHit slideHit, NavSampleTolerance, NavMesh.AllAreas))
                    {
                        return slideHit.position;
                    }
                }
            }

            if (NavMesh.SamplePosition(clamped, out NavMeshHit finalHit, NavSampleTolerance, NavMesh.AllAreas))
            {
                return finalHit.position;
            }
            return edgeHit.position;
        }

        // Kiểm tra điểm cuối có nằm trên NavMesh đã bake không
        if (NavMesh.SamplePosition(rayTarget, out NavMeshHit targetHit, NavSampleTolerance, NavMesh.AllAreas))
        {
            return targetHit.position;
        }

        hitBoundary = true;
        return startHit.position + dir * Mathf.Max(0.15f, dist * 0.5f);
    }

    private bool HasBakedNavMeshAtDirection(Vector3 dir, float probeDist)
    {
        Vector3 origin = transform.position;
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            origin = agent.transform.position;
        }

        if (!NavMesh.SamplePosition(origin, out NavMeshHit originHit, 1.5f, NavMesh.AllAreas))
        {
            return true;
        }

        Vector3 endPos = originHit.position + dir.normalized * Mathf.Max(0.4f, probeDist);
        if (NavMesh.Raycast(originHit.position, endPos, out _, NavMesh.AllAreas))
        {
            return false;
        }

        return NavMesh.SamplePosition(endPos, out _, NavSampleTolerance, NavMesh.AllAreas);
    }

    /// <summary>
    /// Khi đang đuổi theo (không phải tuần tra): bắn tia xuống dưới tìm mặt đất và Player bên dưới để nhảy/rơi xuống.
    /// </summary>
    public bool TryDropDownTowardPlayerBelow()
    {
        if (!testEnabled || enemyAI == null || enemyAI.PlayerTransform == null)
        {
            return false;
        }

        if (jumpMover != null && jumpMover.IsBusyJumping)
        {
            return true;
        }

        if (enemyAI.CurrentState == EnemyAIBase.EnemyState.Patrol || enemyAI.CurrentState == EnemyAIBase.EnemyState.Idle)
        {
            return false;
        }

        if (!enemyAI.IsGroundedOnGroundMask())
        {
            return false;
        }

        Vector3 playerPos = enemyAI.PlayerTransform.position;
        float verticalDrop = transform.position.y - playerPos.y;
        if (verticalDrop < 0.75f || verticalDrop > Mathf.Max(1.0f, dropDownCheckDepth))
        {
            return false;
        }

        Vector3 flatToPlayer = new Vector3(playerPos.x - transform.position.x, 0f, playerPos.z - transform.position.z);
        float horizDist = flatToPlayer.magnitude;
        if (horizDist > 6.5f)
        {
            return false;
        }

        Vector3 downOrigin = transform.position + Vector3.up * 0.25f;
        float maxScan = Mathf.Max(1.0f, dropDownCheckDepth);
        int groundMask = enemyAI.GroundLayerMask.value != 0 ? enemyAI.GroundLayerMask.value : ~0;

        if (!Physics.Raycast(downOrigin, Vector3.down, out RaycastHit groundHit, maxScan, groundMask, QueryTriggerInteraction.Ignore))
        {
            return false;
        }

        if (showRays)
        {
            Debug.DrawLine(downOrigin, groundHit.point, Color.magenta);
        }

        float playerDeltaY = Mathf.Abs(groundHit.point.y - playerPos.y);
        if (playerDeltaY > 2.2f)
        {
            return false;
        }

        Vector3 jumpDir = horizDist > 0.05f ? (flatToPlayer / horizDist) : transform.forward;
        enemyAI.DetachAgentForPhysicsJump();

        if (rb != null && !rb.isKinematic)
        {
            Vector3 vel = rb.linearVelocity;
            vel.x = jumpDir.x * 3.5f;
            vel.z = jumpDir.z * 3.5f;
            vel.y = Mathf.Min(vel.y, -1.5f);
            rb.linearVelocity = vel;
        }
        return true;
    }

    /// <summary>
    /// Tính điểm đích cho chế độ đuổi theo: có giữ khoảng cách cơ bản, không ủi liên tục, né tường & ranh giới NavMesh mượt.
    /// </summary>
    public bool TryGetChaseDestination(out Vector3 destination, out bool holdStill)
    {
        destination = transform.position;
        holdStill = false;

        if (!testEnabled || enemyAI == null || enemyAI.PlayerTransform == null)
        {
            hasActivePathTarget = false;
            return false;
        }

        Vector3 toPlayer = enemyAI.PlayerTransform.position - transform.position;
        toPlayer.y = 0f;
        float dist = toPlayer.magnitude;
        if (dist < 0.001f)
        {
            holdStill = true;
            RecordPathTarget(ActivePathMode.Chase, transform.position);
            return true;
        }

        float stopRadius = Mathf.Max(0.8f, keepPlayerDistance);
        if (dist <= stopRadius)
        {
            holdStill = true;
            preferredSide = 0;
            RecordPathTarget(ActivePathMode.Chase, transform.position);
            return true;
        }

        Vector3 pathGoal = enemyAI.PlayerTransform.position;
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            NavMeshPath path = new NavMeshPath();
            if (agent.CalculatePath(enemyAI.PlayerTransform.position, path) && path.corners.Length >= 2)
            {
                pathGoal = path.corners[1];
            }
        }

        Vector3 dirToGoal = pathGoal - transform.position;
        dirToGoal.y = 0f;
        if (dirToGoal.sqrMagnitude < 0.0001f)
        {
            dirToGoal = toPlayer;
        }

        Vector3 safeDir = GetSmoothSafeDirection(dirToGoal.normalized, allowDropDown: true);
        float stepDist = Mathf.Min(dist - stopRadius * 0.7f, 2.5f);
        stepDist = Mathf.Max(1.0f, stepDist);
        Vector3 rawDest = transform.position + safeDir * stepDist;
        destination = ClampToBakedNavMeshBoundary(rawDest, out _);
        RecordPathTarget(ActivePathMode.Chase, destination);
        return true;
    }

    /// <summary>
    /// Tính điểm đích mượt cho tuần tra hoặc tìm kiếm: né tường/vực sâu, bám biên NavMesh và chống đứng dính tường lâu.
    /// </summary>
    public Vector3 GetSmoothPatrolDestination(Vector3 desiredTarget)
    {
        if (!testEnabled || enemyAI == null)
        {
            RecordPathTarget(ActivePathMode.Patrol, desiredTarget);
            return desiredTarget;
        }

        Vector3 moved = transform.position - lastSamplePos;
        moved.y = 0f;
        if (moved.magnitude >= 0.2f)
        {
            lastSamplePos = transform.position;
            stuckTimer = 0f;
        }
        else
        {
            stuckTimer += Time.deltaTime;
        }

        Vector3 toTarget = desiredTarget - transform.position;
        toTarget.y = 0f;
        if (toTarget.sqrMagnitude < 0.0001f)
        {
            RecordPathTarget(ActivePathMode.Patrol, transform.position);
            return transform.position;
        }

        Vector3 baseDir = toTarget.normalized;
        if (stuckTimer >= 0.65f)
        {
            preferredSide = preferredSide == 0 ? 1 : -preferredSide;
            baseDir = (Quaternion.Euler(0f, preferredSide * 90f, 0f) * baseDir).normalized;
            stuckTimer = 0f;
            lastSamplePos = transform.position;
        }

        Vector3 safeDir = GetSmoothSafeDirection(baseDir, allowDropDown: false);
        float stepDist = Mathf.Min(toTarget.magnitude, 2.4f);
        stepDist = Mathf.Max(0.8f, stepDist);
        Vector3 rawResult = transform.position + safeDir * stepDist;
        Vector3 result = ClampToBakedNavMeshBoundary(rawResult, out _);
        RecordPathTarget(ActivePathMode.Patrol, result);
        return result;
    }

    /// <summary>
    /// Dùng raycast để định hướng đâu là tường / vực sâu / biên NavMesh, sau đó chọn hướng di chuyển mượt mà.
    /// </summary>
    public Vector3 GetSmoothSafeDirection(Vector3 desiredDir, bool allowDropDown)
    {
        Vector3 dir = new Vector3(desiredDir.x, 0f, desiredDir.z);
        if (dir.sqrMagnitude < 0.0001f)
        {
            return smoothMoveDir;
        }
        dir.Normalize();

        if (!testEnabled || enemyAI == null)
        {
            smoothMoveDir = BlendDirection(smoothMoveDir, dir);
            return smoothMoveDir;
        }

        if (IsDirectionSafe(dir, allowDropDown, showRays))
        {
            preferredSide = 0;
            smoothMoveDir = BlendDirection(smoothMoveDir, dir);
            return smoothMoveDir;
        }

        if (preferredSide != 0)
        {
            for (int step = 1; step <= MaxAvoidSteps; step++)
            {
                float signedAngle = preferredSide * avoidAngleStep * step;
                Vector3 candidate = (Quaternion.Euler(0f, signedAngle, 0f) * dir).normalized;
                if (IsDirectionSafe(candidate, allowDropDown, showRays))
                {
                    smoothMoveDir = BlendDirection(smoothMoveDir, candidate);
                    return smoothMoveDir;
                }
            }
        }

        for (int step = 1; step <= MaxAvoidSteps; step++)
        {
            float angle = avoidAngleStep * step;

            Vector3 rightDir = (Quaternion.Euler(0f, angle, 0f) * dir).normalized;
            if (IsDirectionSafe(rightDir, allowDropDown, showRays))
            {
                preferredSide = 1;
                smoothMoveDir = BlendDirection(smoothMoveDir, rightDir);
                return smoothMoveDir;
            }

            Vector3 leftDir = (Quaternion.Euler(0f, -angle, 0f) * dir).normalized;
            if (IsDirectionSafe(leftDir, allowDropDown, showRays))
            {
                preferredSide = -1;
                smoothMoveDir = BlendDirection(smoothMoveDir, leftDir);
                return smoothMoveDir;
            }
        }

        // Ưu tiên chọn hướng vẫn còn nằm trên NavMesh thay vì quay 110 độ ra ngoài vùng bake gây rung giật
        if (HasBakedNavMeshAtDirection(smoothMoveDir, ForwardProbeDistance))
        {
            smoothMoveDir = BlendDirection(smoothMoveDir, smoothMoveDir);
            return smoothMoveDir;
        }

        Vector3 turnAwayDir = (Quaternion.Euler(0f, 110f, 0f) * dir).normalized;
        smoothMoveDir = BlendDirection(smoothMoveDir, turnAwayDir);
        return smoothMoveDir;
    }

    private bool IsDirectionSafe(Vector3 dir, bool allowDropDown, bool drawRay)
    {
        string targetWallTag = enemyAI != null ? enemyAI.wallTag : "Wall";
        Vector3 rayOrigin = transform.position + Vector3.up * RayHeightOffset;
        float checkDist = Mathf.Max(0.3f, wallCheckDistance);

        if (!string.IsNullOrWhiteSpace(targetWallTag) &&
            Physics.Raycast(rayOrigin, dir, out RaycastHit wallHit, checkDist, ~0, QueryTriggerInteraction.Ignore))
        {
            if (wallHit.collider != null && IsNearTagMatch(wallHit.collider.tag, targetWallTag))
            {
                if (drawRay)
                {
                    Debug.DrawLine(rayOrigin, wallHit.point, Color.red);
                }
                return false;
            }
        }

        if (drawRay)
        {
            Debug.DrawRay(rayOrigin, dir * checkDist, Color.green);
        }

        // Kiểm tra ranh giới NavMesh đã bake phía trước để không đẩy hướng ra ngoài vùng bake
        if (!allowDropDown && !HasBakedNavMeshAtDirection(dir, ForwardProbeDistance))
        {
            if (drawRay)
            {
                Debug.DrawRay(transform.position + Vector3.up * 0.2f, dir * ForwardProbeDistance, new Color(1f, 0.5f, 0f));
            }
            return false;
        }

        Vector3 probeTop = transform.position + dir * ForwardProbeDistance + Vector3.up * 0.4f;
        float maxDrop = Mathf.Max(0.4f, cliffCheckDepth) + 0.4f;
        int groundMask = enemyAI != null && enemyAI.GroundLayerMask.value != 0 ? enemyAI.GroundLayerMask.value : ~0;

        bool hasGroundAhead = Physics.Raycast(probeTop, Vector3.down, out RaycastHit cliffHit, maxDrop, groundMask, QueryTriggerInteraction.Ignore);
        if (!hasGroundAhead)
        {
            if (drawRay)
            {
                Debug.DrawRay(probeTop, Vector3.down * maxDrop, Color.yellow);
            }
            return allowDropDown;
        }

        if (drawRay)
        {
            Debug.DrawLine(probeTop, cliffHit.point, Color.cyan);
        }
        return true;
    }

    private static Vector3 BlendDirection(Vector3 current, Vector3 target)
    {
        Vector3 a = new Vector3(current.x, 0f, current.z);
        Vector3 b = new Vector3(target.x, 0f, target.z);
        if (a.sqrMagnitude < 0.0001f) return b.sqrMagnitude > 0.0001f ? b.normalized : Vector3.forward;
        if (b.sqrMagnitude < 0.0001f) return a.normalized;

        float factor = 1f - Mathf.Exp(-SmoothSpeed * Time.deltaTime);
        Vector3 blended = Vector3.Slerp(a.normalized, b.normalized, factor);
        blended.y = 0f;
        return blended.sqrMagnitude > 0.0001f ? blended.normalized : b.normalized;
    }

    private void OnDrawGizmosSelected()
    {
        if (!showRays) return;

        Vector3 origin = transform.position + Vector3.up * RayHeightOffset;
        Vector3 forward = new Vector3(transform.forward.x, 0f, transform.forward.z);
        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
        forward.Normalize();

        float checkDist = Mathf.Max(0.3f, wallCheckDistance);

        Gizmos.color = Color.green;
        Gizmos.DrawRay(origin, forward * checkDist);

        Gizmos.color = new Color(1f, 0.75f, 0.1f, 0.9f);
        for (int step = 1; step <= MaxAvoidSteps; step++)
        {
            float angle = avoidAngleStep * step;
            Gizmos.DrawRay(origin, (Quaternion.Euler(0f, angle, 0f) * forward).normalized * checkDist);
            Gizmos.DrawRay(origin, (Quaternion.Euler(0f, -angle, 0f) * forward).normalized * checkDist);
        }

        Vector3 probeTop = transform.position + forward * ForwardProbeDistance + Vector3.up * 0.4f;
        Gizmos.color = Color.yellow;
        Gizmos.DrawRay(probeTop, Vector3.down * (Mathf.Max(0.4f, cliffCheckDepth) + 0.4f));

        Vector3 downOrigin = transform.position + Vector3.up * 0.25f;
        Gizmos.color = Color.magenta;
        Gizmos.DrawRay(downOrigin, Vector3.down * Mathf.Max(1.0f, dropDownCheckDepth));

        Gizmos.color = Color.cyan;
        DrawCircle(transform.position, Mathf.Max(0.8f, keepPlayerDistance), 28);

        if (hasActivePathTarget)
        {
            Gizmos.color = Color.red;
            Vector3 start = transform.position + Vector3.up * PathLineHeight;
            Vector3 end = new Vector3(currentPathTarget.x, currentPathTarget.y + PathLineHeight, currentPathTarget.z);

            if (activePathMode == ActivePathMode.Chase && agent != null && agent.enabled && agent.isOnNavMesh &&
                agent.hasPath && agent.path.corners.Length >= 2)
            {
                Vector3[] corners = agent.path.corners;
                for (int i = 0; i < corners.Length - 1; i++)
                {
                    DrawThickRedSegment(corners[i] + Vector3.up * PathLineHeight, corners[i + 1] + Vector3.up * PathLineHeight, useDebugLine: false);
                }
                DrawThickRedSegment(corners[corners.Length - 1] + Vector3.up * PathLineHeight, end, useDebugLine: false);
            }
            else
            {
                DrawThickRedSegment(start, end, useDebugLine: false);
            }

            DrawCircle(currentPathTarget + Vector3.up * 0.1f, PathTargetRingRadius, 24);
        }
    }

    private static void DrawCircle(Vector3 center, float radius, int segments)
    {
        if (radius <= 0f) return;
        float step = (Mathf.PI * 2f) / Mathf.Max(8, segments);
        Vector3 prev = center + new Vector3(radius, 0f, 0f);
        for (int i = 1; i <= segments; i++)
        {
            float a = step * i;
            Vector3 next = center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }
}