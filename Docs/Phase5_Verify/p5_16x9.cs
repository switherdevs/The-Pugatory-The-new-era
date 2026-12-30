// Phase 5 Item 2 — native 16:9 sanity check for the Vietnamese wheel.
//   A) switch the Game view to the NATIVE "16:9 Aspect" preset via UnityEditor reflection
//      (editor layout only: no OS window / cursor manipulation), read the real Screen size,
//      confirm it is exactly 16:9 and that the wheel layout keeps overlaps=0 / outside=0 /
//      sectorOverlaps=0 and every label still fits its plate;
//   B) restore the P4 1280x720 preset and re-verify;
//   C) analytic sweep of the layoutScale formula across 16:9 sizes (shrink path below 720p).
// Cursor: Open()/CancelAndClose() save+restore it; asserted at teardown.
var sb = new System.Text.StringBuilder();
string outDir = @"D:\unity 3d\Pugatory the new era ultra\Docs\Phase5_Verify\";
string outFile = outDir + "verify_16x9.txt";

var asm = typeof(UnityEditor.Editor).Assembly;
var gvType = asm.GetType("UnityEditor.GameView");
var gv = UnityEditor.EditorWindow.GetWindow(gvType);
var sizesType = asm.GetType("UnityEditor.GameViewSizes");
var singletonType = typeof(UnityEditor.ScriptableSingleton<>).MakeGenericType(sizesType);
var sizesInstance = singletonType.GetProperty("instance").GetValue(null);
var group = sizesInstance.GetType().GetProperty("currentGroup").GetValue(sizesInstance);
var groupType = group.GetType();
string[] texts = (string[])groupType.GetMethod("GetDisplayTexts").Invoke(group, null);
int idx169 = -1;
int idx720 = -1;
int idx1080 = -1;
for (int i = 0; i < texts.Length; i++)
{
    if (texts[i] == null) continue;
    if (texts[i].Contains("16:9 Aspect") && idx169 < 0) idx169 = i;
    if (texts[i].Contains("1280x720") && idx720 < 0) idx720 = i;
    if (texts[i].Contains("1920x1080") && idx1080 < 0) idx1080 = i;
}
var sizeSel = gvType.GetMethod("SizeSelectionCallback",
    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);

sb.AppendLine("=== PHASE 5 ITEM 2c: NATIVE 16:9 SANITY (WHEEL LAYOUT) ===");
sb.AppendLine("unity=" + UnityEngine.Application.unityVersion +
              " | screen=" + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height +
              " | time=" + UnityEngine.Time.time.ToString("0.00"));
sb.AppendLine("presets: 16:9AspectIdx=" + idx169 + " p4_1280x720Idx=" + idx720);

var wheel = SquadWheelChatUI.Instance;
sb.AppendLine("wheelInstance=" + (wheel != null));
if (wheel == null)
{
    System.IO.File.WriteAllText(outFile, sb.ToString(), new System.Text.UTF8Encoding(false));
    return sb.ToString();
}

UnityEngine.CursorLockMode lockBefore = UnityEngine.Cursor.lockState;
bool visBefore = UnityEngine.Cursor.visible;
bool ok = true;
int w169 = 0, h169 = 0, wBack = 0, hBack = 0;
float k169 = 0f, k720 = 0f;
int ov169 = -1, out169 = -1, sec169 = -1, ovBack = -1, outBack = -1, secBack = -1;
int labelOver169 = -1, labelOver720 = -1;

try
{
    // ---- A) native 16:9 ----
    if (idx169 >= 0)
    {
        sizeSel.Invoke(gv, new object[] { idx169, null });
        gv.maximized = true;
        UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        await System.Threading.Tasks.Task.Delay(400);
    }
    w169 = UnityEngine.Screen.width;
    h169 = UnityEngine.Screen.height;
    bool is169 = (w169 * 9 == h169 * 16);
    bool is169Round = System.Math.Abs(w169 * 9 - h169 * 16) <= 16;
    sb.AppendLine("--- A) NATIVE 16:9 ASPECT ---");
    sb.AppendLine("screen169=" + w169 + "x" + h169 + " exact16x9=" + is169 + " withinRounding=" + is169Round +
                  " ratio=" + ((float)w169 / (float)h169).ToString("0.0000"));

    wheel.Open();
    await System.Threading.Tasks.Task.Delay(250);
    k169 = wheel.LayoutScale;
    ov169 = wheel.LastLayoutOverlapCount;
    out169 = wheel.LastLayoutOutsideCount;
    sec169 = wheel.LastSectorOverlapCount;
    var plates169 = wheel.GetPlates();
    var sectors169 = wheel.GetSectors();
    int zeroArea169 = 0;
    for (int i = 0; i < plates169.Length; i++)
        if (plates169[i].rect.width <= 0f || plates169[i].rect.height <= 0f) zeroArea169++;

    // Every wheel label must still fit its plate at this size.
    labelOver169 = 0;
    float worstSlack169 = 9999f;
    var wtexts = UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Text>(UnityEngine.FindObjectsSortMode.None);
    int diacriticLabels = 0;
    for (int i = 0; i < wtexts.Length; i++)
    {
        UnityEngine.UI.Text t = wtexts[i];
        if (t == null || t.canvas == null) continue;
        if (t.canvas.sortingOrder != 500) continue;
        if (!t.gameObject.activeInHierarchy) continue;
        if (string.IsNullOrEmpty(t.text)) continue;
        float rectW = t.rectTransform.rect.width;
        float slack = rectW - t.preferredWidth;
        if (slack < worstSlack169) worstSlack169 = slack;
        if (t.preferredWidth > rectW + 0.5f) labelOver169++;
        for (int c = 0; c < t.text.Length; c++) { if (t.text[c] > 0x7F) { diacriticLabels++; break; } }
    }
    sb.AppendLine("layoutScale169=" + k169.ToString("0.000") +
                  " overlaps=" + ov169 + " outside=" + out169 + " sectorOverlaps=" + sec169 +
                  " plates=" + plates169.Length + " zeroArea=" + zeroArea169 + " sectors=" + sectors169.Length);
    sb.AppendLine("labelsOverflowingPlate=" + labelOver169 + " worstSlackPx=" + worstSlack169.ToString("0.0") +
                  " labelsWithDiacritics=" + diacriticLabels);
    wheel.CancelAndClose();
    await System.Threading.Tasks.Task.Delay(120);
}
catch (System.Exception ex)
{
    sb.AppendLine("EXCEPTION(A): " + ex.GetType().Name + ": " + ex.Message);
    ok = false;
    if (SquadWheelChatUI.IsOpen) wheel.CancelAndClose();
}

// ---- A2) fixed 1920x1080 preset: a TRUE exact 16:9 render target ----
int w1080 = 0, h1080 = 0, ov1080 = -1, out1080 = -1, sec1080 = -1, labelOver1080 = -1;
float k1080 = 0f;
try
{
    if (idx1080 >= 0)
    {
        sizeSel.Invoke(gv, new object[] { idx1080, null });
        gv.maximized = true;
        UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        await System.Threading.Tasks.Task.Delay(400);
    }
    w1080 = UnityEngine.Screen.width;
    h1080 = UnityEngine.Screen.height;
    sb.AppendLine("--- A2) FIXED 1920x1080 (EXACT 16:9 TARGET) ---");
    sb.AppendLine("screen1080=" + w1080 + "x" + h1080 + " exact16x9=" + (w1080 * 9 == h1080 * 16));
    wheel.Open();
    await System.Threading.Tasks.Task.Delay(250);
    k1080 = wheel.LayoutScale;
    ov1080 = wheel.LastLayoutOverlapCount;
    out1080 = wheel.LastLayoutOutsideCount;
    sec1080 = wheel.LastSectorOverlapCount;
    labelOver1080 = 0;
    float worstSlack1080 = 9999f;
    var wtexts3 = UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Text>(UnityEngine.FindObjectsSortMode.None);
    for (int i = 0; i < wtexts3.Length; i++)
    {
        UnityEngine.UI.Text t = wtexts3[i];
        if (t == null || t.canvas == null) continue;
        if (t.canvas.sortingOrder != 500) continue;
        if (!t.gameObject.activeInHierarchy) continue;
        if (string.IsNullOrEmpty(t.text)) continue;
        float slack = t.rectTransform.rect.width - t.preferredWidth;
        if (slack < worstSlack1080) worstSlack1080 = slack;
        if (t.preferredWidth > t.rectTransform.rect.width + 0.5f) labelOver1080++;
    }
    sb.AppendLine("layoutScale1080=" + k1080.ToString("0.000") +
                  " overlaps=" + ov1080 + " outside=" + out1080 + " sectorOverlaps=" + sec1080 +
                  " labelsOverflowingPlate=" + labelOver1080 + " worstSlackPx=" + worstSlack1080.ToString("0.0"));
    wheel.CancelAndClose();
    await System.Threading.Tasks.Task.Delay(120);
}
catch (System.Exception ex)
{
    sb.AppendLine("EXCEPTION(A2): " + ex.GetType().Name + ": " + ex.Message);
    ok = false;
    if (SquadWheelChatUI.IsOpen) wheel.CancelAndClose();
}

try
{
    // ---- B) restore the 1280x720 preset ----
    if (idx720 >= 0)
    {
        sizeSel.Invoke(gv, new object[] { idx720, null });
        gv.maximized = true;
        UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        await System.Threading.Tasks.Task.Delay(400);
    }
    wBack = UnityEngine.Screen.width;
    hBack = UnityEngine.Screen.height;
    sb.AppendLine("--- B) RESTORED 1280x720 ---");
    sb.AppendLine("screenBack=" + wBack + "x" + hBack + " exact16x9=" + (wBack * 9 == hBack * 16));

    wheel.Open();
    await System.Threading.Tasks.Task.Delay(250);
    k720 = wheel.LayoutScale;
    ovBack = wheel.LastLayoutOverlapCount;
    outBack = wheel.LastLayoutOutsideCount;
    secBack = wheel.LastSectorOverlapCount;
    labelOver720 = 0;
    float worstSlack720 = 9999f;
    var wtexts2 = UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Text>(UnityEngine.FindObjectsSortMode.None);
    for (int i = 0; i < wtexts2.Length; i++)
    {
        UnityEngine.UI.Text t = wtexts2[i];
        if (t == null || t.canvas == null) continue;
        if (t.canvas.sortingOrder != 500) continue;
        if (!t.gameObject.activeInHierarchy) continue;
        if (string.IsNullOrEmpty(t.text)) continue;
        float rectW = t.rectTransform.rect.width;
        float slack = rectW - t.preferredWidth;
        if (slack < worstSlack720) worstSlack720 = slack;
        if (t.preferredWidth > rectW + 0.5f) labelOver720++;
    }
    sb.AppendLine("layoutScale720=" + k720.ToString("0.000") +
                  " overlaps=" + ovBack + " outside=" + outBack + " sectorOverlaps=" + secBack +
                  " labelsOverflowingPlate=" + labelOver720 + " worstSlackPx=" + worstSlack720.ToString("0.0"));
    wheel.CancelAndClose();
    await System.Threading.Tasks.Task.Delay(120);
}
catch (System.Exception ex)
{
    sb.AppendLine("EXCEPTION(B): " + ex.GetType().Name + ": " + ex.Message);
    ok = false;
    if (SquadWheelChatUI.IsOpen) wheel.CancelAndClose();
}

// ---- C) analytic sweep of the SAME formula RecomputeLayout() uses ----
// needV / needH are the authored 1280x720 design constants in SquadWheelChatUI:
//   needV = max(outerBandOuter + gap + latchH, outerBandOuter + gap + counterH) = 250+10+38 = 298
//   needH = max(outerBandOuter + outerLabelW/2, counterW/2 + gap + legendW, latchW + gap/2)
//         = max(316, 270, 195) = 316
//   k     = clamp(min((h/2 - 10 - 12)/needV, (w/2 - 10 - 12)/needH), 0.30, 1.0)
sb.AppendLine("--- C) 16:9 SWEEP (layoutScale formula, shrink path) ---");
float needV = 298f;
float needH = 316f;
float marginPlusPad = 22f;
int[] sw = { 640, 854, 960, 1280, 1600, 1920, 2560, 3840 };
int sweepOk = 0;
for (int i = 0; i < sw.Length; i++)
{
    int w = sw[i];
    int h = (w * 9) / 16;
    // Same clamps as RecomputeLayout(): availV/availH floor at 40, k clamped to [0.30, 1.0].
    float availV = UnityEngine.Mathf.Max(40f, h * 0.5f - marginPlusPad);
    float availH = UnityEngine.Mathf.Max(40f, w * 0.5f - marginPlusPad);
    float k = UnityEngine.Mathf.Clamp(UnityEngine.Mathf.Min(availV / needV, availH / needH), 0.30f, 1.0f);
    // Half-extents of the union of every plate at scale k, incl. the bracket pad.
    float halfNeededV = needV * k + marginPlusPad;
    float halfNeededH = needH * k + marginPlusPad;
    bool fitsV = halfNeededV <= h * 0.5f + 0.01f;
    bool fitsH = halfNeededH <= w * 0.5f + 0.01f;
    bool verticalBinds = (availV / needV) <= (availH / needH);
    if (fitsV && fitsH) sweepOk++;
    sb.AppendLine("  " + w + "x" + h +
                  " k=" + k.ToString("0.000") +
                  " halfV=" + halfNeededV.ToString("0.0") + "/" + (h * 0.5f).ToString("0") +
                  " halfH=" + halfNeededH.ToString("0.0") + "/" + (w * 0.5f).ToString("0") +
                  " fits=" + (fitsV && fitsH) + " verticalBinds=" + verticalBinds);
}
sb.AppendLine("sweepFits=" + sweepOk + "/" + sw.Length);

sb.AppendLine("--- TEARDOWN ---");
sb.AppendLine("closed=" + (!SquadWheelChatUI.IsOpen));
sb.AppendLine("cursorAfter lock=" + UnityEngine.Cursor.lockState + " visible=" + UnityEngine.Cursor.visible +
              " | restored=" + (UnityEngine.Cursor.lockState == lockBefore && UnityEngine.Cursor.visible == visBefore));
sb.AppendLine("finalScreen=" + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height);

ok = ok && w169 > 0 && h169 > 0 &&
     System.Math.Abs(w169 * 9 - h169 * 16) <= 16 &&
     ov169 == 0 && out169 == 0 && sec169 == 0 && labelOver169 == 0 &&
     w1080 == 1920 && h1080 == 1080 &&
     ov1080 == 0 && out1080 == 0 && sec1080 == 0 && labelOver1080 == 0 &&
     wBack == 1280 && hBack == 720 &&
     ovBack == 0 && outBack == 0 && secBack == 0 && labelOver720 == 0 &&
     sweepOk == sw.Length && !SquadWheelChatUI.IsOpen &&
     UnityEngine.Cursor.lockState == lockBefore && UnityEngine.Cursor.visible == visBefore;

sb.AppendLine("--- RESULT ---");
sb.AppendLine("native16x9=" + (ok ? "PASS" : "FAIL"));
System.IO.File.WriteAllText(outFile, sb.ToString(), new System.Text.UTF8Encoding(false));
return sb.ToString();
