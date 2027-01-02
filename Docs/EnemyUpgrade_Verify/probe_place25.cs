using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

// Probe 25: reproduce the run22 F4.7/F4.8 staging flake.
//
// run22 logged: "placed victim2=True dist=38.4 victim2OnNav=True victim2Busy=False victim2Crippled=True"
// HardPlaceNear reported success (ag.transform.position was within 3m+1.5 of the medic at the
// moment it returned), yet 120ms later the two were 38.4m apart. Distance is symmetric, so either
// the medic walked off or the victim's NavMeshAgent snapped back to a stale internal position.
//
// This probe replicates the staging exactly and samples both bodies every ~20ms, logging every
// agent internal so we can see WHICH body moved and WHY.

var sb = new StringBuilder();
Action<string> Log = s => sb.AppendLine(s);
Func<object, string, object> GetF = (o, n) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o);
Action<object, string, object> SetF = (o, n, v) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(o, v);

var savedLock = Cursor.lockState; var savedVis = Cursor.visible;
float savedTimeScale = Time.timeScale;
Time.timeScale = 1f;

var medic = GameObject.Find("Enemy_Medic_1").GetComponent<EnemyAI>();
var medic2 = GameObject.Find("Enemy_Medic_2").GetComponent<EnemyAI>();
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

Func<NavMeshAgent, Vector3, float, bool> HardPlaceNear = (ag, center, radius) =>
{
    if (ag == null || !ag.enabled) return false;
    for (int i = 0; i < 24; i++)
    {
        Vector3 dir = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
        NavMeshHit nh;
        if (!NavMesh.SamplePosition(center + dir * radius, out nh, Mathf.Max(3f, radius * 0.5f), NavMesh.AllAreas))
        {
            continue;
        }
        ag.enabled = false;
        ag.transform.position = nh.position;
        ag.enabled = true;
        ag.updatePosition = true;
        if (ag.isOnNavMesh)
        {
            ag.ResetPath();
            ag.velocity = Vector3.zero;
            ag.isStopped = true;
        }
        if (ag.isOnNavMesh && Vector3.Distance(ag.transform.position, center) <= radius + 1.5f)
        {
            return true;
        }
    }
    return false;
};

try
{
    var victim2 = allScene.FirstOrDefault(e => e != null && e != medic && e != medic2 && !e.IsDead
        && e.name.StartsWith("Enemy_TamXa") && e.BodyStatus != null);
    var v2Status = victim2.BodyStatus;
    var v2Agent = victim2.GetComponent<NavMeshAgent>();
    var v2Rb = victim2.GetComponent<Rigidbody>();
    var mAgent = medic.GetComponent<NavMeshAgent>();

    Log("setup victim2=" + victim2.name + " v2Pos0=" + victim2.transform.position.ToString("F2")
        + " medicPos0=" + medic.transform.position.ToString("F2")
        + " dist0=" + Vector3.Distance(medic.transform.position, victim2.transform.position).ToString("F1")
        + " v2Rb=" + (v2Rb != null) + " v2Interp=" + (v2Rb != null ? v2Rb.interpolation.ToString() : "n/a")
        + " v2Kin=" + (v2Rb != null ? v2Rb.isKinematic.ToString() : "n/a")
        + " v2Radius=" + v2Agent.radius.ToString("F2") + " v2OnNav=" + v2Agent.isOnNavMesh
        + " v2UpdPos=" + v2Agent.updatePosition);

    // Freeze the medics exactly like the harness F4 section does.
    if (medic.enabled) medic.enabled = false;
    if (medic2 != null && medic2.enabled) medic2.enabled = false;
    Action PlacePlayerSafe = () =>
    {
        if (player == null) return;
        var cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        player.transform.position = victim2.transform.position + Vector3.right * 80f;
        if (cc != null) cc.enabled = true;
    };
    PlacePlayerSafe();

    // Only victim2 crippled.
    foreach (var e in allScene)
    {
        if (e == null) continue;
        if (e.BodyStatus != null && e.BodyStatus.DangBiGayChan) e.BodyStatus.KhoiPhucGayChan();
        e.RescueBusy = false;
        e.RescueTick = null;
    }
    if (!victim2.enabled && !victim2.IsDead) victim2.enabled = true;
    v2Status.ApDungGayChan();
    victim2.RescueBusy = false;
    victim2.RescueTick = null;

    Log("pre-place: medicPos=" + medic.transform.position.ToString("F2")
        + " v2Pos=" + victim2.transform.position.ToString("F2")
        + " dist=" + Vector3.Distance(medic.transform.position, victim2.transform.position).ToString("F1")
        + " medicAgentStop=" + mAgent.isStopped + " medicAgentPath=" + mAgent.hasPath
        + " medicAgentVel=" + mAgent.velocity.magnitude.ToString("F1"));

    Vector3 medicAtPlace = medic.transform.position;
    bool placed = HardPlaceNear(v2Agent, medicAtPlace, 3f);
    if (!placed) placed = HardPlaceNear(v2Agent, medicAtPlace, 6f);
    if (medic.Mover != null) medic.Mover.Stop();
    Log("placed=" + placed
        + " distNow=" + Vector3.Distance(medic.transform.position, victim2.transform.position).ToString("F2")
        + " v2Pos=" + victim2.transform.position.ToString("F2")
        + " v2Next=" + v2Agent.nextPosition.ToString("F2")
        + " v2OnNav=" + v2Agent.isOnNavMesh + " v2Stop=" + v2Agent.isStopped
        + " v2Path=" + v2Agent.hasPath + " v2Pending=" + v2Agent.pathPending
        + " v2Vel=" + v2Agent.velocity.magnitude.ToString("F2")
        + " v2Spd=" + v2Agent.speed.ToString("F2")
        + " v2UpdPos=" + v2Agent.updatePosition + " v2Enabled=" + v2Agent.enabled
        + " medicStop=" + mAgent.isStopped + " medicPath=" + mAgent.hasPath
        + " medicVel=" + mAgent.velocity.magnitude.ToString("F1")
        + " medicDest=" + mAgent.destination.ToString("F2"));

    // Sample for 600ms.
    float t0 = Time.realtimeSinceStartup;
    Vector3 prevV = victim2.transform.position;
    Vector3 prevM = medic.transform.position;
    int i = 0;
    while (Time.realtimeSinceStartup - t0 < 0.6f)
    {
        Log("  t=" + (Time.realtimeSinceStartup - t0).ToString("F2")
            + " dist=" + Vector3.Distance(medic.transform.position, victim2.transform.position).ToString("F2")
            + " v2Pos=" + victim2.transform.position.ToString("F2")
            + " v2Step=" + Vector3.Distance(prevV, victim2.transform.position).ToString("F2")
            + " v2Next=" + v2Agent.nextPosition.ToString("F2")
            + " v2OnNav=" + v2Agent.isOnNavMesh + " v2Stop=" + v2Agent.isStopped
            + " v2Path=" + v2Agent.hasPath + " v2Vel=" + v2Agent.velocity.magnitude.ToString("F2")
            + " v2Spd=" + v2Agent.speed.ToString("F2") + " v2Upd=" + v2Agent.updatePosition
            + " v2En=" + v2Agent.enabled + " v2Interp=" + (v2Rb != null ? v2Rb.interpolation.ToString() : "n/a")
            + " v2Kin=" + (v2Rb != null ? v2Rb.isKinematic.ToString() : "n/a")
            + " | mPos=" + medic.transform.position.ToString("F2")
            + " mStep=" + Vector3.Distance(prevM, medic.transform.position).ToString("F2")
            + " mStop=" + mAgent.isStopped + " mPath=" + mAgent.hasPath
            + " mVel=" + mAgent.velocity.magnitude.ToString("F1")
            + " mAI=" + medic.enabled + " mCtrl=" + (medic.GetComponent<EnemyMedicController>() != null
                ? medic.GetComponent<EnemyMedicController>().enabled.ToString() : "n/a")
            + " v2AI=" + victim2.enabled + " v2State=" + victim2.CurrentState);
        prevV = victim2.transform.position;
        prevM = medic.transform.position;
        i++;
        await Task.Delay(20);
    }
    Log("samples=" + i);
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

System.IO.File.WriteAllText("Docs/EnemyUpgrade_Verify/probe_place25.log", sb.ToString());
return sb.ToString();
