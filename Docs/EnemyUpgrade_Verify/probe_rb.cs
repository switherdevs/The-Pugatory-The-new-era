using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

// Probe 10: is the victim's Rigidbody (non-kinematic in the prefab, forced kinematic by
// EnemyNavMover.Awake, interpolation = Interpolate) the writer that reverts transform.position?
// Isolated test, no drag: on a crippled victim with agent.updatePosition=false, write
// transform.position and watch whether it sticks with interpolation ON vs OFF.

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
var vRb = victim.GetComponent<Rigidbody>();
var vRbChildren = victim.GetComponentsInChildren<Rigidbody>(true);
var vStatus = victim.BodyStatus;

try
{
    medicCtrl.enabled = false;
    medic.enabled = false;

    Log("victim=" + victim.name + " rb=" + (vRb != null)
        + (vRb != null ? (" isKinematic=" + vRb.isKinematic + " interp=" + vRb.interpolation
            + " detectCollisions=" + vRb.detectCollisions + " useGravity=" + vRb.useGravity
            + " constraints=" + vRb.constraints + " mass=" + vRb.mass) : "")
        + " childRbCount=" + vRbChildren.Length
        + " agentOnNav=" + vAgent.isOnNavMesh
        + " agentUpdatePos=" + vAgent.updatePosition
        + " agentStopped=" + vAgent.isStopped
        + " agentSpeed=" + vAgent.speed);

    // Cripple + lock the agent the same way the drag does.
    vStatus.KhoiPhucGayChan();
    vStatus.ApDungGayChan();
    victim.RescueBusy = false;
    victim.RescueTick = null;
    vAgent.ResetPath();
    vAgent.velocity = Vector3.zero;
    vAgent.isStopped = true;
    vAgent.updatePosition = false;
    vAgent.updateRotation = false;
    await Task.Delay(60);

    Vector3 origin = victim.transform.position;
    Func<Vector3, string, Task> StepTest = async (target, label) =>
    {
        NavMeshHit nh;
        Vector3 p = NavMesh.SamplePosition(target, out nh, 6f, NavMesh.AllAreas) ? nh.position : target;
        victim.transform.position = p;
        Vector3 rbPosAfterWrite = vRb != null ? vRb.position : Vector3.zero;
        Log("  [" + label + "] wrote=" + p.ToString("F2") + " rbPosImmediately=" + rbPosAfterWrite.ToString("F2"));
        for (int i = 1; i <= 6; i++)
        {
            await Task.Yield();
            Log("    +" + i + " tPos=" + victim.transform.position.ToString("F2")
                + " dev=" + Vector3.Distance(victim.transform.position, p).ToString("F2")
                + (vRb != null ? (" rbPos=" + vRb.position.ToString("F2")) : ""));
        }
    };

    Log("--- TEST 1: as shipped (interpolation=" + (vRb != null ? vRb.interpolation.ToString() : "n/a") + ", isKinematic=" + (vRb != null ? vRb.isKinematic.ToString() : "n/a") + ") ---");
    await StepTest(origin + new Vector3(-8f, 0f, 0f), "interp ON");

    if (vRb != null)
    {
        vRb.interpolation = RigidbodyInterpolation.None;
        await Task.Delay(40);
        Log("--- TEST 2: rb.interpolation = None (isKinematic=" + vRb.isKinematic + ") ---");
        await StepTest(origin + new Vector3(-16f, 0f, 0f), "interp OFF");
    }

    if (vRb != null)
    {
        vRb.interpolation = RigidbodyInterpolation.Interpolate;
        await Task.Delay(40);
        Log("--- TEST 3: rb.interpolation = Interpolate again ---");
        await StepTest(origin + new Vector3(-24f, 0f, 0f), "interp ON again");
    }

    if (vRb != null)
    {
        // Test 4: interpolation ON but also write rb.position (physics-side teleport)
        Log("--- TEST 4: interpolation ON + rb.position write ---");
        Vector3 p4 = NavMesh.SamplePosition(origin + new Vector3(-32f, 0f, 0f), out NavMeshHit nh4, 6f, NavMesh.AllAreas) ? nh4.position : origin;
        victim.transform.position = p4;
        vRb.position = p4;
        Log("  wrote transform + rb.position = " + p4.ToString("F2"));
        for (int i = 1; i <= 6; i++)
        {
            await Task.Yield();
            Log("    +" + i + " tPos=" + victim.transform.position.ToString("F2")
                + " dev=" + Vector3.Distance(victim.transform.position, p4).ToString("F2")
                + " rbPos=" + vRb.position.ToString("F2"));
        }
    }
}
catch (Exception ex)
{
    Log("EXCEPTION " + ex);
}
finally
{
    try { if (vAgent != null) { vAgent.updatePosition = true; vAgent.updateRotation = true; vAgent.isStopped = true; } } catch { }
    try { if (vRb != null) { vRb.interpolation = RigidbodyInterpolation.Interpolate; } } catch { }
    try { foreach (var e in allScene) { if (e == null) continue; e.RescueTick = null; e.RescueBusy = false; if (e.BodyStatus != null && e.BodyStatus.DangBiGayChan) e.BodyStatus.KhoiPhucGayChan(); if (!e.enabled && !e.IsDead) e.enabled = true; } } catch { }
    try { if (rescue != null) { rescue.enabled = rescueWasEnabled; } } catch { }
    try { foreach (var m in savedMates) if (m != null) m.enabled = true; } catch { }
    try { foreach (var c in savedClimb) if (c != null) c.enabled = true; } catch { }
    try { foreach (var h in savedHeal) if (h != null) h.enabled = true; } catch { }
    Cursor.lockState = savedLock;
    Cursor.visible = savedVis;
    Time.timeScale = savedTimeScale > 0f ? savedTimeScale : 1f;
    sb.AppendLine("RESTORED");
}

System.IO.File.WriteAllText("Docs/EnemyUpgrade_Verify/probe_rb.log", sb.ToString());
return sb.ToString();
