// Recon: enemy positions, navmesh reachability, player warp feasibility.
var sb = new System.Text.StringBuilder();
var mgr = SquadManager.Instance;
mgr.ResolvePlayer();
var pl = mgr.PlayerTransform;
sb.AppendLine("player=" + pl.position.ToString("0.00") + " cc=" + (pl.GetComponent<CharacterController>() != null));
var all = EnemyAI.AllEnemies;
sb.AppendLine("enemies=" + all.Count);
for (int i = 0; i < all.Count; i++)
{
    var e = all[i];
    if (e == null) continue;
    UnityEngine.AI.NavMeshAgent ea = e.GetComponent<UnityEngine.AI.NavMeshAgent>();
    sb.AppendLine("  [" + i + "] " + e.name + " pos=" + e.transform.position.ToString("0.00") +
                  " dead=" + e.IsDead + " state=" + e.CurrentState +
                  " distToPlayer=" + Vector3.Distance(e.transform.position, pl.position).ToString("0.0") +
                  " navAgent=" + (ea != null) + " onNavMesh=" + (ea != null && ea.isOnNavMesh) +
                  " active=" + e.gameObject.activeInHierarchy);
}
// NavMesh probe around enemy 0
if (all.Count > 0)
{
    UnityEngine.AI.NavMeshHit hit;
    bool ok = UnityEngine.AI.NavMesh.SamplePosition(all[0].transform.position + new Vector3(8f, 0f, 8f), out hit, 12f, UnityEngine.AI.NavMesh.AllAreas);
    sb.AppendLine("navProbeNearEnemy0=" + ok + " pos=" + (ok ? hit.position.ToString("0.00") : "n/a"));
    sb.AppendLine("enemy0 hp=" + (all[0].GetComponent<HealthSystem>() != null ? all[0].GetComponent<HealthSystem>().MauHienTai.ToString("0") : "n/a") +
                  " sensor=" + (all[0].Sensor != null) +
                  " sensorTarget=" + (all[0].Sensor != null && all[0].Sensor.CurrentTarget != null ? all[0].Sensor.CurrentTarget.name : "null"));
}
return sb.ToString();
