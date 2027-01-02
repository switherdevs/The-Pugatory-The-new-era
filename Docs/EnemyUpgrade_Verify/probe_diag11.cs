using UnityEngine;
using UnityEngine.AI;
using System;
using System.Text;
using System.Linq;
using System.Threading.Tasks;
using System.Reflection;
using System.Collections.Generic;

var sb = new StringBuilder();
float savedTS = Time.timeScale; Time.timeScale = 1f;
var player = GameObject.FindGameObjectWithTag("Player");
var cc = player.GetComponent<CharacterController>();
var savedPlayerPos = player.transform.position;
var allScene = UnityEngine.Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Include, FindObjectsSortMode.None)
    .Where(e => e != null && e.gameObject.scene.IsValid()).ToArray();
var rescue = UnityEngine.Object.FindFirstObjectByType<EnemyCrippledRescueController>();
if (rescue != null) rescue.enabled = false;
var savedMates = new List<SquadTeammate>();
foreach (var m in UnityEngine.Object.FindObjectsByType<SquadTeammate>(FindObjectsInactive.Include, FindObjectsSortMode.None))
{ if (m != null && m.enabled) { m.enabled = false; savedMates.Add(m); } }

sb.AppendLine("player start @" + player.transform.position.ToString("F2") + " grounded=" + cc.isGrounded
    + " ccHeight=" + cc.height.ToString("F2") + " ccCenter=" + cc.center.ToString("F2"));

// Ground at the enemy platform is y=6.12; the player capsule bottom is position.y - height/2.
Vector3 flat = new Vector3(18.34f, 0f, -139.64f);
RaycastHit gh;
Physics.Raycast(flat + Vector3.up * 20f, Vector3.down, out gh, 60f, ~0, QueryTriggerInteraction.Ignore);
sb.AppendLine("ground at candidate: " + gh.collider.name + " y=" + gh.point.y.ToString("F2"));
float properY = gh.point.y + cc.height * 0.5f + 0.15f;
sb.AppendLine("--- place at properY=" + properY.ToString("F2") + " ---");
player.transform.position = new Vector3(flat.x, properY, flat.z);
for (int i = 0; i < 8; i++)
{
    await Task.Delay(100);
    sb.AppendLine("  t=" + ((i + 1) * 0.1f).ToString("F1")
        + " pos=" + player.transform.position.ToString("F2")
        + " grounded=" + cc.isGrounded + " vel=" + cc.velocity.ToString("F2"));
}

player.transform.position = savedPlayerPos;
foreach (var m in savedMates) if (m != null) m.enabled = true;
Time.timeScale = savedTS;
return sb.ToString();
