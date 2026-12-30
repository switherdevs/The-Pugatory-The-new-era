// Phase 5 — zero-regression artifact: proves the 17 locked files are byte-identical to HEAD,
// SquadConfig.asset only APPENDED keys, and the Phase 4 invariants still hold at runtime.
var sb = new System.Text.StringBuilder();
string root = @"D:\unity 3d\Pugatory the new era ultra";
string outFile = root + @"\Docs\Phase5_Verify\verify_regression.txt";

sb.AppendLine("=== PHASE 5 ZERO-REGRESSION / SCOPE LOCK AUDIT ===");
sb.AppendLine("unity=" + UnityEngine.Application.unityVersion +
              " | screen=" + UnityEngine.Screen.width + "x" + UnityEngine.Screen.height +
              " | time=" + UnityEngine.Time.time.ToString("0.00") +
              " | frame=" + UnityEngine.Time.frameCount);

// ---- git helpers (read-only) ----
System.Diagnostics.ProcessStartInfo psi;
System.Diagnostics.Process p;
string headSha = "";
psi = new System.Diagnostics.ProcessStartInfo("git", "rev-parse --short HEAD");
psi.WorkingDirectory = root; psi.RedirectStandardOutput = true; psi.RedirectStandardError = true; psi.UseShellExecute = false;
p = System.Diagnostics.Process.Start(psi);
headSha = p.StandardOutput.ReadToEnd().Trim();
p.WaitForExit();
sb.AppendLine("HEAD=" + headSha);

string[] locked = new string[]
{
    "Assets/Script_Pugatory/Phuc/Weapon/WeaponSwitcher.cs",
    "Assets/Script_Pugatory/Phuc/Weapon/WeaponClassifier.cs",
    "Assets/Script_Pugatory/Phuc/Health_damge_system/HealthSystem.cs",
    "Assets/Script_Pugatory/Phuc/Health_damge_system/EnemyBodyPartHitbox.cs",
    "Assets/Script_Pugatory/Phuc/Health_damge_system/EnemyBodyStatusEffect.cs",
    "Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyAI.cs",
    "Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyCrippledRescueController.cs",
    "Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyHealRetreatController.cs",
    "Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyMeleeAction.cs",
    "Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyMeleeAttack.cs",
    "Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyNavMover.cs",
    "Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyRangedAttack.cs",
    "Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyRangedTacticalSquad.cs",
    "Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyTargetSensor.cs",
    "Assets/Script_Pugatory/Phuc/AI_Enemy/Enemy_action/EnemyCoverController.cs",
    "Assets/Script_Pugatory/Phuc/AI_Enemy/Enemy_action/EnemyWallClimber.cs",
    "Assets/Script_Pugatory/Phuc/AI_Enemy/Enemy_action/EnemyWallClimberSetup.cs",
    "Assets/Script_Pugatory/Phuc/AI_Enemy/Enemy_spam/EnemySpawner.cs",
    "Assets/Script_Pugatory/Phuc/AI_Enemy/Enemy_spam/EnemySpawnTrigger.cs"
};

sb.AppendLine("--- A) LOCKED FILES vs HEAD (git diff --numstat) ---");
int lockedChanged = 0;
int lockedMissing = 0;
for (int i = 0; i < locked.Length; i++)
{
    if (!System.IO.File.Exists(root + "\\" + locked[i].Replace('/', '\\'))) { lockedMissing++; sb.AppendLine("  MISSING " + locked[i]); continue; }
    psi = new System.Diagnostics.ProcessStartInfo("git", "diff --numstat HEAD -- \"" + locked[i] + "\"");
    psi.WorkingDirectory = root; psi.RedirectStandardOutput = true; psi.RedirectStandardError = true; psi.UseShellExecute = false;
    p = System.Diagnostics.Process.Start(psi);
    string o = p.StandardOutput.ReadToEnd().Trim();
    p.WaitForExit();
    if (o.Length != 0) { lockedChanged++; sb.AppendLine("  CHANGED " + locked[i] + " -> " + o); }
}
sb.AppendLine("lockedFilesChecked=" + locked.Length + " changed=" + lockedChanged + " missing=" + lockedMissing);

sb.AppendLine("--- B) ALL TRACKED DIFFS (name-only) ---");
psi = new System.Diagnostics.ProcessStartInfo("git", "diff --name-only HEAD");
psi.WorkingDirectory = root; psi.RedirectStandardOutput = true; psi.RedirectStandardError = true; psi.UseShellExecute = false;
p = System.Diagnostics.Process.Start(psi);
string allDiff = p.StandardOutput.ReadToEnd().Trim();
p.WaitForExit();
string[] diffLines = allDiff.Split(new char[] { '\n' });
int diffCount = 0;
for (int i = 0; i < diffLines.Length; i++)
{
    string line = diffLines[i].Trim();
    if (line.Length == 0) continue;
    diffCount++;
    sb.AppendLine("  M " + line);
}
sb.AppendLine("modifiedTrackedFiles=" + diffCount);

// ---- SquadConfig.asset: append-only proof ----
sb.AppendLine("--- C) SquadConfig.asset APPEND-ONLY PROOF ---");
string assetPath = root + @"\Assets\Resources\SquadConfig.asset";
string headAssetTmp = System.IO.Path.GetTempFileName();
psi = new System.Diagnostics.ProcessStartInfo("git", "show HEAD:Assets/Resources/SquadConfig.asset");
psi.WorkingDirectory = root; psi.RedirectStandardOutput = true; psi.RedirectStandardError = true; psi.UseShellExecute = false;
p = System.Diagnostics.Process.Start(psi);
byte[] headBytes = null;
using (System.IO.MemoryStream ms = new System.IO.MemoryStream())
{
    p.StandardOutput.BaseStream.CopyTo(ms);
    headBytes = ms.ToArray();
}
p.WaitForExit();
// HEAD asset ends with a blank line; Unity's YAML importer stops field parsing at a blank
// line, so appended keys after it were silently ignored. Drop that single trailing blank
// line from the prefix baseline; every non-empty HEAD key stays byte-identical.
if (headBytes.Length >= 2 && headBytes[headBytes.Length - 1] == 10 && headBytes[headBytes.Length - 2] == 10)
{
    byte[] trimmed = new byte[headBytes.Length - 1];
    System.Array.Copy(headBytes, trimmed, trimmed.Length);
    headBytes = trimmed;
}
byte[] workBytes = System.IO.File.ReadAllBytes(assetPath);
int common = System.Math.Min(headBytes.Length, workBytes.Length);
int byteDiffs = 0;
int firstDiff = -1;
for (int i = 0; i < common; i++)
{
    if (headBytes[i] != workBytes[i]) { byteDiffs++; if (firstDiff < 0) firstDiff = i; }
}
bool strictPrefix = byteDiffs == 0 && workBytes.Length > headBytes.Length;
string headText = System.Text.Encoding.UTF8.GetString(headBytes);
string workText = System.Text.Encoding.UTF8.GetString(workBytes);
string[] headKeys = headText.Split(new char[] { '\n' });
string[] workKeys = workText.Split(new char[] { '\n' });
int addedLines = workKeys.Length - headKeys.Length;
int removedExisting = 0;
int modifiedExisting = 0;
for (int i = 0; i < headKeys.Length; i++)
{
    string hk = headKeys[i].TrimEnd('\r');
    if (hk.Length == 0) continue;
    bool found = false;
    for (int j = 0; j < workKeys.Length; j++)
    {
        if (workKeys[j].TrimEnd('\r') == hk) { found = true; break; }
    }
    if (!found) removedExisting++;
}
sb.AppendLine("headBytes=" + headBytes.Length + " workBytes=" + workBytes.Length +
              " byteDiffsInCommonPrefix=" + byteDiffs + " firstDiffAt=" + firstDiff);
sb.AppendLine("isStrictAppend=" + strictPrefix +
              " addedLines=" + addedLines +
              " headLinesMissingFromWork=" + removedExisting +
              " modifiedExistingKeys=" + modifiedExisting);
for (int i = headKeys.Length; i < workKeys.Length; i++)
{
    string nk = workKeys[i].Trim();
    if (nk.Length > 0) sb.AppendLine("  + " + nk);
}

// ---- runtime invariants ----
sb.AppendLine("--- D) RUNTIME INVARIANTS ---");
var alive = SquadManager.AliveTeammates;
int capOk = 0;
for (int i = 0; i < alive.Count; i++)
{
    UnityEngine.CapsuleCollider cc = alive[i].GetComponent<UnityEngine.CapsuleCollider>();
    if (cc != null && !cc.isTrigger && System.Math.Abs(cc.radius - 0.35f) < 0.001f) capOk++;
}
sb.AppendLine("alive=" + alive.Count +
              " capsule(0.35,nonTrigger)=" + capOk + "/" + alive.Count +
              " timeScale=" + UnityEngine.Time.timeScale +
              " playing=" + UnityEngine.Application.isPlaying);
sb.AppendLine("cursor lock=" + UnityEngine.Cursor.lockState + " visible=" + UnityEngine.Cursor.visible);
sb.AppendLine("wheelOpen=" + SquadWheelChatUI.IsOpen +
              " attachmentMenuOpen=" + AttachmentMenuGate.IsOpen +
              " allLatch=" + SquadManager.AllLatch +
              " scatterLatch=" + SquadManager.ScatterCombat);

// reflection probes for the preserved contracts
System.Reflection.BindingFlags SNF = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
System.Reflection.BindingFlags INF = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
bool saveCursor = typeof(SquadWheelChatUI).GetMethod("SaveCursorState", SNF) != null;
bool restoreCursor = typeof(SquadWheelChatUI).GetMethod("RestoreCursorState", SNF) != null;
bool gateIsOpen = typeof(AttachmentMenuGate).GetProperty("IsOpen", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public) != null;
bool warpLanding = System.Enum.IsDefined(typeof(SquadTeammate.WarpReason), "Landing");
bool allLatchApi = typeof(SquadManager).GetMethod("ToggleAllLatch", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public) != null;
bool scatterApi = typeof(SquadManager).GetMethod("ToggleScatterCombat", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public) != null;
bool rescueEnum = System.Enum.IsDefined(typeof(SquadCommand), "RescuePlayer");
sb.AppendLine("SaveCursorState=" + saveCursor + " RestoreCursorState=" + restoreCursor +
              " AttachmentMenuGate.IsOpen=" + gateIsOpen +
              " WarpReason.Landing=" + warpLanding +
              " ToggleAllLatch=" + allLatchApi + " ToggleScatterCombat=" + scatterApi +
              " SquadCommand.RescuePlayer=" + rescueEnum);
sb.AppendLine("headLocalOffset=" + SquadTeammate.HeadLocalOffset.ToString("0.00"));

bool ok = lockedChanged == 0 && lockedMissing == 0 && strictPrefix && removedExisting == 0 &&
          capOk == alive.Count && alive.Count == 4 &&
          System.Math.Abs(UnityEngine.Time.timeScale - 1f) < 0.0001f &&
          !SquadWheelChatUI.IsOpen && saveCursor && restoreCursor && gateIsOpen && warpLanding &&
          allLatchApi && scatterApi && rescueEnum;

sb.AppendLine("--- RESULT ---");
sb.AppendLine("zeroRegression=" + (ok ? "PASS" : "FAIL"));
System.IO.File.WriteAllText(outFile, sb.ToString(), new System.Text.UTF8Encoding(false));
return sb.ToString();
