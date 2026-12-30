var al = SquadManager.AliveTeammates;
string s = "alive=" + al.Count;
for (int i = 0; i < al.Count; i++)
{
    var p = al[i].transform.Find("HeadPivot");
    if (p == null) { s += "\n" + al[i].name + " NO PIVOT"; continue; }
    var rs = p.GetComponentsInChildren<UnityEngine.Renderer>(true);
    s += "\n" + al[i].name + " renderers=" + rs.Length;
    for (int r = 0; r < rs.Length; r++)
    {
        var rr = rs[r];
        s += " [" + rr.gameObject.name + " enabled=" + rr.enabled + " visible=" + rr.isVisible + " mat=" + (rr.sharedMaterial != null ? rr.sharedMaterial.name : "null") + " layer=" + rr.gameObject.layer + " bounds=" + rr.bounds.size.ToString("0.00") + "]";
    }
}
return s;