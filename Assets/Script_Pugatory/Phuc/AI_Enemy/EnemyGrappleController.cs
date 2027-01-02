using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using System.Reflection;
using System.Collections.Generic;

/// <summary>
/// Melee ambusher brain + grapple QTE authority.
///
/// Two jobs:
///   1. Melee-only enemies pick an enclosed blind corner near the player (Ambush state), lunge
///      once the player is inside the trigger range and unaware, and start a grapple.
///   2. While the player is grappled the whole roster holds its attacks (static flag read by
///      EnemyMeleeAction.ExecuteHit / EnemyRangedAttack.TryAttack), the player's movement is
///      frozen, the two E-key consumers (DualModeDoor / EnemySpawnTrigger) are disabled so the
///      QTE mashing cannot toggle a door or fire a spawn trigger, and the QTE loops until the
///      player mashes E ten times in three seconds or dies.
///
/// The player's movement speed fields (normalSpeed / runSpeed) are never touched: the freeze is
/// component disable + velocity zeroing, so re-enabling cannot leave a permanent speed-0 lock.
/// </summary>
[DefaultExecutionOrder(50)]
public class EnemyGrappleController : MonoBehaviour
{
    // ---- tuning (locked spec) ----
    public const int RequiredPresses = 10;
    public const float QteDuration = 3f;
    public const float FailDamage = 25f;
    public const float GrappleRange = 2.2f;
    public const float AmbushTriggerRange = 5f;
    public const float AmbushHoldRange = 12f;

    private const float HideRepathInterval = 0.75f;
    private const float AmbushOverrideSeconds = 6f;
    private const float RegrappleCooldown = 6f;
    private const float InvestigateSeconds = 3f;
    private const float InvestigateWait = 1.5f;

    // ---- static authority (read by the hold-fire / hold-melee gates) ----
    public static bool PlayerIsGrappled { get; private set; }
    public static Transform ActiveGrappler { get; private set; }

    private static Transform s_player;
    private static FieldInfo[] s_velocityFieldInfos;
    private static FieldInfo s_isDashingField;
    private static readonly string[] VelocityFieldNames = { "currentMoveVelocity", "smoothVelocityRef", "velocity" };

    // ---- per-enemy state ----
    private EnemyAI ai;
    private EnemyMeleeAttack meleeAttack;
    private EnemyRangedAttack rangedAttack;
    private EnemyTargetSensor sensor;
    private NavMeshAgent agent;

    private bool grappling;
    private int qtePresses;
    private float qteTimeLeft;
    private Transform grappledPlayer;
    private HealthSystem grappledHealth;

    private IronStormMovement playerMovement;
    private bool movementWasEnabled;

    private struct SuppressedFlag
    {
        public Behaviour behaviour;
    }

    private readonly List<SuppressedFlag> suppressedEKey = new List<SuppressedFlag>();

    private float nextHideRepathTime;
    private float regrappleCooldownUntil;

    public bool IsGrappling => grappling;
    public int QtePresses => qtePresses;
    public float QteTimeLeft => qteTimeLeft;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        PlayerIsGrappled = false;
        ActiveGrappler = null;
        s_player = null;
        s_velocityFieldInfos = null;
        s_isDashingField = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AttachToMeleeEnemies()
    {
        EnemyAI[] all = Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            EnsureAttached(all[i]);
        }
    }

    /// <summary>
    /// Idempotent attach for one enemy. Called from <see cref="AttachToMeleeEnemies"/> and from
    /// EnemyAI.OnEnable so runtime-spawned prefab instances (EnemySpawnTrigger) get the ambusher
    /// brain too. Melee-only units: a ranged unit keeps its cover behaviour.
    /// </summary>
    public static void EnsureAttached(EnemyAI enemy)
    {
        if (enemy == null) return;
        if (enemy.GetComponent<EnemyMeleeAttack>() == null) return;
        if (enemy.GetComponent<EnemyRangedAttack>() != null) return;
        if (!enemy.TryGetComponent(out EnemyGrappleController _))
        {
            enemy.gameObject.AddComponent<EnemyGrappleController>();
        }
    }

    private void Awake()
    {
        ResolveRefs();
    }

    private void ResolveRefs()
    {
        if (ai == null) ai = GetComponent<EnemyAI>();
        if (meleeAttack == null) meleeAttack = GetComponent<EnemyMeleeAttack>();
        if (rangedAttack == null) rangedAttack = GetComponent<EnemyRangedAttack>();
        if (sensor == null) sensor = GetComponent<EnemyTargetSensor>();
        if (agent == null && ai != null && ai.Mover != null) agent = ai.Mover.Agent;
        if (agent == null) agent = GetComponent<NavMeshAgent>();
    }

    private void OnDisable()
    {
        if (grappling) EndGrapple(false);
        EnemyCoverController.ReleaseReservation(this);
    }

    private void OnDestroy()
    {
        if (grappling) EndGrapple(false);
        EnemyCoverController.ReleaseReservation(this);
    }

    private static Transform Player
    {
        get
        {
            if (s_player == null)
            {
                GameObject go = GameObject.FindGameObjectWithTag("Player");
                s_player = go != null ? go.transform : null;
            }
            return s_player;
        }
    }

    // =====================================================================================
    // Ambush hide + lunge
    // =====================================================================================

    private void Update()
    {
        ResolveRefs();

        if (grappling)
        {
            TickGrapple();
            return;
        }

        // Another enemy already holds the player: nobody else lunges or hides.
        if (PlayerIsGrappled)
        {
            return;
        }

        if (ai == null || !ai.enabled || ai.IsDead) return;

        // Melee-only ambushers. Ranged units keep their cover behaviour.
        if (meleeAttack == null || rangedAttack != null) return;

        // Hard states: a crippled / rescuing / grenade-fleeing unit cannot ambush.
        if (ai.IsCrippled || ai.RescueBusy) return;
        if (sensor != null && sensor.HasGrenadeThreat) return;

        Transform player = Player;
        if (player == null) return;

        float dist = Vector3.Distance(transform.position, player.position);
        if (dist > AmbushHoldRange)
        {
            // Player left the ambush bubble: hand the state back to the normal evaluator.
            if (ai.CurrentState == EnemyState.Ambush)
            {
                ai.OverrideState(EnemyState.Return, 0.05f);
            }
            return;
        }

        if (Time.time < regrappleCooldownUntil) return;

        if (Time.time >= nextHideRepathTime)
        {
            nextHideRepathTime = Time.time + HideRepathInterval;
            if (ai.CurrentState != EnemyState.Ambush)
            {
                Vector3 hidePoint;
                if (EnemyCoverController.TryFindEnclosedCover(
                        transform.position,
                        player,
                        this,
                        sensor != null ? sensor.ObstacleMask : (LayerMask)~0,
                        sensor != null ? sensor.EyeHeight : 1.6f,
                        8f, 2.5f, 0.4f,
                        out hidePoint))
                {
                    ai.OverrideState(EnemyState.Ambush, AmbushOverrideSeconds);
                    if (ai.Mover != null) ai.Mover.MoveTo(hidePoint);
                }
            }
        }

        if (ai.CurrentState != EnemyState.Ambush) return;
        if (dist > AmbushTriggerRange) return;

        bool concealed = sensor != null && EnemyStealthSensor.IsPlayerConcealedFor(sensor);
        bool hasLos = sensor != null && sensor.HasLineOfSight;

        Vector3 toEnemy = transform.position - player.position;
        toEnemy.y = 0f;
        Vector3 playerFwd = player.forward;
        playerFwd.y = 0f;
        float facing = (toEnemy.sqrMagnitude > 0.0001f && playerFwd.sqrMagnitude > 0.0001f)
            ? Vector3.Dot(playerFwd.normalized, toEnemy.normalized)
            : 0f;
        bool playerLookingAway = facing < 0.35f;

        if (concealed && !(hasLos && playerLookingAway)) return;

        if (dist <= GrappleRange)
        {
            BeginGrapple(player);
            return;
        }

        ApplyLungeSpeed();
        if (ai.Mover != null) ai.Mover.MoveTo(player.position);
    }

    private void ApplyLungeSpeed()
    {
        float speed = ai != null ? ai.ChaseSpeed : 0f;
        if (speed <= 0.01f) return;
        if (agent == null) return;
        if (!agent.isOnNavMesh) return;

        EnemyBodyStatusEffect body = ai.BodyStatus;
        if (body != null)
        {
            // Single speed authority: never write agent.speed behind its back.
            body.DatTocDoMongMuon(speed);
        }
        else if (agent.speed < speed)
        {
            agent.speed = speed;
        }
    }

    // =====================================================================================
    // Grapple + QTE
    // =====================================================================================

    /// <summary>Starts the grapple QTE. Public so the PlayMode harness can drive it directly.</summary>
    public bool BeginGrapple(Transform player)
    {
        if (PlayerIsGrappled) return false;
        if (player == null) return false;

        ResolveRefs();
        if (ai != null && ai.IsDead) return false;

        HealthSystem hp = player.GetComponentInChildren<HealthSystem>(true);
        if (hp != null && hp.DaChet) return false;

        PlayerIsGrappled = true;
        ActiveGrappler = transform;
        grappling = true;
        grappledPlayer = player;
        grappledHealth = hp;

        SuppressEKeyConsumers();
        LockPlayerMovement(player);

        qtePresses = 0;
        qteTimeLeft = QteDuration;

        if (ai != null)
        {
            if (ai.Mover != null) ai.Mover.Stop();
            ai.OverrideState(EnemyState.Attack, QteDuration + 1f);
        }
        return true;
    }

    /// <summary>Test hook: feeds one E press through the same counter/completion path as Update.</summary>
    public void ForceQtePress()
    {
        RegisterQtePress();
    }

    private void RegisterQtePress()
    {
        if (!grappling) return;
        qtePresses++;
        if (qtePresses >= RequiredPresses)
        {
            EndGrapple(true);
        }
    }

    private void TickGrapple()
    {
        if (grappledPlayer == null || grappledHealth == null || grappledHealth.DaChet)
        {
            EndGrapple(false);
            return;
        }

        qteTimeLeft -= Time.deltaTime;

        if (Input.GetKeyDown(KeyCode.E)
            || (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame))
        {
            RegisterQtePress();
            if (!grappling) return;
        }

        if (qteTimeLeft <= 0f)
        {
            grappledHealth.NhanSatThuong(FailDamage);
            if (grappledHealth.DaChet)
            {
                EndGrapple(false);
                return;
            }

            // Loop restarts: the player keeps mashing until success or death.
            qtePresses = 0;
            qteTimeLeft = QteDuration;
            if (ai != null)
            {
                ai.OverrideState(EnemyState.Attack, QteDuration + 1f);
            }
        }
    }

    /// <summary>Releases the grapple and restores every borrowed flag (movement, E-key consumers).</summary>
    public void EndGrapple(bool playerWon)
    {
        if (!grappling) return;

        Vector3 lastPlayerPos = grappledPlayer != null ? grappledPlayer.position : transform.position;

        RestoreEKeyConsumers();
        RestorePlayerMovement();

        grappling = false;
        qtePresses = 0;
        qteTimeLeft = 0f;
        grappledPlayer = null;
        grappledHealth = null;

        if (ReferenceEquals(ActiveGrappler, transform))
        {
            ActiveGrappler = null;
        }
        if (ActiveGrappler == null)
        {
            PlayerIsGrappled = false;
        }

        if (playerWon)
        {
            regrappleCooldownUntil = Time.time + RegrappleCooldown;
            if (ai != null)
            {
                ai.SetInvestigatePoint(lastPlayerPos, InvestigateWait);
                ai.OverrideState(EnemyState.Investigate, InvestigateSeconds);
            }
        }
    }

    // =====================================================================================
    // Borrowed state: E-key consumers + player movement
    // =====================================================================================

    private void SuppressEKeyConsumers()
    {
        suppressedEKey.Clear();

        // The only two components in the project that read the E key. Never edited: only the
        // enabled flag is borrowed for the duration of the QTE so a mash cannot toggle a door or
        // fire a spawn trigger.
        DualModeDoor[] doors = Object.FindObjectsByType<DualModeDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < doors.Length; i++)
        {
            DualModeDoor door = doors[i];
            if (door == null || !door.enabled) continue;
            suppressedEKey.Add(new SuppressedFlag { behaviour = door });
            door.enabled = false;
        }

        EnemySpawnTrigger[] triggers = Object.FindObjectsByType<EnemySpawnTrigger>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < triggers.Length; i++)
        {
            EnemySpawnTrigger trigger = triggers[i];
            if (trigger == null || !trigger.enabled) continue;
            suppressedEKey.Add(new SuppressedFlag { behaviour = trigger });
            trigger.enabled = false;
        }
    }

    private void RestoreEKeyConsumers()
    {
        for (int i = 0; i < suppressedEKey.Count; i++)
        {
            Behaviour b = suppressedEKey[i].behaviour;
            if (b != null) b.enabled = true;
        }
        suppressedEKey.Clear();
    }

    private void LockPlayerMovement(Transform player)
    {
        if (playerMovement == null)
        {
            playerMovement = player.GetComponentInChildren<IronStormMovement>(true);
        }
        if (playerMovement == null) return;

        movementWasEnabled = playerMovement.enabled;
        ZeroPlayerVelocity(playerMovement);
        playerMovement.enabled = false;
    }

    private void RestorePlayerMovement()
    {
        if (playerMovement != null)
        {
            playerMovement.enabled = movementWasEnabled;
            // Zeroing again after re-enable kills a stale slide: no resume-mid-dash, and the
            // speed fields (normalSpeed / runSpeed) were never written, so no speed-0 lock.
            ZeroPlayerVelocity(playerMovement);
        }
        playerMovement = null;
    }

    private static void EnsureMovementFields()
    {
        if (s_velocityFieldInfos != null && s_isDashingField != null) return;

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        s_velocityFieldInfos = new FieldInfo[VelocityFieldNames.Length];
        for (int i = 0; i < VelocityFieldNames.Length; i++)
        {
            s_velocityFieldInfos[i] = typeof(IronStormMovement).GetField(VelocityFieldNames[i], flags);
        }
        s_isDashingField = typeof(IronStormMovement).GetField("isDashing", flags);
    }

    private static void ZeroPlayerVelocity(IronStormMovement movement)
    {
        if (movement == null) return;
        EnsureMovementFields();

        for (int i = 0; i < s_velocityFieldInfos.Length; i++)
        {
            FieldInfo f = s_velocityFieldInfos[i];
            if (f != null && f.FieldType == typeof(Vector3))
            {
                f.SetValue(movement, Vector3.zero);
            }
        }
        if (s_isDashingField != null && s_isDashingField.FieldType == typeof(bool))
        {
            s_isDashingField.SetValue(movement, false);
        }
    }
}
