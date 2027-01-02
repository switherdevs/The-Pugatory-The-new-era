using UnityEngine;
using UnityEngine.AI;
using System;
using System.Linq;
using System.Text;
using System.Reflection;
using System.Threading.Tasks;
using System.Collections.Generic;

var sb = new StringBuilder();
Action<string> D = s => sb.AppendLine(s);
Func<object, string, object> GetF = (o, n) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o);
Action<object, string, object> SetF = (o, n, v) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(o, v);

var plGO = GameObject.FindGameObjectWithTag("Player");
Transform pl = plGO.transform;
CharacterController pcc = plGO.GetComponent<CharacterController>();
Vector3 savedPos = pl.position;

var unreg = new List<SquadTeammate>();
foreach (var m in UnityEngine.Object.FindObjectsByType<SquadTeammate>(FindObjectsInactive.Include, FindObjectsSortMode.None))
{
    if (m == null || m.IsDead) continue;
    SquadManager.Unregister(m);
    m.enabled = false;
    unreg.Add(m);
}

Func<Vector3, float> FloorY = spot =>
{
    RaycastHit[] hits = Physics.RaycastAll(spot + Vector3.up * 3f, Vector3.down, 12f, ~0, QueryTriggerInteraction.Ignore);
    float best = spot.y; bool found = false;
    foreach (var h in hits)
    {
        if (h.collider == null) continue;
        if (h.collider.transform.root == pl.root) continue;
        if (h.collider.GetComponentInParent<EnemyAI>() != null) continue;
        if (h.collider.GetComponentInParent<SquadTeammate>() != null) continue;
        if (!found || h.point.y > best) { best = h.point.y; found = true; }
    }
    return best;
};
Action<Vector3> PlacePlayer = spot =>
{
    float fy = FloorY(spot);
    pl.position = new Vector3(spot.x, fy + pcc.height * 0.5f + 0.05f, spot.z);
    Physics.SyncTransforms();
};
Func<NavMeshAgent, Vector3, float, bool> HardPlace = (ag, center, radius) =>
{
    if (ag == null || !ag.enabled) return false;
    var rb = ag.GetComponent<Rigidbody>();
    var savedInterp = rb != null ? rb.interpolation : RigidbodyInterpolation.None;
    for (int i = 0; i < 24; i++)
    {
        Vector3 dir = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
        NavMeshHit nh;
        if (!NavMesh.SamplePosition(center + dir * radius, out nh, Mathf.Max(4f, radius * 1.5f), NavMesh.AllAreas)) continue;
        if (rb != null) rb.interpolation = RigidbodyInterpolation.None;
        ag.enabled = false;
        ag.transform.position = nh.position;
        ag.enabled = true;
        ag.updatePosition = true;
        if (ag.isOnNavMesh) { ag.ResetPath(); ag.velocity = Vector3.zero; ag.isStopped = true; }
        Physics.SyncTransforms();
        if (rb != null) rb.interpolation = savedInterp;
        if (ag.isOnNavMesh && Vector3.Distance(ag.transform.position, center) <= radius + 2f) return true;
    }
    return false;
};

var live = UnityEngine.Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None)
    .Where(e => e != null && e.gameObject.activeInHierarchy && !e.IsDead).ToArray();
var eMelee = live.FirstOrDefault(e => e.GetComponent<EnemyMeleeAttack>() != null && e.GetComponent<EnemyRangedAttack>() == null);
D("melee=" + eMelee.name);

var walls = new List<GameObject>();
EnemyGrappleController gc = null;
try
{
    Vector3 pocket = new Vector3(-3.24f, 0.48f, 24f);
    float wallTop = pocket.y + 2.5f;
    Action<Vector3, Vector3> Wall = (pos, size) =>
    {
        var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
        w.name = "ProbePocketWall";
        w.transform.position = pos;
        w.transform.localScale = size;
        walls.Add(w);
    };
    Wall(new Vector3(pocket.x + 2.6f, wallTop, pocket.z), new Vector3(0.5f, 4f, 6.5f));
    Wall(new Vector3(pocket.x - 2.6f, wallTop, pocket.z), new Vector3(0.5f, 4f, 6.5f));
    Wall(new Vector3(pocket.x, wallTop, pocket.z + 2.6f), new Vector3(6.5f, 4f, 0.5f));
    Wall(new Vector3(pocket.x, wallTop, pocket.z - 2.6f), new Vector3(6.5f, 4f, 0.5f));
    PlacePlayer(new Vector3(pocket.x, 0.48f, pocket.z - 3f));
    await Task.Delay(150);
    SetF(eMelee, "lockStateFromInspector", true);
    SetF(eMelee, "enableRandomPatrol", false);
    SetF(eMelee, "stateOverrideUntil", 0f);
    SetF(eMelee, "state", EnemyState.Idle);
    HardPlace(eMelee.GetComponent<NavMeshAgent>(), pocket, 0.6f);
    gc = eMelee.GetComponent<EnemyGrappleController>();
    await Task.Delay(200);
    // Force a live grapple so the ambusher stands next to the player like in E2E.6.
    bool began = gc.BeginGrapple(pl);
    D("began=" + began + " meleePos=" + eMelee.transform.position.ToString("F1")
        + " player=" + pl.position.ToString("F2"));
    await Task.Delay(150);
    D("playerAfter=" + pl.position.ToString("F2") + " dist=" + Vector3.Distance(eMelee.transform.position, pl.position).ToString("F2"));

    int losMask = ~0;
    losMask &= ~(1 << pl.gameObject.layer);
    int enemyLayerBit = LayerMask.NameToLayer("Enemy");
    if (enemyLayerBit >= 0) losMask &= ~(1 << enemyLayerBit);
    int allyLayerBit = LayerMask.NameToLayer("Ally");
    if (allyLayerBit >= 0) losMask &= ~(1 << allyLayerBit);
    for (int i = 0; i < 8; i++)
    {
        Vector3 dir = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward;
        Vector3 cand = pl.position + dir * 12f;
        NavMeshHit nh;
        bool navOk = NavMesh.SamplePosition(cand, out nh, 3f, NavMesh.AllAreas);
        Vector3 basePos = navOk ? nh.position : cand;
        Vector3 eye = basePos + Vector3.up * 1.6f;
        Vector3 tgt = pl.position + Vector3.up * 0.8f;
        RaycastHit[] hs = Physics.RaycastAll(eye, (tgt - eye).normalized, Vector3.Distance(eye, tgt), losMask, QueryTriggerInteraction.Ignore);
        var names = new List<string>();
        foreach (var h in hs)
        {
            if (h.collider == null) continue;
            names.Add(h.collider.name + "(L" + h.collider.gameObject.layer + ",d" + h.distance.ToString("F1") + ")");
        }
        D("dir" + (i * 45) + " nav=" + navOk + " pos=" + basePos.ToString("F1")
            + " blockers=" + (names.Count == 0 ? "NONE" : string.Join(",", names.ToArray())));
    }
}
finally
{
    if (gc != null && gc.IsGrappling) gc.EndGrapple(false);
    foreach (var w in walls) if (w != null) UnityEngine.Object.Destroy(w);
    if (eMelee != null)
    {
        var s = eMelee.GetComponent<EnemyStealthSensor>();
        if (s != null) s.DebugApplyTier(StealthTier.None);
        SetF(eMelee, "lockStateFromInspector", false);
        SetF(eMelee, "stateOverrideUntil", 0f);
    }
    foreach (var m in unreg) { if (m != null) { SquadManager.Register(m); m.enabled = true; } }
    pl.position = savedPos;
    Physics.SyncTransforms();
}
return sb.ToString();
