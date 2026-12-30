// Force the Game view to 1280x720 via UnityEditor reflection (no OS cursor touch).
var asm = typeof(UnityEditor.Editor).Assembly;
var gvType = asm.GetType("UnityEditor.GameView");
var sizesType = asm.GetType("UnityEditor.GameViewSizes");
var sb = new System.Text.StringBuilder();

var gv = UnityEditor.EditorWindow.GetWindow(gvType);
sb.AppendLine("gameView=" + (gv != null));

var singletonType = typeof(UnityEditor.ScriptableSingleton<>).MakeGenericType(sizesType);
var instance = singletonType.GetProperty("instance").GetValue(null);
var groupProp = instance.GetType().GetProperty("currentGroup");
var group = groupProp.GetValue(instance);
var groupType = group.GetType();

var getDisplayTexts = groupType.GetMethod("GetDisplayTexts");
string[] texts = (string[])getDisplayTexts.Invoke(group, null);
var getSize = groupType.GetMethod("GetGameViewSize");
int targetIndex = -1;
for (int i = 0; i < texts.Length; i++)
{
    sb.AppendLine("  size[" + i + "] = " + texts[i]);
    if (texts[i] != null && texts[i].Contains("1280x720") && targetIndex < 0) targetIndex = i;
}
sb.AppendLine("targetIndex=" + targetIndex);

if (targetIndex >= 0)
{
    var sizeType = asm.GetType("UnityEditor.GameViewSize");
    var gvSizes = groupType.GetMethod("GetGameViewSize");
    object sizeObj = gvSizes.Invoke(group, new object[] { targetIndex });
    // Prefer the fixed preset "P4 1280x720" if it exists, else any 1280x720 entry.
    var sizeSelectionCallback = gvType.GetMethod("SizeSelectionCallback",
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
    sizeSelectionCallback.Invoke(gv, new object[] { targetIndex, null });
    sb.AppendLine("callbackInvoked=true");
}

// Read back the current size
var currentSizeProp = gvType.GetProperty("targetSize", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
if (currentSizeProp != null)
{
    object cur = currentSizeProp.GetValue(gv);
    sb.AppendLine("targetSize=" + cur);
}

UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
sb.AppendLine("screenNow=" + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height);

string path = @"D:\unity 3d\Pugatory the new era ultra\Docs\Phase5_Verify\verify_gvsize.txt";
System.IO.File.WriteAllText(path, sb.ToString(), new System.Text.UTF8Encoding(false));
return sb.ToString();
