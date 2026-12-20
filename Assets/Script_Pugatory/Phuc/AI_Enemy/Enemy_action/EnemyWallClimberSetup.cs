using UnityEditor;
using UnityEngine;

public static class EnemyWallClimberSetup
{
    [MenuItem("Tools/Enemy/Gắn EnemyWallClimber vào tất cả prefab quái")]
    private static void AddToEnemyPrefabs()
    {
        string[] guids = AssetDatabase.FindAssets("t:Prefab");
        int changed = 0;

        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null || asset.GetComponentInChildren<EnemyAI>(true) == null)
            {
                continue;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                bool dirty = false;
                EnemyAI[] enemies = root.GetComponentsInChildren<EnemyAI>(true);
                foreach (EnemyAI enemy in enemies)
                {
                    if (!enemy.TryGetComponent<EnemyWallClimber>(out _))
                    {
                        enemy.gameObject.AddComponent<EnemyWallClimber>();
                        dirty = true;
                    }
                }

                if (dirty)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    changed++;
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        EditorUtility.DisplayDialog("Hoàn tất", $"Đã gắn EnemyWallClimber vào {changed} prefab quái.", "OK");
    }
}