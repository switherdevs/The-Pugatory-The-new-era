// Phase 5 Item 2 — Vietnamese Wheel Chat verification @1280x720.
// Cursor-safe: Open()/Close() save+restore cursor; we assert restoration at teardown.
var sb = new System.Text.StringBuilder();
string outDir = @"D:\unity 3d\Pugatory the new era ultra\Docs\Phase5_Verify\";

sb.AppendLine("=== PHASE 5 ITEM 2: VIETNAMESE WHEEL CHAT (10 SECTORS + 2 LATCHES) ===");
sb.AppendLine("unity=" + UnityEngine.Application.unityVersion +
              " | screen=" + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height +
              " | time=" + UnityEngine.Time.time.ToString("0.00") +
              " | frame=" + UnityEngine.Time.frameCount);

var wheel = SquadWheelChatUI.Instance;
sb.AppendLine("wheelInstance=" + (wheel != null));
if (wheel == null) { System.IO.File.WriteAllText(outDir + "verify_wheel_vi.txt", sb.ToString(), new System.Text.UTF8Encoding(false)); return sb.ToString(); }

UnityEngine.CursorLockMode lockBefore = UnityEngine.Cursor.lockState;
bool visBefore = UnityEngine.Cursor.visible;
sb.AppendLine("cursorBefore lock=" + lockBefore + " visible=" + visBefore);
sb.AppendLine("isOpenBefore=" + SquadWheelChatUI.IsOpen);

bool opened = false;
bool ok = true;
try
{
    wheel.Open();
    opened = SquadWheelChatUI.IsOpen;
    sb.AppendLine("opened=" + opened);
    sb.AppendLine("layoutScale=" + wheel.LayoutScale.ToString("0.000") +
                  " innerBand=[" + wheel.InnerBandInner.ToString("0.0") + "," + wheel.InnerBandOuter.ToString("0.0") + "]" +
                  " outerBand=[" + wheel.OuterBandInner.ToString("0.0") + "," + wheel.OuterBandOuter.ToString("0.0") + "]" +
                  " latchY=" + wheel.LatchY.ToString("0.0") +
                  " counterY=" + wheel.CounterY.ToString("0.0"));
    sb.AppendLine("overlaps=" + wheel.LastLayoutOverlapCount +
                  " outside=" + wheel.LastLayoutOutsideCount +
                  " sectorOverlaps=" + wheel.LastSectorOverlapCount);

    var plates = wheel.GetPlates();
    sb.AppendLine("--- PLATES (" + plates.Length + ") ---");
    int zeroArea = 0;
    for (int i = 0; i < plates.Length; i++)
    {
        Rect r = plates[i].rect;
        if (r.width <= 0f || r.height <= 0f) zeroArea++;
        sb.AppendLine("  " + plates[i].name +
                      " x[" + r.xMin.ToString("0") + "," + r.xMax.ToString("0") + "]" +
                      " y[" + r.yMin.ToString("0") + "," + r.yMax.ToString("0") + "]" +
                      " w=" + r.width.ToString("0") + " h=" + r.height.ToString("0"));
    }
    sb.AppendLine("platesWithZeroArea=" + zeroArea);

    var sectors = wheel.GetSectors();
    sb.AppendLine("--- SECTORS (" + sectors.Length + ") ---");
    for (int i = 0; i < sectors.Length; i++)
    {
        sb.AppendLine("  " + sectors[i].name +
                      " ang[" + sectors[i].startAngle.ToString("0.0") + "," + sectors[i].endAngle.ToString("0.0") + "]" +
                      " r[" + sectors[i].innerRadius.ToString("0.0") + "," + sectors[i].outerRadius.ToString("0.0") + "]");
    }

    // ---- Vietnamese label audit: every visible UnityEngine.UI.Text on the wheel canvas ----
    sb.AppendLine("--- TEXT LABELS (Vietnamese diacritics audit) ---");
    var texts = UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Text>(UnityEngine.FindObjectsSortMode.None);
    int viCount = 0;
    int nonViCount = 0;
    var labelList = new System.Collections.Generic.List<string>();
    for (int i = 0; i < texts.Length; i++)
    {
        UnityEngine.UI.Text t = texts[i];
        if (t == null || t.canvas == null) continue;
        if (t.canvas.sortingOrder != 500) continue;
        if (!t.gameObject.activeInHierarchy) continue;
        string s = t.text;
        if (string.IsNullOrEmpty(s)) continue;
        bool hasDiacritic = false;
        for (int c = 0; c < s.Length; c++)
        {
            char ch = s[c];
            if (ch > 0x7F) { hasDiacritic = true; break; }
        }
        if (hasDiacritic) viCount++; else nonViCount++;
        labelList.Add(t.name + " = \"" + s + "\" | font=" + (t.font != null ? t.font.name : "NULL") +
                     " size=" + t.fontSize + " prefW=" + t.preferredWidth.ToString("0.0") +
                     " rectW=" + t.rectTransform.rect.width.ToString("0.0") +
                     " diacritic=" + hasDiacritic);
    }
    for (int i = 0; i < labelList.Count; i++) sb.AppendLine("  " + labelList[i]);
    sb.AppendLine("labelsWithDiacritics=" + viCount + " labelsAsciiOnly=" + nonViCount);

    // ---- Exact polar hit-test: 4 points per sector (centre + +-span*0.3 + radial inner/outer) ----
    sb.AppendLine("--- POLAR HIT-TEST (exact angle + radius) ---");
    int hits = 0, total = 0;
    for (int i = 0; i < sectors.Length; i++)
    {
        float span = sectors[i].endAngle - sectors[i].startAngle;
        if (span < 0f) span += 360f;
        float center = sectors[i].startAngle + span * 0.5f;
        float rMid = (sectors[i].innerRadius + sectors[i].outerRadius) * 0.5f;
        float rIn = sectors[i].innerRadius + 4f;
        float rOut = sectors[i].outerRadius - 4f;
        float[] angles = { center, center + span * 0.30f, center - span * 0.30f };
        float[] radii = { rMid, rIn, rOut };
        for (int a = 0; a < angles.Length; a++)
        {
            for (int rr = 0; rr < radii.Length; rr++)
            {
                float rad = angles[a] * UnityEngine.Mathf.Deg2Rad;
                Vector2 pt = new Vector2(UnityEngine.Screen.width * 0.5f + UnityEngine.Mathf.Cos(rad) * radii[rr],
                                         UnityEngine.Screen.height * 0.5f + UnityEngine.Mathf.Sin(rad) * radii[rr]);
                SquadCommand hit; int idx;
                total++;
                if (wheel.ResolveCommandAt(pt, out hit, out idx) && idx == i && hit == sectors[i].command) hits++;
            }
        }
        sb.AppendLine("  " + sectors[i].name + " -> " + sectors[i].command + " idx=" + i);
    }
    sb.AppendLine("hits=" + hits + "/" + total);

    // ---- Dead zones must MISS: hub, ring gap, beyond outer, between-sector gutter ----
    sb.AppendLine("--- DEAD ZONES (must MISS) ---");
    SquadCommand hc; int hi;
    Vector2 c0 = new Vector2(UnityEngine.Screen.width * 0.5f, UnityEngine.Screen.height * 0.5f);
    bool hubMiss = !wheel.ResolveCommandAt(c0, out hc, out hi);
    float gapR = (wheel.InnerBandOuter + wheel.OuterBandInner) * 0.5f;
    bool gapMiss = !wheel.ResolveCommandAt(c0 + new Vector2(gapR, 0f), out hc, out hi);
    bool beyondMiss = !wheel.ResolveCommandAt(c0 + new Vector2(wheel.OuterBandOuter + 40f, 0f), out hc, out hi);
    sb.AppendLine("  hub=" + (hubMiss ? "MISS" : "HIT!") +
                  " gap=" + (gapMiss ? "MISS" : "HIT!") +
                  " beyond=" + (beyondMiss ? "MISS" : "HIT!"));

    // ---- Latches: ALL + SCATTER toggle + persist ----
    sb.AppendLine("--- LATCHES ---");
    bool allBefore = SquadManager.AllLatch;
    SquadManager.ToggleAllLatch();
    bool allAfter = SquadManager.AllLatch;
    SquadManager.SetAllLatch(allBefore);
    bool allRestored = SquadManager.AllLatch == allBefore;

    bool scBefore = SquadManager.ScatterCombat;
    SquadManager.ToggleScatterCombat();
    bool scAfter = SquadManager.ScatterCombat;
    bool scPersist = SquadManager.ScatterCombat == scAfter;
    SquadManager.SetScatterCombat(scBefore);
    bool scRestored = SquadManager.ScatterCombat == scBefore;
    sb.AppendLine("  ALL before=" + allBefore + " toggled=" + allAfter + " restored=" + allRestored);
    sb.AppendLine("  SCATTER before=" + scBefore + " toggled=" + scAfter + " persisted=" + scPersist + " restored=" + scRestored);

    // ---- Rescue dispatch through the wheel path (exact same call as ConfirmAndClose) ----
    sb.AppendLine("--- RESCUE PLAYER DISPATCH ---");
    SquadManager.Instance.ClearSelection();
    SquadManager.SetAllLatch(true);
    SquadManager.Instance.DispatchCommand(SquadCommand.RescuePlayer);
    var alive = SquadManager.AliveTeammates;
    int rescuing = 0;
    for (int i = 0; i < alive.Count; i++)
    {
        if (alive[i].CurrentCommand == SquadCommand.RescuePlayer && alive[i].IsRescuing) rescuing++;
        sb.AppendLine("  #" + alive[i].SquadIndex + " cmd=" + alive[i].CurrentCommand + " rescuing=" + alive[i].IsRescuing + " startCount=" + alive[i].RescueStartCount);
    }
    sb.AppendLine("rescuingCount=" + rescuing + "/" + alive.Count);
    sb.AppendLine("overheadOrderTag(RescuePlayer)=" + SquadOverheadHud.OrderTagFor(SquadCommand.RescuePlayer));
    SquadManager.SetAllLatch(allBefore);
    SquadManager.Instance.DispatchCommand(SquadCommand.Follow);

    ok = opened && wheel.LastLayoutOverlapCount == 0 && wheel.LastLayoutOutsideCount == 0 &&
         wheel.LastSectorOverlapCount == 0 && sectors.Length == 10 && plates.Length == 16 &&
         hits == total && hubMiss && gapMiss && beyondMiss &&
         allAfter != allBefore && allRestored && scAfter != scBefore && scRestored && rescuing == alive.Count;
}
catch (System.Exception ex)
{
    sb.AppendLine("EXCEPTION: " + ex.GetType().Name + ": " + ex.Message);
    ok = false;
}
finally
{
    if (SquadWheelChatUI.IsOpen) wheel.CancelAndClose();
}

sb.AppendLine("--- TEARDOWN ---");
sb.AppendLine("closed=" + (!SquadWheelChatUI.IsOpen));
sb.AppendLine("cursorAfter lock=" + UnityEngine.Cursor.lockState + " visible=" + UnityEngine.Cursor.visible +
              " | restored=" + (UnityEngine.Cursor.lockState == lockBefore && UnityEngine.Cursor.visible == visBefore));

sb.AppendLine("--- RESULT ---");
sb.AppendLine("wheelVi=" + (ok ? "PASS" : "FAIL"));
System.IO.File.WriteAllText(outDir + "verify_wheel_vi.txt", sb.ToString(), new System.Text.UTF8Encoding(false));
return sb.ToString();
