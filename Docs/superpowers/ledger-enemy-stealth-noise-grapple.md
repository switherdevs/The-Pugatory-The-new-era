# SDD ledger — plan: Docs/superpowers/plans/2027-01-02-enemy-stealth-noise-grapple.md

Execution mode: inline (native), no commits (working tree already dirty with prior phase).
Gate: `unity command script eval --file "Docs\EnemyUpgrade_Verify\verify_noise_stealth_grapple.cs"` + `verify_fixes_1to4.cs` regression.

STATUS: **DONE** — 58/58 + 78/78 regression, recompile 0 error, SampleScene.unity clean.

## Task 1 — EnemyNoiseBus
- [x] RED: harness T1.1-T1.6 fails to compile (EnemyNoiseBus missing)
- [x] GREEN: Assets/Script_Pugatory/Phuc/AI_Enemy/EnemyNoiseBus.cs (269 lines)
- [x] Compile gate (0 error)
- [x] T1.1-T1.7 PASS

## Task 2 — EnemyStealthSensor + EnemyAI/EnemyTargetSensor patches
- [x] RED: T2.1-T2.10
- [x] GREEN: EnemyStealthSensor.cs (464 lines) + EnemyAI.cs (:5/:95/:102/:111/:221-227/:619/:721-727) + EnemyTargetSensor.cs (:177/:188)
- [x] Regression verify_fixes_1to4 (78/78)
- [x] T2.1-T2.13 PASS

## Task 3 — EnemyGrappleController + hold gates + ally priority
- [x] RED: T3.1-T3.16
- [x] GREEN: EnemyGrappleController.cs (486 lines) + EnemyMeleeAction.cs:26 + EnemyRangedAttack.cs:151
- [x] **SCOPE-LOCK EXCEPTION: SquadTeammate.Combat.cs:552-553 grappler priority (reported in REPORT_VI.md §Upgrade 3 (c))**
- [x] T3.1, T3.1b, T3.2-T3.11, T3.13-T3.18 PASS (T3.12 folded into T3.13 — same NhanSatThuong damage assertion)

## Task 4 — 7 noise emit hooks
- [x] RED: T4.1-T4.7
- [x] GREEN: WeaponSystem.cs:331/333, SemiAutoWeapon.cs:605/607, SniperWeapon.cs:418/420, MeleeWeapon.cs:378/379, GrenadeWeapon.cs:1318, Bullet.cs:381, IronStormMovement.cs:473
- [x] T4.1-T4.8 PASS

## Task 5 — E2E + logs + REPORT_VI.md
- [x] E2E.1, E2E.1c, E2E.2, E2E.3, E2E.4, E2E.4b, E2E.5, E2E.5b, E2E.5c, E2E.6, E2E.7 PASS
- [x] playmode_verify_noise_stealth_grapple.log — `SUMMARY pass=58 fail=0` (9318 bytes)
- [x] verify_fixes_1to4 regression log — `SUMMARY pass=78 fail=0` (34032 bytes)
- [x] SampleScene.unity clean (`git status --porcelain` empty)
- [x] REPORT_VI.md section "Upgrade 3: Stealth (3 tầng) + Noise + Tactical Grapple (2027-01-02)"

## Notes / deviations
- T3.12 (damage path) merged into T3.13 assertion — no separate check id.
- Stealth = bush/volume heuristic (no runtime light probe API in Unity 6); `AnNapBuiCayPlayer` absent from all prefabs/scenes → that signal is always null.
- E2E harness quirks documented in REPORT_VI.md §Upgrade 3 (e): allies must be disabled, target latch must be cleared, 16-direction LOS scan, 8-direction approach scan, wall names must not contain "bush".
