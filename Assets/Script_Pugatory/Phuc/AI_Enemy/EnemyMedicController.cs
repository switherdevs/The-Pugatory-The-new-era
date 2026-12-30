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
    [SerializeField] private bool logMedicEvents = false;

    public const int MaxActiveMedics = 2;

    private static readonly List<EnemyMedicController> s_active = new List<EnemyMedicController>();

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

    public bool IsChanneling => phase == MedicPhase.Channeling || phase == MedicPhase.Paused;
    public float ChannelProgress => progress;
    public EnemyAI CurrentVictim => victim;

    public static int ActiveMedicCount => s_active.Count;

    public static int TotalRestores { get; private set; }

    public static int TotalAborts { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        s_active.Clear();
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
        if (victim != null)
        {
            victim.RescueBusy = false;
        }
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