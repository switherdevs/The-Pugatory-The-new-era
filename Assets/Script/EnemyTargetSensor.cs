using UnityEngine;

/// <summary>
/// Handles target acquisition only: finds the Player (auto, via tag, cached across all
/// enemies to avoid repeated FindGameObjectWithTag calls), and checks distance + line of
/// sight. Movement and combat read from this component; they never search for the player
/// themselves.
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

    [Header("Vision Cone")]
    [SerializeField] private bool useVisionCone = true;
    [Range(10f, 360f)]
    [SerializeField] private float visionAngle = 110f;

    private static Transform s_cachedPlayer;

    private Transform player;
    private LayerMask obstacleMask;
    private float nextSenseTime;

    public Transform CurrentTarget { get; private set; }
    public bool HasLineOfSight { get; private set; }
    public float DistanceToPlayer { get; private set; } = float.MaxValue;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticCache()
    {
        // Avoids a stale Transform reference surviving across editor Play sessions
        // when Domain Reload is disabled, while still sharing one lookup per run.
        s_cachedPlayer = null;
    }

    private void Awake()
    {
        CachePlayer();
        BuildObstacleMask();
        // Stagger raycast timing across many enemies so they don't all sense on the same frame.
        nextSenseTime = Time.time + Random.Range(0f, senseInterval);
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
        int playerLayer = player != null ? player.gameObject.layer : selfLayer;
        // Raycast against everything except this enemy's own layer and the player's layer,
        // so only real obstacles (walls, terrain, props) can block line of sight.
        obstacleMask = ~((1 << selfLayer) | (1 << playerLayer));
    }

    private void Update()
    {
        if (player == null)
        {
            CachePlayer();
            if (player == null)
            {
                CurrentTarget = null;
                HasLineOfSight = false;
                return;
            }
            BuildObstacleMask();
        }

        DistanceToPlayer = Vector3.Distance(transform.position, player.position);

        if (CurrentTarget == null)
        {
            if (DistanceToPlayer <= detectionRange && IsWithinVisionCone() && TryCheckLineOfSight())
            {
                CurrentTarget = player;
            }
        }
        else
        {
            if (DistanceToPlayer > loseTargetRange)
            {
                CurrentTarget = null;
                HasLineOfSight = false;
            }
            else
            {
                TryCheckLineOfSight();
            }
        }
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

    /// <summary>
    /// Throttled line-of-sight raycast. Returns the up-to-date HasLineOfSight value
    /// (reusing the previous result between intervals rather than recomputing every frame).
    /// </summary>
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

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.6f, 0f, 0.5f);
        Gizmos.DrawWireSphere(transform.position, detectionRange);
        Gizmos.color = new Color(1f, 0f, 0f, 0.3f);
        Gizmos.DrawWireSphere(transform.position, loseTargetRange);

        if (useVisionCone)
        {
            DrawVisionConeGizmo();
        }
    }

    private void DrawVisionConeGizmo()
    {
        Vector3 origin = transform.position + Vector3.up * 0.1f;
        float halfAngle = visionAngle * 0.5f;

        Vector3 leftDir = Quaternion.Euler(0f, -halfAngle, 0f) * transform.forward;
        Vector3 rightDir = Quaternion.Euler(0f, halfAngle, 0f) * transform.forward;

        Gizmos.color = new Color(1f, 0.9f, 0.1f, 0.85f);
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
}