using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Gan vao pickup prefab cua phu kien nam duoi dat.
/// Dung lai he thong pickup cua WeaponSwitcher (Player di vao, nhat E).
/// WeaponSwitcher se nhan ra qua Collider + ResolvePickupWeaponObject.
/// 
/// De tuong thich, component nay them AttachmentPickup vo Root Object.
/// WeaponSwitcher khong biet ve attachment pickup.
/// Ta ghi de bang cach them Collider Trigger + script tu xu ly.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class AttachmentPickup : MonoBehaviour
{
    [Header("Dinh nghia phu kien nay la gi")]
    [SerializeField] public AttachmentDefinition definition;

    [Header("Ban kinh nhat (met)")]
    [SerializeField] private float pickupRadius = 2.5f;

    [Header("Phim nhat (mac dinh E - khop voi WeaponSwitcher, New Input System)")]
    [SerializeField] private InputActionReference pickupAction;

    private bool playerInRange = false;
    private Transform playerTransform;

    private InputAction runtimePickupAction;

    private void Awake()
    {
        // Ensure physical collider (non-trigger) for ground collision so it doesn't fall through
        BoxCollider physCol = null;
        foreach (var bc in GetComponents<BoxCollider>())
        {
            if (!bc.isTrigger) { physCol = bc; break; }
        }
        if (physCol == null)
        {
            physCol = GetComponent<BoxCollider>();
        }
        if (physCol == null)
        {
            physCol = gameObject.AddComponent<BoxCollider>();
            physCol.size = new Vector3(0.2f, 0.2f, 0.2f);
        }
        physCol.isTrigger = false;

        // Ensure trigger sphere collider for pickup detection radius
        SphereCollider triggerCol = null;
        foreach (var sc in GetComponents<SphereCollider>())
        {
            if (sc.isTrigger) { triggerCol = sc; break; }
        }
        if (triggerCol == null)
        {
            triggerCol = gameObject.AddComponent<SphereCollider>();
            triggerCol.radius = pickupRadius;
        }
        triggerCol.isTrigger = true;

        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb == null) rb = gameObject.AddComponent<Rigidbody>();
        rb.useGravity = true;
        rb.isKinematic = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        // Tao runtime InputAction neu chua co asset reference (New Input System, khong dung legacy Input)
        if (pickupAction == null || pickupAction.action == null)
        {
            runtimePickupAction = new InputAction("AttachmentPickup", InputActionType.Button, "<Keyboard>/e");
            runtimePickupAction.Enable();
        }
    }

    private void OnDestroy()
    {
        runtimePickupAction?.Dispose();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.GetComponentInParent<WeaponSwitcher>() != null ||
            other.GetComponentInParent<CharacterController>() != null)
        {
            playerInRange = true;
            playerTransform = other.transform.root;
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.GetComponentInParent<WeaponSwitcher>() != null ||
            other.GetComponentInParent<CharacterController>() != null)
        {
            playerInRange = false;
            playerTransform = null;
        }
    }

    private void Update()
    {
        if (!playerInRange || definition == null) return;

        // Kiem tra phim nhat (New Input System. Khong dung Input.GetKeyDown - legacy API)
        bool pressed = false;
        if (pickupAction != null && pickupAction.action != null)
            pressed = pickupAction.action.WasPressedThisFrame();
        else if (runtimePickupAction != null)
            pressed = runtimePickupAction.WasPressedThisFrame();

        if (pressed)
        {
            TryPickup();
        }
    }

    private void TryPickup()
    {
        AttachmentInventory inv = AttachmentInventory.Instance;
        if (inv == null)
        {
            // Auto-create neu chua co
            var go = new GameObject("AttachmentInventory");
            inv = go.AddComponent<AttachmentInventory>();
        }

        if (!inv.CanAdd())
        {
            Debug.Log("[AttachmentPickup] Inventory day, khong the nhat them.");
            return;
        }

        inv.AddAttachment(definition);
        Debug.Log($"[AttachmentPickup] Da nhat: {definition.displayName}");
        Destroy(gameObject);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.3f, 0.9f, 0.3f, 0.3f);
        Gizmos.DrawSphere(transform.position, pickupRadius);
    }
}
