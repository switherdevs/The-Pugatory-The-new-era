using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.AI;

// Probe 2: mirror ReleaseVictim's exact sequence variants to find which one keeps the warp.
var all = EnemyAI.AllEnemies.ToArray();
var e = all.FirstOrDefault(x => x != null && x.name.StartsWith("Enemy_TamXa"));
if (e == null) { Debug.Log("[PW2] no Enemy_TamXa"); return; }
var ag = e.GetComponent<NavMeshAgent>();
var bs = e.BodyStatus;
bs.KhoiPhucGayChan();
bs.ApDungGayChan();

Vector3 origin = e.transform.position;

// helper: sample a point N metres away on the mesh
System.Func<float, Vector3> spot = (dist) =>
{
    Vector3 raw = origin + e.transform.forward * dist;
    NavMeshHit h;
    return NavMesh.SamplePosition(raw, out h, 8f, NavMesh.AllAreas) ? h.position : raw;
};

// ---- Variant 1: exact ReleaseVictim order (warp, then transform write, then enable)
{
    Vector3 t = spot(9f);
    ag.updatePosition = false;
    ag.updateRotation = false;
    bool w = ag.Warp(t);
    e.transform.position = t;
    if (ag.isOnNavMesh) { ag.ResetPath(); ag.isStopped = true; }
    ag.updatePosition = true;
    ag.updateRotation = true;
    await Task.Delay(120);
    Debug.Log("[PW2] V1 release-order warp=" + w + " target=" + t.ToString("F2")
        + " after=" + e.transform.position.ToString("F2")
        + " next=" + ag.nextPosition.ToString("F2"));
    // restore for next variant
    ag.updatePosition = false;
    ag.Warp(origin);
    e.transform.position = origin;
    ag.updatePosition = true;
    await Task.Delay(80);
}

// ---- Variant 2: warp only, no manual transform write, then enable
{
    Vector3 t = spot(9f);
    ag.updatePosition = false;
    ag.updateRotation = false;
    bool w = ag.Warp(t);
    if (ag.isOnNavMesh) { ag.ResetPath(); ag.isStopped = true; }
    ag.updatePosition = true;
    ag.updateRotation = true;
    await Task.Delay(120);
    Debug.Log("[PW2] V2 warp-only warp=" + w + " target=" + t.ToString("F2")
        + " after=" + e.transform.position.ToString("F2")
        + " next=" + ag.nextPosition.ToString("F2"));
    ag.updatePosition = false;
    ag.Warp(origin);
    e.transform.position = origin;
    ag.updatePosition = true;
    await Task.Delay(80);
}

// ---- Variant 3: transform write, then warp, then enable (AnchorVictimOnNavMesh order)
{
    Vector3 t = spot(9f);
    ag.updatePosition = false;
    ag.updateRotation = false;
    e.transform.position = t;
    bool w = ag.Warp(t);
    if (ag.isOnNavMesh) { ag.ResetPath(); ag.isStopped = true; }
    ag.updatePosition = true;
    await Task.Delay(120);
    Debug.Log("[PW2] V3 anchor-order warp=" + w + " target=" + t.ToString("F2")
        + " after=" + e.transform.position.ToString("F2")
        + " next=" + ag.nextPosition.ToString("F2"));
    ag.updatePosition = false;
    ag.Warp(origin);
    e.transform.position = origin;
    ag.updatePosition = true;
    await Task.Delay(80);
}

// ---- Variant 4: enable updatePosition BEFORE the warp
{
    Vector3 t = spot(9f);
    ag.updatePosition = false;
    ag.updateRotation = false;
    ag.updatePosition = true;
    ag.updateRotation = true;
    bool w = ag.Warp(t);
    if (ag.isOnNavMesh) { ag.ResetPath(); ag.isStopped = true; }
    await Task.Delay(120);
    Debug.Log("[PW2] V4 enable-then-warp warp=" + w + " target=" + t.ToString("F2")
        + " after=" + e.transform.position.ToString("F2")
        + " next=" + ag.nextPosition.ToString("F2"));
}

Debug.Log("[PW2] done");
