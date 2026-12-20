using System;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Enemy agent flees opposite from the nearest grenade threat in real time.
/// Detects threats via Layer 13 ("grenade"), Tag ("Grenade"), or Name (contains "grenade").
/// Drives NavMeshAgent with NavMesh.SamplePosition destination/speed updates,
/// and falls back to direct Transform movement when off-mesh or agent-less.
/// </summary>
[DisallowMultipleComponent]
public class GrenadeFleeAgent : MonoBehaviour
{
    public const int DefaultGrenadeLayer = 13;

    [Header("Flee Settings")]
    [Tooltip("Movement speed away from grenade (units/sec).")]
    public float fleeSpeed = 8.5f;

    [Tooltip("Min distance kept from grenade. Inside this the agent keeps backing off.")]
    public float fleeDistance = 8f;

    [Tooltip("Only grenades within this radius trigger fleeing.")]
    public float detectionRadius = 15f;

    [Tooltip("Layer mask for grenade detection. Default includes layer 13 'grenade'.")]
    public LayerMask layerMask = 1 << DefaultGrenadeLayer;

    [Tooltip("Also detect objects by tag 'Grenade' or name containing 'grenade'.")]
    public bool alsoDetectByNameOrTag = true;

    // Runtime components
    private NavMeshAgent _navAgent;
    private Behaviour _enemyAI;
    private bool _disabledEnemyAI;

    // Detection & state
    private readonly Collider[] _hits = new Collider[512];
    private readonly Collider[] _layerHits = new Collider[32];
    private NavMeshPath _reusablePath;
    private Transform _nearestGrenade;
    private bool _isFleeing;
    private int _runtimeGrenadeLayer = DefaultGrenadeLayer;

    // Sticky flee destination (see ExecuteFlee)
    private Vector3 _fleeDestination;
    private Vector3 _lastFleeGrenadePos;
    private bool _hasFleeDestination;
    private float _stuckTimer;
    private bool _agentDetached;

    // Radial angle offsets for NavMesh destination sampling
    private static readonly float[] AngleOffsets = { 0f, 30f, -30f, 60f, -60f, 90f, -90f, 120f, -120f, 150f, -150f, 180f };
    private static readonly float[] DistanceFractions = { 1.0f, 0.75f, 0.5f, 0.25f };

    public bool IsFleeing => _isFleeing;
    public Transform NearestGrenade => _nearestGrenade;
    public float DistanceToGrenade => _nearestGrenade != null ? Vector3.Distance(transform.position, _nearestGrenade.position) : float.MaxValue;

    private void Awake()
    {
        _navAgent = GetComponent<NavMeshAgent>();
        _enemyAI = GetComponent("EnemyAI") as Behaviour;
        _reusablePath = new NavMeshPath(); // must be created after domain init, not in a field initializer

        int namedLayer = LayerMask.NameToLayer("grenade");
        if (namedLayer >= 0)
        {
            _runtimeGrenadeLayer = namedLayer;
            if (layerMask.value == 0 || layerMask.value == (1 << DefaultGrenadeLayer))
            {
                layerMask = (1 << _runtimeGrenadeLayer) | (1 << DefaultGrenadeLayer);
            }
        }
    }

    private void OnDisable()
    {
        StopFleeing();
    }

    private void Update()
    {
        ScanForGrenade();

        if (_nearestGrenade != null)
        {
            float dist = Vector3.Distance(transform.position, _nearestGrenade.position);
            if (dist < fleeDistance)
            {
                ExecuteFlee(_nearestGrenade.position);
                return;
            }
        }

        // Outside fleeDistance or no grenade detected: stop fleeing
        if (_isFleeing)
        {
            StopFleeing();
        }
    }

    private void ScanForGrenade()
    {
        _nearestGrenade = null;
        float bestSqrDist = float.MaxValue;
        Vector3 myPos = transform.position;

        // 1. Grenade-layer scan first: cheap, small buffer, always reliable.
        int layerScanMask = layerMask.value != 0 ? layerMask.value : (1 << _runtimeGrenadeLayer);
        int count = Physics.OverlapSphereNonAlloc(
            myPos, detectionRadius, _layerHits, layerScanMask, QueryTriggerInteraction.Collide);
        for (int i = 0; i < count; i++)
        {
            Collider c = _layerHits[i];
            if (c == null) continue;
            float sqr = (c.bounds.center - myPos).sqrMagnitude;
            if (sqr < bestSqrDist)
            {
                bestSqrDist = sqr;
                _nearestGrenade = c.transform;
            }
        }

        // 2. Name/tag scan on all layers. Thrown grenades are re-layered to
        //    layerKhiDaNhat (default 0), so the layer scan above misses them.
        //    shortcut: fixed 512 buffer, a level with >512 colliders inside
        //    detectionRadius could still hide a grenade; raise if that happens.
        if (alsoDetectByNameOrTag)
        {
            int allCount = Physics.OverlapSphereNonAlloc(
                myPos, detectionRadius, _hits, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < allCount; i++)
            {
                Collider c = _hits[i];
                if (c == null) continue;
                GameObject go = c.gameObject;
                if (!IsGrenadeThreat(go)) continue;

                float sqr = (c.bounds.center - myPos).sqrMagnitude;
                if (sqr < bestSqrDist)
                {
                    bestSqrDist = sqr;
                    _nearestGrenade = c.transform;
                }
            }
        }

        // 2. Fallback check for tag "Grenade" if collider scan found nothing
        if (_nearestGrenade == null && alsoDetectByNameOrTag)
        {
            try
            {
                GameObject[] tagged = GameObject.FindGameObjectsWithTag("Grenade");
                for (int i = 0; i < tagged.Length; i++)
                {
                    GameObject g = tagged[i];
                    if (g == null || !g.activeInHierarchy || g == gameObject) continue;
                    float sqr = (g.transform.position - myPos).sqrMagnitude;
                    if (sqr <= detectionRadius * detectionRadius && sqr < bestSqrDist)
                    {
                        bestSqrDist = sqr;
                        _nearestGrenade = g.transform;
                    }
                }
            }
            catch (UnityException) { }
        }
    }

    private bool IsGrenadeThreat(GameObject go)
    {
        if (go == null || !go.activeInHierarchy || go == gameObject) return false;

        // Layer check (layer 13 or named "grenade")
        if (go.layer == DefaultGrenadeLayer || go.layer == _runtimeGrenadeLayer) return true;

        if (alsoDetectByNameOrTag)
        {
            // Name check
            string lowerName = go.name.ToLowerInvariant();
            if (lowerName.Contains("grenade")) return true;

            // Tag check
            try
            {
                if (go.CompareTag("Grenade")) return true;
            }
            catch (UnityException) { }

            // Parent/root check
            Transform root = go.transform.root;
            if (root != null && root != go.transform && root != transform)
            {
                if (root.gameObject.layer == DefaultGrenadeLayer || root.gameObject.layer == _runtimeGrenadeLayer) return true;
                if (root.name.ToLowerInvariant().Contains("grenade")) return true;
                try
                {
                    if (root.CompareTag("Grenade")) return true;
                }
                catch (UnityException) { }
            }
        }

        return false;
    }

    private void ExecuteFlee(Vector3 grenadePos)
    {
        _isFleeing = true;

        // Temporarily suspend EnemyAI state machine so it does not fight NavMesh destination
        if (_enemyAI != null && _enemyAI.enabled)
        {
            _enemyAI.enabled = false;
            _disabledEnemyAI = true;
        }

        // Calculate flee direction away from grenade (XZ plane)
        Vector3 away = transform.position - grenadePos;
        away.y = 0f;

        if (away.sqrMagnitude < 0.0001f)
        {
            away = transform.forward.sqrMagnitude > 0.0001f ? -transform.forward : Vector3.back;
            away.y = 0f;
        }
        away.Normalize();

        bool handledByNavMesh = false;

        // Try NavMeshAgent movement first
        if (_navAgent != null && _navAgent.enabled)
        {
            if (_reusablePath == null) _reusablePath = new NavMeshPath();
            if (!_navAgent.isOnNavMesh)
            {
                if (NavMesh.SamplePosition(transform.position, out NavMeshHit selfHit, 5f, NavMesh.AllAreas))
                {
                    _navAgent.Warp(selfHit.position);
                }
            }

            if (_navAgent.isOnNavMesh)
            {
                _navAgent.isStopped = false;
                _navAgent.speed = fleeSpeed;
                _navAgent.stoppingDistance = 0.1f;

                // Recomputing a destination every frame makes the agent jitter in place on
                // small navmesh islands (destination flips between equally-bad points).
                // Keep one destination until the grenade moves or the agent arrives.
                bool arrived = _hasFleeDestination &&
                    (!_navAgent.hasPath || _navAgent.remainingDistance < 0.4f);
                bool grenadeMoved = !_hasFleeDestination ||
                    (grenadePos - _lastFleeGrenadePos).sqrMagnitude > 1f;

                if (arrived || grenadeMoved)
                {
                    float maxStepDist = Mathf.Max(3f, fleeDistance);
                    float myDist = Vector3.Distance(transform.position, grenadePos);
                    Vector3 bestPoint = transform.position;
                    float bestDist = myDist;

                    // Prefer the reachable point that ends up farthest from the grenade.
                    for (int d = 0; d < DistanceFractions.Length; d++)
                    {
                        float step = maxStepDist * DistanceFractions[d];
                        for (int i = 0; i < AngleOffsets.Length; i++)
                        {
                            Vector3 dir = Quaternion.Euler(0f, AngleOffsets[i], 0f) * away;
                            Vector3 candidate = transform.position + dir * step;

                            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
                            {
                                continue;
                            }

                            float dist = Vector3.Distance(hit.position, grenadePos);
                            if (dist <= bestDist + 0.25f) continue; // must actually gain ground

                            if (_navAgent.CalculatePath(hit.position, _reusablePath) &&
                                _reusablePath.status != NavMeshPathStatus.PathInvalid)
                            {
                                bestDist = dist;
                                bestPoint = hit.position;
                            }
                        }
                    }

                    if (bestDist > myDist + 0.25f)
                    {
                        _navAgent.SetDestination(bestPoint);
                        _fleeDestination = bestPoint;
                        _hasFleeDestination = true;
                        _lastFleeGrenadePos = grenadePos;
                        handledByNavMesh = true;
                    }
                }
                else
                {
                    handledByNavMesh = true; // still walking to the existing destination
                }
            }
        }

        // Fallback to direct transform movement if NavMeshAgent is unavailable, off-mesh, or unable to sample
        if (!handledByNavMesh)
        {
            DetachAgent();
            StepTransform(away);
            _stuckTimer = 0f;
            return;
        }

        // Stuck guard: a NavMeshAgent boxed in by a small navmesh island keeps a valid
        // path but never moves. If it stops making progress while still too close to the
        // grenade, detach the agent and step the transform directly so the enemy visibly
        // flees. The agent is re-enabled and warped back onto the mesh in StopFleeing.
        if (_navAgent != null && _navAgent.enabled)
        {
            Vector3 v = _navAgent.velocity;
            v.y = 0f;
            float dist = Vector3.Distance(transform.position, grenadePos);
            bool noProgress = v.sqrMagnitude < 0.04f && dist < fleeDistance;

            _stuckTimer = noProgress ? _stuckTimer + Time.deltaTime : 0f;

            if (_stuckTimer > 0.6f)
            {
                DetachAgent();
                _hasFleeDestination = false;
                _stuckTimer = 0f;
                StepTransform(away);
            }
        }
    }

    // A disabled NavMeshAgent stops writing the transform, so StepTransform can take over.
    private void DetachAgent()
    {
        if (_navAgent == null || !_navAgent.enabled) return;
        _navAgent.isStopped = true;
        _navAgent.enabled = false;
        _agentDetached = true;
    }

    private void StepTransform(Vector3 away)
    {
        transform.position += away * (fleeSpeed * Time.deltaTime);
        if (away.sqrMagnitude > 0.0001f)
        {
            Quaternion targetRot = Quaternion.LookRotation(away, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, 720f * Time.deltaTime);
        }
    }

    private void StopFleeing()
    {
        _isFleeing = false;
        _nearestGrenade = null;
        _hasFleeDestination = false;
        _stuckTimer = 0f;

        // Re-enable EnemyAI if we previously disabled it
        if (_disabledEnemyAI && _enemyAI != null)
        {
            _enemyAI.enabled = true;
            _disabledEnemyAI = false;
        }

        if (_navAgent != null)
        {
            if (_agentDetached)
            {
                // Reattach the agent where the transform ended up, so EnemyAI keeps working.
                _navAgent.enabled = true;
                if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 6f, NavMesh.AllAreas))
                    _navAgent.Warp(hit.position);
                _agentDetached = false;
            }

            if (_navAgent.enabled && _navAgent.isOnNavMesh)
            {
                _navAgent.isStopped = false;
                _navAgent.ResetPath();
            }
        }
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectionRadius);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, fleeDistance);
    }
#endif
}
