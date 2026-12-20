using UnityEngine;

/// <summary>
/// WAVE-002 Partition B helper.
/// Grenade-layer (layer 13) detection API consumed by GrenadeFleeAgent (Partition A),
/// plus test spawn helpers. Never edits GrenadeFleeAgent.cs.
/// </summary>
public class GrenadeThreatDetector : MonoBehaviour
{
    public const int GrenadeLayerIndex = 13;
    public const string GrenadeLayerName = "grenade";

    [Header("Detection")]
    [Tooltip("Layer mask for grenades. Defaults to layer 13 (grenade).")]
    public LayerMask grenadeLayerMask = 1 << GrenadeLayerIndex;

    // Shared scratch buffer, no per-call allocation.
    static readonly Collider[] s_Buffer = new Collider[64];

    // ---- Instance API (uses inspector-configured mask) ----

    public bool HasGrenadeNearby(Vector3 position, float radius)
    {
        return HasGrenadeNearby(position, radius, grenadeLayerMask);
    }

    public Transform GetNearestGrenade(Vector3 position, float radius)
    {
        return GetNearestGrenade(position, radius, grenadeLayerMask);
    }

    // ---- Static API (consumed by GrenadeFleeAgent) ----

    public static bool HasGrenadeNearby(Vector3 position, float radius, LayerMask mask)
    {
        int count = Physics.OverlapSphereNonAlloc(position, radius, s_Buffer, mask, QueryTriggerInteraction.Collide);
        return count > 0;
    }

    public static Transform GetNearestGrenade(Vector3 position, float radius, LayerMask mask)
    {
        int count = Physics.OverlapSphereNonAlloc(position, radius, s_Buffer, mask, QueryTriggerInteraction.Collide);
        Transform nearest = null;
        float bestSqr = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            Collider c = s_Buffer[i];
            if (c == null) continue;
            float sqr = (c.transform.position - position).sqrMagnitude;
            if (sqr < bestSqr)
            {
                bestSqr = sqr;
                nearest = c.transform;
            }
        }
        return nearest;
    }

    public static LayerMask DefaultGrenadeMask => 1 << GrenadeLayerIndex;

    // ---- Test spawn helpers ----

    /// <summary>Spawn a test grenade (sphere trigger) on layer 13, optionally under a parent.</summary>
    public static GameObject SpawnTestGrenade(Vector3 position, Transform parent = null)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "TestGrenade";
        go.layer = GrenadeLayerIndex;
        go.transform.position = position;
        go.transform.localScale = Vector3.one * 0.4f;
        if (parent != null) go.transform.SetParent(parent, true);

        var col = go.GetComponent<Collider>();
        if (col != null) col.isTrigger = true;

        var rb = go.GetComponent<Rigidbody>();
        if (rb == null) rb = go.AddComponent<Rigidbody>();
        rb.useGravity = false;
        rb.isKinematic = true;

        var r = go.GetComponent<Renderer>();
        if (r != null)
        {
            var mat = new Material(Shader.Find("Standard"));
            mat.color = new Color(0.15f, 0.35f, 0.1f);
            r.sharedMaterial = mat;
        }
        return go;
    }

    /// <summary>Spawn a test enemy with GrenadeFleeAgent (if compiled) + this detector.</summary>
    public static GameObject SpawnTestEnemy(Vector3 position, Transform parent = null)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        go.name = "TestEnemy";
        go.transform.position = position;
        if (parent != null) go.transform.SetParent(parent, true);

        // Partition A component: reference by type name only; never edit its file.
        var agentType = System.Type.GetType("GrenadeFleeAgent");
        if (agentType != null) go.AddComponent(agentType);
        go.AddComponent<GrenadeThreatDetector>();
        return go;
    }
}
