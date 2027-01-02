# Enemy Upgrade Verification Report — Fix 1..4 + Upgrade (Threshold 1..5) + Fix Bug 1/2 (drag thật + Medic-call priority)

Ngày: 2027-01-02 (đợt 3 — Fix Bug 1/2; đợt upgrade 2027-01-01; Fix 1..3 viết 2026-12-31)
Scope: 4 defect thật — (1) Medic identity prefab-backed + channel indicator, (2) mobility lock thật khi gãy chân, (3) visible speech cue cho banter, (4) báo cáo trung thực — **+ đợt upgrade AI**: Banter 50/50 roll + telemetry, Safe Drag & Anchor (snap 2.5m / prune cooldown / NavMesh walkable), Split Roles (Dragger + Runner TTL 7s), Medic anti-ping-pong (reacquire 4s / switch 4s / reject 5s), Cursor anti-hijack audit — **+ đợt 3 (Bug 1/2 thật, đo bằng probe PlayMode)**: (Bug 1) đồng đội kéo được xác gãy chân vào chỗ kín/trên cao thật; (Bug 2) Runner đi gọi Medic không còn bị hệ khác giành quyền điều khiển — ưu tiên Medic-call tuyệt đối tới khi xong / fail / hết hạn / nguy hiểm chí mạng.
Baseline: `42cf631` (HEAD hiện tại, mọi thay đổi chưa commit). **Đính chính:** bản report trước ghi baseline `f4f5a68` — đó là commit cha; `Enemy_Medic.prefab`, `EnemyIdleBanterController.cs`, `EnemyMedicController.cs` chỉ tồn tại từ `42cf631` (`git cat-file -e f4f5a68:...` → `fatal: path ... does not exist`), nên cột "Before" thực tế là `42cf631`.

---

## (a) Tooling Used

| Tool | Loại | Dùng? | Việc đã làm / Lý do skip |
|---|---|---|---|
| `unity` CLI (`editor.playmode start/stop`) | MCP/CLI bridge | CÓ | Vào/ra PlayMode sạch trước mỗi lần eval (tránh script cũ còn treo). |
| `unity command script eval --file ... --auto-import --timeout 400\|500\|600` | MCP/CLI bridge | CÓ | Chạy harness PlayMode thật trong Editor. 4 lần fresh liên tiếp sau fix cuối: `SUMMARY pass=78 fail=0` (`run32`/`run33`/`run34`/`run35`, 2027-01-02). |
| `unity command script eval --file probe_*.cs` | MCP/CLI bridge | CÓ | 30 probe PlayMode (probe 1..30) để **chứng minh root cause** trước khi sửa, rồi đo lại after. Ghi chú: CLI trả exit code 1 dù thành công nếu stdout có warning; harness in kết quả ra **stdout** (không có file log) nên mọi lần chạy đều `Tee-Object -FilePath`. |
| `unity command script recompile` + `recompile_status` | MCP/CLI bridge | CÓ | Bắt buộc sau mỗi lần sửa file trong `Assets/`. Kết quả cuối (đợt 3): `status: completed`, `failed: false`, `errors: []`, `compilationFailed: false`. |
| `unity command editor.playmode status` | MCP/CLI bridge | KHÔNG | Không tồn tại trong bản CLI này (đã thử, lỗi). Dùng `start`/`stop` + sleep. |
| `unity pipeline editors` | MCP/CLI bridge | CÓ | Kiểm `serverReachable` trước khi eval — sau `playmode start` phải chờ ~20s, nếu không sẽ gặp `Error: Found a running Unity Editor with the Pipeline package installed, but its Pipeline server isn't reachable`. |
| MCP `codebase-memory-mcp` (`list_projects`, `search_graph`, `query_graph`) | MCP | CÓ | Index sẵn `D-unity-3d-Pugatory-the-new-era-ultra` (6520 nodes / 29151 edges). `search_graph "KhoiPhucGayChan"` → 1 method; `query_graph` chứng minh chỉ `EnemyMedicController.CompleteRestore` gọi `KhoiPhucGayChan` trong `Assets/` (2 rows: `CompleteRestore→KhoiPhucGayChan`, `GhiNhanTrungChan→ApDungGayChan`) = cross-check cho F4.2/F4.3. **Lỗi đã gặp:** lần đầu gọi `search` sai schema → `Invalid input for tool 'search': SchemaError(Expected object)`; `trace_path` với `direction:"callers"` → `Error: Invalid arguments ... direction: Expected "inbound" | "outbound" | "both"`. Đã sửa bằng cách gọi đúng signature (`search_graph` + `query_graph`). |
| MCP `context7` (`resolve-library-id`, `query-docs`) | MCP | CÓ | Tra `NavMeshAgent.isStopped` / `velocity` (Unity 6000.6 docs, lib `/websites/unity_en-us_engine_6000_6`) để xác nhận thứ tự `ResetPath()` → `velocity=0` → `isStopped=true` và việc set `velocity` ghi đè simulation là đúng hướng thiết kế của Fix 2. |
| MCP `unityMCP` (`read_console`, `manage_scene`) | MCP | CÓ | Sau lần chạy 74/74: `read_console(types:["error"])` → `Retrieved 0 log entries`; `manage_scene(get_active)` → `SampleScene`, `isDirty:false`, `rootCount:30`. **Lỗi đã gặp:** `manage_editor({action:"get_state"})` → `Invalid arguments ... action: Expected "telemetry_status" | ... | "stop"` (không có `get_state`), nên không dùng để đọc trạng thái PlayMode; dùng CLI `editor.playmode`. |
| Subagent (`general`, `explore`, ...) | Agent | KHÔNG | Scope nhỏ, 11 file, tự đọc trực tiếp rẻ hơn và không mất context file:line. |
| Skill tool | Skill | CÓ (đợt 3) | Đợt trước ghi "KHÔNG — skill list không load được" (`Unable to load skill list`). **Đợt 3 kiểm lại: `skill` tool hoạt động** (`skill id=verification-before-completion` load được) → đã dùng `verification-before-completion` để chốt quy tắc "không claim pass khi chưa chạy lại lệnh verify fresh". |
| `experimental_image_generate` | Image gen | KHÔNG | Task code/prefab, không cần ảnh. |
| Web search / webfetch | Web | KHÔNG | Không cần tra cứu ngoài; mọi API đã có trong repo (context7 đã đủ cho NavMeshAgent). |
| Unity Editor MCP scene tools (`unityMCP_*` mutate) | MCP | KHÔNG | Prefab/scene sửa bằng text YAML có kiểm soát fileID + verify bằng harness đọc runtime; tránh rủi ro resave toàn scene (`SampleScene.unity` giữ nguyên `git diff` rỗng). Chỉ dùng `read_console`/`manage_scene(get_active)` để đọc. |
| `git` | CLI | CÓ | Đối chiếu before/after metric (`git show HEAD:<file>`), audit scope lock (`git status --porcelain -- Assets`), đếm object prefab (90 → 106). |
| MCP re-check (đợt 3, 2027-01-02) | MCP | CÓ | `codebase-memory-mcp.list_projects` OK (6 project, có `D-unity-3d-Pugatory-the-new-era-ultra`); `search_graph "CountEnclosingObstacles"` → 1 method (`EnemyCoverController.cs 818-881`); `query_graph MATCH (a)-[e]->(b) WHERE b.name='IsEnclosedCover'` → 11 rows, trong đó caller **production** chỉ gồm: `TryFindEnclosedCover` (`EnemyCoverController.cs`), `IsInVerifiedEnclosedCover` (`EnemyMedicController.cs`), `ResolveBodyDropPoint` + `AnchorVictimOnNavMesh` (`EnemyCrippledRescueController.cs`) → **chứng minh thay đổi enclosure chỉ chạm đường rescue/medic, không chạm `FindCoverPoint` baseline**. `query_graph` cho `CountEnclosingObstacles` → chỉ `TryFindEnclosedCover` + `IsEnclosedCover` (cùng file) → đúng scope. `unityMCP.read_console(types:["error"])` → `Retrieved 0 log entries`. **Lỗi gặp lại:** `search` (Code Mode) → `Invalid input for tool 'search': SchemaError(Expected object)` — workaround bằng gọi trực tiếp `tools["codebase-memory-mcp"].search_graph/query_graph`. |

---

## (b) Exact Technical Specs & Before/After Metrics

### Fix 1 — Medic visual identity (prefab-backed) + channel indicator

| Hạng mục | Before (HEAD `42cf631`) | After |
|---|---|---|
| Object trong `Enemy_Medic.prefab` | 90 YAML objects | 106 objects (+16: 4 GO + 4 Transform + 4 MeshFilter + 4 MeshRenderer) |
| Mesh identity Medic | 0 (`MedicBand`/`MedicCross*` không tồn tại) | 4 child GO dưới `Chan`: `MedicBand` (fileID `...0001`), `MedicCrossV` (`...0011`), `MedicCrossH` (`...0021`), `MedicChannelBeacon` (`...0031`) |
| Material | không có | `MedicWhite.mat` (guid `b7c1d4e8a2f34c6b9d0e1a5f7c83b294`, URP Lit, trắng trung tính, không cyan) + `MedicChannel.mat` (guid `c3f8a1d6e4b24f7c9a0d5e2b8f61c473`, URP Lit emissive xanh-lục). 4 material ref trong prefab |
| Collider trên mesh visual | — | 0 (không lệch hitbox) |
| Channel indicator | 0 field `channelIndicator` trong `EnemyMedicController` | `channelIndicator: {fileID: 7100000000000000031}`, `indicatorPulseAmount=0.25`, `indicatorPulseSpeed=4`; beacon `m_IsActive: 0` trong prefab |
| Distinct khỏi `Enemy_TamXa.prefab` | — | `Enemy_TamXa` không chứa mesh nào trong 4 mesh trên (F1.5 PASS) |
| Pulse | — | scale đổi theo `1 + sin(t*speed)*amount` (clamp 0..0.6), KHÔNG Animator (F1.13 PASS) |
| Scene instances | 2 (`Enemy_Medic_1`, `Enemy_Medic_2`) | 2 (không đổi; `SampleScene.unity` không bị sửa trong session này — `git diff` rỗng) |

### Fix 2 — Mobility lock thật khi gãy chân (chỉ Medic 30s mới mở)

| Hạng mục | Before (HEAD) | After |
|---|---|---|
| `DangKhoaDiChuyen` | `=> dangBiChoang` (bỏ qua gãy chân) | `=> dangBiChoang \|\| dangBiGayChan` |
| `HeSoTocDoHienTai` khi gãy chân | `min(heSoLamCham, 0.45)` → còn **45%** tốc độ | **0** (khoá tuyệt đối) |
| `agent.speed` khi gãy chân | 45% tốc độ gốc, agent vẫn chạy | `0`, `isStopped=true`, `hasPath=false` (F2.3 PASS) |
| `EnemyNavMover.MoveTo` | chỉ chặn khi `Agent.isStopped && !DangBiKhoaDiChuyen()` → vẫn cấp destination | `DangBiKhoaDiChuyen()` → `return false`, `hasDestination=false`, `ResetPath()` rồi `isStopped=true` (F2.4 PASS) |
| `EnemyNavMover.Stop` | `isStopped=true; ResetPath();` → **ResetPath xoá cờ stop** | `ResetPath()` trước → `isStopped=true` sau |
| Re-lock mỗi frame | không có | `EnemyBodyStatusEffect.Update` khi `DangKhoaDiChuyen`: `ResetPath()` → `velocity=0` → `isStopped=true` (F2.5 PASS) |
| `CapNhatTocDoDiChuyen` | early-return khi `tocDoCoSo<=0.01` → giữ speed cũ (trượt) | ghi `speed=0` khi bị khoá, kể cả thiếu `EnemyBodyStatusEffect` (fallback trong `EnemyAI`) |
| Chase state khi gãy chân | vẫn `HandleChase` (tự bò) | `HandleCrippledHold()`: `mover.Stop()`, chỉ xoay + melee/ranged nếu có LOS; drift < 0.05m (F2.6, F2.7 PASS) |
| Cover / squad / climber / heal-retreat | vẫn điều khiển agent | `EnemyCoverController.TickCover` → `AbandonCover()` + false (F2.8); `EnemyRangedTacticalSquad.TickMember` giữ khoá (F2.9); `EnemyWallClimber` từ chối start (F2.10) + abort mid-climb (F2.11); `EnemyHealRetreatController.DatTocDoAgent(9)` không nâng được speed (F2.11b) |
| Drag (khiên vác) | — | vẫn hoạt động: `ActiveDragCount=1`, `phase=Dragging hasCover=True`, `moved=9.069m` trong khi `agent.isStopped=True speed=0.00` (F2.14/14b/15 PASS) |
| Drag có heal/clear cripple? | — | KHÔNG: HP 100.0 → 100.0, `DangBiGayChan=True` (F2.16 PASS) |
| Mở khoá | — | chỉ `EnemyMedicController` gọi `KhoiPhucGayChan` (F4.2, F4.3 PASS); sau restore: `DangKhoaDiChuyen=false`, `speed=10.00`, `MoveTo` nhận path (F2.12, F2.13 PASS) |
| Medic channel | 30s (không đổi) | 30s, `coverPauseGrace=4`, cap `MaxActiveMedics=2`, abort khi hit (F1.15 PASS) hoặc grenade |

### Fix 3 — Visible social banter cue (code-only)

| Hạng mục | Before (HEAD) | After |
|---|---|---|
| LOC `EnemyIdleBanterController.cs` | 305 dòng (`42cf631`) | 567 dòng (+265/-3 per `git diff --numstat`) |
| Speech cue | **0** (grep `TextMesh\|Cue\|Bubble` chỉ khớp 1 dòng `RescueTick`) | `CreateCue()`: `TextMesh` (font `Resources.Load<Font>("Fonts/LiberationSans")`, fontSize 48, characterSize 0.05, anchor LowerCenter) + child `BanterBubble` Quad (URP/Unlit, scale 2.6×0.62, alpha 0.72) |
| Số câu thoại | không có (chỉ xoay đầu) | 8 câu (`BanterLines`) |
| Parent | — | `BanterCue` parent = speaker transform (`parentOk=True`) |
| Sway | 0 | `cueSwayAmplitude=0.06`, `cueSwaySpeed=2.6`, `bodySwayDegrees=3.5`, `bodySwaySpeed=3.4`; đo drift thực 0.0501–0.1042 (F3.3 PASS) |
| Billboard | — | `UpdateOneCue` xoay về `Camera.main` |
| Cue uptime đo được | 0 | `VisibleCueCount==2` trong glance window (F3.2 PASS) |
| Pair params | 2–4m, cooldown 8–16s, glance 0.6–1.2s, interval 3–6s, abortRadius 15m | giữ nguyên (không đổi) |
| Abort khi grenade | có pair abort | pair=0, cue=0 ngay, `aGren=True bGren=True` (F3.5 PASS) |
| Abort khi player ≤15m | có | pair=0, cue=0 ngay (F3.6 PASS) |
| Animator | 0 | 0 (F3.4 PASS) |

### Upgrade đợt 2 — Threshold 1..5 (Before = `42cf631`, After = working tree)

| Hạng mục | Before (`42cf631`) | After |
|---|---|---|
| **T1 — Banter 50/50 roll** | Không có roll: `42cf631` chỉ có `nextGlanceTime`/`glanceEndTime`, grep `banterRollChance\|Random.value\|TotalBanter` = 0 hit. Mọi cycle đều glance. | `DefaultBanterRollChance = 0.5f`, `[SerializeField] banterRollChance = 0.5f`; mỗi cycle `TotalBanterRolls++` rồi `if (Random.value >= Mathf.Clamp01(banterRollChance)) { TotalBanterSkips++; ... }` → skip chỉ chờ cycle kế (`NextCycleDelay()` 8–16s), **không `failStreak`** (F1.18 PASS: `const=0.50 live=0.50 noFailStreak=True`). |
| T1 — telemetry | 0 counter | `TotalBanterRolls`, `TotalBanterSkips`, `TotalBanterTriggers` (static, có `ResetBanterTelemetry`). Đo thật: chance=0 → `rolls+13 skips+13 triggers+0 cues=0 glancing=0` (F1.16); chance=1 → `rolls+2 triggers+2 skips+0` (F1.17). |
| **T2 — Safe Drag & Anchor: snap** | `CompleteDrag`: `NavMesh.SamplePosition(coverPoint, 1.5f)`; nếu fail thì `victim.transform.position = pair.coverPoint` **kể cả khi off-mesh** → có thể strand body ngoài NavMesh. Không có `snapMax`. | `snapMax = 2.5f`; nếu `FlatDistance(victim, coverPoint) > snapMax` → `TotalSnapAborts++`, set `pairBlockedUntil[victim] = now + pairRetryCooldown`, `AbortPair(pair, "snap exceeded at release")` (F2.21 PASS: `snapAborts+1 pairs=0 busy=False`). Sample bán kính `snapMax`; fail → `pairBlockedUntil` + `AbortPair("cover point left navmesh")` (F2.22 PASS). |
| T2 — drag timeout / prune | `pairBlockedUntil` chỉ ghi, **không bao giờ prune** (grep `Prune` = 0 hit trong HEAD) → dictionary phình vô hạn. | `PruneCooldownTables(now)` gọi mỗi `MaintainPairs` tick: xoá entry hết hạn/`null` (F2.18 PASS: `before=1 after=0`). Snap abort khi drag vượt `snapMax` + timeout → `pairBlockedUntil` (F2.17 PASS: `blockedFor=3.0s`). |
| T2 — off-mesh release | `ReleaseVictim`: nếu `!sampled` thì **không làm gì** → body nằm ngoài NavMesh, `agent.Warp` không chạy. | Fallback 3 tầng: `lastSafePosition` → `rescuer.transform.position` (nếu rescuer agent on-mesh) → nếu vẫn không có thì `TotalOffMeshReleases++`. Sau đó `agent.ResetPath(); agent.isStopped = true;` (đúng thứ tự — `ResetPath` xoá cờ stop nên phải set sau). F2.19 PASS (`onNavMesh=True distToRescuer=0.00`), F2.20 PASS (`offMeshReleases+1 onNavMesh=True`). |
| T2 — NavMesh walkable | Không kiểm tra `coverPoint` còn trên NavMesh lúc release. | `SampleNavMeshRadii` + `NavMesh.SamplePosition(..., snapMax)`; guard `offMeshTolerance = 2.5f`; guard độ lệch `FlatDistance(rescuer, victim) > max(5, maxPairDistance)` khi tick drag (dòng 370/381). |
| **T3 — Split Roles (Dragger + Runner)** | Không có Runner: grep `Runner\|runner` trong `EnemyCrippledRescueController.cs` @ `42cf631` = **0 hit**. Một call chỉ có 1 rescuer kéo. | Mỗi call tối đa **1 Dragger + 1 Runner** (F3.7 PASS: `dragger=Enemy_Melete runner=Enemy_Melete runnerVictim=Enemy_TamXa pairs=1 runners=1`). `CreateRunnerCall` → `expireTime = Time.time + max(1, runnerTtl)`, `runnerTtl = 7f`. |
| T3 — Runner TTL | — | Hết TTL → `TotalRunnerTtlReleases++`, `ReleaseRunner` chỉ nhả **role Runner**, **pair Dragger còn nguyên**, call không abort; set `runnerBlockedUntil[victim] = now + runnerRetryCooldown` (F3.8 PASS: `ttl+1 runners=0 pairs=1 runnerBlocked=True pairBlocked=False`). `runnerRetryCooldown = 4f` → đo `window=3.96s` (F3.9 PASS). |
| T3 — Runner abort | — | Grenade → `ReleaseRunner(call, "grenade")` (F3.10 PASS: `runners=0 playerAborts+0`); Player ≤ 15m → `TotalRunnerPlayerAborts++` (F3.11 PASS: `playerAborts+1 victimDist=6.2`). Ngưỡng chốt: `runnerTtl=7.0 retry=4.0 nominate=3.5 playerAbort=15.0 snap=2.5 offMesh=2.5` (F3.12 PASS). |
| **T4 — Medic anti-ping-pong** | `Abort()` chỉ `victim.RescueBusy=false; phase=Idle; victim=null;` — **không cooldown** (grep `reacquireCooldown\|switchCooldown\|callRejectCooldown\|IsCallRejected` @ `42cf631` = 0 hit). Medic bắt lại victim ngay frame sau. | `reacquireCooldown = 4f` theo `(medic, victim)` (`reacquireBlockedUntil`), `switchCooldown = 4f` (`switchBlockedUntil` + `lastVictim`), `callRejectCooldown = 5f` (`s_callRejects` static theo `(call, medic)`). `Abort()` gọi `StartCooldownsAfterChannel(abortedVictim)` cho **mọi** lý do abort (hit/grenade/cover/pause). F4.5 PASS: `window=4.00s switchWindow=4.00s reacquireBlocked+1 acquired=False`; F4.6 PASS: hết window acquire lại được. |
| T4 — switch cooldown | — | F4.7 PASS: `acquired=False switchBlocked+1 victim2Crippled=True dist=3.0`; F4.8 PASS: victim cũ đã chết → `bypassed=True` (waive switch block). |
| T4 — reject 5s + alternate medic | `TryAcceptCall` không tồn tại @ `42cf631` (grep = 0 hit). | F4.9 PASS: `accepted=False rejected=True window=5.00s`; F4.10 PASS: `picked=Enemy_Medic_2 rejectedMedic=Enemy_Medic_1` (Runner nhảy sang medic khác thay vì loop); F4.11 PASS: hết 5s medic eligible lại; F4.12 PASS: `ClearCallRejects` wipe bảng static, cap `MaxActiveMedics=2` giữ nguyên (`activeMedics=2 max=2`). |
| **T5 — Cursor anti-hijack** | Chưa audit. | Audit toàn repo: 16 write sites, **0 file `Enemy*.cs`**. Ngoài UI save/restore (`MenuCheatVoHanDan`, `GameOverController`, `SquadWheelChatUI`, `AttachmentMenuUI`) chỉ `IronStormCamera.cs:207-208` ghi trong `Start()`. F5.1 PASS (`enemyWrites=False cursor=Locked/False saved=Locked/False stable=True`); F5.2 PASS (`writes=2 inStart=2 perFrame=False`). Harness restore trong `finally`: `RESTORED enemies=24 rescue=True cursor=Locked/False`. |
| **Regression Fix 1..3** | — | F6.1 PASS (4 medic meshes trên cả 2 scene medic, beacon ẩn khi idle); F6.2 PASS (single authority lock→release, `factor=1.00`); F6.3 PASS (banter controller sống, roll 0.50, no Animator). |

### Đợt 3 — Fix Bug 1 & Bug 2 (root cause chứng minh bằng probe, Before = `42cf631` / working tree trước đợt 3)

> Cách làm: mỗi bug đều **chứng minh root cause bằng probe PlayMode trước khi sửa**, rồi sửa, rồi đo lại bằng đúng probe đó. Không giữ implementation cũ (snap 2.5m) khi nó là nguyên nhân.

#### Bug 1 — Đồng đội không kéo thật được xác gãy chân vào chỗ kín / trên cao

| Hạng mục | Before (working tree trước đợt 3) | After |
|---|---|---|
| **Root cause (probe `probe_phase2_before.log`)** | Transport kéo **ghim Y của victim** và **exp-lerp** vị trí; hễ khoảng cách vượt `snapMax` là abort. Bằng chứng: `[Rescue] Huy cap cuu ho: snap exceeded at release` **2 lần**, rồi `Runner ket thuc: ttl`; `pairs` rơi về 0 hàng loạt (t=1.1/2.1/3.1s `pairs=0 phase=?`, `rvFlat=1.46`, vPos gần như đứng yên `(-5.9,-18.2)`), `resyncs=2`, `victimEnclosed=False`. | Kéo kiểu **trail-following trên NavMesh** + **anchor-on-cover**, bỏ hẳn `snapMax`. `probe_drag7_after.log`: `frames=132 moved=7.66 completed=1 resyncs=0 maxFrameStep=0.328@1.23s anchor=(8.51,6.14,-152.52) vEnd=(8.51,6.14,-152.52)`; gap kéo ổn định 1.15–1.55m; **0 `vVel` spike**; sau release `d=0.00` giữ nguyên suốt 1.0s (`vUpd=True vStop=True vSpd=0.00`). |
| Kéo có vào được pocket kín? (`probe_phase2`) | `RESULT: completed=1 resyncs=2 pocket=(-3.3,5.6,-17.1) victimToPocket=2.28 victimEnclosed=False victimOnMesh=True vY=5.56 rY=5.56` | `RESULT: completed=1 resyncs=0 pocket=(1.2,6.1,-151.7) victimToPocket=1.58 pocketEnclosed=True victimEnclosed=True victimOnMesh=True vY=6.14 rY=6.14` (cùng độ cao rescuer `rY=6.14` → **lên được nền cao**, không còn ghim Y). |
| **Drag-lag (root cause probe 16)** | Rigidbody kinematic với `interpolation = Interpolate` lượng tử hoá transform-write theo physics tick → body trễ/giật theo rescuer. | `LockVictim` ép `RigidbodyInterpolation.None`, `ReleaseVictim` khôi phục lại. |
| **Anchor-loss (root cause probe 19 C/D/E, 20 S6/S7, 24)** | `NavMeshAgent` revert transform 1 frame sau khi release; `Warp` trả `true` nhưng là no-op. | Thứ tự thắng xác định: `agent.enabled=false` → gán transform → `enabled=true` → `updatePosition=true` → `ResetPath()` / `velocity=0` / `isStopped=true` (giữ đúng single-authority của `EnemyBodyStatusEffect`). |
| **Release-pop (root cause probe `probe_release2.log`)** | Body anchor đúng điểm rescuer đang đứng → avoidance depenetrate 1 frame (`vVel=96.71 m/s`, 0.99 m). | `ResolveBodyDropPoint(pair, point)` đẩy điểm drop ra `victimRadius + rescuerRadius + 0.15 ≈ 1.15m` bằng vòng 16 hướng; `settleThreshold = max(0.12, dragOffset*0.08)`. Đo sau fix: gap 1.15m, **0 spike**. |
| **`LastDragAnchor`** | Gán `coverHit.position` thô. | Gán vị trí **sau khi resolve drop point** (`victim.transform.position`). |
| **Teleport snap-back (root cause probe 28/29)** | Prefab mang **Rigidbody kinematic + `m_Interpolate: 1`**; `EnemyNavMover.Awake` chỉ ép `isKinematic=true`, không chạm interpolation. `probe_place28`: variant A (thứ tự hiện tại) **24/60 snap-back** (lệch tới 51.08m), B (+`Physics.SyncTransforms`) 15/60, C (`interpolation=None` lúc đặt) **0/60**, D 0/60. `probe_place29`: E/F **0/40**, G (restore, không sync) 3/40, H 0/40. | `ReleaseVictim`: ép `interpolation=None` **trước** teleport, gọi `Physics.SyncTransforms()` **trước khi** khôi phục `pair.victimInterpolation`. Harness `HardPlaceNear` cũng theo đúng thứ tự này. |
| **Pocket kín thật (root cause probe 30)** | `CountEnclosingObstacles` trả **2 trong bãi trống** (0 hình học thế giới trong 4m) vì đếm **collider của chính enemy**: prefab có BoxCollider non-trigger tên `pack`/`pack (1)`/`pack (2)` ở **layer 0 (Default)**, mà `EnemyTargetSensor.BuildObstacleMask` chỉ loại layer của enemy + `Ally` → layer 0 vẫn nằm trong mask. Ring: `[4:pack (2) L0 CHAR d=0.33][5:pack (1) L0 CHAR d=0.32]`. Lỗi thứ 2: hàm tăng **theo hướng tia**, không theo **collider phân biệt** (trái docstring) → 2 tia cùng trúng 1 pack = "2 vật cản". Hệ quả: "enclosed" gần như luôn true, F2.23 flip theo hướng xoay body (`run28` FAIL: `victimEnclosed=False` dù log lúc drop `enclosed=True`). | `EnemyCoverController.cs` (chỉ đường rescue/medic — MCP `query_graph` xác nhận chỉ `TryFindEnclosedCover`, `IsInVerifiedEnclosedCover`, `ResolveBodyDropPoint`, `AnchorVictimOnNavMesh` gọi): thêm `IsCharacterCollider(Collider)` (loại `EnemyAI`/`EnemyTargetSensor`/`SquadTeammate` + root tag `Player`); `HasLineOfSightBetweenStatic` dùng `RaycastNonAlloc` + bỏ qua character; `CountEnclosingObstacles` bỏ qua character + **dedup theo collider** qua `s_enclosingSeen` (16, clear trong `ResetStaticState`), `RescueRayBufferSize` 8→16; `TryFindEnclosedCover` bỏ qua character. Đo lại `probe_pack30_after.log`: `0,0,0,0,0,0,0,0 min=0 max=0` cho **cả 8 hướng xoay**, verdict `ok` (trước: `2,2,2,2,2,2,2,2`). |
| Verify tổng sau fix | `run28`: `SUMMARY pass=77 fail=1` (F2.23 FAIL) | `run32`/`run33`/`run34` (2027-01-02 14:06/14:08/14:09): **`SUMMARY pass=78 fail=0` cả 3 lần liên tiếp**; F2.23 PASS với `victimAtDropEnclosed=True anchorAtDropEnclosed=True victimLiveEnclosed=True anchorLiveEnclosed=True` và ring chỉ ra tường thật (`TestDragPocketWall`, `Cube (1) L15`, `Cube (6) L15`) — pack bị lọc. |

#### Bug 2 — Runner đi gọi Medic bị giành quyền (intent conflict)

| Hạng mục | Before | After |
|---|---|---|
| **Root cause 1 (probe `probe_phase2_before.log` C3)** | `EnemyWallClimber` **không có guard `RescueBusy`/`RescueTick`** (chỉ có `IsCrippled`), nên nó tự lái `mover.MoveTo` / ghi `transform.position` và set `enemyAI.enabled = false` → `EnemyAI.Update` **không bao giờ chạy tới hook `RescueTick`**. Bằng chứng: `RUNNER TRACE frames=233 rescueTickNull=0 aiDisabled=0 stopped=0 destOffMedicFrames=215 maxDestDevFromMedic=40.7 climbFrames=192` (192/233 frame bị climber chiếm, destination lệch medic 215 frame). | Thêm `IsRescueBusy()` guard cho `EnemyWallClimber` (`TryStartClimb` + `AbortClimb`); `TickRunner` `AssertRunnerSpeed` + `mover.Stop()`. Đo lại (`probe_phase2_c3events.log`): `RUNNER TRACE frames=183 rescueTickNull=0 aiDisabled=0 stopped=0 destOffMedicFrames=5 maxDestDevFromMedic=31.8 climbFrames=0`; events kết `[Rescue] Runner ket thuc: already served`; `STATE: ... runnerRejects=0 runnerUnreachable=0 carryResyncs=0`. |
| **Root cause 2 — sensor stale** (probe `probe_stale_distance.cs`) | `EnemyTargetSensor.Update()` **early-return trước khi gán `DistanceToPlayer`** → distance đứng ở giá trị cũ, quyết định abort/priority dựa trên số liệu chết. | `NearestThreatDistance()` + gán ở **cả hai nhánh early-return** (`float.MaxValue` khi không có threat). |
| **Root cause 3 — NRE** (`EnemyWallClimber.cs:262`) | Field private non-serialized chỉ gán trong `Awake`; helper gắn component runtime dùng `FindObjectsInactive.Include` → component thêm runtime có field null → NRE trong `TryStartClimb`. | `ResolveRefs()` gọi từ `Awake`/`Update`/`TryStartClimb` + null guard. |
| **Root cause 4 — Runner kẹt partial path** (probe `probe_runner24.log`) | `NavMeshAgent` với destination không nối được thì **dừng ở điểm gần nhất** trong khi `EnemyNavMover.MoveTo` early-return `true` mãi mãi → Runner đứng vĩnh viễn, không bao giờ kết thúc call. Bằng chứng: `pathStatus=PathPartial`, `flat=8.17` không đổi suốt 3.1s, `vel=0.0`, `isStopped=False`, `hasPath=True`. | `TickRunner` stall block: `runnerStallTimeout=1.5f`, `runnerUnreachableUntil`, `TotalRunnerUnreachable`, `NoReachableMedic`/`IsRunnerUnreachable`/`MarkRunnerUnreachable`/`GiveUpOnMedic`, prune trong `PruneCooldownTables`, `DescribeState` in `runnerUnreachable=`. Đo lại `probe_runner24.log`: `unreachable=2`, call kết `[Rescue] Runner ket thuc: no route` tại **3.13s** (`runners=0 runnerBusy=False`). |
| Verify | — | F2.23 PASS + toàn bộ 78 check PASS 4 lần liên tiếp (`run32/33/34/35`). |

#### Ghi chú vận hành đợt 3

- **Log debug `[Rescue] anchor set point=...` / `[Rescue] release commit=...`**: **GIỮ LẠI** nhưng nằm sau `if (logRescueEvents)` (`[SerializeField] private bool logRescueEvents = false;` — mặc định **tắt**), nên không tốn log/GC trong production. Các field mới thêm trong log đó (`threat=`, `threatPos=`, `enclosed=`, `pocketEnclosed=`, `pocket=`) chỉ để chẩn đoán và đã giúp lộ ra lỗi pack-collider. Có thể xoá an toàn nếu muốn log gọn hơn.
- **Scope-lock re-audit (`git status --porcelain`)**: `WeaponSwitcher`, `WeaponClassifier`, `HealthSystem` → **không có thay đổi**. `Squad*` → chỉ `EnemyRangedTacticalSquad.cs` (đúng phần Fix 2 guard được phép). Danh sách file sửa (tracked, ngoài `Packages/`): `Enemy_Medic.prefab`, `EnemyAI.cs`, `EnemyCrippledRescueController.cs`, `EnemyHealRetreatController.cs`, `EnemyIdleBanterController.cs`, `EnemyMedicController.cs`, `EnemyNavMover.cs`, `EnemyRangedTacticalSquad.cs`, `EnemyTargetSensor.cs`, `EnemyCoverController.cs`, `EnemyWallClimber.cs`, `EnemyBodyStatusEffect.cs`, `REPORT_VI.md`. `SampleScene.unity` **không sửa**.
- **`Packages/com.coplaydev.unity-mcp/**` có rất nhiều deletion trong `git status`** — **không phải do tôi**, đã tồn tại trước phiên làm việc (package này chuyển từ `embedded` sang git `#v10.4.1` trong `manifest.json`/`packages-lock.json`, cũng không do tôi). Không revert khi chưa hỏi.
- **Harness F2.23 hardening**: thêm snapshot `playerAtComplete`, dual-oracle `victimAtDropEnclosed`/`anchorAtDropEnclosed` + live `victimLiveEnclosed`/`anchorLiveEnclosed`, và `RingDump` 8 tia in `colliderName + layer + distance`. Chính `RingDump` là thứ lộ ra `Pack L0 d=0.35` trong bãi trống.

### Fix 4 — Report

- File này (`REPORT_VI.md`) viết lại đủ 3 phần (a)/(b)/(c), số liệu lấy từ log chạy thật, không suy diễn.
- Đợt upgrade bổ sung: Tooling Used có MCP thật (`codebase-memory-mcp`, `context7`, `unityMCP` đọc) kèm **exact error** của các lần gọi sai schema; Before/After cho T1..T5 lấy từ `git show HEAD:<file>` (không phải phỏng đoán).

### Kết quả verify tổng

| Lần chạy | PASS | FAIL |
|---|---|---|
| `playmode_verify.log` (baseline cũ) | 36 | 0 |
| `playmode_verify_fix123.log` (Fix 1..3, 2026-12-31 10:33) | 45 | 0 |
| `playmode_verify_upgrade.log` (Fix 1..3 + Upgrade T1..T5, 2027-01-01 09:26) | 74 | 0 |
| `verify_fixes_1to4_run25/26/27.log` (sau Fix Bug 1/2 lần đầu, 2027-01-02 13:09–13:12) | 78 | 0 |
| `verify_fixes_1to4_run28.log` (2027-01-02 13:36) — **regression F2.23** | 77 | **1** |
| **`verify_fixes_1to4_run32/33/34.log` (2027-01-02 14:06 / 14:08 / 14:09) — 3 lần fresh liên tiếp sau fix pack-collider** | **78** | **0** |
| **`verify_fixes_1to4_run35.log` (2027-01-02, chạy lại fresh ngay trước khi chốt report)** | **78** | **0** |

- Log cuối: `SUMMARY pass=78 fail=0`, 4 lần liên tiếp (run32/33/34/35) cùng `F2.23 PASS` với `victimAtDropEnclosed=True anchorAtDropEnclosed=True victimLiveEnclosed=True anchorLiveEnclosed=True`, `playerAtComplete == playerNow` (player đứng yên trong lúc kiểm tra). `run35` chạy sau khi xác nhận không có file nào trong `Assets/` bị sửa kể từ `run34`.
- Cảnh báo: `verify_fixes_1to4_run31.log` (`pass=34 fail=8`, 2026-12-31 08:44) và `verify_fixes_1to4_run3.log` là **file cũ từ phiên trước** — không phải kết quả đợt này. Luôn kiểm `LastWriteTime`.
- Harness `verify_fixes_1to4.cs`: 2627 dòng, 78 check runtime.
- Recompile lần cuối (fresh): `status=completed`, `failed=false`, `errors=[]`, `compilationFailed=false` (chỉ warning vô hại `CS0252` trong harness, ngoài `Assets/`).
- Cursor restore trong `finally`: harness không bao giờ set cứng OS cursor; chỉ snapshot/restore `Cursor.lockState`/`visible`.

---

## (c) Evidence paths

| Bằng chứng | File |
|---|---|
| **Log verify final 78/78 (đợt 3, 4 lần fresh)** | `Docs/EnemyUpgrade_Verify/verify_fixes_1to4_run32.log`, `run33.log`, `run34.log`, `run35.log` |
| Log regression F2.23 (bắt được lỗi pack-collider) | `Docs/EnemyUpgrade_Verify/verify_fixes_1to4_run28.log` |
| Probe chứng minh pack-collider = false "enclosed" (before/after) | `Docs/EnemyUpgrade_Verify/probe_pack30.cs` → `probe_pack30.log` (count 2) / `probe_pack30_after.log` (count 0) |
| Probe Bug 1/2 before/after (drag + runner) | `Docs/EnemyUpgrade_Verify/probe_phase2.cs` → `probe_phase2_before.log`, `probe_phase2_after_packfix.log`, `probe_phase2_c3events.log` |
| Probe drag chi tiết (gap, velocity, release) | `Docs/EnemyUpgrade_Verify/probe_drag7.cs` → `probe_drag7_after.log` |
| Probe teleport snap-back (ma trận A..H) | `Docs/EnemyUpgrade_Verify/probe_place28.log`, `probe_place29.log` |
| Probe release-pop / depenetration (A..E) | `Docs/EnemyUpgrade_Verify/probe_release2.log` |
| Probe Runner partial-path stall | `Docs/EnemyUpgrade_Verify/probe_runner24.log` |
| Log verify đợt upgrade 74/74 | `Docs/EnemyUpgrade_Verify/playmode_verify_upgrade.log` |
| Harness chính (F1..F6, 78 checks runtime) | `Docs/EnemyUpgrade_Verify/verify_fixes_1to4.cs` (2627 dòng) |
| Log verify Fix 1..3 (45/45) | `Docs/EnemyUpgrade_Verify/playmode_verify_fix123.log` |
| Log verify baseline cũ 36/36 | `Docs/EnemyUpgrade_Verify/playmode_verify.log` |
| Harness baseline | `Docs/EnemyUpgrade_Verify/verify_medic.cs` |
| Prefab/scene audit | `Docs/EnemyUpgrade_Verify/prefab_scene_audit.log` |
| Compile status | `Docs/EnemyUpgrade_Verify/compile_status.log` |
| Probe chẩn đoán `isStopped` ordering | `Docs/EnemyUpgrade_Verify/probe_diag12.cs` / `.log` |
| Probe chẩn đoán drag/cover | `probe_diag9.cs`, `probe_diag10.cs`, `probe_diag11.cs` (+ `.log`) |
| Probe banter/cue | `probe_cue_drag.cs`, `probe_drift.cs` |
| Material mới | `Assets/Material/Enemy/MedicWhite.mat`, `Assets/Material/Enemy/MedicChannel.mat` |
| Prefab Medic | `Assets/Prefab/Phuc/Enemy/Enemy_Medic.prefab` |
| Nguồn code upgrade | `Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyIdleBanterController.cs` (567), `EnemyCrippledRescueController.cs` (**2119**), `EnemyMedicController.cs` (716), `EnemyCoverController.cs` (**974**), `EnemyWallClimber.cs` (**697**), `EnemyTargetSensor.cs` (**688**), `EnemyNavMover.cs` (**170**), `EnemyAI.cs` (**1058**) |
| Cross-check call graph (MCP) | `codebase-memory-mcp.query_graph`: chỉ `CompleteRestore → KhoiPhucGayChan` và `GhiNhanTrungChan → ApDungGayChan` trong `Assets/` |

---

## Remaining gaps (trung thực)

1. ~~**`EnemyMedicController.Abort()` không có re-acquire cooldown.**~~ **ĐÃ FIX ở đợt upgrade (Threshold 4).** `Abort()` nay gọi `StartCooldownsAfterChannel(abortedVictim)` cho mọi lý do abort → `reacquireBlockedUntil[victim] = now + 4s`, `switchBlockedUntil = now + 4s`, `lastVictim = victim`; `TryAcceptCall` còn có `s_callRejects` 5s theo `(call, medic)`. Verify: F4.5/F4.6/F4.7/F4.8/F4.9/F4.10/F4.11/F4.12 PASS. Gap này đóng.
2. ~~**Harness tắt `EnemyHealRetreatController` + `EnemyWallClimber` toàn cục**~~ **Đã bổ sung bằng chứng ở đợt 3 (một phần).** Harness chính vẫn tắt 2 hệ này để cô lập F1..F4, nhưng `probe_phase2` C3 bật **HealRetreat + WallClimber + Squad đồng thời** và đo được `RUNNER TRACE frames=183 rescueTickNull=0 aiDisabled=0 stopped=0 destOffMedicFrames=5 maxDestDevFromMedic=31.8 climbFrames=0`, kết `[Rescue] Runner ket thuc: already served`, `runnerRejects=0` (`probe_phase2_c3events.log`) — tức là 3 hệ bật cùng lúc không còn giành quyền. **Vẫn mở một phần:** chưa có test end-to-end *trọn vòng* (kéo → Medic channel → restore) trong **một** lần chạy có tất cả hệ bật; F2.13 test channel riêng, F2.23 test drag riêng.
3. **`EnemyWallClimber` vẫn có nhánh `enemyAI.enabled = false`** (L331/L466/L503/L553). Đợt 3 đã bịt **đường vào** khi rescue đang bận: `IsRescueBusy()` guard ở `TryStartClimb` (L293) và `AbortClimb`/tick (L189) → `enemyAI.RescueBusy || enemyAI.RescueTick != null` (L229). Nhánh cũ vẫn còn nhưng chỉ chạy khi không có rescue; `probe_phase2` C3 xác nhận `aiDisabled=0` trong suốt 183 frame. **Vẫn mở (đã giảm rủi ro).**
4. **Visual identity mới chỉ verify bằng dữ liệu** (material/mesh/beacon/pulse/distinct khỏi TamXa), chưa có ảnh chụp màn hình so sánh trong game. Cần 1 lần chạy tay trong Editor để xác nhận bằng mắt. **Vẫn mở.**
5. **`heSoTocDoKhiGayChan = 0.45` vẫn còn trong prefab** (giữ để không vỡ dữ liệu prefab cũ). Field không còn ảnh hưởng tốc độ; chỉ còn là legacy. Nếu muốn sạch hoàn toàn cần migration prefab. **Vẫn mở.**
6. **`SampleScene.unity` không bị sửa** — 2 instance Medic đã có sẵn từ `42cf631` (đính chính: report trước ghi `f4f5a68`, sai — prefab/scene Medic chỉ có từ `42cf631`). Đang đúng 2 Medic instance. **Đã đóng.**
7. **Working tree chưa commit.** `git status --porcelain` (ngoài `Packages/`): **13 file modified** = 12 trong `Assets/` (`Enemy_Medic.prefab`, `EnemyAI.cs`, `EnemyCrippledRescueController.cs`, `EnemyHealRetreatController.cs`, `EnemyIdleBanterController.cs`, `EnemyMedicController.cs`, `EnemyNavMover.cs`, `EnemyRangedTacticalSquad.cs`, `EnemyTargetSensor.cs`, `EnemyCoverController.cs`, `EnemyWallClimber.cs`, `EnemyBodyStatusEffect.cs`) + `Docs/EnemyUpgrade_Verify/REPORT_VI.md`; **+4 untracked** trong `Assets/Material/Enemy/` (`MedicWhite.mat`, `MedicChannel.mat` + 2 `.meta`); **55 untracked** trong `Docs/EnemyUpgrade_Verify/` (harness + 30 probe + log). `Packages/manifest.json` + `packages-lock.json` dirty **do môi trường** (chuyển `com.coplaydev.unity-mcp` từ `embedded` sang git `#v10.4.1`), kèm nhiều deletion dưới `Packages/com.coplaydev.unity-mcp/**` — **không phải do tôi, đã có trước phiên, không revert**. **Vẫn mở.**
8. **Hai lỗi gọi MCP đã gặp khi làm đợt upgrade** (ghi để minh bạch, không phải bug sản phẩm): `search` sai schema → `SchemaError(Expected object)`; `codebase-memory-mcp.trace_path(direction:"callers")` → `Expected "inbound" | "outbound" | "both"`; `unityMCP.manage_editor(action:"get_state")` → không có action này. Đã workaround bằng `search_graph`/`query_graph` và CLI `editor.playmode`. **Đã xử lý.**
9. **Nợ kỹ thuật nhỏ trong harness:** `verify_fixes_1to4.cs` có warning `CS0252` (~dòng 302, so sánh reference) — vô hại, nằm ngoài `Assets/` nên không ảnh hưởng build. **Vẫn mở (cosmetic).**
10. **`EnemyMedicController.TotalReacquireBlocks` / `TotalSwitchBlocks` là counter tăng mỗi lần bị chặn**, không phải mỗi lần abort; harness F4.5/F4.7 phải dùng `>` thay vì `== +1` để tránh flake khi có tick nền. Ghi nhận để lần sau viết assert tương ứng. **Đã xử lý trong harness.**
11. **Rigidbody interpolation chỉ được neutralise trong đường rescue** (`ReleaseVictim` ép `None` → teleport → `SyncTransforms()` → khôi phục), **không** sửa toàn cục trong `EnemyNavMover.Awake`. Nghĩa là các teleport khác ngoài rescue (spawner, warp của hệ khác) vẫn có thể gặp snap-back nếu prefab giữ `m_Interpolate: 1`. Đây là chủ ý (scope lock, không chạm baseline nav). **Vẫn mở — ghi nhận là nợ kỹ thuật.**
12. **Debug log `[Rescue] anchor set point=` / `release commit=` được giữ lại** sau cờ `logRescueEvents` (mặc định `false`) kèm các field chẩn đoán mới (`threat=`, `threatPos=`, `enclosed=`, `pocketEnclosed=`, `pocket=`). Không ảnh hưởng production vì tắt mặc định; có thể xoá nếu muốn log gọn. **Đã quyết định giữ.**
13. **Chưa có ảnh chụp / quay video gameplay thật** cho cả Bug 1 (kéo vào pocket kín) và Bug 2 (Runner gọi Medic). Bằng chứng hiện tại là số liệu probe/harness trong PlayMode thật (vị trí, velocity, frame trace, event log), không phải bằng chứng thị giác. **Vẫn mở.**

---

## Upgrade 3: Stealth (3 tầng) + Noise + Tactical Grapple (2027-01-02)

### (a) Tóm tắt đã ship

| # | Hạng mục | Trạng thái |
|---|---|---|
| 1 | **Stealth 3 tầng** (Tier1 loud noise → rush + roam; Tier2 suspect → bật đèn pin của địch + quét → về tuần tra; Tier3 light → nhìn thoáng → về tuần tra). Ẩn trong bụi/volume tối gần như không bị phát hiện, trừ 6 ngoại lệ: bắn không giảm thanh, chạy/sprint, dash, va chạm thân, đèn pin/laser của player chiếu thẳng, alert toàn cục. | DONE |
| 2 | **Noise bus** (gunshot, footstep, melee, bullet impact, explosion) có occlusion/muffle, coalesce/dedupe, tôn trọng ally + hard-state (crippled/rescue/grenade-flee). | DONE |
| 3 | **Tactical gunplay + ambush grapple QTE**: ranged giữ khoảng cách sau tường, có spacing/rotation (không dồn cục); melee ẩn góc khuất, lao ra grapple. QTE mash `E` 10 lần / 3s, **không nhận damage khi đang grapple**, fail → damage qua `HealthSystem.NhanSatThuong` + lặp tới chết. `E` bị "nuốt" (không cho `DualModeDoor`/`EnemySpawnTrigger` nổ). Mọi địch xung quanh (ranged + melee) **HOLD đòn** khi player bị grapple. Ally ưu tiên bắn kẻ đang grapple. | DONE |

### (b) File mới (3 file, 1219 dòng)

| File | Dòng | Vai trò |
|---|---|---|
| `Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyNoiseBus.cs` | 269 | `NoiseKind{Footstep,Melee,Gunshot,BulletImpact,Explosion}`, `NoiseEvent`, `Capacity=32`, `CoalesceDistance=3f`, `CoalesceWindow=0.35f`, `MuffleFactor=0.55f`, `Emit` (:55), `TryConsume` (:123), `IsLoudPlayerNoiseWithin` (:200), `ActiveCount`, `ClearAll()`, reset qua `SubsystemRegistration`. |
| `Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyStealthSensor.cs` | 464 | `[DefaultExecutionOrder(-50)]`, `StealthTier{None,Tier1LoudNoise,Tier2Suspect,Tier3Light}`, `IsPlayerConcealedFor` (:132, frame-cached), `NotifyPlayerExposed` (:82), `DebugReset` (:73), `DebugApplyTier` (:344), `RefreshProbe` (:169), `IsBushTransform` (:257), `Update` (:274), `ApplyTier` (:349), `BeginSweep`/`TickSweep`/`EndSweep` (:421/:431), `ResolveFlashlight` (:441, tái dùng `Spot Light` con sẵn có — `Enemy_Melete` intensity 20, `Enemy_TamXa` intensity 10, **không** `AddComponent<Light>`), auto-attach `AfterSceneLoad` (:92). |
| `Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyGrappleController.cs` | 486 | Ẩn nấp qua `EnemyCoverController.TryFindEnclosedCover`, lunge, `BeginGrapple` (:271), `ForceQtePress` (:303), `EndGrapple` (:355), suppress/restore phím `E`, zero velocity bằng reflection, `OnDisable`/`OnDestroy` safety, `RegrappleCooldown=6f`, `EnsureAttached`. |

### (c) File đã sửa (đúng dòng)

| File | Dòng | Nội dung |
|---|---|---|
| `EnemyAI.cs` | :5 | `enum EnemyState { ..., Suspect, Ambush }` |
| | :95 | `public int NoiseStamp { get; set; }` (con trỏ noise riêng từng địch) |
| | :102-108 | `OverrideState(EnemyState, float)` + `stateOverrideUntil` |
| | :111-117 | `SetInvestigatePoint(Vector3, float)` |
| | :221-227 | `OnEnable`: tự gắn `EnemyStealthSensor` + `EnemyGrappleController.EnsureAttached(this)` (sống sót khi `EnemyWallClimber` tắt `EnemyAI`) |
| | :619 | `EvaluateState` guard: `if (Time.time < stateOverrideUntil && sensor.CurrentTarget == null) return;` (target sống luôn thắng override) |
| | :721-727 | `case Suspect` (sweep + đèn pin do sensor sở hữu) / `case Ambush` (hide-point + lunge do controller sở hữu) |
| `EnemyTargetSensor.cs` | :177, :188 | Gate `IsPlayerConcealedFor` trong `SelectTargetCandidate` (hook **trước** early-return) |
| `EnemyMeleeAction.cs` | :26 | `if (EnemyGrappleController.PlayerIsGrappled) return;` — HOLD đòn melee |
| `EnemyRangedAttack.cs` | :151 | `if (EnemyGrappleController.PlayerIsGrappled) return;` — HOLD đòn ranged |
| `SquadTeammate.Combat.cs` | :552-553 | **⚠️ SCOPE-LOCK EXCEPTION (đã báo cáo)** — ally ưu tiên bắn `EnemyGrappleController.ActiveGrappler` |
| `WeaponSystem.cs` | :331, :333 | `Emit(Gunshot)` + `NotifyPlayerExposed(3f)` khi không giảm thanh |
| `SemiAutoWeapon.cs` | :605, :607 | `Emit(Gunshot)` + `NotifyPlayerExposed(3f)` |
| `SniperWeapon.cs` | :418, :420 | `Emit(Gunshot)` + `NotifyPlayerExposed(3f)` |
| `MeleeWeapon.cs` | :378, :379 | `Emit(Melee)` + `NotifyPlayerExposed(3f)` |
| `GrenadeWeapon.cs` | :1318 | `Emit(Explosion, max(8, banKinhNo*1.6f))` |
| `Bullet.cs` | :381 | `Emit(BulletImpact, 10f)` đầu `ProcessImpact` |
| `IronStormMovement.cs` | :473 | `Emit(Footstep, isCrouching ? 0f : (IsRunning ? 12f : 5f))` — ngồi im lặng |

### (d) Kết quả verify (fresh PlayMode, build cuối)

| Gate | Kết quả | Log |
|---|---|---|
| `verify_noise_stealth_grapple.cs` | **`SUMMARY pass=58 fail=0`** | `Docs/EnemyUpgrade_Verify/playmode_verify_noise_stealth_grapple.log` (9318 bytes) |
| Regression `verify_fixes_1to4.cs` | **`SUMMARY pass=78 fail=0`** | `Docs/EnemyUpgrade_Verify/playmode_verify_regression.log` (34032 bytes) |
| Recompile | **0 error** (output rỗng) | — |
| `SampleScene.unity` | **sạch** (`git status --porcelain` rỗng) | — |

**PASS ids (58):** T1.1-T1.7 (noise bus), T2.1-T2.13 (stealth tier machine), T3.1, T3.1b, T3.2-T3.11, T3.13-T3.18 (grapple QTE; **T3.12 gộp vào T3.13** — damage path `NhanSatThuong` kiểm trong cùng assertion), T4.1-T4.8 (emission hooks), E2E.1, E2E.1c, E2E.2, E2E.3, E2E.4, E2E.4b, E2E.5, E2E.5b, E2E.5c, E2E.6, E2E.7.

**Diag E2E (bằng chứng thật, không vacuous):**
- `E2E.1 concealed=True target=null state=Suspect tier=Tier2Suspect` — ẩn trong bụi, 1.6s không bị acquire.
- `E2E.1c acquired=True in=0.05s` — cùng địch đó acquire ngay khi bỏ bụi (chứng minh gate là nguyên nhân, không phải mù).
- `E2E.2 tier=Tier1LoudNoise state=Investigate ipErr=0.00`.
- `E2E.3 tier=Tier1LoudNoise state=Investigate ipErr=0.00 agOnNav=True agPath=True agRem=0.2` — địch 30m, tiếng súng 20m, chạy đúng tới điểm tiếng.
- `E2E.4 ambush=True hidePos=(-3.2,0.5,24.6) dPlayer=4.33`.
- `E2E.4 lunge grappling=True state=Attack t=0.69 dist=2.03`.
- `E2E.5 fails=3 hp=25.0/100.0 grappled=True presses=0` — 3 lần fail = 3 tick damage (100→25), QTE vẫn lặp.
- **`E2E.6 shots=0->0 openDir=True rangedHasTarget=True rangedTarget=Player rangedState=Attack fireAllowed=True dist=10.7`** — địch ranged **đang khóa player trong tầm bắn** mà vẫn bắn 0 phát (hold-fire thật, không phải "không có target").
- `E2E.7 mate=SquadAlly_2 picked=Enemy_Melete grappler=Enemy_Melete t=0.05`.
- `E2E.5b grappled=False mv=True hp=25.0->25.0` — 10 lần `E` kết thúc QTE, movement restore, không mất máu.

### (e) Known limits (trung thực)

1. **Stealth là heuristic volume/bụi, KHÔNG phải light probe runtime.** Unity 6 không có API "đang ở trong bóng tối"; phán quyết = `AnNapBuiCayPlayer.DangAnToanTrongBuiCay` (nếu có) + overlap `Bush` layer/tag + tên object chứa `"bush"`. Hệ quả: object tên chứa "bush" sẽ bị coi là bụi (harness phải tránh đặt tên `AmbushBox` → dùng `E2E_PocketWall`).
2. **`AnNapBuiCayPlayer` không tồn tại trên prefab/scene nào** → tín hiệu đó hiện luôn null; chỉ nhánh bush volume đang hoạt động thật.
3. **Damage QTE fail đi qua `HealthSystem.NhanSatThuong`** (để `PlayerShield` còn áp dụng nếu sau này có), nhưng **scene hiện không có `PlayerShield`** → damage vào thẳng máu. 3 fail = 25×3 = 100 → 25 máu còn lại (khớp log).
4. **`E` bị nuốt bằng cách disable runtime** `DualModeDoor` + `EnemySpawnTrigger` (cache + restore `enabled`), không sửa file của chúng. Nếu có script khác đọc `E` trong tương lai sẽ không được bảo vệ.
5. **Movement lock** dùng `IronStormMovement.enabled=false` + zero `currentMoveVelocity`/`smoothVelocityRef`/`velocity`/`isDashing` bằng reflection; **không** chạm `normalSpeed`/`runSpeed`.
6. **E2E.6 phải quét 16 hướng** để tìm hướng có LOS: hộp ambush + prop thật (`LuuDan`, `Table`, `Cube (3)`, `Door_ThuCong`, `Jumpack`) chặn gần hết, chỉ hướng `-x` (270°) thoáng.
7. **E2E phải tắt ally** (`SquadManager.Unregister` + `enabled=false`): ally bắn → `Bullet.cs` phát `BulletImpact` noise → đẩy địch sang `Tier3Light`, phá assertion stealth. Đã restore trong `finally`.
8. **`EnemyTargetSensor` latch target cũ** qua early-return `CurrentTarget != null && IsTargetAlive`; harness phải gọi `ClearTarget()` (reflection) khi cô lập địch.
9. **Working tree vẫn chưa commit** (21 file modified + 3 file mới untracked); `SampleScene.unity` sạch. Không có git commit trong đợt này.
