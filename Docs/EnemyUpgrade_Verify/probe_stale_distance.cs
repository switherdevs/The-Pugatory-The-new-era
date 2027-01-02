// PROBE: is EnemyTargetSensor.DistanceToPlayer stale when no candidate is inside detectionRange?
// Update() early-returns at "if (candidate == null) { ClearTarget(); return; }" BEFORE the
// DistanceToPlayer assignment, so the property keeps its last value forever.
// If confirmed, PlayerWithin() (rescue Runner abort) and IsIdleSafe() (banter) read a lie.
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.AI;

var enemies = UnityEngine.Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None)
    .Where(e => e != null && e.gameObject.scene.IsValid() && e.Sensor != null).ToArray();
EnemyAI e0 = enemies.FirstOrDefault(e => e.name.StartsWith("Enemy_Melete"));
if (e0 == null) { Debug.Log("PROBE_STALE: no Enemy_Melete"); return; }

GameObject playerGo = GameObject.FindGameObjectWithTag("Player");
var cc = playerGo.GetComponent<CharacterController>();
var ag = e0.GetComponent<NavMeshAgent>();
var sensor = e0.Sensor;

Debug.Log("PROBE_STALE start: enemy=" + e0.name
    + " distProp=" + sensor.DistanceToPlayer.ToString("F2")
    + " real=" + Vector3.Distance(e0.transform.position, playerGo.transform.position).ToString("F2"));

// 1) Put the player 10m from the enemy so the sensor sees a candidate (within detectionRange 15m)
//    and assigns DistanceToPlayer.
NavMeshHit nh;
Vector3 spot = e0.transform.position + Vector3.forward * 10f;
if (NavMesh.SamplePosition(spot, out nh, 8f, NavMesh.AllAreas)) spot = nh.position;
RaycastHit fh;
float floorY = spot.y;
if (Physics.Raycast(spot + Vector3.up * 2f, Vector3.down, out fh, 8f, ~0, QueryTriggerInteraction.Ignore)) floorY = fh.point.y;
playerGo.transform.position = new Vector3(spot.x, floorY + cc.height * 0.5f + 0.05f, spot.z);
await Task.Delay(600);
Debug.Log("PROBE_STALE near:  distProp=" + sensor.DistanceToPlayer.ToString("F2")
    + " real=" + Vector3.Distance(e0.transform.position, playerGo.transform.position).ToString("F2")
    + " target=" + (sensor.CurrentTarget != null ? sensor.CurrentTarget.name : "null"));

// 2) Teleport the player 120m away (well outside detectionRange 15m and loseTargetRange 20m).
//    If the sensor still reports the old small distance, the property is stale.
playerGo.transform.position = new Vector3(spot.x + 120f, playerGo.transform.position.y, spot.z + 120f);
await Task.Delay(900);
float realFar = Vector3.Distance(e0.transform.position, playerGo.transform.position);
Debug.Log("PROBE_STALE far:   distProp=" + sensor.DistanceToPlayer.ToString("F2")
    + " real=" + realFar.ToString("F2")
    + " target=" + (sensor.CurrentTarget != null ? sensor.CurrentTarget.name : "null")
    + " stale=" + (realFar > 40f && sensor.DistanceToPlayer < 20f));
