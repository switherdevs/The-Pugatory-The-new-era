using UnityEngine;
using System.Text;
using System.Linq;

var sb = new StringBuilder();

// 1) Materials import check
foreach (var path in new[] { "Assets/Material/Enemy/MedicWhite.mat", "Assets/Material/Enemy/MedicChannel.mat", "Assets/Material/Enemy/New Material.mat" })
{
    var mat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(path);
    if (mat == null) { sb.AppendLine("MAT NULL: " + path); continue; }
    sb.AppendLine("MAT " + path + " shader=" + (mat.shader != null ? mat.shader.name : "NULL")
        + " color=" + mat.color
        + " emission=" + (mat.HasProperty("_EmissionColor") ? mat.GetColor("_EmissionColor").ToString() : "n/a")
        + " keywords=[" + string.Join(",", mat.shaderKeywords) + "]");
}

// 2) Prefab check
var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/Phuc/Enemy/Enemy_Medic.prefab");
if (prefab == null) sb.AppendLine("PREFAB NULL");
else
{
    sb.AppendLine("PREFAB " + prefab.name + " children=" + prefab.transform.childCount);
    var chan = prefab.transform.Find("Chan");
    sb.AppendLine("Chan found=" + (chan != null) + " children=" + (chan != null ? chan.childCount : -1));
    if (chan != null)
    {
        for (int i = 0; i < chan.childCount; i++)
        {
            var c = chan.GetChild(i);
            var mr = c.GetComponent<Renderer>();
            sb.AppendLine("  Chan/" + c.name + " active=" + c.gameObject.activeSelf
                + " pos=" + c.localPosition + " scale=" + c.localScale
                + " mat=" + (mr != null && mr.sharedMaterial != null ? mr.sharedMaterial.name + "/" + mr.sharedMaterial.shader.name : "none")
                + " hasCollider=" + (c.GetComponent<Collider>() != null));
        }
    }
    var ctrl = prefab.GetComponent<EnemyMedicController>();
    sb.AppendLine("Controller=" + (ctrl != null));
    if (ctrl != null)
    {
        var f = typeof(EnemyMedicController).GetField("channelIndicator", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var val = f != null ? f.GetValue(ctrl) as GameObject : null;
        sb.AppendLine("channelIndicator field=" + (val != null ? val.name : "null"));
    }
    var tam = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/Phuc/Enemy/Enemy_TamXa.prefab");
    if (tam != null)
    {
        var tamChan = tam.transform.Find("Chan");
        sb.AppendLine("TamXa Chan children=" + (tamChan != null ? tamChan.childCount : -1));
        sb.AppendLine("TamXa has medic white child=" + (tam.GetComponentsInChildren<Renderer>(true).Any(r => r.name == "MedicBand" || r.name == "MedicCrossV" || r.name == "MedicCrossH" || r.name == "MedicChannelBeacon")));
    }
}

// 3) Quad facing probe
var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
var mf = q.GetComponent<MeshFilter>();
var norms = mf.sharedMesh.normals;
sb.AppendLine("QUAD normal[0]=" + (norms.Length > 0 ? norms[0].ToString() : "none"));
UnityEngine.Object.DestroyImmediate(q);

// 4) Font probe
var font = Resources.Load<Font>("Fonts/LiberationSans");
sb.AppendLine("FONT loaded=" + (font != null) + (font != null ? " name=" + font.name : ""));

sb.AppendLine("DONE");
return sb.ToString();
