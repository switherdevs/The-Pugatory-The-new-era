using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

// Probe 19: isolate the NavMeshAgent commit rule.
// probe_drag7: body carried 13m, `agent.nextPosition = point` read back the STALE (5.31,-145.40)
//   (internal next was 10.8m from the target) -> body snapped back at release.
// probe_agent2: same code, internal next 9.9m from target -> commit WORKED (dAnchor=0.00).
// Hypothesis: the nextPosition setter clamps/ignores targets beyond some distance from the
// agent's internal position. Part 1 sweeps the distance; Part 2 compares commit strategies
// at the failing distance.

var sb = new StringBuilder();
Action<string> Log = s => sb.AppendLine(s);
Func<object, string, object> GetF = (o, n) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o);
Action<object, string, object> SetF = (o, n, v) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(o, v);

var savedLock = Cursor.lockState; var savedVis = Cursor.visible;
float savedTimeScale = Time.timeScale;
Time.timeScale = 1f;

var medic = GameObject.Find("Enemy_Medic_1").GetComponent<EnemyAI>();
var medicCtrl = medic.GetComponent<EnemyMedicController>();
var rescue = UnityEngine.Object.FindFirstObjectByType<EnemyCrippledRescueController>();
bool rescueWasEnabled = rescue != null && rescue.enabled;
if (rescue != null) rescue.enabled = false;

var allScene = UnityEngine.Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None)
    .Where(e => e != null && e.gameObject.scene.IsValid()).ToArray();
foreach (var e in allScene)
{
    if (e == null) continue;
    e.RescueTick = null;
    e.RescueBusy = false;
    if (e.BodyStatus != null && e.BodyStatus.DangBiGayChan) e.BodyStatus.KhoiPhucGayChan();
    if (!e.enabled && !e.IsDead) e.enabled = true;
}
var savedMates = new List<SquadTeammate>();
foreach (var m in UnityEngine.Object.FindObjectsByType<SquadTeammate>(FindObjectsInactive.Include, FindObjectsSortMode.None))
{
    if (m != null && m.enabled) { m.enabled = false; savedMates.Add(m); }
}
var savedClimb = new List<EnemyWallClimber>();
var savedHeal = new List<EnemyHealRetreatController>();
foreach (var e in allScene)
{
    var wc = e.GetComponent<EnemyWallClimber>();
    if (wc != null && wc.enabled) { wc.enabled = false; savedClimb.Add(wc); }
    var hr = e.GetComponent<EnemyHealRetreatController>();
    if (hr != null && hr.enabled) { hr.enabled = false; savedHeal.Add(hr); }
}
await Task.Delay(200);

var all = EnemyAI.AllEnemies.ToArray();
var player = GameObject.FindGameObjectWithTag("Player");
var savedPlayerPos = player.transform.position;
var playerHealth = player.GetComponent<HealthSystem>();
float origInvuln = (float)GetF(playerHealth, "thoiGianBatTuSauTrungDon");
SetF(playerHealth, "mauHienTai", playerHealth.MauToiDa);
SetF(playerHealth, "thoiGianBatTuSauTrungDon", 99999f);
Time.timeScale = 1f;

var victim = all.First(e => e != null && e.enabled && !e.IsMedic && !e.IsCrippled && !e.IsDead && e.name.StartsWith("Enemy_TamXa"));
var vAgent = victim.GetComponent<NavMeshAgent>();
Vector3 home = victim.transform.position;

// Reset the agent's internal position to `p` (disable -> move transform -> enable).
Func<Vector3, Task> SyncTo = async p =>
{
    vAgent.enabled = false;
    victim.transform.position = p;
    await Task.Yield();
    vAgent.enabled = true;
    vAgent.updatePosition = true;
    vAgent.updateRotation = true;
    if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
    await Task.Yield();
};

try
{
    medicCtrl.enabled = false;
    medic.enabled = false;
    victim.enabled = false;
    await SyncTo(home);
    Log("victim=" + victim.name + " home=" + home.ToString("F2")
        + " onNav=" + vAgent.isOnNavMesh + " next=" + vAgent.nextPosition.ToString("F2")
        + " speed=" + vAgent.speed.ToString("F2") + " radius=" + vAgent.radius.ToString("F2")
        + " dt=" + Time.deltaTime.ToString("F4"));

    // ---------- Part 1: distance sweep of `nextPosition = target` ----------
    Log("--- Part 1: nextPosition setter sweep (updatePosition=false, transform carried to target) ---");
    Vector3 dir = Vector3.forward;
    foreach (float d in new[] { 1f, 3f, 5f, 8f, 9f, 10f, 11f, 12f, 15f })
    {
        await SyncTo(home);
        Vector3 target = home + dir * d;
        NavMeshHit th;
        if (NavMesh.SamplePosition(target, out th, 4f, NavMesh.AllAreas)) target = th.position;
        float actual = Vector3.Distance(home, target);

        vAgent.updatePosition = false;
        vAgent.updateRotation = false;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        // Carry the transform away (the drag does this over many frames).
        victim.transform.position = target;
        await Task.Yield();
        Vector3 nextBefore = vAgent.nextPosition;
        vAgent.nextPosition = target;
        Vector3 nextAfter = vAgent.nextPosition;
        float err = Vector3.Distance(nextAfter, target);
        Log("  d=" + actual.ToString("F2") + " nextBefore=" + nextBefore.ToString("F2")
            + " nextAfter=" + nextAfter.ToString("F2") + " err=" + err.ToString("F2")
            + " errFromInternal=" + Vector3.Distance(nextBefore, nextAfter).ToString("F2"));
        // Now hand control back and see where the body ends up.
        vAgent.updatePosition = true;
        vAgent.updateRotation = true;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        await Task.Yield();
        float dev1 = Vector3.Distance(victim.transform.position, target);
        for (int f = 0; f < 5; f++) await Task.Yield();
        float dev5 = Vector3.Distance(victim.transform.position, target);
        Log("      after updatePosition=true: dev1=" + dev1.ToString("F2") + " dev5=" + dev5.ToString("F2")
            + " pos=" + victim.transform.position.ToString("F2"));
    }

    // ---------- Part 2: strategy comparison at the failing distance (12 m) ----------
    Log("--- Part 2: commit strategies at d=12 (updatePosition=false, body carried 12m) ---");
    Func<string, Func<Vector3, Task>, Task> RunStrategy = async (name, commit) =>
    {
        await SyncTo(home);
        Vector3 target = home + dir * 12f;
        NavMeshHit th;
        if (NavMesh.SamplePosition(target, out th, 4f, NavMesh.AllAreas)) target = th.position;

        vAgent.updatePosition = false;
        vAgent.updateRotation = false;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        // Emulate the drag: carry the body in small steps toward the target.
        Vector3 start = home;
        for (int i = 1; i <= 30; i++)
        {
            victim.transform.position = Vector3.Lerp(start, target, i / 30f);
            await Task.Yield();
        }
        Vector3 carried = victim.transform.position;
        Vector3 nextBefore = vAgent.nextPosition;

        await commit(target);
        Vector3 nextImm = vAgent.nextPosition;
        string imm = "imm[next=" + nextImm.ToString("F2") + " pos=" + victim.transform.position.ToString("F2")
            + " upd=" + vAgent.updatePosition + " onNav=" + vAgent.isOnNavMesh + " en=" + vAgent.enabled + "]";
        float maxDev = 0f, endDev = 0f;
        for (int f = 1; f <= 25; f++)
        {
            await Task.Yield();
            float dev = Vector3.Distance(victim.transform.position, target);
            if (dev > maxDev) maxDev = dev;
            endDev = dev;
        }
        Log("  [" + name + "]");
        Log("    carried=" + carried.ToString("F2") + " target=" + target.ToString("F2")
            + " nextBefore=" + nextBefore.ToString("F2") + " gapInternal=" + Vector3.Distance(nextBefore, target).ToString("F2"));
        Log("    " + imm);
        Log("    RESULT endDev=" + endDev.ToString("F2") + " maxDev=" + maxDev.ToString("F2")
            + " HOLDS=" + (endDev < 0.35f) + " nextEnd=" + vAgent.nextPosition.ToString("F2")
            + " posEnd=" + victim.transform.position.ToString("F2"));
    };

    await RunStrategy("A nextPosition=target then updatePosition=true", async p =>
    {
        vAgent.nextPosition = p;
        vAgent.updatePosition = true;
        vAgent.updateRotation = true;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        await Task.Yield();
    });

    await RunStrategy("B Warp(target) then updatePosition=true", async p =>
    {
        bool w = vAgent.Warp(p);
        Log("    Warp=" + w);
        vAgent.updatePosition = true;
        vAgent.updateRotation = true;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        await Task.Yield();
    });

    await RunStrategy("C disable, transform, enable", async p =>
    {
        vAgent.enabled = false;
        victim.transform.position = p;
        for (int k = 0; k < 3; k++) await Task.Yield();
        vAgent.enabled = true;
        vAgent.updatePosition = true;
        vAgent.updateRotation = true;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        await Task.Yield();
    });

    await RunStrategy("D disable, transform, enable, nextPosition=target", async p =>
    {
        vAgent.enabled = false;
        victim.transform.position = p;
        for (int k = 0; k < 3; k++) await Task.Yield();
        vAgent.enabled = true;
        vAgent.nextPosition = p;
        vAgent.updatePosition = true;
        vAgent.updateRotation = true;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        await Task.Yield();
    });

    await RunStrategy("E step nextPosition in 2m increments, then updatePosition=true", async p =>
    {
        Vector3 from = vAgent.nextPosition;
        float total = Vector3.Distance(from, p);
        int steps = Mathf.Max(1, Mathf.CeilToInt(total / 2f));
        for (int i = 1; i <= steps; i++)
        {
            Vector3 q = Vector3.Lerp(from, p, i / (float)steps);
            NavMeshHit qh;
            if (NavMesh.SamplePosition(q, out qh, 2f, NavMesh.AllAreas)) q = qh.position;
            vAgent.nextPosition = q;
            await Task.Yield();
        }
        vAgent.nextPosition = p;
        vAgent.updatePosition = true;
        vAgent.updateRotation = true;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        await Task.Yield();
    });

    await RunStrategy("F keep updatePosition=false, transform=target (park)", async p =>
    {
        victim.transform.position = p;
        await Task.Yield();
    });
}
catch (Exception ex)
{
    Log("EXCEPTION " + ex);
}
finally
{
    try { if (rescue != null) rescue.enabled = rescueWasEnabled; } catch { }
    try { foreach (var e in allScene) { if (e == null) continue; e.RescueTick = null; e.RescueBusy = false; if (e.BodyStatus != null && e.BodyStatus.DangBiGayChan) e.BodyStatus.KhoiPhucGayChan(); if (!e.enabled && !e.IsDead) e.enabled = true; var a = e.GetComponent<NavMeshAgent>(); if (a != null) { a.enabled = true; a.updatePosition = true; a.updateRotation = true; } } } catch { }
    try { if (victim != null) victim.enabled = true; } catch { }
    try { foreach (var m in savedMates) if (m != null) m.enabled = true; } catch { }
    try { foreach (var c in savedClimb) if (c != null) c.enabled = true; } catch { }
    try { foreach (var h in savedHeal) if (h != null) h.enabled = true; } catch { }
    Cursor.lockState = savedLock;
    Cursor.visible = savedVis;
    Time.timeScale = savedTimeScale > 0f ? savedTimeScale : 1f;
    if (player != null) player.transform.position = savedPlayerPos;
    try { if (playerHealth != null) SetF(playerHealth, "thoiGianBatTuSauTrungDon", origInvuln); } catch { }
    sb.AppendLine("RESTORED");
}

System.IO.File.WriteAllText("Docs/EnemyUpgrade_Verify/probe_commit.log", sb.ToString());
return sb.ToString();
