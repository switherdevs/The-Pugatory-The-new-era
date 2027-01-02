using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.AI;

// Decisive micro-probe: does NavMeshAgent.Warp() stick when updatePosition == false, and what
// happens to transform/nextPosition once updatePosition is restored to true?
// This mirrors exactly what EnemyCrippledRescueController.AnchorVictimOnNavMesh + ReleaseVictim do.

var all = EnemyAI.AllEnemies.ToArray();
var e = all.FirstOrDefault(x => x != null && x.name.StartsWith("Enemy_TamXa"));
if (e == null) { Debug.Log("[PROBE] no Enemy_TamXa"); return; }
var ag = e.GetComponent<NavMeshAgent>();
var bs = e.BodyStatus;

bs.KhoiPhucGayChan();
bs.ApDungGayChan(); // locks the agent: isStopped=true, speed 0

Debug.Log("[PROBE] start pos=" + e.transform.position.ToString("F2")
    + " next=" + ag.nextPosition.ToString("F2")
    + " updPos=" + ag.updatePosition + " onNav=" + ag.isOnNavMesh + " stopped=" + ag.isStopped);

ag.updatePosition = false;
ag.updateRotation = false;

Vector3 raw = e.transform.position + e.transform.forward * 10f;
NavMeshHit hit;
Vector3 target = NavMesh.SamplePosition(raw, out hit, 8f, NavMesh.AllAreas) ? hit.position : raw;
Debug.Log("[PROBE] target=" + target.ToString("F2") + " (raw=" + raw.ToString("F2") + ")");

// --- Case A: transform moved, then Warp, then updatePosition restored (what ReleaseVictim does)
e.transform.position = target;
bool w = ag.Warp(target);
Debug.Log("[PROBE] A after warp=" + w
    + " pos=" + e.transform.position.ToString("F2")
    + " next=" + ag.nextPosition.ToString("F2")
    + " onNav=" + ag.isOnNavMesh);

ag.updatePosition = true;
ag.updateRotation = true;
for (int i = 0; i < 6; i++)
{
    await Task.Delay(30);
    Debug.Log("[PROBE] A frame " + i
        + " pos=" + e.transform.position.ToString("F2")
        + " next=" + ag.nextPosition.ToString("F2")
        + " updPos=" + ag.updatePosition
        + " stopped=" + ag.isStopped + " hasPath=" + ag.hasPath);
}

// --- Case B: Warp only (transform NOT pre-set) while updatePosition == false
ag.updatePosition = false;
Vector3 target2 = target + Vector3.forward * 6f;
NavMeshHit hit2;
target2 = NavMesh.SamplePosition(target2, out hit2, 8f, NavMesh.AllAreas) ? hit2.position : target2;
bool w2 = ag.Warp(target2);
Debug.Log("[PROBE] B after warp=" + w2
    + " pos=" + e.transform.position.ToString("F2")
    + " next=" + ag.nextPosition.ToString("F2"));
ag.updatePosition = true;
for (int i = 0; i < 4; i++)
{
    await Task.Delay(30);
    Debug.Log("[PROBE] B frame " + i
        + " pos=" + e.transform.position.ToString("F2")
        + " next=" + ag.nextPosition.ToString("F2"));
}

// --- Case C: set updatePosition=true FIRST, then Warp (the ordering we replaced)
ag.updatePosition = false;
e.transform.position = target;
ag.updatePosition = true;
Vector3 beforeWarp = ag.nextPosition;
bool w3 = ag.Warp(target);
Debug.Log("[PROBE] C warp=" + w3
    + " pos=" + e.transform.position.ToString("F2")
    + " nextBeforeWarp=" + beforeWarp.ToString("F2")
    + " next=" + ag.nextPosition.ToString("F2"));
for (int i = 0; i < 4; i++)
{
    await Task.Delay(30);
    Debug.Log("[PROBE] C frame " + i
        + " pos=" + e.transform.position.ToString("F2")
        + " next=" + ag.nextPosition.ToString("F2"));
}

Debug.Log("[PROBE] done");
