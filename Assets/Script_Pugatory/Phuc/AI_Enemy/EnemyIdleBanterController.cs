using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Code-only idle banter: pairs of idle/standing-still enemies glance at each other in short
/// windows. No Animator required: only the root yaw is rotated and restored. Aborts and snaps back
/// immediately when the player or a threat is close, visible, or a grenade is present.
/// </summary>
[DisallowMultipleComponent]
public class EnemyIdleBanterController : MonoBehaviour
{
    private struct Pair
    {
        public EnemyAI a;
        public EnemyAI b;
        public Quaternion baseA;
        public Quaternion baseB;
        public float nextGlanceTime;
        public float glanceEndTime;
        public bool glancing;
    }

    [SerializeField] private float minPairDistance = 2f;
    [SerializeField] private float maxPairDistance = 4f;
    [SerializeField] private float minCooldown = 8f;
    [SerializeField] private float maxCooldown = 16f;
    [SerializeField] private float minGlanceDuration = 0.6f;
    [SerializeField] private float maxGlanceDuration = 1.2f;
    [SerializeField] private float minGlanceInterval = 3f;
    [SerializeField] private float maxGlanceInterval = 6f;
    [SerializeField] private float abortRadius = 15f;
    [SerializeField] private float turnSharpness = 10f;

    private static EnemyIdleBanterController s_instance;

    private readonly List<Pair> pairs = new List<Pair>();
    private readonly Dictionary<EnemyAI, int> pairByEnemy = new Dictionary<EnemyAI, int>();
    private float nextPairScanTime;

    public static EnemyIdleBanterController Instance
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

    public int ActivePairCount => pairs.Count;
    public int GlancingCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < pairs.Count; i++)
            {
                if (pairs[i].glancing) count++;
            }
            return count;
        }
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
        EnemyIdleBanterController existing = FindFirstObjectByType<EnemyIdleBanterController>();
        if (existing != null)
        {
            s_instance = existing;
            return;
        }
        GameObject host = new GameObject("EnemyIdleBanterController (Auto)");
        s_instance = host.AddComponent<EnemyIdleBanterController>();
        DontDestroyOnLoad(host);
    }

    private void Awake()
    {
        if (s_instance == null)
        {
            s_instance = this;
        }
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
        float now = Time.time;
        PruneAndAbortPairs();

        if (now >= nextPairScanTime)
        {
            nextPairScanTime = now + 0.5f;
            ScanForPairs(now);
        }

        TickPairs(now);
    }

    private void PruneAndAbortPairs()
    {
        for (int i = pairs.Count - 1; i >= 0; i--)
        {
            Pair p = pairs[i];
            if (p.a == null || p.b == null || !IsIdleSafe(p.a) || !IsIdleSafe(p.b)
                || FlatDistance(p.a.transform.position, p.b.transform.position) > maxPairDistance + 1f)
            {
                RemovePair(i);
            }
        }
    }

    private void ScanForPairs(float now)
    {
        IReadOnlyList<EnemyAI> all = EnemyAI.AllEnemies;
        for (int i = 0; i < all.Count; i++)
        {
            EnemyAI a = all[i];
            if (a == null || !IsIdleSafe(a) || pairByEnemy.ContainsKey(a))
            {
                continue;
            }
            for (int j = i + 1; j < all.Count; j++)
            {
                EnemyAI b = all[j];
                if (b == null || !IsIdleSafe(b) || pairByEnemy.ContainsKey(b))
                {
                    continue;
                }
                float d = FlatDistance(a.transform.position, b.transform.position);
                if (d < minPairDistance || d > maxPairDistance)
                {
                    continue;
                }
                AddPair(a, b, now);
                break;
            }
        }
    }

    private void AddPair(EnemyAI a, EnemyAI b, float now)
    {
        Pair p = new Pair
        {
            a = a,
            b = b,
            baseA = a.transform.rotation,
            baseB = b.transform.rotation,
            nextGlanceTime = now + Random.Range(minCooldown, Mathf.Max(minCooldown, maxCooldown)),
            glancing = false
        };
        pairByEnemy[a] = pairs.Count;
        pairByEnemy[b] = pairs.Count;
        pairs.Add(p);
    }

    private void RemovePair(int index)
    {
        Pair p = pairs[index];
        if (p.a != null)
        {
            p.a.transform.rotation = p.baseA;
            pairByEnemy.Remove(p.a);
        }
        if (p.b != null)
        {
            p.b.transform.rotation = p.baseB;
            pairByEnemy.Remove(p.b);
        }
        pairs.RemoveAt(index);

        // Rebuild index map after removal (list is tiny).
        pairByEnemy.Clear();
        for (int i = 0; i < pairs.Count; i++)
        {
            if (pairs[i].a != null) pairByEnemy[pairs[i].a] = i;
            if (pairs[i].b != null) pairByEnemy[pairs[i].b] = i;
        }
    }

    private void TickPairs(float now)
    {
        float k = 1f - Mathf.Exp(-Mathf.Max(1f, turnSharpness) * Time.deltaTime);
        for (int i = 0; i < pairs.Count; i++)
        {
            Pair p = pairs[i];
            if (p.a == null || p.b == null)
            {
                continue;
            }

            if (!p.glancing)
            {
                // Restore base rotation while waiting.
                p.a.transform.rotation = Quaternion.Slerp(p.a.transform.rotation, p.baseA, k);
                p.b.transform.rotation = Quaternion.Slerp(p.b.transform.rotation, p.baseB, k);

                if (now >= p.nextGlanceTime)
                {
                    p.glancing = true;
                    p.glanceEndTime = now + Random.Range(minGlanceDuration, Mathf.Max(minGlanceDuration, maxGlanceDuration));
                    pairs[i] = p;
                }
                continue;
            }

            if (now >= p.glanceEndTime)
            {
                p.glancing = false;
                p.nextGlanceTime = now + Random.Range(minGlanceInterval, Mathf.Max(minGlanceInterval, maxGlanceInterval));
                pairs[i] = p;
                continue;
            }

            Quaternion lookA = LookYaw(p.a.transform.position, p.b.transform.position, p.baseA);
            Quaternion lookB = LookYaw(p.b.transform.position, p.a.transform.position, p.baseB);
            p.a.transform.rotation = Quaternion.Slerp(p.a.transform.rotation, lookA, k);
            p.b.transform.rotation = Quaternion.Slerp(p.b.transform.rotation, lookB, k);
        }
    }

    private static Quaternion LookYaw(Vector3 from, Vector3 to, Quaternion fallback)
    {
        Vector3 dir = to - from;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f)
        {
            return fallback;
        }
        return Quaternion.LookRotation(dir.normalized, Vector3.up);
    }

    private bool IsIdleSafe(EnemyAI ai)
    {
        if (ai == null || !ai.isActiveAndEnabled || ai.IsDead || ai.IsCrippled
            || ai.RescueBusy || ai.RescueTick != null || ai.TacticalTick != null)
        {
            return false;
        }

        EnemyState st = ai.CurrentState;
        if (st != EnemyState.Idle && st != EnemyState.Patrol && st != EnemyState.Return)
        {
            return false;
        }

        EnemyNavMover mover = ai.Mover;
        if (mover != null && mover.Agent != null)
        {
            NavMeshAgent agent = mover.Agent;
            if (!agent.isOnNavMesh || agent.velocity.sqrMagnitude > 0.05f * 0.05f || !agent.isStopped && agent.hasPath && agent.remainingDistance > 0.5f)
            {
                return false;
            }
        }

        EnemyTargetSensor sensor = ai.Sensor;
        if (sensor == null)
        {
            return true;
        }
        if (sensor.CurrentTarget != null || sensor.HasLineOfSight || sensor.HasGrenadeThreat)
        {
            return false;
        }
        if (sensor.DistanceToPlayer <= Mathf.Max(1f, abortRadius))
        {
            return false;
        }
        return true;
    }

    private static float FlatDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }
}