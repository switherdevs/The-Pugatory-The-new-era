using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

// Probe 29: pick the minimal robust production fix for the teleport snap-back proven in probe 28.
//
// probe 28 (60 teleports each, kinematic Rigidbody with interpolation=Interpolate):
//   A  current order (disable -> transform -> enable -> upd=true)         24/60 snapped back
//   B  A + Physics.SyncTransforms()                                       15/60
//   C  interpolation=None during placement, restored 3 frames later         0/60
//   D  C + Physics.SyncTransforms()                                        0/60
//
// The mechanism is the one already proven for the drag-lag bug (probe 16): a kinematic Rigidbody
// with interpolation ON keeps its own physics pose and re-blends the transform between the old and
// the new pose after a teleport, pulling the body back toward where it was.
//
// Candidate production shapes (all start from interpolation=None, which is what LockVictim leaves
// during a drag, and all end with interpolation restored to Interpolate):
//   E  place, then Physics.SyncTransforms(), then restore interpolation
//   F  place, restore interpolation, then Physics.SyncTransforms()
//   G  place, restore interpolation, no SyncTransforms (control - expect snap-backs)
//   H  place, wait 1 frame, then restore interpolation + SyncTransforms

var sb = new StringBuilder();
Action<string> Log = s => sb.AppendLine(s);
Func<object, string, object> GetF = (o, n) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o);
Action<object, string, object> SetF = (o, n, v) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(o, v);

var savedLock = Cursor.lockState; var savedVis = Cursor.visible;
float savedTimeScale = Time.timeScale;
Time.timeScale = 1f;

var medic = GameObject.Find("Enemy_Medic_1").GetComponent<EnemyAI>();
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
    var medic2 = GameObject.Find("Enemy_Medic_2") != null ? GameObject.Find("Enemy_Medic_2").GetComponent<EnemyAI>() : null;
    if (medic.enabled) medic.enabled = false;
    if (medic2 != null && medic2.enabled) medic2.enabled = false;

    var victim2 = allScene.FirstOrDefault(e => e != null && e != medic && e != medic2 && !e.IsDead
        && e.name.StartsWith("Enemy_TamXa") && e.BodyStatus != null && e.gameObject.activeInHierarchy
        && e.GetComponent<Rigidbody>() != null && e.GetComponent<Rigidbody>().isKinematic);
    var v2Status = victim2.BodyStatus;
    var v2Agent = victim2.GetComponent<NavMeshAgent>();
    var v2Rb = victim2.GetComponent<Rigidbody>();
    if (!victim2.enabled && !victim2.IsDead) victim2.enabled = true;

    foreach (var e in allScene)
    {
        if (e == null) continue;
        if (e.BodyStatus != null && e.BodyStatus.DangBiGayChan) e.BodyStatus.KhoiPhucGayChan();
        e.RescueBusy = false;
        e.RescueTick = null;
    }
    v2Status.ApDungGayChan();
    victim2.RescueBusy = false;
    victim2.RescueTick = null;
    if (medic.Mover != null) medic.Mover.Stop();

    Log("victim=" + victim2.name + " rb=" + (v2Rb != null)
        + " interp=" + v2Rb.interpolation
        + " kin=" + v2Rb.isKinematic
        + " radius=" + v2Agent.radius.ToString("F2")
        + " simMode=" + Physics.simulationMode);

    Vector3 origin = victim2.transform.position;
    Vector3 farSpot = origin;
    {
        NavMeshHit nh;
        if (NavMesh.SamplePosition(origin, out nh, 5f, NavMesh.AllAreas)) farSpot = nh.position;
    }
    Vector3 spot;
    {
        NavMeshHit nh;
        Vector3 center = medic.transform.position;
        spot = center;
        for (int i = 0; i < 24; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
            if (NavMesh.SamplePosition(center + dir * 3f, out nh, 3f, NavMesh.AllAreas)) { spot = nh.position; break; }
        }
    }
    Log("farSpot=" + farSpot.ToString("F1") + " spot=" + spot.ToString("F1")
        + " dist=" + Vector3.Distance(farSpot, spot).ToString("F1"));

    // Every iteration teleports the body 20-50m so the physics pose is genuinely stale.
    Action Park = () =>
    {
        v2Agent.enabled = false;
        victim2.transform.position = farSpot;
        v2Agent.enabled = true;
        v2Agent.updatePosition = true;
        if (v2Agent.isOnNavMesh) { v2Agent.ResetPath(); v2Agent.velocity = Vector3.zero; v2Agent.isStopped = true; }
        Physics.SyncTransforms();
    };

    Func<string, Task<int>> RunVariant = async (variant) =>
    {
        int snaps = 0;
        var detail = new StringBuilder();
        for (int k = 0; k < 40; k++)
        {
            Park();
            await Task.Delay(40);
            // LockVictim leaves interpolation at None while the body is being carried.
            v2Rb.interpolation = RigidbodyInterpolation.None;
            await Task.Delay(30);

            v2Agent.enabled = false;
            victim2.transform.position = spot;
            v2Agent.enabled = true;
            v2Agent.updatePosition = true;
            if (v2Agent.isOnNavMesh) { v2Agent.ResetPath(); v2Agent.velocity = Vector3.zero; v2Agent.isStopped = true; }
            Vector3 placedAt = victim2.transform.position;

            if (variant == "E") { Physics.SyncTransforms(); v2Rb.interpolation = RigidbodyInterpolation.Interpolate; }
            else if (variant == "F") { v2Rb.interpolation = RigidbodyInterpolation.Interpolate; Physics.SyncTransforms(); }
            else if (variant == "G") { v2Rb.interpolation = RigidbodyInterpolation.Interpolate; }
            else if (variant == "H")
            {
                await Task.Delay(16);
                v2Rb.interpolation = RigidbodyInterpolation.Interpolate;
                Physics.SyncTransforms();
            }

            for (int f = 0; f < 6; f++) await Task.Delay(16);
            Vector3 after = victim2.transform.position;
            float dev = Vector3.Distance(after, placedAt);
            if (dev > 1f)
            {
                snaps++;
                detail.Append("[k=" + k + " dev=" + dev.ToString("F2")
                    + " after=" + after.ToString("F1")
                    + " next=" + (v2Agent.isOnNavMesh ? v2Agent.nextPosition.ToString("F1") : "off") + "]");
            }
        }
        Log("variant " + variant + " snaps=" + snaps + "/40 " + detail.ToString());
        return snaps;
    };

    await RunVariant("E");
    await RunVariant("F");
    await RunVariant("G");
    await RunVariant("H");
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

System.IO.File.WriteAllText("Docs/EnemyUpgrade_Verify/probe_place29.log", sb.ToString());
return sb.ToString();
