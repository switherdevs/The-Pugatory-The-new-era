# BAO CAO PHASE 6 — PREFAB DAU NPC (SPACE MARINE)

## Muc tieu
Thay dau procedural (sphere + visor) cua NPC dong doi bang prefab `AllyHead_SpaceMarine` dung model Space Marine helmet, giu nguyen moi invariant Phase 4/5.

## Thay doi
- `Assets/Prefab/Phuc/Squad/AllyHead_SpaceMarine.prefab` (guid `1b9556b4b0d4b914abe5409f120c9e8c`): root children `Head` (mesh helmet, scale 0.20, y offset 0.30) + `Visor` (bar amber emissive, local `(0,0.064,0.185)`, scale `(0.17,0.03,0.05)`); 0 collider; layer `Ally`.
- `Assets/Prefab/Phuc/Squad/Materials/AllyHead_SpaceMarine.mat` (guid `6cc50fae984862446a2efa5a99c69494`), `AllyHead_Visor.mat` (guid `9966e26ce5934f04987ef8bbb57117b9`).
- `SquadConfig.cs`: them cuoi file (APPEND-ONLY) `public GameObject allyHeadPrefab;`.
- `SquadTeammate.Phase5.cs :: EnsureHeadNode`: neu `allyHeadPrefab != null` thi `Instantiate`, root doi ten `HeadPivot`, localPosition `(0,1.20,0)`, layer `Ally` toan subtree, xoa collider, `headVisor = headPivot.Find("Visor")`. Null = giu duong procedural cu.
- `Assets/Resources/SquadConfig.asset`: appending `allyHeadPrefab`; dong trong cuoi file HEAD (`\n\n`) bi loai bo vi YAML importer dung parse field sau dong trong (byte prefix con lai van giong HEAD).

## Ket qua kiem chung (docs/Phase5_Verify)
- `verify_head.txt`: `headGaze=PASS`, `structureOk=4/4`, `headColliders=0`, `headAboveBody=True` (headBottomLocalY 1.06..1.10 > bodyTop 1.00), pivotLocalY 1.20, layer Ally, agent on root. Aim: `aimSamples>0`, `maxAimErr<=8`.
- `verify_regression.txt`: `zeroRegression=PASS`, 19 file locked byte-identical voi HEAD `f731b78`, `isStrictAppend=True`.
- Prefab runtime: 4 ally deu co `Head` (lscale 0.200) + `Visor` (mat `AllyHead_Visor`, 0 collider).
- Build: Editor.log khong co `error CS`/`warning CS`.
- Anh: `shot_squad_gaze.png` — 4 ally voi mu Space Marine.

## Gioi han da biet
- Model goc 86003 verts / 172034 faces — nang; neu can toi uu thi decimate sau.
- Prefab chi thay phan dau; than ally van la capsule procedural.
- Chua commit (du lieu Phase 4/5/6 con uncommitted).