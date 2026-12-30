var gv = UnityEditor.EditorWindow.GetWindow(typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.GameView"));
string s = "screen=" + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height +
           " | maximized=" + gv.maximized + " | focused=" + gv.hasFocus +
           " | targetSize=" + typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.GameView")
               .GetProperty("targetSize", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
               .GetValue(gv);
return s;
