using UnityEngine;

/// <summary>
/// Vat pham phu kien nam trong the gioi (duoi dat / tren bang).
/// Trach nhiem duy nhat: khi duoc nhat, chuyen quyen so huu cho khau sung dang cam.
/// Tinh idempotent: neu khau sung da so huu hoac khong tuong thich -> khong lam gi, vat pham van nam nguyen do.
/// </summary>
public class AttachmentPickup : MonoBehaviour
{
    [Tooltip("Prefab phu kien duoc trao cho nguoi choi khi nhat.")]
    [SerializeField] private WeaponAttachment attachmentPrefab;

    [Tooltip("Tu huy object nay sau khi nhat thanh cong.")]
    [SerializeField] private bool destroyOnPickup = true;

    public WeaponAttachment AttachmentPrefab => attachmentPrefab;
    public bool DestroyOnPickup => destroyOnPickup;

    /// <summary>Gan prefab phu kien cho vat pham nay (dung khi spawn vat pham drop tu runtime).</summary>
    public void SetAttachmentPrefab(WeaponAttachment prefab)
    {
        attachmentPrefab = prefab;
    }

    /// <summary>Kiem tra truoc: khau sung nay co the nhat vat pham nay khong (khong side effect).</summary>
    public bool CanBePickedUpBy(WeaponAttachmentManager manager)
    {
        if (manager == null || attachmentPrefab == null) return false;

        AttachmentSlot slot = attachmentPrefab.Slot;
        if (!manager.IsSlotSupported(slot)) return false;
        if (manager.IsSlotOwned(slot)) return false;

        return true;
    }

    /// <summary>Gan phu kien vao mot khau sung cu the. Khong log, khong side effect khi that bai.</summary>
    public bool TryPickupInto(WeaponAttachmentManager manager)
    {
        if (manager == null || attachmentPrefab == null) return false;
        if (!manager.TryPickupAttachment(attachmentPrefab)) return false;

        if (destroyOnPickup)
        {
            Destroy(gameObject);
        }

        return true;
    }

    /// <summary>Nhat phu kien vao khau sung nguoi choi dang cam (tim tu WeaponSwitcher).</summary>
    public bool TryPickupByPlayer(WeaponSwitcher switcher)
    {
        if (switcher == null || attachmentPrefab == null) return false;

        GameObject current = switcher.CurrentWeaponObject;
        if (current == null) return false;

        WeaponAttachmentManager manager = current.GetComponentInChildren<WeaponAttachmentManager>(true);
        if (manager == null) return false;

        return TryPickupInto(manager);
    }

    /// <summary>
    /// Sinh mot vat pham phu kien trong the gioi (dung khi nguoi choi bam DROP trong UI).
    /// Vat pham co Rigidbody dong + Collider bat lai de roi xuong dat va nhat lai duoc.
    /// </summary>
    public static AttachmentPickup SpawnWorldPickup(WeaponAttachment prefab, Vector3 position, Quaternion rotation)
    {
        if (prefab == null) return null;

        WeaponAttachment spawned = Instantiate(prefab, position, rotation);
        spawned.name = prefab.name + "_Dropped";

        // Tra ve trang thai vat pham the gioi: collider + rigidbody hoat dong tro lai.
        Collider[] colliders = spawned.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            Collider col = colliders[i];
            if (col == null) continue;

            MeshCollider meshCol = col as MeshCollider;
            if (meshCol != null && !meshCol.convex && meshCol.sharedMesh != null)
            {
                meshCol.convex = true;
            }

            col.enabled = true;
        }

        Rigidbody[] bodies = spawned.GetComponentsInChildren<Rigidbody>(true);
        for (int i = 0; i < bodies.Length; i++)
        {
            Rigidbody body = bodies[i];
            if (body == null) continue;
            body.isKinematic = false;
            body.useGravity = true;
            body.detectCollisions = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }

        AttachmentPickup pickup = spawned.GetComponent<AttachmentPickup>();
        if (pickup == null)
        {
            pickup = spawned.gameObject.AddComponent<AttachmentPickup>();
        }
        pickup.SetAttachmentPrefab(prefab);
        pickup.enabled = true;

        return pickup;
    }
}
