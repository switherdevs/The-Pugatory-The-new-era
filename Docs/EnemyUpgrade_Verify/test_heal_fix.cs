using UnityEngine;
using UnityEngine.AI;
using System;
using System.Text;
using System.Linq;
using System.Threading.Tasks;
using System.Reflection;

var sb = new StringBuilder();
Func<object, string, object> GetF = (o, n) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o);
Action<object, string, object> SetF = (o, n, v) => o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(o, v);
Time.timeScale = 1f;
var savedLock = Cursor.lockState; var savedVis = Cursor.visible;
var rescue = UnityEngine.Object.FindFirstObjectByType<EnemyCrippledRescueController>();
bool rescueWas = rescue != null && rescue.enabled;
if (rescue != null) rescue.enabled = false;
var medic = GameObject.Find("Enemy_Medic_1").GetComponent<EnemyAI>();
var medicCtrl = medic.GetComponent<EnemyMedicController>();
var allScene = UnityEngine.Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(e => e != null && e.gameObject.scene.IsValid()).ToArray();
var savedHeal = allScene.Select(e => e.GetComponent<EnemyHealRetreatController>()).Where(c => c != null && c.enabled).ToArray();
foreach (var e in allScene) { if (e == null) continue; var wc = e.GetComponent<EnemyWallClimber>(); if (wc != null) wc.enabled = false; var hr = e.GetComponent<EnemyHealRetreatController>(); if (hr != null) hr.enabled = false; }
var all = EnemyAI.AllEnemies.ToArray();
var victim = all.First(e => e != null && e != medic && !e.IsMedic && !e.IsDead && e.name.StartsWith("Enemy_TamXa"));
var vh = victim.GetComponent<HealthSystem>();
var vs = victim.BodyStatus;
float origHp = vh.MauHienTai;
try
{
    vs.ApDungGayChan();
    SetF(vh, "mauHienTai", 20f);
    victim.RescueBusy = false;
    var vAgent = victim.GetComponent<NavMeshAgent>();
    vAgent.Warp(medic.transform.position + medic.transform.right * 1.6f);
    // Production path: heal-retreat stays enabled on the crippled victim.
    var hr = victim.GetComponent<EnemyHealRetreatController>();
    if (hr != null) hr.enabled = true;
    await Task.Delay(700);
    sb.AppendLine("after 0.7s crippled: victimEnabled=" + victim.enabled + " activeList=" + EnemyAI.AllEnemies.Contains(victim) + " hrPhase=" + GetF(hr, "phase"));
    float t = Time.time;
    while (Time.time - t < 6f && !medicCtrl.IsChanneling) await Task.Delay(50);
    sb.AppendLine("medicChanneling=" + medicCtrl.IsChanneling + " victimEnabled=" + victim.enabled + " inList=" + EnemyAI.AllEnemies.Contains(victim));
}
finally
{
    vs.KhoiPhucGayChan();
    SetF(vh, "mauHienTai", origHp);
    foreach (var e in allScene) { if (e == null) continue; e.RescueTick = null; e.RescueBusy = false; if (!e.enabled && !e.IsDead) e.enabled = true; }
    foreach (var hr in savedHeal) if (hr != null) hr.enabled = true;
    if (rescue != null) rescue.enabled = rescueWas;
    Cursor.lockState = savedLock; Cursor.visible = savedVis;
}
return sb.ToString();