using UnityEngine;

public enum NoiseKind { Footstep, Melee, Gunshot, BulletImpact, Explosion }

public struct NoiseEvent
{
    public Vector3 Position;
    public float Radius;
    public NoiseKind Kind;
    public Transform Source;
    public bool Suppressed;
    public float Time;
    public int Stamp;
}

/// <summary>
/// Global noise bus: emitters push a world-space event, enemies pull the nearest unheard one.
/// Fixed ring buffer, no allocation per frame, no LINQ. Overlapping events of the same kind and
/// place coalesce so a burst of impacts cannot flood every enemy on the map.
/// </summary>
public static class EnemyNoiseBus
{
    public const int Capacity = 32;
    public const float CoalesceDistance = 3f;
    public const float CoalesceWindow = 0.35f;
    public const float MuffleFactor = 0.55f;
    public const float MinRadius = 0.01f;

    private static readonly NoiseEvent[] s_events = new NoiseEvent[Capacity];
    private static int s_start;
    private static int s_count;
    private static int s_stamp;

    private static int s_obstacleMask;
    private static bool s_maskBuilt;

    public static int ActiveCount => s_count;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        s_start = 0;
        s_count = 0;
        s_stamp = 0;
        s_maskBuilt = false;
        s_obstacleMask = 0;
    }

    public static void ClearAll()
    {
        s_start = 0;
        s_count = 0;
    }

    public static void Emit(Vector3 position, float radius, NoiseKind kind, Transform source, bool suppressed = false)
    {
        if (radius <= MinRadius)
        {
            return;
        }

        float now = Time.time;

        // Coalesce: same kind, same suppression state, close in space and time -> one event.
        for (int i = 0; i < s_count; i++)
        {
            int idx = (s_start + i) % Capacity;
            NoiseEvent existing = s_events[idx];
            if (existing.Kind != kind || existing.Suppressed != suppressed)
            {
                continue;
            }
            if (now - existing.Time > CoalesceWindow)
            {
                continue;
            }
            if (Vector3.Distance(position, existing.Position) > CoalesceDistance)
            {
                continue;
            }

            existing.Position = position;
            existing.Radius = Mathf.Max(existing.Radius, radius);
            existing.Time = now;
            existing.Stamp = ++s_stamp;
            if (source != null)
            {
                existing.Source = source;
            }
            s_events[idx] = existing;
            return;
        }

        NoiseEvent evt = new NoiseEvent
        {
            Position = position,
            Radius = radius,
            Kind = kind,
            Source = source,
            Suppressed = suppressed,
            Time = now,
            Stamp = ++s_stamp
        };

        if (s_count >= Capacity)
        {
            // Evict the oldest slot and reuse it as the newest.
            s_events[s_start] = evt;
            s_start = (s_start + 1) % Capacity;
        }
        else
        {
            s_events[(s_start + s_count) % Capacity] = evt;
            s_count++;
        }
    }

    /// <summary>
    /// Pops the nearest unheard event that reaches <paramref name="enemy"/>.
    /// Hard-state enemies (stunned / crippled / mid-rescue / dead) never react, and noise whose
    /// source is the enemy itself or another enemy is ignored (friendly fire is not a threat cue).
    /// </summary>
    public static bool TryConsume(EnemyAI enemy, ref int lastStamp, out NoiseEvent evt)
    {
        evt = default;
        if (enemy == null || enemy.IsDead)
        {
            return false;
        }

        EnemyBodyStatusEffect body = enemy.BodyStatus;
        if (body != null && body.DangKhoaDiChuyen)
        {
            return false;
        }
        if (enemy.RescueBusy)
        {
            return false;
        }

        float eyeHeight = enemy.Sensor != null ? enemy.Sensor.EyeHeight : 1.6f;
        Vector3 eye = enemy.transform.position + Vector3.up * eyeHeight;
        Transform enemyRoot = enemy.transform.root;

        bool found = false;
        float bestSqr = float.MaxValue;
        NoiseEvent best = default;

        for (int i = 0; i < s_count; i++)
        {
            NoiseEvent candidate = s_events[(s_start + i) % Capacity];
            if (candidate.Stamp <= lastStamp)
            {
                continue;
            }
            if (candidate.Source != null)
            {
                Transform srcRoot = candidate.Source.root;
                if (srcRoot == enemyRoot)
                {
                    continue;
                }
                if (srcRoot.GetComponentInChildren<EnemyAI>(true) != null)
                {
                    continue;
                }
            }

            float effectiveRadius = candidate.Radius;
            if (IsOccluded(eye, candidate.Position))
            {
                effectiveRadius *= MuffleFactor;
            }

            float sqr = (candidate.Position - eye).sqrMagnitude;
            if (sqr > effectiveRadius * effectiveRadius)
            {
                continue;
            }

            if (sqr < bestSqr)
            {
                bestSqr = sqr;
                best = candidate;
                found = true;
            }
        }

        if (!found)
        {
            return false;
        }

        lastStamp = best.Stamp;
        evt = best;
        return true;
    }

    /// <summary>True when the player made a loud unsuppressed noise within the last window seconds.</summary>
    public static bool IsLoudPlayerNoiseWithin(float window)
    {
        float now = Time.time;
        for (int i = 0; i < s_count; i++)
        {
            NoiseEvent evt = s_events[(s_start + i) % Capacity];
            if (evt.Suppressed)
            {
                continue;
            }
            if (evt.Kind != NoiseKind.Gunshot && evt.Kind != NoiseKind.Explosion)
            {
                continue;
            }
            if (now - evt.Time > window)
            {
                continue;
            }
            if (IsPlayerSource(evt.Source))
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsPlayerSource(Transform source)
    {
        if (source == null)
        {
            return false;
        }
        if (source.CompareTag("Player"))
        {
            return true;
        }
        HealthSystem hp = source.root.GetComponentInChildren<HealthSystem>(true);
        return hp != null && hp.Phe == HealthSystem.LoaiDoiTuong.NguoiChoi;
    }

    private static bool IsOccluded(Vector3 from, Vector3 to)
    {
        int mask = GetObstacleMask();
        if (mask == 0)
        {
            return false;
        }
        return Physics.Linecast(from, to, mask, QueryTriggerInteraction.Ignore);
    }

    private static int GetObstacleMask()
    {
        if (s_maskBuilt)
        {
            return s_obstacleMask;
        }

        int mask = ~0;
        int enemyLayer = LayerMask.NameToLayer("Enemy");
        if (enemyLayer >= 0) mask &= ~(1 << enemyLayer);
        int playerLayer = LayerMask.NameToLayer("Player");
        if (playerLayer >= 0) mask &= ~(1 << playerLayer);
        int allyLayer = LayerMask.NameToLayer("Ally");
        if (allyLayer >= 0) mask &= ~(1 << allyLayer);

        s_obstacleMask = mask;
        s_maskBuilt = true;
        return s_obstacleMask;
    }
}
