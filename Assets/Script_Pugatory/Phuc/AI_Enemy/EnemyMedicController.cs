using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Medic support: approaches the nearest crippled ally and channels a 30s heal that restores
/// 100% HP and clears the permanent leg cripple. Damage aborts the channel and resets progress,
/// except while both medic and victim sit in Enclosed cover (then it pauses for up to 4s before
/// aborting). A grenade always aborts immediately so the medic can flee.
/// </summary>
[DisallowMultipleComponent]
public class EnemyMedicController : MonoBehaviour
{
    private enum MedicPhase { Idle, Approaching, Channeling, Paused }

    [Header("Medic Channel")]
    [SerializeField] private float channelDuration = 30f;
    [SerializeField] private float coverPauseGrace = 4f;
    [SerializeField] private float maxApproachDistance = 35f;
    [SerializeField] private float channelDistance = 2.5f;
    [SerializeField] private float enclosureDistance = 4f;
    [Tooltip("(Chong ping-pong: sau khi huy channel, khong duoc lay lai DUNG nan nhan cu trong bao lau, tinh bang giay)")]
    [SerializeField] private float reacquireCooldown = 4f;
    [Tooltip("(Chong ping-pong: sau khi huy/xong channel, khong duoc doi sang nan nhan KHAC trong bao lau; bo qua neu nan nhan cu da chet)")]
    [SerializeField] private float switchCooldown = 4f;
    [Tooltip("(Chong ping-pong: mot loi goi (call, medic) bi tu choi se bi Runner bo qua trong bao lau, tinh bang giay)")]
    [SerializeField] private float callRejectCooldown = 5f;
    [SerializeField] private bool logMedicEvents = false;

    [Header("Channel Indicator (Fix 1 - visible 30s heal cue, no Animator)")]
    [Tooltip("Child mesh bat/tat theo trang thai channel (prefab: MedicChannelBeacon). De trong se tu tao runtime.")]
    [SerializeField] private GameObject channelIndicator;
    [SerializeField] private float indicatorPulseAmount = 0.25f;
    [SerializeField] private float indicatorPulseSpeed = 4f;

    public const int MaxActiveMedics = 2;

    private static readonly List<EnemyMedicController> s_active = new List<EnemyMedicController>();

    // Anti-ping-pong: (call = victim being rescued, medic) reject window. A Runner that gets
    // rejected by one medic marks that pair for rejectCooldown so it moves to the alternate medic
    // instead of re-calling the same one every scan.
    private static readonly Dictionary<EnemyAI, Dictionary<EnemyMedicController, float>> s_callRejects
        = new Dictionary<EnemyAI, Dictionary<EnemyMedicController, float>>();

    private EnemyAI ai;
    private EnemyNavMover mover;
    private EnemyTargetSensor sensor;
    private EnemyRangedAttack ranged;
    private HealthSystem health;

    private MedicPhase phase;
    private EnemyAI victim;
    private float progress;
    private float pauseTimer;
    private Transform lastAttacker;
    private bool hitPending;
    private int pendingAttackSerial;

    // Per (medic, victim) re-acquire block, and a per-medic switch block.
    private readonly Dictionary<EnemyAI, float> reacquireBlockedUntil = new Dictionary<EnemyAI, float>();
    private float switchBlockedUntil;
    private EnemyAI lastVictim;

    public int TotalReacquireBlocks { get; private set; }
    public int TotalSwitchBlocks { get; private set; }

    private Vector3 indicatorBaseScale = Vector3.one;
    private bool indicatorBaseScaleCaptured;
    private bool indicatorActive;

    public bool IsChanneling => phase == MedicPhase.Channeling || phase == MedicPhase.Paused;

    /// <summary>True khi beacon channel dang bat (dung cho test/audit Fix 1).</summary>
    public bool ChannelIndicatorVisible => indicatorActive && channelIndicator != null && channelIndicator.activeInHierarchy;
    public float ChannelProgress => progress;
    public EnemyAI CurrentVictim => victim;

    public static int ActiveMedicCount => s_active.Count;

    /// <summary>Read-only view of the enabled medic controllers (used by the rescue Runner).</summary>
    public static IReadOnlyList<EnemyMedicController> ActiveMedics => s_active;

    public static int TotalRestores { get; private set; }

    public static int TotalAborts { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        s_active.Clear();
        s_callRejects.Clear();
        TotalRestores = 0;
        TotalAborts = 0;
    }

    private void Awake()
    {
        ai = GetComponent<EnemyAI>();
        mover = GetComponent<EnemyNavMover>();
        sensor = GetComponent<EnemyTargetSensor>();
        ranged = GetComponent<EnemyRangedAttack>();
        health = GetComponent<HealthSystem>();
        ResolveChannelIndicator();
    }

    /// <summary>
    /// Tim child beacon trong prefab (mac dinh ten "MedicChannelBeacon"). Neu prefab khong co,
    /// tu tao mot khoi nho runtime de cue van hien thi (code-only, khong can Animator).
    /// </summary>
    private void ResolveChannelIndicator()
    {
        if (channelIndicator == null)
        {
            Transform found = transform.Find("Chan/MedicChannelBeacon");
            if (found == null)
            {
                Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] != null && renderers[i].name == "MedicChannelBeacon")
                    {
                        found = renderers[i].transform;
                        break;
                    }
                }
            }
            if (found != null)
            {
                channelIndicator = found.gameObject;
            }
        }

        if (channelIndicator == null)
        {
            GameObject beacon = GameObject.CreatePrimitive(PrimitiveType.Cube);
            beacon.name = "MedicChannelBeacon";
            Collider col = beacon.GetComponent<Collider>();
            if (col != null)
            {
                col.enabled = false;
                Destroy(col);
            }
            beacon.transform.SetParent(transform, false);
            beacon.transform.localPosition = new Vector3(0f, 2.45f, 0f);
            beacon.transform.localScale = new Vector3(0.2f, 0.2f, 0.2f);
            Renderer r = beacon.GetComponent<Renderer>();
            if (r != null)
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                if (lit != null)
                {
                    Material mat = new Material(lit);
                    mat.color = new Color(0.12f, 1f, 0.56f, 1f);
                    r.sharedMaterial = mat;
                }
            }
            channelIndicator = beacon;
        }

        indicatorBaseScale = channelIndicator.transform.localScale;
        indicatorBaseScaleCaptured = true;
        SetChannelIndicator(false);
    }

    /// <summary>Bat/tat beacon channel. Khong dung Animator: chi bat GameObject va pulse scale nhe.</summary>
    private void SetChannelIndicator(bool visible)
    {
        indicatorActive = visible;
        if (channelIndicator == null)
        {
            return;
        }

        if (channelIndicator.activeSelf != visible)
        {
            channelIndicator.SetActive(visible);
        }

        if (!indicatorBaseScaleCaptured)
        {
            indicatorBaseScale = channelIndicator.transform.localScale;
            indicatorBaseScaleCaptured = true;
        }

        if (!visible)
        {
            channelIndicator.transform.localScale = indicatorBaseScale;
        }
    }

    private void PulseChannelIndicator()
    {
        if (!indicatorActive || channelIndicator == null || !indicatorBaseScaleCaptured)
        {
            return;
        }
        float pulse = 1f + Mathf.Sin(Time.time * Mathf.Max(0.1f, indicatorPulseSpeed)) * Mathf.Clamp(indicatorPulseAmount, 0f, 0.6f);
        channelIndicator.transform.localScale = indicatorBaseScale * pulse;
    }

    private void OnEnable()
    {
        if (!s_active.Contains(this))
        {
            if (s_active.Count >= MaxActiveMedics)
            {
                enabled = false;
                return;
            }
            s_active.Add(this);
        }
    }

    private void OnDisable()
    {
        s_active.Remove(this);
        Abort(null, "disabled");
        SetChannelIndicator(false);
    }

    /// <summary>
    /// Runner -> Medic call. A Runner that located a crippled ally asks a specific medic to take
    /// the case. Returns false when the medic cannot accept right now (busy, wrong state, dead
    /// victim, or a live reject window), so the Runner can move to the alternate medic without
    /// looping. Records the (call, medic) reject window on refusal.
    /// </summary>
    public static bool TryAcceptCall(EnemyMedicController medic, EnemyAI victim)
    {
        if (medic == null || victim == null || !medic.isActiveAndEnabled)
        {
            return false;
        }

        if (IsCallRejected(victim, medic))
        {
            return false;
        }

        bool accepted = medic.AcceptCallInternal(victim);
        if (!accepted)
        {
            MarkCallRejected(victim, medic);
        }
        return accepted;
    }

    /// <summary>Runner-side helper: true while (call, medic) is inside its reject window.</summary>
    public static bool IsCallRejected(EnemyAI call, EnemyMedicController medic)
    {
        if (call == null || medic == null)
        {
            return false;
        }

        Dictionary<EnemyMedicController, float> map;
        if (!s_callRejects.TryGetValue(call, out map) || map == null)
        {
            return false;
        }

        float until;
        if (!map.TryGetValue(medic, out until))
        {
            return false;
        }

        if (Time.time >= until)
        {
            map.Remove(medic);
            if (map.Count == 0)
            {
                s_callRejects.Remove(call);
            }
            return false;
        }

        return true;
    }

    private static void MarkCallRejected(EnemyAI call, EnemyMedicController medic)
    {
        if (call == null || medic == null)
        {
            return;
        }

        Dictionary<EnemyMedicController, float> map;
        if (!s_callRejects.TryGetValue(call, out map) || map == null)
        {
            map = new Dictionary<EnemyMedicController, float>();
            s_callRejects[call] = map;
        }

        map[medic] = Time.time + Mathf.Max(0.1f, medic.callRejectCooldown);
    }

    /// <summary>Clears the static reject table (used by the verification harness).</summary>
    public static void ClearCallRejects()
    {
        s_callRejects.Clear();
    }

    private bool AcceptCallInternal(EnemyAI callVictim)
    {
        if (callVictim == null || callVictim.IsDead || !callVictim.IsCrippled)
        {
            return false;
        }

        if (phase != MedicPhase.Idle || victim != null)
        {
            return false;
        }

        if (ai != null && ai.IsDead)
        {
            return false;
        }

        if (IsReacquireBlocked(callVictim) || IsSwitchBlocked(callVictim))
        {
            return false;
        }

        victim = callVictim;
        victim.RescueBusy = true;
        progress = 0f;
        pauseTimer = 0f;
        hitPending = false;
        lastAttacker = null;
        phase = MedicPhase.Approaching;
        return true;
    }

    private bool IsReacquireBlocked(EnemyAI candidate)
    {
        if (candidate == null)
        {
            return false;
        }

        float until;
        if (!reacquireBlockedUntil.TryGetValue(candidate, out until))
        {
            return false;
        }

        if (Time.time >= until)
        {
            reacquireBlockedUntil.Remove(candidate);
            return false;
        }

        TotalReacquireBlocks++;
        return true;
    }

    private bool IsSwitchBlocked(EnemyAI candidate)
    {
        // Switching to a DIFFERENT victim is blocked for switchCooldown, unless the previous
        // victim is dead (then there is nothing to protect from ping-pong).
        if (candidate == null || lastVictim == null || candidate == lastVictim)
        {
            return false;
        }

        if (lastVictim.IsDead)
        {
            switchBlockedUntil = 0f;
            return false;
        }

        if (Time.time >= switchBlockedUntil)
        {
            return false;
        }

        TotalSwitchBlocks++;
        return true;
    }

    private void StartCooldownsAfterChannel(EnemyAI previousVictim)
    {
        float now = Time.time;
        if (previousVictim != null)
        {
            lastVictim = previousVictim;
            reacquireBlockedUntil[previousVictim] = now + Mathf.Max(0.1f, reacquireCooldown);
            switchBlockedUntil = now + Mathf.Max(0.1f, switchCooldown);
        }
    }

    /// <summary>Called by EnemyBodyStatusEffect when this unit takes a hit.</summary>
    public static void ThongBaoBiDanh(EnemyAI biDanh, Transform keTanCong)
    {
        if (biDanh == null)
        {
            return;
        }

        for (int i = 0; i < s_active.Count; i++)
        {
            EnemyMedicController medic = s_active[i];
            if (medic == null || !medic.isActiveAndEnabled)
            {
                continue;
            }
            if (medic.ai == biDanh || medic.victim == biDanh)
            {
                medic.lastAttacker = keTanCong;
                medic.hitPending = true;
            }
        }
    }

    /// <summary>Driven from EnemyAI.Update before grenade flee. Returns true while this component
    /// owns the frame (approaching / channeling / paused).</summary>
    public bool TickMedic(EnemyAI owner)
    {
        if (!isActiveAndEnabled || owner == null)
        {
            return false;
        }
        if (ai == null)
        {
            ai = owner;
        }
        if (ai.IsDead)
        {
            Abort(null, "medic dead");
            return false;
        }

        // Grenade: abort immediately and hand the frame to EnemyAI's grenade flee.
        bool grenade = (sensor != null && sensor.HasGrenadeThreat)
            || (victim != null && victim.Sensor != null && victim.Sensor.HasGrenadeThreat);
        if (grenade)
        {
            if (victim != null)
            {
                Abort(null, "grenade");
            }
            return false;
        }

        if (phase == MedicPhase.Idle)
        {
            if (!TryAcquireVictim())
            {
                return false;
            }
            phase = MedicPhase.Approaching;
        }

        if (victim == null || victim.IsDead || !victim.isActiveAndEnabled || !victim.IsCrippled)
        {
            Abort(null, "victim invalid");
            return false;
        }

        if (hitPending)
        {
            hitPending = false;
            if (IsInVerifiedEnclosedCover())
            {
                if (phase != MedicPhase.Paused)
                {
                    phase = MedicPhase.Paused;
                    pauseTimer = Mathf.Max(0.1f, coverPauseGrace);
                    if (logMedicEvents) Debug.Log("[Medic] " + name + " paused in cover");
                }
            }
            else
            {
                Abort(null, "hit");
                return false;
            }
        }

        if (phase == MedicPhase.Approaching)
        {
            return TickApproach();
        }

        return TickChannel();
    }

    private bool TryAcquireVictim()
    {
        IReadOnlyList<EnemyAI> all = EnemyAI.AllEnemies;
        EnemyAI best = null;
        float bestDistance = Mathf.Max(2f, maxApproachDistance);
        Vector3 selfPos = transform.position;

        for (int i = 0; i < all.Count; i++)
        {
            EnemyAI other = all[i];
            if (other == null || other == ai || other == victim)
            {
                continue;
            }
            if (!other.isActiveAndEnabled || other.IsDead || other.IsMedic)
            {
                continue;
            }
            if (!other.IsCrippled || other.RescueBusy)
            {
                continue;
            }
            // Anti-ping-pong: the same victim cannot be re-acquired inside reacquireCooldown and a
            // different victim cannot be picked inside switchCooldown (unless the old one is dead).
            if (IsReacquireBlocked(other) || IsSwitchBlocked(other))
            {
                continue;
            }
            float distance = Vector3.Distance(selfPos, other.transform.position);
            if (distance > bestDistance)
            {
                continue;
            }
            best = other;
            bestDistance = distance;
        }

        if (best == null)
        {
            return false;
        }

        victim = best;
        victim.RescueBusy = true;
        progress = 0f;
        pauseTimer = 0f;
        hitPending = false;
        lastAttacker = null;
        return true;
    }

    private bool TickApproach()
    {
        SetChannelIndicator(false);

        if (mover == null || mover.Agent == null || !mover.Agent.isOnNavMesh)
        {
            return false;
        }

        victim.RescueBusy = true;
        Vector3 victimPos = victim.transform.position;
        float flat = FlatDistance(transform.position, victimPos);
        if (flat <= Mathf.Max(0.5f, channelDistance))
        {
            mover.Stop();
            mover.ClearDestination();
            phase = MedicPhase.Channeling;
            if (logMedicEvents) Debug.Log("[Medic] " + name + " channel start -> " + victim.name);
            return true;
        }

        if (FlatDistance(transform.position, victimPos) > Mathf.Max(5f, maxApproachDistance))
        {
            Abort(null, "victim too far");
            return false;
        }

        mover.SetStoppingDistance(Mathf.Max(0.3f, channelDistance * 0.5f));
        if (!mover.MoveTo(victimPos))
        {
            Abort(null, "no path to victim");
            return false;
        }

        return true;
    }

    private bool TickChannel()
    {
        if (mover != null)
        {
            mover.Stop();
        }
        victim.RescueBusy = true;

        // Fix 1: beacon chi sang khi dang channel (Channeling hoac Paused trong cover).
        SetChannelIndicator(true);
        PulseChannelIndicator();

        if (phase == MedicPhase.Channeling)
        {
            progress += Time.deltaTime;
            if (progress >= Mathf.Max(0.1f, channelDuration))
            {
                CompleteRestore();
                return false;
            }
            return true;
        }

        // Paused: requires both medic and victim to stay in verified enclosed cover.
        if (!IsInVerifiedEnclosedCover())
        {
            Abort(null, "left cover");
            return false;
        }

        pauseTimer -= Time.deltaTime;
        if (pauseTimer <= 0f)
        {
            Abort(null, "pause grace expired");
            return false;
        }

        return true;
    }

    private void CompleteRestore()
    {
        EnemyAI healed = victim;
        if (healed != null)
        {
            HealthSystem victimHealth = healed.GetComponent<HealthSystem>();
            if (victimHealth != null && !victimHealth.DaChet)
            {
                victimHealth.HoiMau(victimHealth.MauToiDa);
            }
            EnemyBodyStatusEffect status = healed.BodyStatus;
            if (status != null)
            {
                status.KhoiPhucGayChan();
            }
            healed.RescueBusy = false;
        }

        TotalRestores++;
        if (logMedicEvents) Debug.Log("[Medic] " + name + " restored " + (healed != null ? healed.name : "?"));
        SetChannelIndicator(false);
        StartCooldownsAfterChannel(healed);
        phase = MedicPhase.Idle;
        victim = null;
        progress = 0f;
        pauseTimer = 0f;
        hitPending = false;
        lastAttacker = null;
        if (ranged != null)
        {
            ranged.ResetModifiers();
        }
    }

    private void Abort(EnemyAI target, string reason)
    {
        if (victim != null && target == null && phase != MedicPhase.Idle)
        {
            TotalAborts++;
        }

        // Anti-ping-pong: any abort (hit / grenade / lost cover / pause grace / victim invalid)
        // starts the per-(medic, victim) re-acquire block and the per-medic switch block.
        EnemyAI abortedVictim = victim;
        if (abortedVictim != null)
        {
            victim.RescueBusy = false;
            StartCooldownsAfterChannel(abortedVictim);
        }
        SetChannelIndicator(false);
        phase = MedicPhase.Idle;
        victim = null;
        progress = 0f;
        pauseTimer = 0f;
        hitPending = false;
        lastAttacker = null;
        if (!string.IsNullOrEmpty(reason) && logMedicEvents && target == null && reason != "disabled")
        {
            Debug.Log("[Medic] " + name + " abort: " + reason);
        }
    }

    private bool IsInVerifiedEnclosedCover()
    {
        if (victim == null)
        {
            return false;
        }

        Vector3 threatPos;
        Transform threat = lastAttacker;
        if (threat == null && sensor != null)
        {
            threat = sensor.CurrentTarget;
        }
        if (threat == null && victim.Sensor != null)
        {
            threat = victim.Sensor.CurrentTarget;
        }
        if (threat == null)
        {
            return false;
        }
        threatPos = threat.position;

        LayerMask mask = sensor != null ? sensor.ObstacleMask : ~0;
        float eye = sensor != null ? sensor.EyeHeight : 1.6f;
        float enc = Mathf.Max(1f, enclosureDistance);

        return EnemyCoverController.IsEnclosedCover(transform.position, threatPos, mask, eye, enc)
            && EnemyCoverController.IsEnclosedCover(victim.transform.position, threatPos, mask, eye, enc);
    }

    private static float FlatDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }
}