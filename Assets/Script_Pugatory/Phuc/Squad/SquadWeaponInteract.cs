using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Physical weapon handoff for squad: starter weapon creation, physical drop with Rigidbody,
/// table/prop pickup, and unarmed-player yield fallback without duplicating the instance.
/// </summary>
public class SquadWeaponInteract : MonoBehaviour
{
    public static SquadWeaponInteract Instance { get; private set; }

    private static readonly Dictionary<int, float> s_pickupCooldownUntil = new Dictionary<int, float>();

    // Weapons dropped by a squad teammate (swap/yield). Armed teammates will not swap back to
    // these, which breaks the pick-up/drop ping-pong loop; unarmed teammates may still reclaim them.
    private static readonly HashSet<int> s_squadDroppedIds = new HashSet<int>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_pickupCooldownUntil.Clear();
        s_squadDroppedIds.Clear();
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

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public static GameObject GiveStarterWeapon(SquadTeammate teammate)
    {
        if (teammate == null) return null;
        if (teammate.HasWeapon) return teammate.HeldWeapon;

        GameObject weapon = GameObject.CreatePrimitive(PrimitiveType.Cube);
        weapon.name = "SquadRifle_" + teammate.name;
        weapon.transform.localScale = new Vector3(0.55f, 0.12f, 0.14f);
        weapon.AddComponent<WeaponClassifier>();

        Rigidbody rb = weapon.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;

        weapon.transform.SetParent(teammate.transform, false);
        weapon.transform.localPosition = new Vector3(0.32f, 0.25f, 0.42f);
        weapon.transform.localRotation = Quaternion.Euler(0f, 0f, 15f);

        WeaponClassifier.RefreshWeaponVisualState(weapon, forceHeldState: true);
        EnforceSquadWeaponLayer(weapon);
        teammate.SetHeldWeapon(weapon);
        return weapon;
    }

    /// <summary>Drops the teammate's physical weapon to the ground with Rigidbody.</summary>
    public static GameObject DropWeapon(SquadTeammate teammate, Vector3 impulse, bool placeAtDropOrigin, Vector3 dropOrigin = default)
    {
        if (teammate == null || !teammate.HasWeapon) return null;

        GameObject weapon = teammate.DetachWeaponForDrop();
        if (weapon == null) return null;

        weapon.SetActive(true);
        weapon.transform.SetParent(null, true);
        Vector3 pos = placeAtDropOrigin ? dropOrigin : teammate.transform.position + teammate.transform.forward * 0.8f + Vector3.up * 1.0f;
        weapon.transform.position = pos;
        weapon.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(teammate.transform.forward, Vector3.up).normalized + Vector3.forward * 0.001f, Vector3.up);

        Collider[] cols = weapon.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++)
        {
            if (cols[i] != null) cols[i].enabled = true;
        }

        Rigidbody rb = weapon.GetComponent<Rigidbody>();
        if (rb == null) rb = weapon.AddComponent<Rigidbody>();
        if (!rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
        rb.isKinematic = false;
        rb.useGravity = true;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.AddForce(impulse, ForceMode.Impulse);

        WeaponClassifier.RefreshWeaponVisualState(weapon, forceHeldState: false);
        // The classifier already got its held layer when the weapon was equipped; keep it pinned
        // to the squad rule so dropping never drifts it off Default (0).
        WeaponClassifier.RefreshWeaponVisualState(weapon, forceHeldState: false);
        EnforceSquadWeaponLayer(weapon);
        MarkPickupCooldown(weapon, 6f);
        MarkSquadDropped(weapon);
        return weapon;
    }

    public static void MarkPickupCooldown(GameObject weapon, float seconds)
    {
        if (weapon == null) return;
        int id = weapon.GetInstanceID();
        if (seconds <= 0f) s_pickupCooldownUntil.Remove(id);
        else s_pickupCooldownUntil[id] = Time.time + seconds;
    }

    /// <summary>
    /// Squad weapon layer rule: a weapon handled by a teammate (equipped OR dropped) must stay on
    /// Default (layer 0) instead of drifting back to the "Weapon" layer. Pins the classifier so
    /// WeaponClassifier's held/dropped auto-switch cannot flip it back.
    /// </summary>
    public static void EnforceSquadWeaponLayer(GameObject weapon)
    {
        if (weapon == null) return;

        SquadConfig cfg = SquadConfig.Active;
        if (cfg == null || !cfg.enforceDefaultWeaponLayer) return;

        int targetLayer = Mathf.Clamp(cfg.squadWeaponLayer, 0, 31);
        bool includeChildren = cfg.applyLayerToWeaponChildren;

        WeaponClassifier classifier = weapon.GetComponent<WeaponClassifier>();
        if (classifier == null) classifier = weapon.GetComponentInChildren<WeaponClassifier>(true);

        if (classifier != null)
        {
            classifier.ApplySquadLayerOverride(targetLayer, includeChildren);
            return;
        }

        weapon.layer = targetLayer;
        if (!includeChildren) return;
        Transform[] children = weapon.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            if (children[i] != null) children[i].gameObject.layer = targetLayer;
        }
    }

    /// <summary>Marks a weapon as dropped by the squad so armed teammates do not swap back into it.</summary>
    public static void MarkSquadDropped(GameObject weapon)
    {
        if (weapon != null) s_squadDroppedIds.Add(weapon.GetInstanceID());
    }

    public static bool IsSquadDropped(GameObject weapon)
    {
        return weapon != null && s_squadDroppedIds.Contains(weapon.GetInstanceID());
    }

    /// <summary>True when the weapon is a free physical pickup (not held by Player/teammate, not cooling down).</summary>
    public static bool IsPickupAvailable(GameObject weapon, SquadTeammate picker, bool onlyWhenUnarmed)
    {
        if (weapon == null || !weapon.activeInHierarchy) return false;
        if (onlyWhenUnarmed && picker != null && picker.HasWeapon) return false;
        if (picker != null && weapon.transform.IsChildOf(picker.transform)) return false;

        if (s_pickupCooldownUntil.TryGetValue(weapon.GetInstanceID(), out float until) && Time.time < until) return false;

        // Armed teammates never swap back to a gun the squad just dropped; unarmed teammates may reclaim it.
        if (picker != null && picker.HasWeapon && IsSquadDropped(weapon)) return false;

        WeaponClassifier classifier = weapon.GetComponent<WeaponClassifier>();
        if (classifier == null) classifier = weapon.GetComponentInChildren<WeaponClassifier>(true);
        if (classifier == null || !classifier.isActiveAndEnabled) return false;
        if (classifier.CheckIsHeldByPlayer()) return false;
        if (weapon.transform.root != null && weapon.transform.root.CompareTag("Player")) return false;
        return true;
    }

    /// <summary>
    /// Attach the SAME physical weapon instance to the teammate. If armed and swap is allowed,
    /// the old weapon is physically dropped first (cooldown + squad-dropped flag so armed
    /// teammates do not swap back into it). No duplicate instance is ever spawned.
    /// </summary>
    public static bool TryPickupWeapon(SquadTeammate teammate, GameObject weapon, bool onlyWhenUnarmed)
    {
        if (teammate == null || teammate.IsDead) return false;
        if (!IsPickupAvailable(weapon, teammate, onlyWhenUnarmed)) return false;

        if (teammate.HasWeapon)
        {
            if (onlyWhenUnarmed) return false;
            GameObject old = DropWeapon(teammate, Vector3.up * 0.2f, false);
            if (old != null) MarkPickupCooldown(old, 6f);
        }

        Rigidbody rb = weapon.GetComponent<Rigidbody>();
        if (rb == null) rb = weapon.AddComponent<Rigidbody>();
        if (!rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
        rb.isKinematic = true;
        rb.useGravity = false;

        Collider[] cols = weapon.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++)
        {
            if (cols[i] != null) cols[i].enabled = false;
        }

        weapon.transform.SetParent(teammate.transform, false);
        weapon.transform.localPosition = new Vector3(0.32f, 0.25f, 0.42f);
        weapon.transform.localRotation = Quaternion.Euler(0f, 0f, 15f);
        WeaponClassifier.RefreshWeaponVisualState(weapon, forceHeldState: true);
        EnforceSquadWeaponLayer(weapon);
        teammate.SetHeldWeapon(weapon);
        MarkPickupCooldown(weapon, 0f);
        return true;
    }

    /// <summary>
    /// Swap-weapon handoff: drop physical weapon to ground for existing Player pickup flow.
    /// If Player is unarmed, equip the SAME instance directly (safe fallback, no duplication).
    /// </summary>
    public static bool YieldWeaponToPlayer(SquadTeammate teammate, Transform playerTransform, WeaponSwitcher playerSwitcher)
    {
        if (teammate == null || teammate.IsDead || !teammate.HasWeapon) return false;
        if (playerTransform == null) return false;

        Transform cam = Camera.main != null ? Camera.main.transform : playerTransform;
        Vector3 desired = playerTransform.position + Vector3.up * 0.4f + cam.forward * 1.1f;
        // Ground-sample the drop point; fall back to player position so the weapon never drops into void.
        Vector3 dropPos;
        if (NavMesh.SamplePosition(desired, out NavMeshHit groundHit, 4f, NavMesh.AllAreas))
        {
            dropPos = groundHit.position + Vector3.up * 0.4f;
        }
        else
        {
            dropPos = playerTransform.position + Vector3.up * 0.8f;
            Debug.LogWarning("[Squad] Drop point ngoai NavMesh; fallback ve vi tri Player de tranh roi vao void.");
        }
        Vector3 impulse = cam.forward * 1.5f + Vector3.up * 1.0f;

        GameObject dropped = DropWeapon(teammate, impulse, true, dropPos);
        if (dropped == null) return false;

        if (playerSwitcher == null) return true;
        if (playerSwitcher.IsSwitchingWeapon) return true;

        bool playerUnarmed = playerSwitcher.CurrentWeaponObject == null || !playerSwitcher.IsCurrentWeaponHeld;
        if (!playerUnarmed) return true;

        // Equip the same physical instance; if slot unavailable EquipPickedUpWeapon returns false
        // and the weapon simply stays as a ground drop for the normal E pickup flow.
        if (playerSwitcher.EquipPickedUpWeapon(dropped))
        {
            Rigidbody rb = dropped.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = true;
                rb.useGravity = false;
            }
            return true;
        }

        return true;
    }
}
