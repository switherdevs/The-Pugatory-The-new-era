using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

// Probe 20: settle the NavMeshAgent resync rule.
// Evidence so far:
//   - probe 12 C4 / probe 18 H / probe 19 F: keeping updatePosition=false holds the body at ANY
//     carried position (dev=0.00 indefinitely, even 12m from the agent's internal position).
//   - probe 19 Part 1: `nextPosition = p` reads back p (err=0.00) yet handing control back
//     (updatePosition=true) sometimes snaps the body to a stale internal point (d=3, d=9).
//   - probe 19 C/D/E: disable agent -> move transform -> enable agent held (maxDev=0.00) BUT used
//     awaits between disable and enable.
// Here we test the SYNCHRONOUS variants we can actually run from ReleaseVictim (no awaits),
// plus the Warp ordering question, after a 12m carry with updatePosition=false.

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
    if (m != null && m.enabled) { m.enabled = false; savedMates.Add(m); }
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
Vector3 target = home + Vector3.forward * 12f;
NavMeshHit th;
if (NavMesh.SamplePosition(target, out th, 5f, NavMesh.AllAreas)) target = th.position;

// Emulate the drag: agent locked (updatePosition=false) and the body carried 12m in small steps.
Func<Task> EmulateDrag = async () =>
{
    vAgent.enabled = true;
    vAgent.updatePosition = true;
    vAgent.updateRotation = true;
    if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
    victim.transform.position = home;
    await Task.Delay(60);
    if (vAgent.isOnNavMesh) { vAgent.nextPosition = home; }
    await Task.Delay(60);
    vAgent.updatePosition = false;
    vAgent.updateRotation = false;
    if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
    for (int i = 1; i <= 30; i++)
    {
        victim.transform.position = Vector3.Lerp(home, target, i / 30f);
        await Task.Yield();
    }
};

Func<string, Func<Task>, Task> Run = async (name, commit) =>
{
    await EmulateDrag();
    Vector3 carried = victim.transform.position;
    Vector3 internalBefore = vAgent.nextPosition;
    await commit();
    string imm = "imm[pos=" + victim.transform.position.ToString("F2")
        + " next=" + vAgent.nextPosition.ToString("F2")
        + " upd=" + vAgent.updatePosition + " en=" + vAgent.enabled
        + " onNav=" + vAgent.isOnNavMesh + "]";
    float maxDev = 0f, endDev = 0f;
    string f1 = "";
    for (int f = 1; f <= 25; f++)
    {
        await Task.Yield();
        float dev = Vector3.Distance(victim.transform.position, target);
        if (dev > maxDev) maxDev = dev;
        endDev = dev;
        if (f == 1) f1 = "f1[pos=" + victim.transform.position.ToString("F2") + " dev=" + dev.ToString("F2") + "]";
    }
    Log("  [" + name + "]");
    Log("    carried=" + carried.ToString("F2") + " target=" + target.ToString("F2")
        + " internalBefore=" + internalBefore.ToString("F2")
        + " gap=" + Vector3.Distance(internalBefore, target).ToString("F2"));
    Log("    " + imm);
    Log("    " + f1);
    Log("    RESULT endDev=" + endDev.ToString("F2") + " maxDev=" + maxDev.ToString("F2")
        + " HOLDS=" + (endDev < 0.35f) + " posEnd=" + victim.transform.position.ToString("F2")
        + " nextEnd=" + vAgent.nextPosition.ToString("F2") + " upd=" + vAgent.updatePosition);
};

try
{
    medicCtrl.enabled = false;
    medic.enabled = false;
    victim.enabled = false;
    Log("victim=" + victim.name + " home=" + home.ToString("F2") + " target=" + target.ToString("F2")
        + " agentUpdatePos=" + vAgent.updatePosition + " onNav=" + vAgent.isOnNavMesh);

    await Run("S1 sync disable -> enable -> upd=true (no yield)", async () =>
    {
        vAgent.enabled = false;
        vAgent.enabled = true;
        vAgent.updatePosition = true;
        vAgent.updateRotation = true;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        await Task.Yield();
    });

    await Run("S2 upd=true first, then Warp(target)", async () =>
    {
        vAgent.updatePosition = true;
        vAgent.updateRotation = true;
        bool w = vAgent.Warp(target);
        Log("    Warp=" + w);
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        await Task.Yield();
    });

    await Run("S3 Warp(target) while upd=false, then upd=true", async () =>
    {
        bool w = vAgent.Warp(target);
        Log("    Warp=" + w);
        vAgent.updatePosition = true;
        vAgent.updateRotation = true;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        await Task.Yield();
    });

    await Run("S4 nextPosition=target while upd=false, then upd=true", async () =>
    {
        vAgent.nextPosition = target;
        vAgent.updatePosition = true;
        vAgent.updateRotation = true;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        await Task.Yield();
    });

    await Run("S5 PARK: keep upd=false, transform=target", async () =>
    {
        victim.transform.position = target;
        await Task.Yield();
    });

    await Run("S6 sync disable -> transform -> enable -> upd=true", async () =>
    {
        vAgent.enabled = false;
        victim.transform.position = target;
        vAgent.enabled = true;
        vAgent.updatePosition = true;
        vAgent.updateRotation = true;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        await Task.Yield();
    });

    await Run("S7 disable -> yield2 -> transform -> enable -> upd=true", async () =>
    {
        vAgent.enabled = false;
        for (int k = 0; k < 2; k++) await Task.Yield();
        victim.transform.position = target;
        vAgent.enabled = true;
        vAgent.updatePosition = true;
        vAgent.updateRotation = true;
        if (vAgent.isOnNavMesh) { vAgent.ResetPath(); vAgent.velocity = Vector3.zero; vAgent.isStopped = true; }
        await Task.Yield();
    });

    // Does the parked body survive 0.5s and still report onNav + isStopped (harness invariants)?
    await EmulateDrag();
    victim.transform.position = target;
    await Task.Delay(500);
    Log("PARK 0.5s: pos=" + victim.transform.position.ToString("F2")
        + " dev=" + Vector3.Distance(victim.transform.position, target).ToString("F2")
        + " onNav=" + vAgent.isOnNavMesh + " isStopped=" + vAgent.isStopped
        + " speed=" + vAgent.speed.ToString("F2") + " hasPath=" + vAgent.hasPath
        + " upd=" + vAgent.updatePosition);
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

System.IO.File.WriteAllText("Docs/EnemyUpgrade_Verify/probe_resync.log", sb.ToString());
return sb.ToString();
