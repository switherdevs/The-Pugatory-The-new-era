using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.AI;

// Probe 4: clean isolation. The rescue coordinator MUST be disabled or it re-locks the victim
// every frame (that contaminated probe 3: updPos was forced back to false).
var rescueCtrl = UnityEngine.Object.FindFirstObjectByType<EnemyCrippledRescueController>();
bool rescueWasEnabled = rescueCtrl != null && rescueCtrl.enabled;
if (rescueCtrl != null) rescueCtrl.enabled = false;
foreach (var a in EnemyAI.AllEnemies)
{
    if (a == null) continue;
    a.RescueTick = null;
    a.RescueBusy = false;
}
await Task.Delay(200);

var all = EnemyAI.AllEnemies.ToArray();
var e = all.FirstOrDefault(x => x != null && x.name.StartsWith("Enemy_TamXa"));
if (e == null) { Debug.Log("[PW4] no Enemy_TamXa"); if (rescueCtrl != null) rescueCtrl.enabled = rescueWasEnabled; return; }
var ag = e.GetComponent<NavMeshAgent>();
var bs = e.BodyStatus;

bs.KhoiPhucGayChan();
bs.ApDungGayChan();
await Task.Delay(120);

Vector3 origin = e.transform.position;
Debug.Log("[PW4] origin=" + origin.ToString("F2") + " updPos=" + ag.updatePosition
    + " stop=" + ag.isStopped + " hasPath=" + ag.hasPath + " onNav=" + ag.isOnNavMesh);

System.Func<float, Vector3> spot = (dist) =>
{
    Vector3 raw = origin + e.transform.forward * dist;
    NavMeshHit h;
    return NavMesh.SamplePosition(raw, out h, 10f, NavMesh.AllAreas) ? h.position : raw;
};

System.Func<string, Task> watch = async (label) =>
{
    for (int i = 0; i < 12; i++)
    {
        await Task.Delay(30);
        if (i == 0 || i == 3 || i == 8 || i == 11)
        {
            Debug.Log("[PW4] " + label + " f" + i
                + " pos=" + e.transform.position.ToString("F2")
                + " next=" + ag.nextPosition.ToString("F2")
                + " updPos=" + ag.updatePosition
                + " stop=" + ag.isStopped + " hasPath=" + ag.hasPath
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
    await Task.Delay(150);
};

// ---- A: current ReleaseVictim shape. updatePosition=false for the whole drag, per-frame
// transform writes, then warp + transform write + enable at release.
{
    Vector3 t = spot(9f);
    ag.updatePosition = false;
    ag.updateRotation = false;
    Vector3 cur = e.transform.position;
    float t0 = Time.realtimeSinceStartup;
    while (Time.realtimeSinceStartup - t0 < 1.2f)
    {
        cur = Vector3.MoveTowards(cur, t, 9f * Time.deltaTime);
        e.transform.position = cur;
        await Task.Delay(16);
    }
    Vector3 end = e.transform.position;
    bool w = ag.Warp(end);
    e.transform.position = end;
    if (ag.isOnNavMesh) { ag.ResetPath(); ag.isStopped = true; }
    ag.updatePosition = true;
    ag.updateRotation = true;
    Debug.Log("[PW4] A dragEnd=" + end.ToString("F2") + " target=" + t.ToString("F2")
        + " warp=" + w + " next=" + ag.nextPosition.ToString("F2"));
    await watch("A");
    await resetToOrigin();
}

// ---- B: keep updatePosition TRUE for the whole drag, Warp per frame, release = stop only.
{
    Vector3 t = spot(9f);
    Vector3 cur = e.transform.position;
    float t0 = Time.realtimeSinceStartup;
    while (Time.realtimeSinceStartup - t0 < 1.2f)
    {
        if (ag.isOnNavMesh) { ag.ResetPath(); ag.isStopped = true; }
        cur = Vector3.MoveTowards(cur, t, 9f * Time.deltaTime);
        ag.Warp(cur);
        await Task.Delay(16);
    }
    Vector3 end = e.transform.position;
    if (ag.isOnNavMesh) { ag.ResetPath(); ag.isStopped = true; }
    Debug.Log("[PW4] B dragEnd=" + end.ToString("F2") + " target=" + t.ToString("F2")
        + " next=" + ag.nextPosition.ToString("F2") + " updPos=" + ag.updatePosition);
    await watch("B");
    await resetToOrigin();
}

// ---- C: updatePosition=false, Warp per frame (no transform writes), enable at release.
{
    Vector3 t = spot(9f);
    ag.updatePosition = false;
    ag.updateRotation = false;
    Vector3 cur = e.transform.position;
    float t0 = Time.realtimeSinceStartup;
    while (Time.realtimeSinceStartup - t0 < 1.2f)
    {
        cur = Vector3.MoveTowards(cur, t, 9f * Time.deltaTime);
        ag.Warp(cur);
        await Task.Delay(16);
    }
    Vector3 end = e.transform.position;
    ag.updatePosition = true;
    ag.updateRotation = true;
    if (ag.isOnNavMesh) { ag.ResetPath(); ag.isStopped = true; }
    Debug.Log("[PW4] C dragEnd=" + end.ToString("F2") + " target=" + t.ToString("F2")
        + " next=" + ag.nextPosition.ToString("F2"));
    await watch("C");
    await resetToOrigin();
}

bs.KhoiPhucGayChan();
if (rescueCtrl != null) rescueCtrl.enabled = rescueWasEnabled;
Debug.Log("[PW4] done");
