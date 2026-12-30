// Recon for combat test setup: enemy HP, ally weapon state, navmesh near player, warp feasibility.
var sb = new System.Text.StringBuilder();
var mgr = SquadManager.Instance;
mgr.ResolvePlayer();
var pl = mgr.PlayerTransform;
Vector3 p = pl.position;
sb.AppendLine("player=" + p.ToString("0.00") + " eulerY=" + pl.eulerAngles.y.ToString("0.0"));
sb.AppendLine("allLatch=" + SquadManager.AllLatch + " scatter=" + SquadManager.ScatterCombat);

var alive = SquadManager.AliveTeammates;
for (int i = 0; i < alive.Count; i++)
{
    var m = alive[i];
    sb.AppendLine("  ally#" + m.SquadIndex + " " + m.DisplayName + " pos=" + m.transform.position.ToString("0.00") +
                  " dist=" + Vector3.Distance(m.transform.position, p).ToString("0.00") +
                  " cmd=" + m.CurrentCommand + " weapon=" + m.HasWeapon +
                  " attackEnemy=" + (m.AttackEnemy != null ? m.AttackEnemy.name : "null"));
}

// NavMesh probes around the player at 10/14/18 m.
float[] radii = new float[] { 10f, 14f, 18f };
for (int i = 0; i < radii.Length; i++)
{
    float ang = i * 120f + 20f;
    Vector3 cand = p + Quaternion.Euler(0f, ang, 0f) * Vector3.forward * radii[i];
    UnityEngine.AI.NavMeshHit hit;
    bool ok = UnityEngine.AI.NavMesh.SamplePosition(cand, out hit, 8f, UnityEngine.AI.NavMesh.AllAreas);
    sb.AppendLine("  probe r=" + radii[i] + " ang=" + ang + " ok=" + ok + " pos=" + (ok ? hit.position.ToString("0.00") : "n/a") +
                  " flatDistToPlayer=" + (ok ? Vector3.Distance(new Vector3(hit.position.x, 0f, hit.position.z), new Vector3(p.x, 0f, p.z)).ToString("0.00") : "n/a"));
}

// Enemy stats: HP + whether its agent is on the navmesh.
var all = EnemyAI.AllEnemies;
int shown = 0;
for (int i = 0; i < all.Count && shown < 6; i++)
{
    var e = all[i];
    if (e == null || e.IsDead) continue;
    HealthSystem hp = e.GetComponent<HealthSystem>();
    UnityEngine.AI.NavMeshAgent ea = e.GetComponent<UnityEngine.AI.NavMeshAgent>();
    sb.AppendLine("  enemy[" + i + "] " + e.name + " hp=" + (hp != null ? hp.MauHienTai.ToString("0") + "/" + hp.MauToiDa.ToString("0") : "n/a") +
                  " onNavMesh=" + (ea != null && ea.isOnNavMesh) +
                  " state=" + e.CurrentState + " distToPlayer=" + Vector3.Distance(e.transform.position, p).ToString("0.0") +
                  " speed=" + (ea != null ? ea.speed.ToString("0.0") : "n/a"));
    shown++;
}
return sb.ToString();
