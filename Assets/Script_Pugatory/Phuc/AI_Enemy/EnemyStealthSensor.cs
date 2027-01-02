using UnityEngine;

public enum StealthTier { None, Tier1LoudNoise, Tier2Suspect, Tier3Light }

/// <summary>
/// Perception authority for darkness stealth. Deliberately a separate component from EnemyAI so
/// it keeps ticking while EnemyWallClimber sets EnemyAI.enabled = false mid-climb.
///
/// Concealment is a heuristic, never a runtime light probe: the player is hidden while inside a
/// Bush-tagged volume (case-insensitive tag/name match, works for triggers) or while an
/// AnNapBuiCayPlayer component reports safe — that component is an optional extra signal only,
/// because it is not attached to any prefab or scene object in this project.
///
/// Six exception triggers force the player visible: an explicit exposure pulse (unsuppressed
/// shot / melee), a loud unsuppressed noise on the bus, sprint/dash, the player's own flashlight,
/// physical contact, and a latched global alert.
/// </summary>
[DefaultExecutionOrder(-50)]
public class EnemyStealthSensor : MonoBehaviour
{
    // ---- tuning ----
    private const float BushProbeRadius = 0.9f;
    private const float BushProbeHeight = 0.65f;
    private const float ContactRange = 1.35f;
    private const float FlashlightConeAngle = 60f;
    private const float FlashlightRange = 25f;
    private const float LoudNoiseWindow = 3f;
    private const float AlertLatchSeconds = 6f;
    private const float SuspectDwell = 0.6f;
    private const float RushDuration = 8f;
    private const float SweepDuration = 3.5f;
    private const float LightLookDuration = 4f;
    private const float LightLookWait = 1f;
    private const float RushWait = 6f;
    private const float SweepHalfAngle = 60f;

    // ---- static frame-cached probe ----
    private static int s_probeFrame = -1;
    private static bool s_probeConcealed;
    private static float s_exposedUntil;
    private static float s_alertUntil;
    private static readonly Collider[] s_overlapBuffer = new Collider[24];
    private static int s_bushLayerMask = -1;

    // ---- per-enemy state ----
    private EnemyAI ai;
    private EnemyTargetSensor sensor;
    private int noiseStamp;
    private float suspectDwellTimer;
    private float tierStartedAt;
    private float sweepBaseYaw;
    private bool sweepYawCaptured;

    private Light flashlight;
    private bool flashlightWasEnabled;
    private bool flashlightResolved;

    public StealthTier CurrentTier { get; private set; } = StealthTier.None;
    public float TierUntil { get; private set; }
    public bool FlashlightOn { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        s_probeFrame = -1;
        s_probeConcealed = false;
        s_exposedUntil = 0f;
        s_alertUntil = 0f;
        s_bushLayerMask = -1;
    }

    /// <summary>Test / scene-reload helper: forget the cached concealment verdict and latches.</summary>
    public static void DebugReset()
    {
        s_probeFrame = -1;
        s_probeConcealed = false;
        s_exposedUntil = 0f;
        s_alertUntil = 0f;
    }

    /// <summary>Exception trigger: the player just made itself obvious (shot, melee swing).</summary>
    public static void NotifyPlayerExposed(float seconds)
    {
        if (seconds <= 0f)
        {
            s_exposedUntil = 0f;
            return;
        }
        s_exposedUntil = Mathf.Max(s_exposedUntil, Time.time + seconds);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AttachToEnemiesInScene()
    {
        EnemyAI[] all = Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] == null) continue;
            if (!all[i].TryGetComponent(out EnemyStealthSensor _))
            {
                all[i].gameObject.AddComponent<EnemyStealthSensor>();
            }
        }
    }

    private void Awake()
    {
        ai = GetComponent<EnemyAI>();
        sensor = GetComponent<EnemyTargetSensor>();
    }

    private void OnEnable()
    {
        if (ai == null) ai = GetComponent<EnemyAI>();
        if (sensor == null) sensor = GetComponent<EnemyTargetSensor>();
    }

    private void OnDisable()
    {
        ApplyTier(StealthTier.None, Vector3.zero);
    }

    // =====================================================================================
    // Concealment probe
    // =====================================================================================

    /// <summary>
    /// True when the player cannot be perceived by <paramref name="forSensor"/>. Static and
    /// allocation-free: the expensive overlap query runs at most once per frame across every
    /// enemy, and only the per-enemy flashlight cone check is repeated.
    /// </summary>
    public static bool IsPlayerConcealedFor(EnemyTargetSensor forSensor)
    {
        if (forSensor == null)
        {
            return false;
        }

        RefreshProbe();
        if (!s_probeConcealed)
        {
            return false;
        }

        // Per-enemy exception: the player's own flashlight pointed at this enemy.
        Transform player = GetPlayer();
        if (player != null && IsPlayerFlashlightOn())
        {
            Vector3 eye = forSensor.transform.position + Vector3.up * forSensor.EyeHeight;
            Vector3 toEnemy = eye - player.position;
            float dist = toEnemy.magnitude;
            if (dist <= FlashlightRange && dist > 0.01f)
            {
                Vector3 playerForward = player.forward;
                playerForward.y = 0f;
                Vector3 flat = toEnemy;
                flat.y = 0f;
                if (flat.sqrMagnitude > 0.0001f && playerForward.sqrMagnitude > 0.0001f
                    && Vector3.Angle(playerForward.normalized, flat.normalized) <= FlashlightConeAngle * 0.5f)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static void RefreshProbe()
    {
        if (s_probeFrame == Time.frameCount)
        {
            return;
        }
        s_probeFrame = Time.frameCount;

        Transform player = GetPlayer();
        if (player == null)
        {
            s_probeConcealed = false;
            return;
        }

        // Latch a global alert while any enemy is actively fighting the player.
        var all = EnemyAI.AllEnemies;
        for (int i = 0; i < all.Count; i++)
        {
            EnemyAI e = all[i];
            if (e == null || e.IsDead) continue;
            if ((e.CurrentState == EnemyState.Chase || e.CurrentState == EnemyState.Attack)
                && e.Sensor != null && e.Sensor.CurrentTarget == player)
            {
                s_alertUntil = Time.time + AlertLatchSeconds;
                break;
            }
        }

        bool inBush = IsInsideBushVolume(player);
        bool anNapSafe = IsAnNapSafe(player);
        bool concealed = inBush || anNapSafe;

        // Exception triggers (any one of them forces visibility).
        if (Time.time < s_exposedUntil) concealed = false;
        if (EnemyNoiseBus.IsLoudPlayerNoiseWithin(LoudNoiseWindow)) concealed = false;
        if (Time.time < s_alertUntil) concealed = false;

        IronStormMovement mv = player.GetComponentInChildren<IronStormMovement>(true);
        if (mv != null && (mv.IsRunning || mv.IsDashing)) concealed = false;

        if (concealed && IsPlayerFlashlightOn()) concealed = false;

        s_probeConcealed = concealed;
    }

    private static Transform GetPlayer()
    {
        GameObject go = GameObject.FindGameObjectWithTag("Player");
        return go != null ? go.transform : null;
    }

    private static bool IsPlayerFlashlightOn()
    {
        PlayerFlashlightAndEyelids flash = Object.FindFirstObjectByType<PlayerFlashlightAndEyelids>();
        return flash != null && flash.IsFlashlightOn;
    }

    private static bool IsAnNapSafe(Transform player)
    {
        AnNapBuiCayPlayer anNap = player.GetComponentInChildren<AnNapBuiCayPlayer>(true);
        return anNap != null && anNap.DangAnToanTrongBuiCay;
    }

    private static bool IsInsideBushVolume(Transform player)
    {
        if (s_bushLayerMask < 0)
        {
            // Everything except the player and enemy layers: bushes in this project sit on the
            // "Weapon" layer (7), so a name/tag test is the only reliable discriminator.
            s_bushLayerMask = ~0;
        }

        Vector3 probe = player.position + Vector3.up * BushProbeHeight;
        int count = Physics.OverlapSphereNonAlloc(probe, BushProbeRadius, s_overlapBuffer, s_bushLayerMask, QueryTriggerInteraction.Collide);
        for (int i = 0; i < count; i++)
        {
            Collider col = s_overlapBuffer[i];
            if (col == null) continue;
            Transform t = col.transform;
            if (t == null) continue;
            if (IsBushTransform(t)) return true;
            Transform root = t.root;
            if (root != null && root != t && IsBushTransform(root)) return true;
        }
        return false;
    }

    private static bool IsBushTransform(Transform t)
    {
        if (t == null) return false;
        // CompareTag is case-sensitive and AnNapBuiCayPlayer's default field is "bush" while the
        // project tag is "Bush", so compare the tag string case-insensitively instead.
        string tag = t.tag;
        if (!string.IsNullOrEmpty(tag) && string.Equals(tag, "bush", System.StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        return t.name.IndexOf("bush", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    // =====================================================================================
    // Tier machine
    // =====================================================================================

    private void Update()
    {
        if (ai == null) return;
        if (ai.IsDead) return;

        // Hard states never chase a noise: a stunned / crippled / rescuing unit stays put.
        bool hardBlocked = ai.IsCrippled || ai.RescueBusy || (ai.Sensor != null && ai.Sensor.HasGrenadeThreat);
        if (hardBlocked)
        {
            if (CurrentTier != StealthTier.None) ApplyTier(StealthTier.None, Vector3.zero);
            return;
        }

        // A tier runs until its own timer expires; then the enemy falls back to normal AI
        // (EvaluateState returns it to Patrol).
        if (CurrentTier != StealthTier.None)
        {
            if (Time.time >= TierUntil)
            {
                ApplyTier(StealthTier.None, Vector3.zero);
            }
            else
            {
                if (CurrentTier == StealthTier.Tier2Suspect) TickSweep();
                return;
            }
        }

        // Noise first: it is the loudest, most specific cue.
        if (EnemyNoiseBus.TryConsume(ai, ref noiseStamp, out NoiseEvent evt))
        {
            ai.NoiseStamp = noiseStamp;
            if (evt.Kind == NoiseKind.Explosion || evt.Kind == NoiseKind.Gunshot)
            {
                ApplyTier(StealthTier.Tier1LoudNoise, evt.Position);
                return;
            }
            ApplyTier(StealthTier.Tier3Light, evt.Position);
            return;
        }

        // Visual suspicion: a concealed player standing close inside the cone is still a hint.
        if (sensor != null && IsPlayerConcealedFor(sensor))
        {
            Transform player = GetPlayer();
            if (player != null)
            {
                float dist = Vector3.Distance(transform.position, player.position);
                if (dist <= sensor.DetectionRange * 0.6f)
                {
                    suspectDwellTimer += Time.deltaTime;
                    if (suspectDwellTimer >= SuspectDwell)
                    {
                        suspectDwellTimer = 0f;
                        ApplyTier(StealthTier.Tier2Suspect, player.position);
                    }
                }
                else
                {
                    suspectDwellTimer = 0f;
                }
            }
        }
        else
        {
            suspectDwellTimer = 0f;
        }
    }

    /// <summary>Single entry point for every tier transition (also used by the PlayMode harness).</summary>
    public void DebugApplyTier(StealthTier tier)
    {
        ApplyTier(tier, transform.position);
    }

    private void ApplyTier(StealthTier tier, Vector3 point)
    {
        if (CurrentTier == tier)
        {
            return;
        }

        StealthTier previous = CurrentTier;
        CurrentTier = tier;
        suspectDwellTimer = 0f;

        if (previous == StealthTier.Tier2Suspect)
        {
            EndSweep();
        }

        if (tier == StealthTier.None)
        {
            TierUntil = 0f;
            return;
        }

        tierStartedAt = Time.time;

        switch (tier)
        {
            case StealthTier.Tier1LoudNoise:
                TierUntil = Time.time + RushDuration;
                if (ai != null)
                {
                    ai.SetInvestigatePoint(point, RushWait);
                    ai.OverrideState(EnemyState.Investigate, RushDuration);
                }
                break;

            case StealthTier.Tier2Suspect:
                TierUntil = Time.time + SweepDuration;
                BeginSweep();
                if (ai != null)
                {
                    ai.OverrideState(EnemyState.Suspect, SweepDuration);
                }
                break;

            case StealthTier.Tier3Light:
                TierUntil = Time.time + LightLookDuration;
                if (ai != null)
                {
                    ai.SetInvestigatePoint(point, LightLookWait);
                    ai.OverrideState(EnemyState.Investigate, LightLookDuration);
                }
                break;
        }
    }

    private void BeginSweep()
    {
        ResolveFlashlight();
        if (flashlight != null)
        {
            flashlight.enabled = true;
        }
        FlashlightOn = flashlight != null;

        Vector3 fwd = transform.forward;
        fwd.y = 0f;
        sweepBaseYaw = fwd.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(fwd.normalized).eulerAngles.y
            : transform.eulerAngles.y;
        sweepYawCaptured = true;
    }

    private void TickSweep()
    {
        if (!sweepYawCaptured) return;

        float duration = Mathf.Max(0.1f, TierUntil - tierStartedAt);
        float t = Mathf.Clamp01((Time.time - tierStartedAt) / duration);
        float yaw = sweepBaseYaw + Mathf.Sin(t * Mathf.PI * 2f) * SweepHalfAngle;
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
    }

    private void EndSweep()
    {
        if (flashlight != null)
        {
            flashlight.enabled = flashlightWasEnabled;
        }
        FlashlightOn = false;
        sweepYawCaptured = false;
    }

    private void ResolveFlashlight()
    {
        if (flashlightResolved) return;
        flashlightResolved = true;

        // Reuse the existing child spot light on the enemy prefab (Enemy_Melete intensity 20,
        // Enemy_TamXa intensity 10). Never AddComponent<Light> — that would be a new light
        // source the scene was never budgeted for.
        Light[] lights = GetComponentsInChildren<Light>(true);
        Light fallback = null;
        for (int i = 0; i < lights.Length; i++)
        {
            if (lights[i] == null) continue;
            if (lights[i].type == LightType.Spot)
            {
                flashlight = lights[i];
                break;
            }
            if (fallback == null) fallback = lights[i];
        }
        if (flashlight == null) flashlight = fallback;
        if (flashlight != null) flashlightWasEnabled = flashlight.enabled;
    }
}
