using UnityEngine;
using UnityEngine.AI;
using System;
using System.Text;
using System.Linq;
using System.Threading.Tasks;
using System.Reflection;
using System.Collections.Generic;

var sb = new StringBuilder();
var player = GameObject.FindGameObjectWithTag("Player");
sb.AppendLine("player=" + player.name + " @" + player.transform.position.ToString("F2")
    + " active=" + player.activeInHierarchy + " layer=" + player.layer);
foreach (var c in player.GetComponentsInChildren<Component>(true))
{
    sb.AppendLine("  comp: " + c.GetType().Name + " enabled=" + (c is Behaviour b ? b.enabled.ToString() : "n/a"));
}
var rb = player.GetComponent<Rigidbody>();
if (rb != null) sb.AppendLine("rb: useGravity=" + rb.useGravity + " isKinematic=" + rb.isKinematic + " constraints=" + rb.constraints);
var cc = player.GetComponent<CharacterController>();
if (cc != null) sb.AppendLine("cc: enabled=" + cc.enabled + " onGround=" + cc.isGrounded);

// Which enemies exist and where (for choosing a rescuer with open ground)
sb.AppendLine("--- enemies ---");
var allScene = UnityEngine.Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None)
    .Where(e => e != null && e.gameObject.scene.IsValid()).ToArray();
foreach (var e in allScene.Where(x => x.name.StartsWith("Enemy_Melete")))
{
    sb.AppendLine("  " + e.name + " @" + e.transform.position.ToString("F2") + " enabled=" + e.enabled + " dead=" + e.IsDead);
}
sb.AppendLine("--- player ground probe ---");
RaycastHit gh;
if (Physics.Raycast(player.transform.position + Vector3.up * 0.5f, Vector3.down, out gh, 200f))
    sb.AppendLine("ground below player: " + gh.collider.name + " @" + gh.point.ToString("F2"));
else sb.AppendLine("no ground below player");
return sb.ToString();
