using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

// Probe 27: stress the "disable -> transform -> enable -> updatePosition=true" re-placement
// sequence 60 times on a CRIPPLED, AI-ENABLED enemy (the exact harness F4.7 / production
// ReleaseVictim situation), and count how often the agent does NOT adopt the new transform.
//
// run23 F4.7 proved the failure mode: HardPlaceNear returned true (transform within 3m of the
// medic, isOnNavMesh true), yet 120ms later the body was 38.6m away at its OLD position and
// agent.nextPosition was the OLD position too. So the agent never re-read the transform on
// enable and then pushed the stale internal position back onto the transform.
//
// Each iteration places the body at a fresh NavMesh point ~2-10m from the medic, waits 5
// frames, and records whether the body stayed (dev<0.5) or snapped back (dev>1). We also
// record the agent internals and the Rigidbody state so the failure can be characterised.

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
    var medic2 = GameObject.Find("Enemy_Medic_2") != null ? GameObject.Find("Enemy_Medic_2").GetComponent<EnemyAI>() : null;
    // Freeze both medics exactly like the F4 harness section.
    if (medic.enabled) medic.enabled = false;
    if (medic2 != null && medic2.enabled) medic2.enabled = false;

    var victim2 = allScene.FirstOrDefault(e => e != null && e != medic && e != medic2 && !e.IsDead
        && e.name.StartsWith("Enemy_TamXa") && e.BodyStatus != null);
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

    Log("victim=" + victim2.name + " medic=" + medic.transform.position.ToString("F2")
        + " v2Pos0=" + victim2.transform.position.ToString("F2")
        + " rb=" + (v2Rb != null) + " interp=" + (v2Rb != null ? v2Rb.interpolation.ToString() : "n/a")
        + " kin=" + (v2Rb != null ? v2Rb.isKinematic.ToString() : "n/a")
        + " radius=" + v2Agent.radius.ToString("F2")
        + " crippled=" + v2Status.DangBiGayChan + " aiEnabled=" + victim2.enabled);

    int attempts = 60, placedTrue = 0, snappedBack = 0, offMesh = 0;
    for (int k = 0; k < attempts; k++)
    {
        Vector3 medicPos = medic.transform.position;
        // Vary the radius so the body lands at different NavMesh spots (including tight ones).
        float radius = 3f + (k % 5) * 1.5f;
        Vector3 before = victim2.transform.position;
        bool placed = HardPlaceNear(v2Agent, medicPos, radius);
        Vector3 placedAt = victim2.transform.position;
        string placedNext = v2Agent.isOnNavMesh ? v2Agent.nextPosition.ToString("F1") : "offmesh";
        bool placedOnNav = v2Agent.isOnNavMesh;
        bool placedUpd = v2Agent.updatePosition;

        // 5 frames.
        for (int f = 0; f < 5; f++) await Task.Delay(16);

        Vector3 after = victim2.transform.position;
        float devPlaced = Vector3.Distance(after, placedAt);
        float devMedic = Vector3.Distance(after, medic.transform.position);
        bool onNavAfter = v2Agent.isOnNavMesh;
        bool snapped = devPlaced > 1f;
        if (placed) placedTrue++;
        if (!onNavAfter) offMesh++;
        if (snapped)
        {
            snappedBack++;
            Log("SNAP k=" + k + " radius=" + radius.ToString("F1")
                + " placed=" + placed + " onNavAtPlace=" + placedOnNav + " updAtPlace=" + placedUpd
                + " before=" + before.ToString("F1")
                + " placedAt=" + placedAt.ToString("F1") + " nextAtPlace=" + placedNext
                + " after=" + after.ToString("F1") + " devPlaced=" + devPlaced.ToString("F2")
                + " devMedic=" + devMedic.ToString("F1")
                + " nextAfter=" + (onNavAfter ? v2Agent.nextPosition.ToString("F1") : "offmesh")
                + " onNavAfter=" + onNavAfter
                + " stop=" + v2Agent.isStopped + " path=" + v2Agent.hasPath
                + " vel=" + v2Agent.velocity.magnitude.ToString("F2")
                + " spd=" + v2Agent.speed.ToString("F2")
                + " interp=" + (v2Rb != null ? v2Rb.interpolation.ToString() : "n/a")
                + " aiEn=" + victim2.enabled + " state=" + victim2.CurrentState
                + " crippled=" + v2Status.DangBiGayChan);
        }
        // Reset the body to a known far spot occasionally so the next placement is a real move.
        if (k % 7 == 6)
        {
            await Task.Delay(60);
        }
    }
    Log("RESULT attempts=" + attempts + " placedTrue=" + placedTrue
        + " snappedBack=" + snappedBack + " offMeshAfter=" + offMesh);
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

System.IO.File.WriteAllText("Docs/EnemyUpgrade_Verify/probe_place27.log", sb.ToString());
return sb.ToString();
