using UnityEngine;

/// <summary>
/// Handles target acquisition only: finds the Player (auto, via tag, cached across all
/// enemies to avoid repeated FindGameObjectWithTag calls), checks distance + line of
/// sight, and detects nearby threats on the "Grenade" layer so enemies can flee.
/// </summary>
[DisallowMultipleComponent]
public class EnemyTargetSensor : MonoBehaviour
{
    [Header("Detection")]
    [Tooltip("Range at which the enemy first notices the player.")]
    [SerializeField] private float detectionRange = 15f;

    [Tooltip("Range at which an already-detected player is 'lost' (kept larger than detectionRange to avoid flicker at the boundary).")]
    [SerializeField] private float loseTargetRange = 20f;

    [Tooltip("Height offset used for the line-of-sight raycast, so it isn't cast from the floor.")]
    [SerializeField] private float eyeHeight = 1.6f;

    [Tooltip("How often (seconds) the line-of-sight raycast runs. Distance checks still run every frame (cheap); only the raycast is throttled.")]
    [SerializeField] private float senseInterval = 0.15f;

    [Header("Grenade Threat (Flee)")]
    [Tooltip("Ban kinh quai phat hien vat the co layer 'Grenade' de bo chay.")]
    [SerializeField] private float grenadeDetectRadius = 11f;
    [Tooltip("Tuy chon ghi de mask luu dan. De 0 se tu dong dung layer ten 'Grenade'.")]
    [SerializeField] private LayerMask grenadeMaskOverride = 0;
    [Tooltip("Neu bat, ngoai layer 'Grenade' con bat ca object/root co ten hoac tag chua 'grenade' de tranh lech layer prefab.")]
    [SerializeField] private bool alsoDetectGrenadeByNameOrTag = true;

    [Header("Vision Cone")]
    [SerializeField] private bool useVisionCone = true;
    [Range(10f, 360f)]
    [SerializeField] private float visionAngle = 110f;

    [Header("Vertical Vision (Up / Down)")]
    [Tooltip("Bat de quai co goc nhin tren duoi (nhin len cao hoac xuong thap), giup thay Player o tang khac / cau thang / doc.")]
    [SerializeField] private bool useVerticalVisionCone = true;
    [Tooltip("Tong goc nhin theo chieu tren duoi (do). Vi du 150 = +/-75 do so voi phuong ngang.")]
    [Range(10f, 360f)]
    [SerializeField] private float verticalVisionAngle = 150f;

    [Header("Head Look")]
    [Tooltip("Transform phan dau cua quai. De trong se tu dong tim child co ten chua 'Head'.")]
    [SerializeField] private Transform head;
    [SerializeField] private bool rotateHeadWhenTargetFound = true;
    [SerializeField] private float headTurnSpeed = 10f;
    [Range(0f, 90f)]
    [SerializeField] private float maxHeadUpAngle = 65f;
    [Range(0f, 90f)]
    [SerializeField] private float maxHeadDownAngle = 65f;
    [Range(0f, 180f)]
    [SerializeField] private float maxHeadYawAngle = 85f;

    [Header("Gizmos")]
    [Tooltip("Bat/tat hien thi Gizmos cua Sensor trong Scene.")]
    [SerializeField] private bool showGizmos = true;
    [Tooltip("Bat de hien thi Gizmos ngay ca khi khong chon quai (huu ich khi canh nhieu quai cung luc).")]
    [SerializeField] private bool showGizmosAlways = false;

    private static Transform s_cachedPlayer;

    private Transform player;
    private LayerMask obstacleMask;
    private LayerMask effectiveGrenadeMask;
    private float nextSenseTime;
    private Quaternion headInitialLocalRot = Quaternion.identity;
    private bool hasHeadInitialLocalRot;

    public Transform CurrentTarget { get; private set; }
    public bool HasLineOfSight { get; private set; }
    public float DistanceToPlayer { get; private set; } = float.MaxValue;

    public bool HasGrenadeThreat { get; private set; }
    public Vector3 NearestGrenadePosition { get; private set; }
    public float GrenadeDetectRadius => grenadeDetectRadius;

    public LayerMask ObstacleMask => obstacleMask;
    public float EyeHeight => eyeHeight;
    public float DetectionRange => detectionRange;
    public float LoseTargetRange => loseTargetRange;

    public Vector3 LastKnownPosition { get; private set; }
    public bool HasLastKnownPosition { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticCache()
    {
        s_cachedPlayer = null;
    }

    private void Awake()
    {
        AutoAssignHead();
        CachePlayer();
        BuildObstacleMask();
        BuildGrenadeMask();
        nextSenseTime = Time.time + Random.Range(0f, senseInterval);
    }

    private void BuildGrenadeMask()
    {
        if (grenadeMaskOverride.value != 0)
        {
            effectiveGrenadeMask = grenadeMaskOverride;
            return;
        }

        int grenadeLayer = LayerMask.NameToLayer("Grenade");
        effectiveGrenadeMask = grenadeLayer >= 0 ? (1 << grenadeLayer) : 0;
    }

    private void AutoAssignHead()
    {
        if (head == null)
        {
            Transform[] children = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < children.Length; i++)
            {
                if (children[i] != null && children[i] != transform &&
                    children[i].name.ToLowerInvariant().Contains("head"))
                {
                    head = children[i];
                    break;
                }
            }
        }

        if (head != null && !hasHeadInitialLocalRot)
        {
            headInitialLocalRot = head.localRotation;
            hasHeadInitialLocalRot = true;
        }
    }

    private void CachePlayer()
    {
        if (s_cachedPlayer == null)
        {
            GameObject found = GameObject.FindGameObjectWithTag("Player");
            if (found != null)
            {
                s_cachedPlayer = found.transform;
            }
        }
        player = s_cachedPlayer;
    }

    private void BuildObstacleMask()
    {
        int selfLayer = gameObject.layer;
        int allyLayer = LayerMask.NameToLayer("Ally");
        int mask = ~(1 << selfLayer);
        if (player != null) mask &= ~(1 << player.gameObject.layer);
        if (allyLayer >= 0) mask &= ~(1 << allyLayer);
        obstacleMask = mask;
    }

    private static bool IsTargetAlive(Transform t)
    {
        if (t == null || !t.gameObject.activeInHierarchy) return false;
        SquadTeammate mate = t.GetComponent<SquadTeammate>();
        if (mate != null) return !mate.IsDead;
        HealthSystem hp = t.GetComponentInParent<HealthSystem>();
        if (hp != null) return !hp.DaChet;
        return true;
    }

    private Transform SelectTargetCandidate()
    {
        if (CurrentTarget != null && IsTargetAlive(CurrentTarget))
        {
            // A concealed player is not a valid target even if already acquired: drop the lock
            // (ClearTarget latches LastKnownPosition, which still feeds Investigate) instead of
            // keeping it alive through the loseTargetRange shortcut.
            bool concealedPlayer = CurrentTarget == s_cachedPlayer && EnemyStealthSensor.IsPlayerConcealedFor(this);
            if (!concealedPlayer)
            {
                float curSqr = (CurrentTarget.position - transform.position).sqrMagnitude;
                if (curSqr <= loseTargetRange * loseTargetRange) return CurrentTarget;
            }
        }

        Transform best = null;
        float bestSqr = detectionRange * detectionRange;

        if (IsTargetAlive(s_cachedPlayer) && !EnemyStealthSensor.IsPlayerConcealedFor(this))
        {
            float sqr = (s_cachedPlayer.position - transform.position).sqrMagnitude;
            if (sqr <= bestSqr)
            {
                bestSqr = sqr;
                best = s_cachedPlayer;
            }
        }

        var allies = SquadManager.AliveTeammates;
        for (int i = 0; i < allies.Count; i++)
        {
            SquadTeammate mate = allies[i];
            if (mate == null || mate.IsDead) continue;
            float sqr = (mate.transform.position - transform.position).sqrMagnitude;
            if (sqr <= bestSqr)
            {
                bestSqr = sqr;
                best = mate.transform;
            }
        }

        return best;
    }

    /// <summary>
    /// Khoang cach that den muc tieu gan nhat (Player hoac dong doi con song), khong phu thuoc
    /// detectionRange. Dung de DistanceToPlayer luon dung ca khi khong co ung vien nao trong tam
    /// phat hien: truoc day Update() return som va giu lai gia tri cu, khien cac he thong doc
    /// DistanceToPlayer (Runner huy vi "player close", banter IsIdleSafe, tam ban cua ranged)
    /// tuong nhu Player van o sat ben canh.
    /// </summary>
    private float NearestThreatDistance()
    {
        float best = float.MaxValue;

        if (IsTargetAlive(s_cachedPlayer))
        {
            best = Vector3.Distance(transform.position, s_cachedPlayer.position);
        }

        var allies = SquadManager.AliveTeammates;
        for (int i = 0; i < allies.Count; i++)
        {
            SquadTeammate mate = allies[i];
            if (mate == null || mate.IsDead) continue;
            float d = Vector3.Distance(transform.position, mate.transform.position);
            if (d < best) best = d;
        }

        return best;
    }

    private void Update()
    {
        if (head == null)
        {
            AutoAssignHead();
        }

        if (effectiveGrenadeMask.value == 0 && grenadeMaskOverride.value == 0)
        {
            BuildGrenadeMask();
        }

        UpdateGrenadeThreat();

        if (s_cachedPlayer == null)
        {
            CachePlayer();
            if (s_cachedPlayer == null && SquadManager.AliveTeammates.Count == 0)
            {
                ClearTarget();
                DistanceToPlayer = float.MaxValue;
                return;
            }
            BuildObstacleMask();
        }

        Transform candidate = SelectTargetCandidate();
        if (candidate == null)
        {
            // No candidate inside detectionRange: keep DistanceToPlayer truthful instead of
            // leaving it frozen at the last in-range value. Consumers (rescue Runner abort,
            // banter idle gate, ranged engagement envelope) treat a small value as "the threat
            // is right here", so a stale 10m reading aborted Runner calls from 90m away and
            // permanently blocked banter pairs after the player had once walked past.
            ClearTarget();
            DistanceToPlayer = NearestThreatDistance();
            return;
        }
        player = candidate;

        DistanceToPlayer = Vector3.Distance(transform.position, player.position);

        if (CurrentTarget == null)
        {
            if (DistanceToPlayer <= detectionRange && IsWithinVisionCone() && IsWithinVerticalVisionCone() && TryCheckLineOfSight())
            {
                CurrentTarget = player;
            }
        }
        else if (CurrentTarget != player)
        {
            CurrentTarget = null;
        }
        else
        {
            if (DistanceToPlayer > loseTargetRange)
            {
                ClearTarget();
            }
            else
            {
                TryCheckLineOfSight();
            }
        }
    }

    private bool IsGrenadeObject(GameObject go)
    {
        if (go == null || !go.activeInHierarchy)
        {
            return false;
        }

        int layerBit = 1 << go.layer;
        if (effectiveGrenadeMask.value != 0 && (effectiveGrenadeMask.value & layerBit) != 0)
        {
            return true;
        }

        Transform root = go.transform.root;
        if (root != null && root.gameObject != go)
        {
            int rootBit = 1 << root.gameObject.layer;
            if (effectiveGrenadeMask.value != 0 && (effectiveGrenadeMask.value & rootBit) != 0)
            {
                return true;
            }
        }

        if (alsoDetectGrenadeByNameOrTag)
        {
            string lowerName = go.name.ToLowerInvariant();
            if (lowerName.Contains("grenade"))
            {
                return true;
            }

            if (root != null)
            {
                string rootLower = root.name.ToLowerInvariant();
                if (rootLower.Contains("grenade"))
                {
                    return true;
                }
            }

            try
            {
                if (go.CompareTag("Grenade") || (root != null && root.CompareTag("Grenade")))
                {
                    return true;
                }
            }
            catch (UnityException)
            {
                // Tag "Grenade" chua duoc tao trong Tag Manager thi bo qua an toan
            }
        }

        return false;
    }

    private void UpdateGrenadeThreat()
    {
        HasGrenadeThreat = false;

        if (grenadeDetectRadius <= 0.01f)
        {
            return;
        }

        int scanMask = (effectiveGrenadeMask.value != 0 && !alsoDetectGrenadeByNameOrTag)
            ? effectiveGrenadeMask.value
            : ~0;

        Collider[] hits = Physics.OverlapSphere(
            transform.position,
            grenadeDetectRadius,
            scanMask,
            QueryTriggerInteraction.Collide
        );

        float closestDistSqr = float.MaxValue;
        Vector3 closestPos = default;
        bool foundAny = false;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i];
            if (col == null || !IsGrenadeObject(col.gameObject))
            {
                continue;
            }

            Vector3 candidatePos = col.bounds.center;
            float distSqr = (candidatePos - transform.position).sqrMagnitude;
            if (distSqr < closestDistSqr)
            {
                closestDistSqr = distSqr;
                closestPos = candidatePos;
                foundAny = true;
            }
        }

        if (foundAny)
        {
            HasGrenadeThreat = true;
            NearestGrenadePosition = closestPos;
        }
    }

    private void LateUpdate()
    {
        UpdateHeadLook();
    }

    private void UpdateHeadLook()
    {
        if (!rotateHeadWhenTargetFound || head == null)
        {
            return;
        }

        if (!hasHeadInitialLocalRot)
        {
            headInitialLocalRot = head.localRotation;
            hasHeadInitialLocalRot = true;
        }

        float step = Mathf.Clamp01(Mathf.Max(0.1f, headTurnSpeed) * Time.deltaTime);

        if (CurrentTarget != null)
        {
            Vector3 targetAimPoint = CurrentTarget.position + Vector3.up * (eyeHeight * 0.5f);
            Vector3 worldDir = targetAimPoint - head.position;
            if (worldDir.sqrMagnitude > 0.0001f)
            {
                Transform refSpace = head.parent != null ? head.parent : transform;
                Vector3 localDir = refSpace.InverseTransformDirection(worldDir.normalized);
                if (localDir.sqrMagnitude > 0.0001f)
                {
                    Quaternion desiredLocalRot = Quaternion.LookRotation(localDir.normalized, Vector3.up);
                    Vector3 euler = desiredLocalRot.eulerAngles;

                    float pitch = NormalizeAngle(euler.x);
                    float yaw = NormalizeAngle(euler.y);

                    pitch = Mathf.Clamp(pitch, -maxHeadUpAngle, maxHeadDownAngle);
                    yaw = Mathf.Clamp(yaw, -maxHeadYawAngle, maxHeadYawAngle);

                    Quaternion clampedLocalRot = Quaternion.Euler(pitch, yaw, 0f) * headInitialLocalRot;
                    head.localRotation = Quaternion.Slerp(head.localRotation, clampedLocalRot, step);
                    return;
                }
            }
        }

        head.localRotation = Quaternion.Slerp(head.localRotation, headInitialLocalRot, step);
    }

    private static float NormalizeAngle(float angle)
    {
        while (angle > 180f) angle -= 360f;
        while (angle < -180f) angle += 360f;
        return angle;
    }

    private void ClearTarget()
    {
        if (CurrentTarget != null)
        {
            LastKnownPosition = CurrentTarget.position;
            HasLastKnownPosition = true;
        }
        CurrentTarget = null;
        HasLineOfSight = false;
    }

    public void ConsumeLastKnownPosition()
    {
        HasLastKnownPosition = false;
    }

    private bool IsWithinVisionCone()
    {
        if (!useVisionCone || player == null)
        {
            return true;
        }

        Vector3 toPlayer = player.position - transform.position;
        toPlayer.y = 0f;
        if (toPlayer.sqrMagnitude < 0.0001f)
        {
            return true;
        }

        Vector3 forward = transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f)
        {
            return true;
        }

        float angle = Vector3.Angle(forward.normalized, toPlayer.normalized);
        return angle <= visionAngle * 0.5f;
    }

    private bool IsWithinVerticalVisionCone()
    {
        if (!useVerticalVisionCone || player == null)
        {
            return true;
        }

        Vector3 origin = transform.position + Vector3.up * eyeHeight;
        Vector3 targetPoint = player.position + Vector3.up * (eyeHeight * 0.5f);
        Vector3 toPlayer = targetPoint - origin;
        if (toPlayer.sqrMagnitude < 0.0001f)
        {
            return true;
        }

        Vector3 horizontalDir = new Vector3(toPlayer.x, 0f, toPlayer.z);
        if (horizontalDir.sqrMagnitude < 0.0001f)
        {
            return true;
        }

        float verticalAngleDelta = Vector3.Angle(horizontalDir.normalized, toPlayer.normalized);
        return verticalAngleDelta <= verticalVisionAngle * 0.5f;
    }

    private bool TryCheckLineOfSight()
    {
        if (Time.time < nextSenseTime)
        {
            return HasLineOfSight;
        }
        nextSenseTime = Time.time + senseInterval;

        Vector3 origin = transform.position + Vector3.up * eyeHeight;
        Vector3 targetPoint = player.position + Vector3.up * (eyeHeight * 0.5f);
        Vector3 toTarget = targetPoint - origin;
        float dist = toTarget.magnitude;

        if (dist <= 0.05f)
        {
            HasLineOfSight = true;
            return true;
        }

        bool blocked = Physics.Raycast(origin, toTarget / dist, dist, obstacleMask, QueryTriggerInteraction.Ignore);
        HasLineOfSight = !blocked;
        return HasLineOfSight;
    }

    private void OnDrawGizmos()
    {
        if (!showGizmos || !showGizmosAlways) return;
        DrawSensorGizmos(alphaScale: 0.55f);
    }

    private void OnDrawGizmosSelected()
    {
        if (!showGizmos) return;
        DrawSensorGizmos(alphaScale: 1f);
    }

    private void DrawSensorGizmos(float alphaScale)
    {
        float s = Mathf.Clamp01(alphaScale);

        Gizmos.color = new Color(1f, 0.6f, 0f, 0.55f * s);
        DrawHorizontalCircleGizmo(transform.position, detectionRange, 48);

        Gizmos.color = new Color(1f, 0.15f, 0.15f, 0.4f * s);
        DrawHorizontalCircleGizmo(transform.position, loseTargetRange, 48);

        if (grenadeDetectRadius > 0.01f)
        {
            Gizmos.color = new Color(1f, 0.25f, 0.9f, 0.65f * s);
            DrawHorizontalCircleGizmo(transform.position, grenadeDetectRadius, 48);
        }

        if (HasGrenadeThreat)
        {
            Gizmos.color = new Color(1f, 0.1f, 0.85f, 0.95f * s);
            Gizmos.DrawSphere(NearestGrenadePosition, 0.28f);
            Gizmos.DrawLine(transform.position + Vector3.up * 0.2f, NearestGrenadePosition);
        }

        Vector3 eyeOrigin = transform.position + Vector3.up * eyeHeight;
        Gizmos.color = new Color(0.2f, 1f, 0.6f, 0.85f * s);
        Gizmos.DrawSphere(eyeOrigin, 0.12f);
        Gizmos.DrawLine(transform.position, eyeOrigin);

        if (head != null)
        {
            Gizmos.color = new Color(1f, 0.45f, 0.85f, 0.9f * s);
            Gizmos.DrawWireSphere(head.position, 0.14f);
            Gizmos.DrawLine(head.position, head.position + head.forward * 1.2f);
        }

        if (useVisionCone)
        {
            DrawVisionConeGizmo(s);
        }

        if (useVerticalVisionCone)
        {
            DrawVerticalVisionGizmo(eyeOrigin, s);
        }
    }

    private static void DrawHorizontalCircleGizmo(Vector3 center, float radius, int segments)
    {
        if (radius <= 0.01f) return;

        int safeSegments = Mathf.Max(12, segments);
        float step = (Mathf.PI * 2f) / safeSegments;
        Vector3 basePos = new Vector3(center.x, center.y + 0.06f, center.z);

        Vector3 prev = basePos + new Vector3(Mathf.Cos(0f) * radius, 0f, Mathf.Sin(0f) * radius);
        for (int i = 1; i <= safeSegments; i++)
        {
            float rad = i * step;
            Vector3 next = basePos + new Vector3(Mathf.Cos(rad) * radius, 0f, Mathf.Sin(rad) * radius);
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }

    private void DrawVisionConeGizmo(float alphaScale)
    {
        Vector3 origin = transform.position + Vector3.up * 0.12f;
        float halfAngle = visionAngle * 0.5f;

        Vector3 leftDir = Quaternion.Euler(0f, -halfAngle, 0f) * transform.forward;
        Vector3 rightDir = Quaternion.Euler(0f, halfAngle, 0f) * transform.forward;

        Gizmos.color = new Color(1f, 0.9f, 0.1f, 0.9f * alphaScale);
        Gizmos.DrawLine(origin, origin + leftDir * detectionRange);
        Gizmos.DrawLine(origin, origin + rightDir * detectionRange);

        int segments = 24;
        Vector3 prevPoint = origin + leftDir * detectionRange;
        for (int i = 1; i <= segments; i++)
        {
            float t = (float)i / segments;
            float currentAngle = Mathf.Lerp(-halfAngle, halfAngle, t);
            Vector3 dir = Quaternion.Euler(0f, currentAngle, 0f) * transform.forward;
            Vector3 nextPoint = origin + dir * detectionRange;
            Gizmos.DrawLine(prevPoint, nextPoint);
            prevPoint = nextPoint;
        }
    }

    private void DrawVerticalVisionGizmo(Vector3 eyeOrigin, float alphaScale)
    {
        float halfVertical = verticalVisionAngle * 0.5f;
        Vector3 forwardFlat = new Vector3(transform.forward.x, 0f, transform.forward.z);
        if (forwardFlat.sqrMagnitude < 0.0001f)
        {
            forwardFlat = Vector3.forward;
        }
        forwardFlat.Normalize();

        Vector3 rightAxis = Vector3.Cross(Vector3.up, forwardFlat).normalized;
        float rayLength = Mathf.Max(0.1f, detectionRange);

        Vector3 upDir = Quaternion.AngleAxis(-halfVertical, rightAxis) * forwardFlat;
        Vector3 downDir = Quaternion.AngleAxis(halfVertical, rightAxis) * forwardFlat;

        Gizmos.color = new Color(0.25f, 0.95f, 1f, 0.9f * alphaScale);
        Gizmos.DrawLine(eyeOrigin, eyeOrigin + upDir * rayLength);
        Gizmos.DrawLine(eyeOrigin, eyeOrigin + downDir * rayLength);

        Gizmos.color = new Color(0.25f, 0.95f, 1f, 0.45f * alphaScale);
        Gizmos.DrawLine(eyeOrigin, eyeOrigin + forwardFlat * rayLength);

        int segments = 24;
        Vector3 prevArcPoint = eyeOrigin + upDir * rayLength;
        for (int i = 1; i <= segments; i++)
        {
            float t = (float)i / segments;
            float currentPitch = Mathf.Lerp(-halfVertical, halfVertical, t);
            Vector3 dir = Quaternion.AngleAxis(currentPitch, rightAxis) * forwardFlat;
            Vector3 nextArcPoint = eyeOrigin + dir * rayLength;
            Gizmos.DrawLine(prevArcPoint, nextArcPoint);
            prevArcPoint = nextArcPoint;
        }
    }
}