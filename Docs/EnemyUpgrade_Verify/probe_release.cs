using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

// Probe 12: isolate the drag-release step. Simulates the exact drag state (crippled victim,
// agent isStopped/ResetPath/velocity=0, updatePosition=false, transform moved manually ~10m)
// and then applies a different release strategy, measuring whether the body stays on the anchor.
//
//   C0: Warp(anchor) then updatePosition=true (current ReleaseVictim order)
//   C1: updatePosition=true first, then Warp(anchor), then velocity=0 + ResetPath + isStopped
//   C2: no Warp: nextPosition=anchor, updatePosition=true, ResetPath, isStopped
//   C3: no Warp: updatePosition=true, agent.Move(anchor - transform.position), ResetPath, isStopped
//   C4: hold: updatePosition stays false (transform only)
//   C5: like C1 but also zero velocity every frame for 10 frames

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
var victim = all.First(e => e != null && e.enabled && !e.IsMedic && !e.IsDead && e.name.StartsWith("Enemy_TamXa"));
var vAgent = victim.GetComponent<NavMeshAgent>();
var vStatus = victim.BodyStatus;

// Pick an open anchor ~10m from the victim, sampled on the NavMesh.
Vector3 home = victim.transform.position;
Vector3 anchor = home;
for (int i = 0; i < 16; i++)
{
    Vector3 dir = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
    NavMeshHit nh;
    if (!NavMesh.SamplePosition(home + dir * 10f, out nh, 4f, NavMesh.AllAreas)) continue;
    RaycastHit gh;
    if (!Physics.Raycast(nh.position + Vector3.up * 0.5f, Vector3.down, out gh, 3f, ~0, QueryTriggerInteraction.Ignore)) continue;
    if (Mathf.Abs(gh.point.y - home.y) > 0.4f) continue;
    anchor = nh.position;
    break;
}

Func<int, string, Task> RunCase = async (variant, name) =>
{
    Log("=== " + name + " (C" + variant + ") ===");
    medicCtrl.enabled = false;
    medic.enabled = false;

    // Reset the actor.
    victim.enabled = true;
    vAgent.enabled = true;
    vAgent.updatePosition = true;
    vAgent.updateRotation = true;
    vAgent.Warp(home);
    vStatus.KhoiPhucGayChan();
    vStatus.ApDungGayChan();
    victim.RescueTick = null;
    victim.RescueBusy = false;
    vAgent.ResetPath();
    vAgent.velocity = Vector3.zero;
    vAgent.isStopped = true;
    await Task.Delay(80);

    // Simulate the drag: lock the agent, carry the body 10m in 20 frames.
    vAgent.updatePosition = false;
    vAgent.updateRotation = false;
    Vector3 start = victim.transform.position;
    Vector3 carryTarget = anchor - new Vector3(0f, 0f, 0f);
    for (int i = 1; i <= 20; i++)
    {
        victim.transform.position = Vector3.Lerp(start, anchor - new Vector3(0f, 0f, 1.5f), i / 20f);
        await Task.Yield();
    }
    Vector3 carried = victim.transform.position;
    Log("  carried=" + carried.ToString("F2") + " anchor=" + anchor.ToString("F2")
        + " next=" + vAgent.nextPosition.ToString("F2")
        + " vel=" + vAgent.velocity.magnitude.ToString("F2"));

    // Release.
    if (variant == 0)
    {
        vAgent.Warp(anchor);
        victim.transform.position = anchor;
        vAgent.ResetPath();
        vAgent.isStopped = true;
        vAgent.updatePosition = true;
        vAgent.updateRotation = true;
    }
    else if (variant == 1)
    {
        vAgent.updatePosition = true;
        vAgent.updateRotation = true;
        vAgent.Warp(anchor);
        vAgent.velocity = Vector3.zero;
        vAgent.ResetPath();
        vAgent.isStopped = true;
    }
    else if (variant == 2)
    {
        vAgent.nextPosition = anchor;
        victim.transform.position = anchor;
        vAgent.updatePosition = true;
        vAgent.updateRotation = true;
        vAgent.ResetPath();
        vAgent.isStopped = true;
    }
    else if (variant == 3)
    {
        vAgent.updatePosition = true;
        vAgent.updateRotation = true;
        Vector3 delta = anchor - victim.transform.position;
        vAgent.Move(delta);
        vAgent.ResetPath();
        vAgent.isStopped = true;
    }
    else if (variant == 4)
    {
        victim.transform.position = anchor;
        vAgent.updatePosition = false;
        vAgent.updateRotation = false;
    }
    else if (variant == 5)
    {
        vAgent.updatePosition = true;
        vAgent.updateRotation = true;
        vAgent.Warp(anchor);
        vAgent.velocity = Vector3.zero;
        vAgent.ResetPath();
        vAgent.isStopped = true;
    }

    float maxDev = 0f;
    for (int f = 1; f <= 40; f++)
    {
        if (variant == 5 && f <= 10)
        {
            vAgent.velocity = Vector3.zero;
            vAgent.ResetPath();
            vAgent.isStopped = true;
        }
        await Task.Yield();
        float dev = Vector3.Distance(victim.transform.position, anchor);
        if (dev > maxDev) maxDev = dev;
        if (f <= 5 || f % 10 == 0)
        {
            Log("  +" + f + " pos=" + victim.transform.position.ToString("F2")
                + " dev=" + dev.ToString("F2")
                + " next=" + vAgent.nextPosition.ToString("F2")
                + " vel=" + vAgent.velocity.magnitude.ToString("F2")
                + " updPos=" + vAgent.updatePosition
                + " stop=" + vAgent.isStopped
                + " hasPath=" + vAgent.hasPath
                + " spd=" + vAgent.speed.ToString("F2"));
        }
    }
    float endDev = Vector3.Distance(victim.transform.position, anchor);
    Log("  RESULT " + name + ": endDev=" + endDev.ToString("F2") + " maxDev=" + maxDev.ToString("F2")
        + " HOLDS=" + (endDev < 0.25f));
};

try
{
    Log("home=" + home.ToString("F2") + " anchor=" + anchor.ToString("F2"));
    await RunCase(0, "Warp then updatePosition (current)");
    await RunCase(1, "updatePosition then Warp then zero velocity");
    await RunCase(2, "nextPosition=anchor (no Warp)");
    await RunCase(3, "agent.Move(anchor)");
    await RunCase(4, "hold updatePosition=false");
    await RunCase(5, "Warp + zero velocity 10 frames");
}
catch (Exception ex)
{
    Log("EXCEPTION " + ex);
}
finally
{
    try { if (rescue != null) rescue.enabled = rescueWasEnabled; } catch { }
    try { foreach (var e in allScene) { if (e == null) continue; e.RescueTick = null; e.RescueBusy = false; if (e.BodyStatus != null && e.BodyStatus.DangBiGayChan) e.BodyStatus.KhoiPhucGayChan(); if (!e.enabled && !e.IsDead) e.enabled = true; var a = e.GetComponent<NavMeshAgent>(); if (a != null) { a.enabled = true; a.updatePosition = true; a.updateRotation = true; } } } catch { }
    try { foreach (var m in savedMates) if (m != null) m.enabled = true; } catch { }
    try { foreach (var c in savedClimb) if (c != null) c.enabled = true; } catch { }
    try { foreach (var h in savedHeal) if (h != null) h.enabled = true; } catch { }
    Cursor.lockState = savedLock;
    Cursor.visible = savedVis;
    Time.timeScale = savedTimeScale > 0f ? savedTimeScale : 1f;
    sb.AppendLine("RESTORED");
}

System.IO.File.WriteAllText("Docs/EnemyUpgrade_Verify/probe_release.log", sb.ToString());
return sb.ToString();
