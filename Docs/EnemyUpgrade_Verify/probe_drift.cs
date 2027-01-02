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

float savedTS = Time.timeScale;
Time.timeScale = 1f;
var victim = UnityEngine.Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None)
    .First(e => e != null && e.gameObject.scene.IsValid() && e.name.StartsWith("Enemy_TamXa") && !e.IsMedic);
var player = GameObject.FindGameObjectWithTag("Player");
var vAgent = victim.GetComponent<NavMeshAgent>();

sb.AppendLine("victim=" + victim.name + " pos=" + victim.transform.position);
sb.AppendLine("components: " + string.Join(", ", victim.GetComponents<MonoBehaviour>().Select(c => c.GetType().Name + (c.enabled ? "" : "(off)"))));
sb.AppendLine("RescueTick=" + (victim.RescueTick != null) + " TacticalTick=" + (victim.TacticalTick != null) + " RescueBusy=" + victim.RescueBusy);
var rescue = UnityEngine.Object.FindFirstObjectByType<EnemyCrippledRescueController>();
sb.AppendLine("rescue enabled=" + (rescue != null && rescue.enabled) + " pairs=" + (rescue != null ? rescue.PairCount : -1));
sb.AppendLine("cover=" + (victim.CoverController != null ? victim.CoverController.enabled.ToString() : "none"));

// disable rescue & heal & climb like harness
if (rescue != null) rescue.enabled = false;
foreach (var e in UnityEngine.Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
{
    if (e == null || !e.gameObject.scene.IsValid()) continue;
    var hr = e.GetComponent<EnemyHealRetreatController>(); if (hr != null) hr.enabled = false;
    var wc = e.GetComponent<EnemyWallClimber>(); if (wc != null) wc.enabled = false;
}

victim.BodyStatus.KhoiPhucGayChan();
victim.BodyStatus.ApDungGayChan();
victim.RescueBusy = false;
victim.RescueTick = null;
SetF(victim, "enableRandomPatrol", false);
SetF(victim, "state", EnemyState.Chase);
player.transform.position = victim.transform.position + victim.transform.forward * 6f;
await Task.Delay(100);

Vector3 p0 = victim.transform.position;
sb.AppendLine("START pos=" + p0 + " isStopped=" + vAgent.isStopped + " speed=" + vAgent.speed + " hasPath=" + vAgent.hasPath
    + " updatePosition=" + vAgent.updatePosition + " onNavMesh=" + vAgent.isOnNavMesh + " state=" + victim.CurrentState
    + " tactical=" + (victim.TacticalTick != null) + " rescue=" + (victim.RescueTick != null));

float maxD = 0f;
float t0 = Time.time;
while (Time.time - t0 < 1.5f)
{
    float d = Vector3.Distance(p0, victim.transform.position);
    if (d > maxD) maxD = d;
    await Task.Delay(50);
}
sb.AppendLine("END drift=" + maxD.ToString("F4") + " pos=" + victim.transform.position
    + " isStopped=" + vAgent.isStopped + " speed=" + vAgent.speed + " vel=" + vAgent.velocity + " hasPath=" + vAgent.hasPath
    + " state=" + victim.CurrentState + " tactical=" + (victim.TacticalTick != null) + " rescue=" + (victim.RescueTick != null)
    + " rescueBusy=" + victim.RescueBusy);

// now try a second window with agent explicitly re-locked and no player nearby
player.transform.position = victim.transform.position + new Vector3(60, 0, 0);
await Task.Delay(200);
p0 = victim.transform.position;
maxD = 0f;
t0 = Time.time;
while (Time.time - t0 < 1.5f)
{
    float d = Vector3.Distance(p0, victim.transform.position);
    if (d > maxD) maxD = d;
    await Task.Delay(50);
}
sb.AppendLine("NO-PLAYER drift=" + maxD.ToString("F4") + " state=" + victim.CurrentState + " isStopped=" + vAgent.isStopped + " speed=" + vAgent.speed);

victim.BodyStatus.KhoiPhucGayChan();
Time.timeScale = savedTS > 0 ? savedTS : 1f;
return sb.ToString();
