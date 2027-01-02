using UnityEngine;
using UnityEngine.AI;
using System;
using System.Text;
using System.Linq;
using System.Threading.Tasks;
using System.Reflection;
using System.Collections.Generic;

// Probe 30: does the strict-enclosure ring count the enemy's OWN body parts as "walls"?
//
// F2.23 flake evidence (run29): the 8-ray ring at the victim's position hit
//   [1:TestDragPocketWall d=1.17][2:Pack d=0.37][3:Pack d=0.35]
// Pack is a BoxCollider on layer 0 (Default) on the enemy prefab. EnemyTargetSensor.BuildObstacleMask
// only excludes the enemy's own layer and Ally, so layer 0 stays INSIDE the obstacle mask, and
// Physics.Raycast returns the nearest hit - the Pack occludes the real walls behind it.
// CountEnclosingObstacles also counts per ray DIRECTION, so two rays on the same Pack count as two
// "obstacles" even though the docstring promises DISTINCT colliders.
//
// This probe teleports a live enemy into a spot with ZERO world geometry within 4m, then:
//   1. prints the raw ring hits (world vs character-part),
//   2. calls EnemyCoverController.CountEnclosingObstacles with primary=null at that open spot,
//   3. rotates the body in 45-degree steps and re-counts (does the answer depend on facing?),
//   4. disables the body-part colliders and repeats 2-3.
// A correct implementation must return 0 in an empty field, for every facing.

var sb = new StringBuilder();
Action<string> Log = s => sb.AppendLine(s);
var savedLock = Cursor.lockState; var savedVis = Cursor.visible;
float savedTimeScale = Time.timeScale;
Time.timeScale = 1f;

var rescue = UnityEngine.Object.FindFirstObjectByType<EnemyCrippledRescueController>();
if (rescue != null) rescue.enabled = false;
var savedMates = new List<SquadTeammate>();
foreach (var m in UnityEngine.Object.FindObjectsByType<SquadTeammate>(FindObjectsInactive.Include, FindObjectsSortMode.None))
    if (m != null && m.enabled) { m.enabled = false; savedMates.Add(m); }
await Task.Delay(150);

var player = GameObject.FindGameObjectWithTag("Player");
if (player != null)
{
    var ph = player.GetComponent<HealthSystem>();
    if (ph != null) { ph.HoiMau(ph.MauToiDa); }
}

var miCount = typeof(EnemyCoverController).GetMethod(
    "CountEnclosingObstacles", BindingFlags.NonPublic | BindingFlags.Static);
Func<Vector3, Collider, LayerMask, float, float, int> CountAt = (pt, primary, mask, eye, dist) =>
    (int)miCount.Invoke(null, new object[] { pt, primary, mask, eye, dist });

// A collider belongs to a character (enemy / ally / player) rather than to world geometry.
Func<Collider, bool> IsCharacter = c =>
{
    if (c == null) return false;
    if (c.GetComponentInParent<EnemyAI>() != null) return true;
    if (c.GetComponentInParent<SquadTeammate>() != null) return true;
    Transform root = c.transform.root;
    if (root != null && root.CompareTag("Player")) return true;
    return false;
};

var enemy = UnityEngine.Object.FindObjectsByType<EnemyAI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
    .Where(e => e != null && e.isActiveAndEnabled && !e.IsDead && !e.IsMedic && e.Sensor != null)
    .OrderBy(e => player != null ? Vector3.Distance(e.transform.position, player.transform.position) : 0f)
    .FirstOrDefault();
if (enemy == null) { Log("NO ACTIVE ENEMY"); return sb.ToString(); }

var sensor = enemy.Sensor;
LayerMask mask = sensor.ObstacleMask;
float eye = sensor.EyeHeight;
var agent = enemy.Mover != null ? enemy.Mover.Agent : null;
Log("enemy=" + enemy.name + " layer=" + enemy.gameObject.layer
    + " mask=0x" + mask.value.ToString("X8") + " eye=" + eye.ToString("F2")
    + " pos=" + enemy.transform.position.ToString("F2"));

// Ring dump: nearest hit per direction, tagged world vs character-part.
Func<Vector3, string> RingDump = pt =>
{
    Vector3 o = pt + Vector3.up * eye;
    var s = new StringBuilder();
    for (int d = 0; d < 8; d++)
    {
        Vector3 dir = Quaternion.Euler(0f, d * 45f, 0f) * Vector3.forward;
        RaycastHit rh;
        if (Physics.Raycast(o, dir, out rh, 4f, mask, QueryTriggerInteraction.Ignore))
            s.Append("[" + d + ":" + rh.collider.name + " L" + rh.collider.gameObject.layer
                + (IsCharacter(rh.collider) ? " CHAR" : " world") + " d=" + rh.distance.ToString("F2") + "]");
    }
    return s.Length == 0 ? "(no hits)" : s.ToString();
};

// Directions where at least one NON-character collider sits within 4m (the honest wall count).
Func<Vector3, int> WorldDirs = pt =>
{
    Vector3 o = pt + Vector3.up * eye;
    int n = 0;
    for (int d = 0; d < 8; d++)
    {
        Vector3 dir = Quaternion.Euler(0f, d * 45f, 0f) * Vector3.forward;
        var hits = Physics.RaycastAll(o, dir, 4f, mask, QueryTriggerInteraction.Ignore);
        foreach (var h in hits)
        {
            if (h.collider == null || IsCharacter(h.collider)) continue;
            n++;
            break;
        }
    }
    return n;
};

// Find a spot with ZERO world geometry within 4m (open field) on the NavMesh.
Vector3 openSpot = Vector3.zero;
bool foundOpen = false;
Vector3 basePos = enemy.transform.position;
for (int ring = 0; ring < 40 && !foundOpen; ring++)
{
    float ang = ring * 37f;
    float rad = 6f + (ring % 8) * 3f;
    Vector3 cand = basePos + Quaternion.Euler(0f, ang, 0f) * Vector3.forward * rad;
    NavMeshHit nh;
    if (!NavMesh.SamplePosition(cand, out nh, 5f, NavMesh.AllAreas)) continue;
    RaycastHit gh;
    if (!Physics.Raycast(nh.position + Vector3.up * 1f, Vector3.down, out gh, 4f, ~0, QueryTriggerInteraction.Ignore)) continue;
    if (Mathf.Abs(gh.point.y - basePos.y) > 1.5f) continue;
    if (WorldDirs(nh.position) != 0) continue;
    openSpot = nh.position;
    foundOpen = true;
}
if (!foundOpen) { Log("could not find an open spot (all candidates had world geometry within 4m)"); return sb.ToString(); }
Log("openSpot=" + openSpot.ToString("F2") + " worldDirsBeforeMove=" + WorldDirs(openSpot));

// Teleport the enemy there (agent off -> transform -> agent on -> ResetPath -> SyncTransforms).
bool agentWasEnabled = agent != null && agent.enabled;
if (agent != null && agent.enabled) agent.enabled = false;
enemy.transform.position = openSpot;
if (agentWasEnabled) agent.enabled = true;
if (agent != null && agent.isOnNavMesh) { agent.ResetPath(); agent.velocity = Vector3.zero; agent.isStopped = true; }
Physics.SyncTransforms();
await Task.Delay(50);
Physics.SyncTransforms();
Vector3 p = enemy.transform.position;
Log("placed pos=" + p.ToString("F2") + " onNav=" + (agent != null && agent.isOnNavMesh)
    + " worldDirs=" + WorldDirs(p) + " ring=" + RingDump(p));

// Body-part colliders: children that are NOT on the enemy's own (mask-excluded) layer.
var bodyParts = enemy.GetComponentsInChildren<Collider>(true)
    .Where(c => c != null && c.gameObject.layer != enemy.gameObject.layer && !c.isTrigger)
    .ToArray();
Log("bodyPartColliders=" + bodyParts.Length + " -> "
    + string.Join(", ", bodyParts.Select(c => c.name + "@L" + c.gameObject.layer)));

Quaternion savedRot = enemy.transform.rotation;
var countsOn = new List<int>();
var countsOff = new List<int>();
for (int i = 0; i < 8; i++)
{
    enemy.transform.rotation = Quaternion.Euler(0f, i * 45f, 0f) * savedRot;
    Physics.SyncTransforms();
    countsOn.Add(CountAt(enemy.transform.position, null, mask, eye, 4f));
}
Log("CountEnclosingObstacles (primary=null) at OPEN FIELD, 8 facings, pack ENABLED : "
    + string.Join(",", countsOn) + "  min=" + countsOn.Min() + " max=" + countsOn.Max());

foreach (var c in bodyParts) if (c != null) c.enabled = false;
Physics.SyncTransforms();
for (int i = 0; i < 8; i++)
{
    enemy.transform.rotation = Quaternion.Euler(0f, i * 45f, 0f) * savedRot;
    Physics.SyncTransforms();
    countsOff.Add(CountAt(enemy.transform.position, null, mask, eye, 4f));
}
Log("CountEnclosingObstacles (primary=null) at OPEN FIELD, 8 facings, pack DISABLED: "
    + string.Join(",", countsOff) + "  min=" + countsOff.Min() + " max=" + countsOff.Max());
Log("VERDICT: open-field count with body parts enabled = "
    + (countsOn.Max() >= 2 ? ">=2 -> FALSE 'enclosed' POSITIVE" : "ok")
    + "; disabled = " + (countsOff.Max() >= 2 ? ">=2 (still wrong)" : "0 (correct)"));

// Restore.
foreach (var c in bodyParts) if (c != null) c.enabled = true;
enemy.transform.rotation = savedRot;
if (agent != null && agent.enabled) agent.enabled = false;
enemy.transform.position = basePos;
if (agentWasEnabled) agent.enabled = true;
if (agent != null && agent.isOnNavMesh) { agent.ResetPath(); agent.velocity = Vector3.zero; agent.isStopped = true; }
Physics.SyncTransforms();
foreach (var m in savedMates) if (m != null) m.enabled = true;
if (rescue != null) rescue.enabled = true;
Time.timeScale = savedTimeScale;
Cursor.lockState = savedLock; Cursor.visible = savedVis;
return sb.ToString();
