using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public enum SquadCommand
{
    Follow,
    HoldPosition,
    Attack,
    GiveWeapon
}

/// <summary>
/// Runtime L4D2-style 4-teammate squad foundation. Owns selection, command dispatch,
/// and the single-nearest swap-weapon handoff.
/// </summary>
public class SquadManager : MonoBehaviour
{
    public static SquadManager Instance { get; private set; }

    private static readonly List<SquadTeammate> s_aliveTeammates = new List<SquadTeammate>();
    private static bool s_squadOwnsX;
    private static bool s_allLatch;

    public static List<SquadTeammate> AliveTeammates => s_aliveTeammates;
    public static bool HasAliveTeammates => s_aliveTeammates.Count > 0;
    public static bool SquadOwnsX => s_squadOwnsX;

    /// <summary>
    /// IRON STORM Wheel Chat ALL latch: while ON, standard commands (Follow/Attack/Hold) are
    /// dispatched to every living ally instead of only the currently selected ones. Swap-weapon
    /// is deliberately excluded — it always targets strictly the single nearest ally.
    /// </summary>
    public static bool AllLatch => s_allLatch;

    public static bool ToggleAllLatch()
    {
        s_allLatch = !s_allLatch;
        return s_allLatch;
    }

    public static void SetAllLatch(bool on)
    {
        s_allLatch = on;
    }

    public static int TeammateCount => Mathf.Max(1, SquadConfig.Active.teammateCount);

    private readonly HashSet<SquadTeammate> selected = new HashSet<SquadTeammate>();
    private readonly List<SquadTeammate> selectedBuffer = new List<SquadTeammate>();

    public int SelectedCount => selected.Count;
    public Transform PlayerTransform { get; private set; }
    public WeaponSwitcher PlayerWeaponSwitcher { get; private set; }

    public static void SetSquadOwnsX(bool owns)
    {
        s_squadOwnsX = owns;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_aliveTeammates.Clear();
        s_squadOwnsX = false;
        s_allLatch = false;
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureBootstrap()
    {
        if (Instance != null) return;
        GameObject go = new GameObject("SquadManager (Auto)");
        go.AddComponent<SquadManager>();
        go.AddComponent<SquadInput>();
        go.AddComponent<SquadWheelChatUI>();
        go.AddComponent<SquadWeaponInteract>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void Start()
    {
        ResolvePlayer();
        if (s_aliveTeammates.Count == 0)
        {
            SpawnTeammates();
        }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public void ResolvePlayer()
    {
        if (PlayerTransform == null)
        {
            GameObject found = GameObject.FindGameObjectWithTag("Player");
            if (found != null)
            {
                PlayerTransform = found.transform;
                PlayerWeaponSwitcher = found.GetComponent<WeaponSwitcher>();
                if (PlayerWeaponSwitcher == null) PlayerWeaponSwitcher = found.GetComponentInChildren<WeaponSwitcher>(true);
            }
        }
    }

    private void SpawnTeammates()
    {
        ResolvePlayer();
        Vector3 origin = PlayerTransform != null ? PlayerTransform.position : transform.position;
        int allyLayer = LayerMask.NameToLayer("Ally");
        SquadConfig cfg = SquadConfig.Active;
        int count = TeammateCount;

        for (int i = 0; i < count; i++)
        {
            float angle = (i / (float)count) * Mathf.PI * 2f;
            Vector3 desired = origin + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * cfg.spawnRadius;

            if (!NavMesh.SamplePosition(desired, out NavMeshHit hit, 8f, NavMesh.AllAreas))
            {
                if (!NavMesh.SamplePosition(origin, out hit, 8f, NavMesh.AllAreas))
                {
                    Debug.LogWarning("[Squad] Khong tim thay NavMesh de spawn teammate.");
                    continue;
                }
            }

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "SquadAlly_" + (i + 1);
            body.transform.position = hit.position;
            if (allyLayer >= 0) body.layer = allyLayer;
            try { body.tag = "Ally"; } catch { }

            NavMeshAgent agent = body.AddComponent<NavMeshAgent>();
            agent.radius = cfg.allyRadius;
            agent.height = cfg.allyHeight;
            agent.speed = cfg.allySpeed;
            agent.stoppingDistance = cfg.allyStoppingDistance;
            agent.angularSpeed = cfg.allyAngularSpeed;

            SquadTeammate teammate = body.AddComponent<SquadTeammate>();
            float slotAngle = (i / (float)count) * Mathf.PI * 2f;
            Vector3 slotOffset = new Vector3(Mathf.Cos(slotAngle), 0f, Mathf.Sin(slotAngle)) * cfg.formationRadius;
            teammate.Init(this, slotOffset);
            SquadWeaponInteract.GiveStarterWeapon(teammate);
            Register(teammate);
        }
    }

    public static void Register(SquadTeammate teammate)
    {
        if (teammate != null && !s_aliveTeammates.Contains(teammate))
        {
            s_aliveTeammates.Add(teammate);
        }
    }

    public static void Unregister(SquadTeammate teammate)
    {
        if (teammate == null) return;
        s_aliveTeammates.Remove(teammate);
        if (Instance != null) Instance.selected.Remove(teammate);
    }

    public static bool IsTransformAlive(Transform t)
    {
        if (t == null) return false;
        SquadTeammate mate = t.GetComponent<SquadTeammate>();
        if (mate == null) mate = t.GetComponentInParent<SquadTeammate>();
        if (mate != null) return !mate.IsDead;
        return t.gameObject.activeInHierarchy;
    }

    public bool ToggleSelect(SquadTeammate teammate)
    {
        if (teammate == null || teammate.IsDead) return false;
        if (selected.Contains(teammate))
        {
            selected.Remove(teammate);
            teammate.SetSelected(false);
        }
        else
        {
            selected.Add(teammate);
            teammate.SetSelected(true);
        }
        return true;
    }

    public bool IsSelected(SquadTeammate teammate) => teammate != null && selected.Contains(teammate);

    public void ClearSelection()
    {
        foreach (SquadTeammate mate in selected)
        {
            if (mate != null) mate.SetSelected(false);
        }
        selected.Clear();
    }

    public void DispatchCommand(SquadCommand command)
    {
        if (command == SquadCommand.GiveWeapon)
        {
            CommandSwapWeapon();
            return;
        }

        // Standard commands hit ONLY currently selected teammates, unless the ALL latch is ON —
        // in which case they fan out to every living ally.
        selectedBuffer.Clear();
        if (s_allLatch)
        {
            selectedBuffer.AddRange(s_aliveTeammates);
        }
        else
        {
            selectedBuffer.AddRange(selected);
        }

        for (int i = 0; i < selectedBuffer.Count; i++)
        {
            SquadTeammate mate = selectedBuffer[i];
            if (mate == null || mate.IsDead) continue;
            mate.ExecuteCommand(command);
        }
    }

    /// <summary>Swap-weapon always targets strictly the single nearest alive teammate.</summary>
    public bool CommandSwapWeapon()
    {
        ResolvePlayer();
        if (PlayerTransform == null) return false;

        SquadTeammate nearest = null;
        float bestSqr = float.MaxValue;
        for (int i = 0; i < s_aliveTeammates.Count; i++)
        {
            SquadTeammate mate = s_aliveTeammates[i];
            if (mate == null || mate.IsDead || !mate.HasWeapon) continue;
            float sqr = (mate.transform.position - PlayerTransform.position).sqrMagnitude;
            if (sqr < bestSqr)
            {
                bestSqr = sqr;
                nearest = mate;
            }
        }

        if (nearest == null) return false;
        return SquadWeaponInteract.YieldWeaponToPlayer(nearest, PlayerTransform, PlayerWeaponSwitcher);
    }
}
