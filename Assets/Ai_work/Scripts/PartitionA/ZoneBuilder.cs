#if UNITY_EDITOR
using UnityEditor;
#endif
using System.Collections.Generic;
using UnityEngine;

namespace AiWork.PartitionA.Build
{
    public static class ZoneBuilder
    {
        public static string Rebuild(Transform aw)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = aw.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.DestroyImmediate(aw.GetChild(i).gameObject);
            }
            sb.AppendLine("cleared_children=" + aw.childCount);

            var cache = new Dictionary<Color, Material>();
            Material Mat(Color c)
            {
                Material m;
                if (!cache.TryGetValue(c, out m))
                {
                    m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                    m.color = c;
                    cache[c] = m;
                }
                return m;
            }

            GameObject Box(string name, Vector3 pos, Vector3 scale, Color c, Transform parent)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                g.name = name;
                g.transform.position = pos;
                g.transform.localScale = scale;
                var r = g.GetComponent<Renderer>();
                if (r != null) r.sharedMaterial = Mat(c);
                if (parent != null) g.transform.SetParent(parent, true);
                return g;
            }

            GameObject Cyc(string name, Vector3 pos, Vector3 scale, Color c, Transform parent)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                g.name = name;
                g.transform.position = pos;
                g.transform.localScale = scale;
                var r = g.GetComponent<Renderer>();
                if (r != null) r.sharedMaterial = Mat(c);
                if (parent != null) g.transform.SetParent(parent, true);
                return g;
            }

            Box("Base_Floor", new Vector3(90f, -0.5f, 12f), new Vector3(60f, 1f, 40f), new Color(0.22f, 0.22f, 0.24f, 1f), aw);

            var za = new GameObject("ZoneA_Root");
            za.transform.SetParent(aw, false);
            za.transform.position = new Vector3(79f, 0f, 0f);

            var hangarCol = new Color(0.16f, 0.45f, 0.16f, 1f);
            var roofCol = new Color(0.25f, 0.6f, 0.25f, 1f);
            var hp = new[]
            {
                new Vector3(81f, 1.5f, 6f), new Vector3(81f, 1.5f, 14f),
                new Vector3(91f, 1.5f, 6f), new Vector3(91f, 1.5f, 14f)
            };
            var hs = new[]
            {
                new Vector3(8f, 3f, 6f), new Vector3(8f, 3f, 6f),
                new Vector3(8f, 3f, 6f), new Vector3(8f, 3f, 6f)
            };
            for (int i = 0; i < hp.Length; i++)
            {
                Box("Hangar_A" + (i + 1), hp[i], hs[i], hangarCol, za.transform);
                Box("Hangar_Roof_A" + (i + 1), hp[i] + new Vector3(0f, 1.6f, 0f), new Vector3(hs[i].x + 0.4f, 0.3f, hs[i].z + 0.4f), roofCol, za.transform);
            }

            var jetCol = new Color(0.55f, 0.57f, 0.6f, 1f);
            var jp = new[]
            {
                new Vector3(78f, 0.4f, 20f), new Vector3(83f, 0.4f, 20f), new Vector3(88f, 0.4f, 20f), new Vector3(93f, 0.4f, 20f),
                new Vector3(78f, 0.4f, 24f), new Vector3(83f, 0.4f, 24f), new Vector3(88f, 0.4f, 24f), new Vector3(93f, 0.4f, 24f)
            };
            for (int i = 0; i < jp.Length; i++)
            {
                Box("Jet_A_" + (i + 1), jp[i], new Vector3(2.2f, 0.8f, 4f), jetCol, za.transform);
            }

            var zb = new GameObject("ZoneB_Root");
            zb.transform.SetParent(aw, false);
            zb.transform.position = new Vector3(99f, 0f, 12f);

            var padCol = new Color(0.12f, 0.4f, 0.12f, 1f);
            var pp = new[]
            {
                new Vector3(100f, 0.1f, 7f), new Vector3(100f, 0.1f, 19f), new Vector3(101.5f, 0.1f, 23f)
            };
            var ps = new[]
            {
                new Vector3(6f, 0.2f, 6f), new Vector3(6f, 0.2f, 6f), new Vector3(5f, 0.2f, 5f)
            };
            for (int i = 0; i < pp.Length; i++)
            {
                Cyc("Helipad_B" + (i + 1), pp[i], ps[i], padCol, zb.transform);
                Box("H_B" + (i + 1), pp[i] + new Vector3(0f, 0.11f, 0f), new Vector3(1.4f, 0.05f, 1.4f), Color.white, zb.transform);
            }

            var heloCol = new Color(0.6f, 0.62f, 0.65f, 1f);
            Box("Heli_B_1", new Vector3(100f, 1.2f, 7f), new Vector3(2.2f, 0.8f, 3.2f), heloCol, zb.transform);
            Box("Heli_B_2", new Vector3(100f, 1.2f, 19f), new Vector3(2.2f, 0.8f, 3.2f), heloCol, zb.transform);
            Box("Heli_B_3", new Vector3(101.5f, 1.2f, 23f), new Vector3(2.2f, 0.8f, 3.2f), heloCol, zb.transform);
            Box("Heli_Flying", new Vector3(112f, 6f, 20f), new Vector3(2f, 0.7f, 2.5f), heloCol, zb.transform);

            var zc = new GameObject("ZoneC_Root");
            zc.transform.SetParent(aw, false);
            zc.transform.position = new Vector3(89f, 0f, 0f);

            var cliffCol = new Color(0.42f, 0.38f, 0.33f, 1f);
            Box("Cliff_C_L", new Vector3(70f, 2.5f, 12f), new Vector3(8f, 5f, 28f), cliffCol, zc.transform);
            Box("Cliff_C_R", new Vector3(110f, 2.5f, 12f), new Vector3(8f, 5f, 28f), cliffCol, zc.transform);
            Box("Cliff_C_B", new Vector3(90f, 2.5f, -2f), new Vector3(44f, 5f, 6f), cliffCol, zc.transform);
            Box("Cliff_C_F", new Vector3(90f, 2.5f, 29f), new Vector3(44f, 5f, 6f), cliffCol, zc.transform);

            var fenceCol = new Color(0.2f, 0.45f, 0.2f, 1f);
            for (int z = 2; z <= 26; z += 4)
            {
                Box("Fence_C_L" + z, new Vector3(75.5f, 0.6f, z), new Vector3(0.4f, 1.2f, 0.4f), fenceCol, zc.transform);
                Box("Fence_C_R" + z, new Vector3(105.5f, 0.6f, z), new Vector3(0.4f, 1.2f, 0.4f), fenceCol, zc.transform);
            }
            for (int x = 76; x <= 104; x += 5)
            {
                Box("Fence_C_B" + x, new Vector3(x, 0.6f, 1.5f), new Vector3(0.4f, 1.2f, 0.4f), fenceCol, zc.transform);
                Box("Fence_C_F" + x, new Vector3(x, 0.6f, 26.5f), new Vector3(0.4f, 1.2f, 0.4f), fenceCol, zc.transform);
            }

            var trunkCol = new Color(0.35f, 0.24f, 0.15f, 1f);
            var leafCol = new Color(0.15f, 0.45f, 0.15f, 1f);
            var tp = new[]
            {
                new Vector3(68f, 5f, 4f), new Vector3(68f, 5f, 10f), new Vector3(68f, 5f, 20f),
                new Vector3(112f, 5f, 6f), new Vector3(112f, 5f, 16f), new Vector3(112f, 5f, 24f)
            };
            for (int i = 0; i < tp.Length; i++)
            {
                Cyc("Tree_Trunk_" + (i + 1), tp[i] + new Vector3(0f, 0.5f, 0f), new Vector3(0.4f, 1f, 0.4f), trunkCol, zc.transform);
                Cyc("Tree_Foliage_" + (i + 1), tp[i] + new Vector3(0f, 1.7f, 0f), new Vector3(1.6f, 1.4f, 1.6f), leafCol, zc.transform);
            }

            var enemies = new GameObject("Enemies");
            enemies.transform.SetParent(aw, false);
            enemies.transform.position = Vector3.zero;

#if UNITY_EDITOR
            var meletePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/Phuc/Enemy/Enemy_Melete.prefab");
            var tamXaPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/Phuc/Enemy/Enemy_TamXa.prefab");
#else
            GameObject meletePrefab = null;
            GameObject tamXaPrefab = null;
#endif

            if (meletePrefab != null)
            {
                var e1 = UnityEngine.Object.Instantiate(meletePrefab, new Vector3(76.5f, 0.1f, 10f), Quaternion.identity, enemies.transform);
                e1.name = "Enemy_Melete_W4_1";
                var e2 = UnityEngine.Object.Instantiate(meletePrefab, new Vector3(95.5f, 0.1f, 10f), Quaternion.identity, enemies.transform);
                e2.name = "Enemy_Melete_W4_2";
            }
            else
            {
                sb.AppendLine("melete_prefab_missing");
            }

            if (tamXaPrefab != null)
            {
                var e3 = UnityEngine.Object.Instantiate(tamXaPrefab, new Vector3(99f, 0.1f, 13f), Quaternion.identity, enemies.transform);
                e3.name = "Enemy_TamXa_W4_1";
                var e4 = UnityEngine.Object.Instantiate(tamXaPrefab, new Vector3(104f, 0.1f, 23f), Quaternion.identity, enemies.transform);
                e4.name = "Enemy_TamXa_W4_2";
            }
            else
            {
                sb.AppendLine("tamxa_prefab_missing");
            }

            var traps = new GameObject("Traps");
            traps.transform.SetParent(aw, false);
            traps.transform.position = Vector3.zero;

            void Trap(string name, Vector3 pos, float yaw)
            {
                var g = new GameObject(name);
                g.transform.SetParent(traps.transform, false);
                g.transform.position = pos;
                g.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                var col = g.AddComponent<BoxCollider>();
                col.isTrigger = true;
                col.size = new Vector3(4f, 2f, 4f);
                var t = g.AddComponent<AiWork.PartitionA.Traps.LaunchTrap>();
                sb.AppendLine(name + " pos=" + pos + " wired=" + (t != null));
            }

            Trap("LaunchTrap_HangarGap", new Vector3(86f, 1f, 10f), 0f);
            Trap("LaunchTrap_TarmacLane", new Vector3(96f, 1f, 22f), 90f);
            Trap("LaunchTrap_HeliApproach", new Vector3(100f, 1f, 13f), 180f);
            Trap("LaunchTrap_CliffEdge", new Vector3(106f, 5f, 20f), -90f);

            sb.AppendLine("done_children=" + aw.childCount);
            return sb.ToString();
        }
    }
}