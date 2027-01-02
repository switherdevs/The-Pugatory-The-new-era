using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

// Probe 26: is the disable -> transform -> enable -> updatePosition=true re-placement order
// actually reliable, and does it depend on the agent's updatePosition value AT ENABLE TIME?
//
// Evidence that prompted this (run23 F4.7, harness staging): HardPlaceNear reported success
// (transform within radius) yet 120ms later the body was 38.6m away at its OLD position, with
// agent.nextPosition == that old position. So the agent's internal position was never re-read
// from the transform: enabling the agent did not adopt the new transform position.
//
// Scenarios, each starting from the same agent with a stale internal position:
//   A: updatePosition is FALSE at enable time (drag leaves it false): disable -> transform ->
//      enable -> updatePosition=true (this is exactly what ReleaseVictim + HardPlaceNear do)
//   B: updatePosition set TRUE while disabled: disable -> transform -> updatePosition=true ->
//      enable
//   C: updatePosition=true at enable time, then ResetPath + velocity=0 + isStopped=true
//   D: disable -> transform -> enable -> Warp(target)
// Each scenario reports the deviation after ~10 frames (agent transform vs target) AND the
// agent's internal nextPosition vs target.

var sb = new StringBuilder();
Action<string> Log = s => sb.AppendLine(s);
Func<object, string, object> GetF = (o, n) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o);
Action<object, string, object> SetF = (o, n, v) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(o, v);

var savedLock = Cursor.lockState; var savedVis = Cursor.visible;
float savedTimeScale = Time.timeScale;
Time.timeScale = 1f;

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
var pcc = player.GetComponent<CharacterController>();
var playerHealth = player.GetComponent<HealthSystem>();
float origInvuln = (float)GetF(playerHealth, "thoiGianBatTuSauTrungDon");
var gameOverCtrl = UnityEngine.Object.FindFirstObjectByType<GameOverController>();
if (playerHealth.DaChet) { playerHealth.HoiSinh(); if (pcc != null) pcc.enabled = true; }
SetF(playerHealth, "mauHienTai", playerHealth.MauToiDa);
SetF(playerHealth, "thoiGianBatTuSauTrungDon", 99999f);
if (gameOverCtrl != null)
{
    SetF(gameOverCtrl, "isGameOverShown", false);
    var goPanel = GetF(gameOverCtrl, "gameOverPanel") as GameObject;
    if (goPanel != null) goPanel.SetActive(false);
}
Time.timeScale = 1f;

try
{
    // Freeze every EnemyAI so nothing else writes the agent, but keep the agents themselves
    // ticking (that is what we are testing).
    foreach (var e in allScene) { if (e != null && e.enabled) e.enabled = false; }
    await Task.Delay(100);

    var victim = allScene.First(e => e != null && e.name.StartsWith("Enemy_TamXa")
        && e.GetComponent<NavMeshAgent>() != null
        && e.GetComponent<NavMeshAgent>().isOnNavMesh);
    var ag = victim.GetComponent<NavMeshAgent>();

    // Pick a target on the NavMesh ~10m away from the agent's current spot.
    Vector3 startPos = ag.transform.position;
    Vector3 target = startPos;
    for (int i = 0; i < 24; i++)
    {
        Vector3 dir = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
        NavMeshHit nh;
        if (NavMesh.SamplePosition(startPos + dir * 10f, out nh, 3f, NavMesh.AllAreas))
        {
            target = nh.position;
            break;
        }
    }
    Log("agent=" + victim.name + " start=" + startPos.ToString("F2") + " target=" + target.ToString("F2")
        + " dist=" + Vector3.Distance(startPos, target).ToString("F2"));

    // Helper: establish a "stale internal position" at startPos by putting the agent back there.
    Action ResetToStart = () =>
    {
        ag.enabled = false;
        ag.transform.position = startPos;
        ag.enabled = true;
        ag.updatePosition = true;
        if (ag.isOnNavMesh) { ag.ResetPath(); ag.velocity = Vector3.zero; ag.isStopped = true; }
    };

    // Wait N frames and report where the agent ended up.
    Func<Task<string>> Settle = async () =>
    {
        await Task.Delay(10);
        Vector3 p0 = ag.transform.position;
        for (int i = 0; i < 12; i++) await Task.Delay(16);
        Vector3 p1 = ag.transform.position;
        Vector3 internalPos = ag.isOnNavMesh ? ag.nextPosition : new Vector3(-9999, -9999, -9999);
        return "pos=" + p1.ToString("F2")
            + " devFromTarget=" + Vector3.Distance(p1, target).ToString("F2")
            + " devFromStart=" + Vector3.Distance(p1, startPos).ToString("F2")
            + " internal=" + internalPos.ToString("F2")
            + " internalDevTarget=" + Vector3.Distance(internalPos, target).ToString("F2")
            + " onNav=" + ag.isOnNavMesh
            + " stop=" + ag.isStopped + " path=" + ag.hasPath
            + " vel=" + ag.velocity.magnitude.ToString("F2")
            + " spd=" + ag.speed.ToString("F2")
            + " upd=" + ag.updatePosition
            + " movedDuringSettle=" + Vector3.Distance(p0, p1).ToString("F2");
    };

    // ---------- Scenario A: updatePosition FALSE at enable time (current code order) ----------
    ResetToStart();
    await Task.Delay(60);
    ag.updatePosition = false;                 // exactly what LockVictim does during a drag
    await Task.Delay(60);
    ag.enabled = false;
    ag.transform.position = target;
    ag.enabled = true;
    ag.updatePosition = true;
    if (ag.isOnNavMesh) { ag.ResetPath(); ag.velocity = Vector3.zero; ag.isStopped = true; }
    Log("A (upd=false at enable, set true after): " + await Settle());

    // ---------- Scenario B: updatePosition TRUE while disabled ----------
    ResetToStart();
    await Task.Delay(60);
    ag.updatePosition = false;
    await Task.Delay(60);
    ag.enabled = false;
    ag.transform.position = target;
    ag.updatePosition = true;                  // set BEFORE enabling
    ag.enabled = true;
    if (ag.isOnNavMesh) { ag.ResetPath(); ag.velocity = Vector3.zero; ag.isStopped = true; }
    Log("B (upd=true before enable): " + await Settle());

    // ---------- Scenario C: updatePosition already true, plain re-enable ----------
    ResetToStart();
    await Task.Delay(60);
    ag.enabled = false;
    ag.transform.position = target;
    ag.enabled = true;
    if (ag.isOnNavMesh) { ag.ResetPath(); ag.velocity = Vector3.zero; ag.isStopped = true; }
    Log("C (upd=true at enable, never false): " + await Settle());

    // ---------- Scenario D: re-enable then Warp ----------
    ResetToStart();
    await Task.Delay(60);
    ag.updatePosition = false;
    await Task.Delay(60);
    ag.enabled = false;
    ag.transform.position = target;
    ag.enabled = true;
    ag.updatePosition = true;
    bool warpOk = ag.Warp(target);
    Log("D (enable then Warp, warpOk=" + warpOk + "): " + await Settle());

    // ---------- Scenario E: the real production sequence: updatePosition=false (drag), then
    // ReleaseVictim exactly as written: enabled=false -> transform -> enabled=true -> upd=true ----------
    ResetToStart();
    await Task.Delay(60);
    ag.updatePosition = false;
    ag.updateRotation = false;
    await Task.Delay(60);
    Vector3 carry = target;
    ag.enabled = false;
    ag.transform.position = carry;
    ag.enabled = true;
    ag.updatePosition = true;
    ag.updateRotation = true;
    if (ag.isOnNavMesh) { ag.ResetPath(); ag.velocity = Vector3.zero; ag.isStopped = true; }
    Log("E (ReleaseVictim order, after upd=false drag): " + await Settle());

    // ---------- Scenario F: same as A but repeat 5x to measure flakiness ----------
    for (int k = 0; k < 5; k++)
    {
        ResetToStart();
        await Task.Delay(40);
        ag.updatePosition = false;
        await Task.Delay(40);
        ag.enabled = false;
        ag.transform.position = target;
        ag.enabled = true;
        ag.updatePosition = true;
        if (ag.isOnNavMesh) { ag.ResetPath(); ag.velocity = Vector3.zero; ag.isStopped = true; }
        Log("F" + k + " (A repeated): " + await Settle());
    }
}
catch (Exception ex)
{
    Log("EXCEPTION " + ex);
}
finally
{
    try { if (rescue != null) rescue.enabled = rescueWasEnabled; } catch { }
    try { foreach (var e in allScene) { if (e == null) continue; e.RescueTick = null; e.RescueBusy = false; if (e.BodyStatus != null && e.BodyStatus.DangBiGayChan) e.BodyStatus.KhoiPhucGayChan(); if (!e.enabled && !e.IsDead) e.enabled = true; } } catch { }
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

System.IO.File.WriteAllText("Docs/EnemyUpgrade_Verify/probe_agentplace26.log", sb.ToString());
return sb.ToString();
