using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

// Probe 28: prove the mechanism behind probe 27's 2/60 snap-back and validate two hardenings.
//
// probe 27 showed: disable -> transform -> enable -> updatePosition=true, then 5 frames later the
// body had drifted 2.18m back toward its previous spot, while agent.nextPosition tracked the
// drifted transform. The victim carries a Rigidbody with interpolation = Interpolate (prefab
// line 1773; EnemyNavMover.Awake forces isKinematic = true but does NOT touch interpolation).
// A kinematic Rigidbody with interpolation ON commits transform writes only on the physics tick
// and re-blends the transform between the old and new physics poses - the exact mechanism that
// was already proven for the drag-lag bug (probe 16: 0.51x effective speed with Interpolate).
//
// Four variants, 60 iterations each on the same crippled, AI-enabled victim:
//   A  baseline: exactly what HardPlaceNear / ReleaseVictim do today
//   B  baseline + Physics.SyncTransforms() right after re-enabling
//   C  Rigidbody interpolation forced to None for the placement, restored 3 frames later
//   D  C + Physics.SyncTransforms()
// A variant is counted as a failure when the body drifts > 1m from the spot it was placed on.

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
    if (victim2 == null)
    {
        victim2 = allScene.FirstOrDefault(e => e != null && e != medic && e != medic2 && !e.IsDead
            && e.name.StartsWith("Enemy_TamXa") && e.BodyStatus != null && e.gameObject.activeInHierarchy);
    }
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
        + " interp=" + (v2Rb != null ? v2Rb.interpolation.ToString() : "n/a")
        + " kin=" + (v2Rb != null ? v2Rb.isKinematic.ToString() : "n/a")
        + " rbEnabled=" + (v2Rb != null && v2Rb.gameObject.activeInHierarchy)
        + " radius=" + v2Agent.radius.ToString("F2")
        + " simMode=" + Physics.simulationMode);

    Vector3 origin = victim2.transform.position;

    // Find a placement spot near the medic, exactly like HardPlaceNear does.
    Func<Vector3> PickSpot = () =>
    {
        Vector3 center = medic.transform.position;
        for (int i = 0; i < 24; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
            NavMeshHit nh;
            if (NavMesh.SamplePosition(center + dir * 3f, out nh, 3f, NavMesh.AllAreas))
            {
                return nh.position;
            }
        }
        return center;
    };

    // Park the body far away so every placement is a real teleport (like the F4 staging).
    Action Park = () =>
    {
        NavMeshHit nh;
        if (NavMesh.SamplePosition(origin, out nh, 5f, NavMesh.AllAreas))
        {
            v2Agent.enabled = false;
            victim2.transform.position = nh.position;
            v2Agent.enabled = true;
            v2Agent.updatePosition = true;
            if (v2Agent.isOnNavMesh) { v2Agent.ResetPath(); v2Agent.velocity = Vector3.zero; v2Agent.isStopped = true; }
            Physics.SyncTransforms();
        }
    };

    Func<string, Task<int>> RunVariant = async (variant) =>
    {
        int snaps = 0;
        var detail = new StringBuilder();
        for (int k = 0; k < 60; k++)
        {
            Park();
            await Task.Delay(40);
            Vector3 spot = PickSpot();
            RigidbodyInterpolation savedInterp = v2Rb != null ? v2Rb.interpolation : RigidbodyInterpolation.None;

            if (variant == "C" || variant == "D")
            {
                if (v2Rb != null) v2Rb.interpolation = RigidbodyInterpolation.None;
            }

            v2Agent.enabled = false;
            victim2.transform.position = spot;
            v2Agent.enabled = true;
            v2Agent.updatePosition = true;
            if (v2Agent.isOnNavMesh) { v2Agent.ResetPath(); v2Agent.velocity = Vector3.zero; v2Agent.isStopped = true; }

            if (variant == "B" || variant == "D") Physics.SyncTransforms();

            Vector3 placedAt = victim2.transform.position;

            if (variant == "C" || variant == "D")
            {
                for (int f = 0; f < 3; f++) await Task.Delay(16);
                Vector3 midPos = victim2.transform.position;
                if (v2Rb != null) v2Rb.interpolation = savedInterp;
                Physics.SyncTransforms();
                if (Vector3.Distance(midPos, placedAt) > 1f)
                {
                    snaps++;
                    detail.Append("[k=" + k + " driftWhileNone=" + Vector3.Distance(midPos, placedAt).ToString("F2") + "]");
                }
                for (int f = 0; f < 4; f++) await Task.Delay(16);
            }
            else
            {
                for (int f = 0; f < 5; f++) await Task.Delay(16);
            }

            Vector3 after = victim2.transform.position;
            float dev = Vector3.Distance(after, placedAt);
            if (dev > 1f)
            {
                snaps++;
                detail.Append("[k=" + k + " placed=" + placedAt.ToString("F1") + " after=" + after.ToString("F1")
                    + " dev=" + dev.ToString("F2") + " next=" + (v2Agent.isOnNavMesh ? v2Agent.nextPosition.ToString("F1") : "off")
                    + " stop=" + v2Agent.isStopped + " vel=" + v2Agent.velocity.magnitude.ToString("F2") + "]");
            }
        }
        Log("variant " + variant + " snaps=" + snaps + "/60 " + detail.ToString());
        return snaps;
    };

    await RunVariant("A");
    await RunVariant("B");
    await RunVariant("C");
    await RunVariant("D");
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

System.IO.File.WriteAllText("Docs/EnemyUpgrade_Verify/probe_place28.log", sb.ToString());
return sb.ToString();
