// Maximize the Game view so Screen.width/height == targetSize (1280x720). Editor layout only.
var asm = typeof(UnityEditor.Editor).Assembly;
var gvType = asm.GetType("UnityEditor.GameView");
var gv = UnityEditor.EditorWindow.GetWindow(gvType);
var sb = new System.Text.StringBuilder();
sb.AppendLine("before: screen=" + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height +
              " maximized=" + gv.maximized + " focused=" + gv.hasFocus);

gv.maximized = true;
gv.Focus();
UnityEditorInternal.InternalEditorUtility.RepaintAllViews();

string path = @"D:\unity 3d\Pugatory the new era ultra\Docs\Phase5_Verify\verify_gvmax.txt";
System.IO.File.WriteAllText(path, sb.ToString(), new System.Text.UTF8Encoding(false));
return sb.ToString();
