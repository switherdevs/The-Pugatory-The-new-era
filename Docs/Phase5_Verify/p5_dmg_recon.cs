// Recon: player HP pool + enemy attack damage to size the combat test window safely.
var sb = new System.Text.StringBuilder();
var mgr = SquadManager.Instance;
mgr.ResolvePlayer();
var pl = mgr.PlayerTransform;
HealthSystem php = pl.GetComponent<HealthSystem>();
if (php == null) php = pl.GetComponentInParent<HealthSystem>();
sb.AppendLine("playerHP=" + (php != null ? php.MauHienTai.ToString("0") + "/" + php.MauToiDa.ToString("0") + " dead=" + php.DaChet : "n/a"));

var all = EnemyAI.AllEnemies;
for (int i = 0; i < all.Count && i < 3; i++)
{
    var e = all[i];
    if (e == null) continue;
    var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
    sb.AppendLine("enemy " + e.name + " type=" + e.GetType().Name);
    foreach (var c in e.GetComponents<MonoBehaviour>())
    {
        if (c == null) continue;
        sb.AppendLine("   comp " + c.GetType().Name);
        if (c.GetType().Name == "EnemyMeleeAttack" || c.GetType().Name == "EnemyRangedAttack")
        {
            foreach (var f in c.GetType().GetFields(flags))
            {
                if (f.Name.ToLower().Contains("damage") || f.Name.ToLower().Contains("range") || f.Name.ToLower().Contains("cooldown") || f.Name.ToLower().Contains("rate"))
                    sb.AppendLine("      " + f.Name + " = " + f.GetValue(c));
            }
        }
    }
}
return sb.ToString();
