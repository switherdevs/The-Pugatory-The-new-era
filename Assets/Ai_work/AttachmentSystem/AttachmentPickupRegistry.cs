using UnityEngine;

/// <summary>
/// Registry don gian: biet cach spawn pickup prefab cho moi loai phu kien.
/// Neu AttachmentDefinition co truong pickupPrefab thi dung no.
/// Neu khong thi tao generic GameObject voi AttachmentPickup + primitive renderer.
/// </summary>
public static class AttachmentPickupRegistry
{
    public static GameObject CreatePickup(AttachmentDefinition def, Vector3 worldPosition)
    {
        if (def == null) return null;

        GameObject go;

        // Dung pickupPrefab neu co (tu AttachmentDefinition mo rong sau)
        // shortcut: lam generic fallback, nang cap khi co custom prefab field
        go = new GameObject($"Pickup_{def.displayName}");
        go.transform.position = worldPosition;

        // Them Rigidbody va Collider
        Rigidbody rb = go.AddComponent<Rigidbody>();
        rb.useGravity = true;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        // Physical collider (non-trigger) for ground collision
        BoxCollider physCol = go.AddComponent<BoxCollider>();
        physCol.size = new Vector3(0.2f, 0.2f, 0.2f);
        physCol.isTrigger = false;

        // Trigger collider for pickup detection
        SphereCollider triggerCol = go.AddComponent<SphereCollider>();
        triggerCol.radius = 2.5f;
        triggerCol.isTrigger = true;

        // Visual placeholder: cube nho mau vang/xanh
        GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
        visual.transform.SetParent(go.transform);
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localScale = Vector3.one * 0.15f;
        // Xoa collider tren visual de khoi tao them collider thua
        UnityEngine.Object.Destroy(visual.GetComponent<Collider>());

        // Mau hien thi theo slot type
        Renderer rend = visual.GetComponent<Renderer>();
        if (rend != null)
        {
            Material mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            if (mat.shader.name == "Hidden/InternalErrorShader")
                mat = new Material(Shader.Find("Standard"));
            mat.color = GetColorForSlot(def.slotType);
            rend.sharedMaterial = mat;
        }

        // AttachmentPickup component
        AttachmentPickup pickup = go.AddComponent<AttachmentPickup>();
        pickup.definition = def;

        return go;
    }

    private static Color GetColorForSlot(AttachmentSlotType slot)
    {
        switch (slot)
        {
            case AttachmentSlotType.Scope:    return new Color(0.2f, 0.6f, 1f);    // xanh duong
            case AttachmentSlotType.Muzzle:   return new Color(0.9f, 0.5f, 0.1f);  // cam
            case AttachmentSlotType.Grip:     return new Color(0.3f, 0.8f, 0.4f);  // xanh la
            case AttachmentSlotType.Magazine: return new Color(0.9f, 0.9f, 0.2f);  // vang
            default: return Color.white;
        }
    }
}
