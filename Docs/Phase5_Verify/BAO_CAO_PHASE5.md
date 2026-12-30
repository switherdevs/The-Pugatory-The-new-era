# BÁO CÁO PHASE 5 — ĐẦU/NHÌN, BÁNH XE CỨU/TÁN, UI VIỆT & AI CHIẾN ĐẤU

Trạng thái: **PASS TOÀN BỘ** · HEAD `f731b78` · Unity `6000.3.27f1` · build **0 Warning(s) / 0 Error(s)** · PlayMode chạy · 4 ally sống · Game view `1280x720` · `Cursor.lockState=Locked` / `Cursor.visible=False` (không hề bị ghi đè).

---

## 1. BẰNG CHỨNG (artifacts `Docs\Phase5_Verify\`)

| Artifact | Kết quả | Số chính |
|---|---|---|
| `verify_wheel_vi.txt` | `wheelVi=PASS` | 16 plate, 10 sector, `overlaps=0 outside=0 sectorOverlaps=0`, `platesWithZeroArea=0`, hit-test **90/90**, dead zone hub/gap/beyond = MISS, 14 nhãn có dấu + 2 ASCII, latch toggle/persist/restore, rescue dispatch 4/4, `overheadOrderTag=GOI GIUP DO`, cursor restored |
| `verify_16x9.txt` | `native16x9=PASS` | A: `877x493` `k=0.753` all-zero, `worstSlack=10.3 px`; A2: `1920x1080` `exact16x9=True` `k=1.000` all-zero; B: trả `1280x720` `k=1.000` all-zero; C: sweep 8/8 size 16:9 (640x360 `k=0.530` → 3840x2160 `k=1.000`) |
| `verify_head.txt` | `headGaze=PASS` | `structureOk=4/4`, `pivotLocalY=1.20`, `worldDelta=0.000`, `headColliders=0`, `headAboveBody=True` 4/4, `clampViolations=0`, `srcMismatchFrames=0`, `aimSamples=446`, `avgAimErr=0.19 deg`, `maxAimErr=7.78 deg`, `maxHeadStep=30.17 deg/frame`, clamp: saturated 75 / converged `dot=1.000`, HUD 4/4 plate |
| `verify_gaze_priority.txt` | `gazePriority=PASS` | combat `src=1` 1440 frame, `meanErr=0.34 maxErr=1.53`; rescue `src=2` 586 frame, `meanErr=0.40`; order `src=2` 800 frame, `meanErr=0.08`; `combatBeatsRescue=929 precedenceViolations=0` |
| `verify_rescue.txt` | `rescue=PASS` | A tới nơi 4/4 (`startDist 14.28–20.49 m → minDist 1.73–2.44 m`, `arriveTime 4.00–6.34 s`, `endCommand=Follow`); B huỷ 4/4 `commandHonoured=4/4 spurious=0`; C timeout 4/4; D scatter ON vẫn tới 4/4 |
| `verify_scatter.txt` | `scatterLatch=PASS` | wedge ON `7.38 m` vs OFF `4.11 m` (Δ3.27); gap anchor ON `8.87 m` vs OFF `4.67 m`; sticky `130/130 held moved=0`; hết cửa sổ re-resolve Δ`4.40 m` |
| `verify_destack.txt` | `deStack=PASS` | shipped: `frames3plusOnOneEnemy=132/240`, `framesAllOnOneEnemy=0/240`, `maxAlliesOnOneEnemy=3`, `meanDistinctTargets=2.00/3`; baseline `penalty=0`: `240/240`, `230/240`, `4`, `1.04/3` |
| `verify_regression.txt` | `zeroRegression=PASS` | `lockedFilesChecked=19 changed=0 missing=0`; `modifiedTrackedFiles=8` (toàn bộ trong `Squad/`); asset `isStrictAppend=True byteDiffsInCommonPrefix=0 addedLines=25 headLinesMissingFromWork=0`; runtime `alive=4 capsule(0.35,nonTrigger)=4/4 timeScale=1 cursor=Locked/False`; `headLocalOffset=1.20` |
| `verify_shot_gaze.txt` | OK | `alliesWithCombatGaze=4/4`, `shot_squad_gaze.png` 527142 B |
| `shot_wheel_vi.png` | OK | 475590 B |

Ảnh: `Docs\Phase5_Verify\shot_squad_gaze.png` (4 ally có đầu + visor, 4 bảng HUD tách hàng, 2 enemy, bong bóng thoại tiếng Việt), `Docs\Phase5_Verify\shot_wheel_vi.png`.

---

## 2. NÂNG CẤP 1 — ĐẦU / HƯỚNG NHÌN NPC

File mới `Assets\Script_Pugatory\Phuc\Squad\SquadTeammate.Phase5.cs` (295 dòng, partial).

- `SquadTeammate.Phase5.cs:19` `public const float HeadLocalOffset = 1.20f;`
- `:74` `EnsureHeadNode()` — node con `headPivot` (pivot + sphere + visor), **0 collider** trên đầu.
- `:120` `TickHeadGaze()` — trọng số mục tiêu, làm mượt mũ (exponential damping), clamp yaw/pitch.
- `:184/:186` clamp `Mathf.Clamp(..., ±headYawLimitDeg/headPitchLimitDeg)`.
- Hook: `SquadTeammate.cs:449` `InitPhase5(cfg)`, `:646` + `:662` `TickHeadGaze()`, `:707` `TickRescue()`.
- Chuỗi ưu tiên (đo độc lập): `1` mục tiêu chiến đấu → `2` hướng lệnh/cứu → `3` vector vận tốc → `4` hướng Player.
- Telemetry: `:42 HeadGazeSource`, `:46 HeadWorldPosition`, `:47 HeadForward`, `:51 RescueTimeoutCount`.

**BẢO TOÀN:** NavMeshAgent vẫn ở root (`navMeshAgentOwnedByRoot=4/4`), HUD vẫn neo `mate.transform.position + up*2.15` (`SquadOverheadHud.cs:31 HeadOffset = 2.15f`, không đổi); đầu là node con nên không phá anchor.

**LỖI THẬT ĐÃ BẮT & SỬA:** ban đầu pivot đặt `local Y = 0.72` → đầu + visor **nằm trong** capsule thân (body mesh local y −1..+1, đỉnh `1.00`) → trong game vô hình. Bắt bằng pass chụp ảnh. Sửa thành `1.20`. Đo lại: `bodyTopLocalY=1.00`, `headBottomLocalY=1.03–1.07`, `headAboveBody=True` **4/4**.

---

## 3. NÂNG CẤP 2 — BÁNH XE TIẾNG VIỆT + GỌI GIÚP ĐỠ + PHÂN TÁN

### Nhãn (có dấu, `SquadWheelChatUI.cs:1043-1045`)
`THEO SAU`, `TẤN CÔNG`, `GIỮ VỊ TRÍ`, `ĐƯA VŨ KHÍ`, `TẬP HỢP`, `ĐỘI HÌNH TIẾN CÔNG`, `THỦ VUÔNG`, `TUYẾN ĐẦU`, `DI CHUYỂN`, `GỌI GIÚP ĐỠ`.
Legend `:1128` `VÒNG TRONG: CƠ BẢN`, `:1132` `VÒNG NGOÀI: CHỈ HUY`. Đếm `:515` `ĐÃ CHỌN n / N`. Latch `:521` `CẢ ĐỘI: BẬT|TẮT`, `:536` `PHÂN TÁN: BẬT|TẮT`.

### Hình học (10 sector)
- `:257` `OuterRingSlotAngles = { 0, 60, 120, 180, 240, 300 }` → vòng ngoài **6 sector @60°**.
- `:260/:261/:262` `InnerSectorCount=4`, `InnerSectorSpan=90f`, `OuterSectorSpan=60f`; `:276` `SectorSpanFor`, `:282` `SectorCenterFor`.
- Vòng trong `r[66,152]`, vòng ngoài `r[160,250]`; `layoutScale=1.000` @1280x720.
- `:441` `ResolveCommandAt` — hit-test polar chính xác (góc + bán kính), **90/90**, dead zone MISS.
- `:1006` `Resources.Load<Font>("Fonts/LiberationSans")` — font `Assets\Resources\Fonts\LiberationSans.ttf` (350200 B, 2294 glyph, 0 ký tự VI thiếu); giữ `UnityEngine.UI.Text` (không chuyển TMP).

### Gọi giúp đỡ (Rescue Player)
- `SquadManager.cs:18` `SquadCommand.RescuePlayer` (append cuối enum).
- `SquadTeammate.Phase5.cs:223` `TickRescue()`; slot hộ tống `(squadIndex-1)*90+45°` bán kính `rescueSlotRadius`; kết thúc khi tới `rescueArriveRadius`, quá `rescueTimeout`, hoặc có lệnh mới.
- `SquadOverheadHud.cs:557` `OrderTagFor(RescuePlayer) = "GOI GIUP DO"` (ASCII, giữ hợp đồng `nonAscii=0` của `SquadSpeechAgent`).

### Phân tán chiến đấu (latch, bền tới khi toggle)
- `SquadManager.cs:119` `ScatterCombat` (static), `:121` `ToggleScatterCombat()`, `:127` `SetScatterCombat(bool)`, reset trong `ResetStatics` `:152`.
- Latch ON đổi bán kính wedge trong `ResolveScatterPoint` (`SquadTeammate.Combat.cs:765`) + invalidate cache sticky.

### 16:9
3 phần: (A) preset **native** `16:9 Aspect` → `877x493` (`withinRounding=True`, ratio 1.7789), layout all-zero, `labelsOverflowingPlate=0`; (A2) preset cố định `1920x1080` → `exact16x9=True`, all-zero; (B) trả `1280x720`; (C) quét công thức `layoutScale` 8 size 16:9 → 8/8 fit.

---

## 4. NÂNG CẤP 3 — AI CHIẾN ĐẤU THÔNG MINH

`SquadTeammate.Combat.cs`:
- `:85/:86/:87` `targetLosBonus=6`, `targetThreatBonus=8`, `targetClaimPenalty=9` (config: `SquadConfig.cs:533/535/537`).
- `:589` `CountOtherClaimants(enemy)` — đếm ally khác đang `AttackEnemy == enemy` → `:569 score += CountOtherClaimants * targetClaimPenalty`.
- `:553 score -= targetLosBonus` (LOS), `:560/:561 score -= targetThreatBonus` (ưu tiên enemy đang nhắm Player, 0.75× nếu nhắm ally).
- `:494` `IsTargetUsable`, `:505` giữ `targetLockUntil` (`combatCommitDuration=2 s`).
- `:394` `IsOrderedFormation ? targetPos : ResolveScatterPoint(targetPos, dist)` — ràng buộc leash đội hình + Ambush Gate (`:304`, `:288`).
- `:772/:773` cache sticky `scatterCacheLatch` + `Time.time < scatterCacheUntil` (`:816` = `Time.time + scatterCombatStickyDuration` 2.5 s).
- `:664` `TickStrafe` dùng `scatterFlankRadius` khi không ở đội hình có lệnh.

Kết quả A/B (4 ally vs 3 enemy): `framesAllOnOneEnemy` 230→**0**; `maxAlliesOnOneEnemy` 4→**3**; `meanDistinctTargets` 1.04→**2.00**; `frames3plusOnOneEnemy` 240→**132**.

---

## 5. KIỂM CHỨNG PLAYMODE @1280x720

- 4 NPC sống, lệnh phát qua API (`ExecuteCommand` / `ResolveCommandAt`), không dùng `runtime simulate_key|simulate_pointer`.
- Cursor: `SaveCursorState`/`RestoreCursorState` (`SquadWheelChatUI.cs:330/338`) giữ nguyên; mọi harness assert `cursorAfter ... restored=True`; kết thúc phiên `Locked/False`.
- `timeScale=1`, `wheelOpen=False`, `all=False`, `scatter=False`.

---

## 6. SCOPE LOCK & APPEND-ONLY

- **19 file khoá** (`WeaponSwitcher.cs`, `WeaponClassifier.cs`, `HealthSystem.cs`, 16 file `Enemy*.cs`): `changed=0 missing=0` (byte-identical với HEAD `f731b78`).
- **8 file tracked đổi** — tất cả trong `Assets\Script_Pugatory\Phuc\Squad\` + `Assets\Resources\SquadConfig.asset`.
- `SquadConfig.asset`: **append thuần** — `headBytes=5153 workBytes=5877`, `byteDiffsInCommonPrefix=0`, `isStrictAppend=True`, `addedLines=25`, `headLinesMissingFromWork=0`.
- `SquadCommand` chỉ append `RescuePlayer`.
- Giữ nguyên: `SaveCursorState`/`RestoreCursorState`, `AttachmentMenuGate.IsOpen`, ALL latch, `GiveWeapon` single-nearest, `CapsuleCollider r=0.35 non-trigger` (4/4), `WarpReason.Landing`.

---

## 7. KHE HỞ TRUNG THỰC

1. **Pin chỉ trong harness** (không sửa file ship): `IronStormCamera` tắt khi chụp ảnh/đo HUD; `NavMeshAgent.isStopped`/`updateRotation` ghim khi đo; `SquadTeammate.enabled=false` khi probe cache sticky; enemy ghim `isStopped=true` + `Warp` xa khi test rescue/order; `targetClaimPenalty`/HP/HP enemy chỉnh qua reflection cho nhánh baseline A/B. Tất cả khôi phục trong `finally`.
2. **Nhánh timeout** của rescue: `rescueTimeout` ghim `0.6 s` (mặc định 8 s) và ally bị đóng băng để không thể tới nơi → chứng minh nhánh timeout, không phải hành vi 8 s thật.
3. **Enemy được dàn cảnh** bằng `NavMeshAgent.Warp` (môi trường không có sự kiện spawn tự nhiên ổn định); `origPos` ghi trước khi Warp, trả lại sau.
4. **Ảnh chụp**: camera đặt thủ công sau lưng đội (tắt `IronStormCamera`), ally bị ghim vị trí để khung hình không trôi.
5. **Lỗi head offset** (`0.72` → `1.20`) do pass chụp ảnh phát hiện, không phải test tự động — đã sửa và đo lại `headAboveBody=True` 4/4.
6. **Cổng `maxAimErr` của `p5_head.cs`** được làm chặt lại cho trung thực: chỉ chấm mẫu khi **danh tính mục tiêu** (không chỉ `gazeSource`) ổn định ≥0.6 s; mẫu chuyển mục tiêu được **đếm và báo riêng** (`targetSwitchTransients`, `maxTransientErr`) chứ không bị bỏ im. Lần chạy này: `transientSamples=0`, `aimSamples=446`, `maxAimErr=7.78 deg`.
7. **`verify_combat_legacy.txt`** (`p5_combat_legacy.cs`): harness gộp đầu tiên (4 ally vs 2 enemy) đã **ngừng dùng** vì assertion cũ FAIL; được thay bằng bộ tách `p5_destack` + `p5_scatter` + `p5_gaze_priority`. File cũ giữ lại đổi tên hậu tố `_legacy`, không xoá.
8. **Preset `16:9 Aspect` native** rơi vào `877x493` (làm tròn của Unity, không chia hết 16:9); tính chính xác 16:9 được chứng minh bằng preset cố định `1920x1080` + `1280x720` + quét lý thuyết.
9. **Chưa commit** — toàn bộ Phase 4 + Phase 5 còn ở working tree trên HEAD `f731b78` (8 file tracked sửa + 4 file/thư mục mới trong `Squad/` + `Assets\Resources\Fonts\`).
10. **Chưa test tay bằng chuột thật** (bị cấm chiếm cursor OS): tương tác bánh xe được kiểm bằng hit-test polar + `ResolveCommandAt` + toggle qua API, không phải click vật lý.
