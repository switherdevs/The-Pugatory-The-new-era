using System;
using System.Collections.Generic;
using UnityEngine;

public class EnemySpawner : MonoBehaviour
{
    public enum EnemyTypeSlot
    {
        EnemyType1,
        EnemyType2,
        AlternateBoth,
        RandomBoth
    }

    [Header("Enemy Prefabs (2 Types)")]
    [Tooltip("First Enemy Prefab (must use MeleeEnemyAI and/or RangedEnemyAI).")]
    [SerializeField] private GameObject enemyPrefab1;

    [Tooltip("Second Enemy Prefab (must use MeleeEnemyAI and/or RangedEnemyAI).")]
    [SerializeField] private GameObject enemyPrefab2;

    [Tooltip("Select which configured enemy type to spawn.")]
    [SerializeField] private EnemyTypeSlot spawnTypeMode = EnemyTypeSlot.AlternateBoth;

    [Header("Spawn Points")]
    [Tooltip("Predefined spawn point Transforms configured in the scene.")]
    [SerializeField] private Transform[] spawnPoints;

    [Tooltip("Pick a valid spawn point randomly; if disabled, cycles through valid spawn points.")]
    [SerializeField] private bool randomSpawnPoint = true;

    [Header("Spawn Timing")]
    [Tooltip("Time interval (in seconds) between spawn attempts.")]
    [SerializeField] private float spawnInterval = 3f;

    [Tooltip("Spawn one enemy immediately when the spawner starts (if conditions allow).")]
    [SerializeField] private bool spawnOnStart = false;

    [Header("Player Reference")]
    [Tooltip("Player Transform assigned immediately to every spawned enemy.")]
    [SerializeField] private Transform playerTarget;

    [Header("Enemy Limit")]
    [Tooltip("Maximum number of simultaneously active spawned enemies.")]
    [SerializeField] private int maxEnemies = 100;

    private readonly List<SpawnedEnemyTracker> _activeEnemies = new List<SpawnedEnemyTracker>();
    private float _spawnTimer;
    private int _nextSpawnPointIndex;
    private bool _alternateToggle;

    private void Awake()
    {
        maxEnemies = Mathf.Max(0, maxEnemies);
        spawnInterval = Mathf.Max(0.05f, spawnInterval);
        _spawnTimer = spawnInterval;
    }

    private void Start()
    {
        if (spawnOnStart)
        {
            TrySpawnEnemy();
            _spawnTimer = spawnInterval;
        }
    }

    private void Update()
    {
        CleanupDestroyedEnemies();

        if (_activeEnemies.Count >= maxEnemies)
        {
            return;
        }

        _spawnTimer -= Time.deltaTime;
        if (_spawnTimer <= 0f)
        {
            _spawnTimer = spawnInterval;
            TrySpawnEnemy();
        }
    }

    public int CurrentEnemyCount
    {
        get
        {
            CleanupDestroyedEnemies();
            return _activeEnemies.Count;
        }
    }

    public bool TrySpawnEnemy()
    {
        CleanupDestroyedEnemies();

        if (_activeEnemies.Count >= maxEnemies)
        {
            return false;
        }

        GameObject chosenPrefab = SelectEnemyPrefab();
        if (chosenPrefab == null)
        {
            return false;
        }

        if (!TryGetValidSpawnPoint(out Transform chosenSpawnPoint))
        {
            return false;
        }

        GameObject spawnedObj = Instantiate(chosenPrefab, chosenSpawnPoint.position, chosenSpawnPoint.rotation);
        if (spawnedObj == null)
        {
            return false;
        }

        AssignPlayerToEnemy(spawnedObj);

        SpawnedEnemyTracker tracker = spawnedObj.GetComponent<SpawnedEnemyTracker>();
        if (tracker == null)
        {
            tracker = spawnedObj.AddComponent<SpawnedEnemyTracker>();
        }
        tracker.Initialize(this);
        _activeEnemies.Add(tracker);

        return true;
    }

    internal void NotifyEnemyRemoved(SpawnedEnemyTracker tracker)
    {
        if (tracker == null)
        {
            return;
        }

        _activeEnemies.Remove(tracker);
    }

    private void CleanupDestroyedEnemies()
    {
        for (int i = _activeEnemies.Count - 1; i >= 0; i--)
        {
            SpawnedEnemyTracker item = _activeEnemies[i];
            if (item == null || item.gameObject == null)
            {
                _activeEnemies.RemoveAt(i);
            }
        }
    }

    private GameObject SelectEnemyPrefab()
    {
        switch (spawnTypeMode)
        {
            case EnemyTypeSlot.EnemyType1:
                return enemyPrefab1;

            case EnemyTypeSlot.EnemyType2:
                return enemyPrefab2;

            case EnemyTypeSlot.RandomBoth:
                if (enemyPrefab1 != null && enemyPrefab2 != null)
                {
                    return UnityEngine.Random.value < 0.5f ? enemyPrefab1 : enemyPrefab2;
                }
                return enemyPrefab1 != null ? enemyPrefab1 : enemyPrefab2;

            case EnemyTypeSlot.AlternateBoth:
            default:
                if (enemyPrefab1 != null && enemyPrefab2 != null)
                {
                    GameObject pick = _alternateToggle ? enemyPrefab2 : enemyPrefab1;
                    _alternateToggle = !_alternateToggle;
                    return pick;
                }
                return enemyPrefab1 != null ? enemyPrefab1 : enemyPrefab2;
        }
    }

    private bool TryGetValidSpawnPoint(out Transform validPoint)
    {
        validPoint = null;

        if (spawnPoints == null || spawnPoints.Length == 0)
        {
            return false;
        }

        List<Transform> validList = new List<Transform>(spawnPoints.Length);
        for (int i = 0; i < spawnPoints.Length; i++)
        {
            if (spawnPoints[i] != null)
            {
                validList.Add(spawnPoints[i]);
            }
        }

        if (validList.Count == 0)
        {
            return false;
        }

        if (randomSpawnPoint)
        {
            validPoint = validList[UnityEngine.Random.Range(0, validList.Count)];
            return true;
        }

        int index = Mathf.Abs(_nextSpawnPointIndex) % validList.Count;
        _nextSpawnPointIndex = (index + 1) % validList.Count;
        validPoint = validList[index];
        return true;
    }

    private void AssignPlayerToEnemy(GameObject enemyObject)
    {
        if (playerTarget == null || enemyObject == null)
        {
            return;
        }

        MeleeEnemyAI[] meleeAIs = enemyObject.GetComponentsInChildren<MeleeEnemyAI>(true);
        for (int i = 0; i < meleeAIs.Length; i++)
        {
            if (meleeAIs[i] != null)
            {
                meleeAIs[i].ReceivePlayerAlert(playerTarget);
            }
        }

        RangedEnemyAI[] rangedAIs = enemyObject.GetComponentsInChildren<RangedEnemyAI>(true);
        for (int i = 0; i < rangedAIs.Length; i++)
        {
            if (rangedAIs[i] != null)
            {
                rangedAIs[i].ReceivePlayerAlert(playerTarget);
            }
        }
    }

    internal sealed class SpawnedEnemyTracker : MonoBehaviour
    {
        private EnemySpawner _owner;
        private bool _notified;

        public void Initialize(EnemySpawner owner)
        {
            _owner = owner;
            _notified = false;
        }

        private void OnDestroy()
        {
            if (_notified)
            {
                return;
            }

            _notified = true;
            if (_owner != null)
            {
                _owner.NotifyEnemyRemoved(this);
            }
        }
    }
}