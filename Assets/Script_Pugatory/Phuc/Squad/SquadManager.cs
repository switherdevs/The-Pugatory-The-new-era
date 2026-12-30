using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public enum SquadCommand
{
    Follow,
    HoldPosition,
    Attack,
    GiveWeapon,
    // Phase 3 — APPEND-ONLY: legacy values above must never be reordered (Wheel Chat serialized index).
    Rally,
    FormationAttack,
    DefenseSquare,
    DefenseFrontline,
    MoveToArea,
    // Phase 5 — APPEND-ONLY: "Gọi giúp đỡ" (recall/escort to Player, overrides posts + scatter).
    RescuePlayer
}

/// <summary>
/// Runtime L4D2-style 4-teammate squad foundation. Owns selection, command dispatch,
/// and the single-nearest swap-weapon handoff.
/// </summary>
public class SquadManager : MonoBehaviour
{
    public static SquadManager Instance { get; private set; }

    private static readonly List<SquadTeammate> s_aliveTeammates = new List<SquadTeammate>();
    // Phase 4: stable display names for the overhead HUD, indexed by squad order (#1..#4).
    private static readonly string[] SquadAllyNames = { "VORN", "KAELEB", "DRAK", "THANE" };
    public static string AllyNameForIndex(int index)
    {
        int i = Mathf.Clamp(index, 0, SquadAllyNames.Length - 1);
        return SquadAllyNames[i];
    }
    private static bool s_squadOwnsX;
    private static bool s_allLatch;
    // Phase 5: "Phân tán chiến đấu" latch — ON = spread + maneuver, OFF = cohesive combat spacing.
    private static bool s_scatterCombat;

    // ---- Phase 3: DesignatedPoint ownership (Double-X ping / FR-02, FR-03, FR-04, FR-08) ----
    private static Vector3 s_designatedPoint;
    private static Vector3 s_designatedNormal = Vector3.up;
    private static bool s_hasDesignatedPoint;
    private static float s_designatedAt;
    private static int s_designatedVersion;
    private static SquadCommand s_designatedOrder = SquadCommand.Follow;

    public static bool HasDesignatedPoint => s_hasDesignatedPoint;
    public static Vector3 DesignatedPoint => s_designatedPoint;
    public static Vector3 DesignatedPointNormal => s_designatedNormal;
    public static int DesignatedPointVersion => s_designatedVersion;
    public static SquadCommand DesignatedOrder => s_designatedOrder;
    public static float DesignatedAge => s_hasDesignatedPoint ? Time.time - s_designatedAt : 0f;
    public static float DesignatedRemaining
    {
        get
        {
            if (!s_hasDesignatedPoint) return 0f;
            float life = Mathf.Max(0f, SquadConfig.Active.pingMarkerLifetime);
            return Mathf.Max(0f, life - (Time.time - s_designatedAt));
        }
    }

    /// <summary>Stores a validated ping. Existing point is only replaced by a newer valid ping.</summary>
    public static void SetDesignatedPoint(Vector3 point, Vector3 normal)
    {
        s_designatedPoint = point;
        s_designatedNormal = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.up;
        s_hasDesignatedPoint = true;
        s_designatedAt = Time.time;
        s_designatedVersion++;
        s_designatedOrder = SquadCommand.Follow;
    }

    public static void ClearDesignatedPoint()
    {
        if (!s_hasDesignatedPoint) return;
        s_hasDesignatedPoint = false;
        s_designatedVersion++;
        s_designatedOrder = SquadCommand.Follow;
    }

    /// <summary>Tags the active point with the order that is currently executing on it (marker state).</summary>
    public static void SetDesignatedOrder(SquadCommand order)
    {
        s_designatedOrder = order;
        s_designatedVersion++;
    }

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

    /// <summary>
    /// Phase 5 — "Phân tán chiến đấu" latch. ON: teammates spread out and maneuver during combat
    /// (wide scatter anchors). OFF: default cohesive combat spacing around the target.
    /// Persisted for the session until toggled again.
    /// </summary>
    public static bool ScatterCombat => s_scatterCombat;

    public static bool ToggleScatterCombat()
    {
        s_scatterCombat = !s_scatterCombat;
        return s_scatterCombat;
    }

    public static void SetScatterCombat(bool on)
    {
        s_scatterCombat = on;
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
        s_scatterCombat = false;
        s_hasDesignatedPoint = false;
        s_designatedPoint = Vector3.zero;
        s_designatedNormal = Vector3.up;
        s_designatedAt = 0f;
        s_designatedVersion = 0;
        s_designatedOrder = SquadCommand.Follow;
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
        go.AddComponent<SquadPingMarkerUI>();
        // Phase 4: all-squad NavMesh path preview (4 lines) + overhead HUD (health / name / #n).
        go.AddComponent<SquadPathPreview>();
        go.AddComponent<SquadOverheadHud>();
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
        // Spawn ring must sit on the PLAYER'S FLOOR, not at the capsule centre. Sampling from
        // player.position with an 8 m sphere picked the nearest island in 3D, which on the real map
        // was a table NavMesh 2 m above the floor (measured: 1 of 4 allies spawned on a table and
        // could never join a formation).
        float floorY = origin.y - 1.5f;
        CharacterController pcc = PlayerTransform != null ? PlayerTransform.GetComponent<CharacterController>() : null;
        if (pcc != null) floorY = pcc.bounds.min.y;
        else
        {
            Collider pcol = PlayerTransform != null ? PlayerTransform.GetComponent<Collider>() : null;
            if (pcol != null) floorY = pcol.bounds.min.y;
        }
        Vector3 floorOrigin = new Vector3(origin.x, floorY, origin.z);
        int allyLayer = LayerMask.NameToLayer("Ally");
        SquadConfig cfg = SquadConfig.Active;
        int count = TeammateCount;

        for (int i = 0; i < count; i++)
        {
            float angle = (i / (float)count) * Mathf.PI * 2f;
            Vector3 desired = floorOrigin + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * cfg.spawnRadius;

            if (!TrySampleSpawnNav(desired, floorY, 4f, out NavMeshHit hit))
            {
                if (!TrySampleSpawnNav(floorOrigin, floorY, 4f, out hit))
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

            // Rig locked: Capsule + CapsuleCollider radius = agent.radius (0.35), non-trigger.
            // No CharacterController, no Animator, no Rigidbody on the ally.
            CapsuleCollider capsule = body.GetComponent<CapsuleCollider>();
            if (capsule != null)
            {
                capsule.radius = Mathf.Max(0.05f, cfg.allyRadius);
                capsule.isTrigger = false;
            }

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
            teammate.SetSquadIndex(i + 1);
            teammate.SetDisplayName(SquadAllyNames[i % SquadAllyNames.Length]);
            SquadWeaponInteract.GiveStarterWeapon(teammate);
            Register(teammate);
        }
    }

    /// <summary>
    /// Spawn-time NavMesh sample inside the Player's own floor band. A plain 8 m sphere from
    /// player.position returns the nearest island in 3D — measured on the real map as a table
    /// NavMesh 2 m above the floor, which spawned an ally that could never join any formation.
    /// </summary>
    private static bool TrySampleSpawnNav(Vector3 desired, float floorY, float radius, out NavMeshHit hit)
    {
        Vector3 anchored = new Vector3(desired.x, floorY, desired.z);
        if (NavMesh.SamplePosition(anchored, out hit, radius, NavMesh.AllAreas) &&
            hit.position.y <= floorY + 0.75f)
        {
            return true;
        }
        if (NavMesh.SamplePosition(desired, out hit, radius, NavMesh.AllAreas) &&
            hit.position.y <= floorY + 0.75f)
        {
            return true;
        }
        return false;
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

        // FR-08: MoveToArea is only legal with a live Double-X DesignatedPoint. Never dispatch
        // into a void and never fall back to "move to Player".
        if (command == SquadCommand.MoveToArea)
        {
            if (!s_hasDesignatedPoint)
            {
                SquadPingMarkerUI.ReportError();
                return;
            }
            SetDesignatedOrder(SquadCommand.MoveToArea);
        }
        else if (command == SquadCommand.Rally)
        {
            // FR-04: Rally uses the live DesignatedPoint when present, otherwise anchors on Player.
            if (s_hasDesignatedPoint) SetDesignatedOrder(SquadCommand.Rally);
        }
        else if (command == SquadCommand.DefenseSquare || command == SquadCommand.DefenseFrontline ||
                 command == SquadCommand.FormationAttack || command == SquadCommand.Follow ||
                 command == SquadCommand.HoldPosition || command == SquadCommand.Attack ||
                 command == SquadCommand.RescuePlayer)
        {
            // Non-point orders keep the ping alive (lifetime only) but drop its order tag.
            if (s_hasDesignatedPoint && s_designatedOrder != SquadCommand.Follow)
            {
                s_designatedOrder = SquadCommand.Follow;
                s_designatedVersion++;
            }
        }

        // Standard commands hit ONLY currently selected teammates, unless the ALL latch is ON —
        // in which case they fan out to every living ally. (Unchanged for the 5 new orders: SRS
        // Sheet 3 CMD-02 states "toan bo NPC duoc chon (hoac ca doi khi ALL=ON)".)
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
