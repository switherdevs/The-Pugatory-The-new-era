# Enemy Upgrade Verification Report

Ngày: 2026-12-30
Scope: Enemy_Medic prefab + 2 scene instance, Medic-only 30s restore, single-shot/anti-hijack guard, rescue/cover safe fixes, idle banter code-only.

## Kết quả metric

- Recompile: `status=completed`, `failed=false`, `errors=[]`, `compilationFailed=false` (`compile_status.log`).
- PlayMode verify: `pass=36 fail=0` (`playmode_verify.log`, chạy lại sau khi force recompile bản `EnemyHealRetreatController`).
- Healing-retreat production check: victim HP thấp + crippled vẫn `enabled=True`, ở lại `EnemyAI.AllEnemies`; Medic channel được (`heal_retreat_prod_check.log`).
- Prefab/scene audit (`prefab_scene_audit.log`):
  - `Enemy_Medic.prefab` tồn tại, root `Enemy_Medic`, GUID `9c57f3f9f54d67346af46895683700ba`.
  - Có `EnemyMedicController` (`d658eeb57cc22054c9291a4b63ee5d0e`), KHÔNG có `EnemyCoverController`.
  - `SampleScene.unity` có đúng 2 PrefabInstance block (`Enemy_Medic_1`, `Enemy_Medic_2`).
- Cursor restore: `Cursor.lockState=Locked`, `Cursor.visible=False`, `enemies=24`, `rescue=True` sau verify.

## PASS bao phủ

- A1-A13: scene/prefab contract, cap 2 medic, Medic không cover/tacticalTick, channel 30s, cover pause grace 4s, squad loại Medic, banter singleton + params 2-4m/8-16s/0.6-1.2s/3-6s/15m, code-only không Animator, single-shot `TryAttack` 1 `Instantiate`, chỉ `EnemyMedicController` gọi `KhoiPhucGayChan`.
- B1-B2: medic thứ 3 bị disable, `ActiveMedicCount == 2`.
- C1-C5: acquire victim, channel progress, restore `TotalRestores +1`, HP hồi về `MauToiDa`, clear `DangBiGayChan`/leg lock + nhả `RescueBusy`.
- D1: mỗi `TryAttack` bắn đúng 1 shot, lần kế bị cooldown chặn.
- E1-E2: hit ngoài cover abort channel, reset progress, `TotalAborts +1`.
- F1-F2: grenade abort tức thì, reset progress, nhả victim, medic rời channel để flee.
- G1-G3: pocket synthetic pass `IsEnclosedCover`; hit trong cover pause giữ progress; hết grace 4s abort và reset.
- H1-H2: non-medic rescue vẫn pair + drag, KHÔNG clear cripple/heal victim.
- I1-I4: banter pair 2-4m, glance xoay root, grenade abort xoá pair ngay, `RemovePair` restore base rotation, player trong 15m suppress pair.

## Gap còn lại (trung thực)

- Harness PlayMode verify disable tạm `EnemyHealRetreatController` + `EnemyWallClimber` trên toàn bộ enemy để cô lập hệ Medic/Rescue/banter; đã thêm check production riêng cho `EnemyHealRetreatController` (pass) nhưng chưa test end-to-end production với `EnemyWallClimber` bật.
- `EnemyWallClimber` vẫn có các nhánh `enemyAI.enabled = false`; nếu enemy đang crippled mà climber chiếm quyền, enemy có thể rời `EnemyAI.AllEnemies`. Chưa sửa vì ngoài scope tối thiểu, ghi nhận để xử lý sau nếu gặp trong gameplay thật.
- Scene diff `SampleScene.unity` gồm 2 prefab instance mới cùng phần resave của Unity; chưa commit.

## File bằng chứng

- `Docs/EnemyUpgrade_Verify/playmode_verify.log`
- `Docs/EnemyUpgrade_Verify/verify_medic.cs`
- `Docs/EnemyUpgrade_Verify/heal_retreat_prod_check.log`
- `Docs/EnemyUpgrade_Verify/prefab_scene_audit.log`
- `Docs/EnemyUpgrade_Verify/compile_status.log`