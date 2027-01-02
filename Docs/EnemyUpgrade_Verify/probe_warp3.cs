using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.AI;

// Probe 3: reproduce the REAL drag lifecycle - updatePosition=false held for ~1.5s while the
// transform is advanced in small steps (exactly what MoveVictimToward does) - then run the
// release variants and watch 10 frames. Probe 2 held updatePosition=false for 0 frames and
// every variant stuck, so the long-held case must be the one that reverts.

var all = EnemyAI.AllEnemies.ToArray();
var e = all.FirstOrDefault(x => x != null && x.name.StartsWith("Enemy_TamXa"));
if (e == null) { Debug.Log("[PW3] no Enemy_TamXa"); return; }
var ag = e.GetComponent<NavMeshAgent>();
var bs = e.BodyStatus;

bs.KhoiPhucGayChan();
bs.ApDungGayChan();

Vector3 origin = e.transform.position;

System.Func<float, Vector3> spot = (dist) =>
{
    Vector3 raw = origin + e.transform.forward * dist;
    NavMeshHit h;
    return NavMesh.SamplePosition(raw, out h, 10f, NavMesh.AllAreas) ? h.position : raw;
};

// Drive a realistic drag: updatePosition=false, advance transform 0.15m/frame for 1.5s.
System.Func<Vector3, Task<Vector3>> doDrag = async (target) =>
{
    ag.updatePosition = false;
    ag.updateRotation = false;
    Vector3 cur = e.transform.position;
    float t0 = Time.realtimeSinceStartup;
    while (Time.realtimeSinceStartup - t0 < 1.5f)
    {
        cur = Vector3.MoveTowards(cur, target, 9f * Time.deltaTime);
        e.transform.position = cur;
        await Task.Delay(16);
    }
    return e.transform.position;
};

System.Func<string, Task> watch = async (label) =>
{
    for (int i = 0; i < 10; i++)
    {
        await Task.Delay(30);
        if (i == 0 || i == 4 || i == 9)
        {
            Debug.Log("[PW3] " + label + " f" + i
                + " pos=" + e.transform.position.ToString("F2")
                + " next=" + ag.nextPosition.ToString("F2")
                + " updPos=" + ag.updatePosition
                + " stop=" + ag.isStopped + " hasPath=" + ag.hasPath
                + " spd=" + ag.speed.ToString("F2")
                + " vel=" + ag.velocity.magnitude.ToString("F2"));
        }
    }
};

System.Func<Task> resetToOrigin = async () =>
{
    ag.updatePosition = false;
    ag.Warp(origin);
    e.transform.position = origin;
    ag.updatePosition = true;
    ag.updateRotation = true;
    await Task.Delay(120);
};

// ---- S1: current ReleaseVictim order (warp+transform while updPos=false, then enable)
{
    Vector3 t = spot(9f);
    Vector3 end = await doDrag(t);
    Debug.Log("[PW3] S1 dragEnd=" + end.ToString("F2") + " target=" + t.ToString("F2")
        + " next=" + ag.nextPosition.ToString("F2"));
    bool w = ag.Warp(end);
    e.transform.position = end;
    if (ag.isOnNavMesh) { ag.ResetPath(); ag.isStopped = true; }
    ag.updatePosition = true;
    ag.updateRotation = true;
    await watch("S1");
    await resetToOrigin();
}

// ---- S2: enable first, THEN warp + ResetPath + isStopped (warp under updPos=true)
{
    Vector3 t = spot(9f);
    Vector3 end = await doDrag(t);
    ag.updatePosition = true;
    ag.updateRotation = true;
    if (ag.isOnNavMesh) { ag.ResetPath(); ag.isStopped = true; }
    bool w = ag.Warp(end);
    Debug.Log("[PW3] S2 dragEnd=" + end.ToString("F2") + " warp=" + w
        + " next=" + ag.nextPosition.ToString("F2"));
    await watch("S2");
    await resetToOrigin();
}

// ---- S3: per-frame Warp while updPos stays TRUE the whole drag (never disable updatePosition)
{
    Vector3 t = spot(9f);
    Vector3 cur = e.transform.position;
    float t0 = Time.realtimeSinceStartup;
    while (Time.realtimeSinceStartup - t0 < 1.5f)
    {
        cur = Vector3.MoveTowards(cur, t, 9f * Time.deltaTime);
        if (ag.isOnNavMesh) { ag.ResetPath(); ag.isStopped = true; }
        ag.Warp(cur);
        await Task.Delay(16);
    }
    Debug.Log("[PW3] S3 dragEnd=" + e.transform.position.ToString("F2") + " target=" + t.ToString("F2")
        + " next=" + ag.nextPosition.ToString("F2") + " updPos=" + ag.updatePosition);
    await watch("S3");
    await resetToOrigin();
}

Debug.Log("[PW3] done");
