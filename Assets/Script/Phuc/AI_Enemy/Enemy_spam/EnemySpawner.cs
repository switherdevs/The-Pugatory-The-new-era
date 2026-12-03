using System;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

public class EnemySpawner : MonoBehaviour
{
    public enum SpawnMode
    {
        Wave,
        Random
    }

    public enum EnemyTypeSlot
    {
        EnemyType1,
        EnemyType2,
        AlternateBoth,
        RandomBoth
    }

    private static readonly Collider[] BoxScanBuffer = new Collider[128];

    [Header("1. Chế Độ Spawn (Wave / Random)")]
    [Tooltip("Chọn 'Wave' để spawn theo từng đợt có số lượng và thời gian nghỉ giữa đợt, hoặc 'Random' để spawn liên tục theo chu kỳ ngẫu nhiên.")]
    [SerializeField] private SpawnMode spawnMode = SpawnMode.Wave;

    [Tooltip("Bật/tắt tự động spawn trong Update. Để FALSE nếu muốn chờ EnemySpawnTrigger kích hoạt.")]
    [SerializeField] private bool autoSpawnEnabled = false;

    [Tooltip("Chỉ spawn ngay 1 con lúc vào game nếu Auto Spawn Enabled đang BẬT. Nếu dùng Trigger thì nên tắt ô này.")]
    [SerializeField] private bool spawnOnStart = false;

    [Header("2. Cấu Hình Quái (2 Loại Enemy)")]
    [Tooltip("Prefab của loại quái thứ 1 (cần có MeleeEnemyAI hoặc RangedEnemyAI).")]
    [SerializeField] private GameObject enemyPrefab1;

    [Tooltip("Prefab của loại quái thứ 2 (cần có MeleeEnemyAI hoặc RangedEnemyAI).")]
    [SerializeField] private GameObject enemyPrefab2;

    [Tooltip("Cách chọn loại quái khi spawn: chỉ Loại 1, chỉ Loại 2, xen kẽ cả 2, hoặc ngẫu nhiên cả 2.")]
    [SerializeField] private EnemyTypeSlot spawnTypeMode = EnemyTypeSlot.RandomBoth;

    [Header("3. Điểm Spawn (Spawn Points)")]
    [Tooltip("Danh sách các Transform điểm spawn cố định đã đặt sẵn trong Scene.")]
    [SerializeField] private Transform[] spawnPoints;

    [Tooltip("Bật (true) để chọn ngẫu nhiên 1 điểm spawn hợp lệ mỗi lần; tắt (false) để spawn xoay vòng lần lượt từng điểm.")]
    [SerializeField] private bool randomSpawnPoint = true;

    [Header("4. Cấu Hình Wave (Dùng Khi Spawn Mode = Wave)")]
    [Tooltip("Số lượng quái cần spawn trong mỗi Wave (đợt).")]
    [SerializeField] private int enemiesPerWave = 5;

    [Tooltip("Thời gian chờ (giây) giữa mỗi lần spawn 1 con quái trong cùng một Wave.")]
    [SerializeField] private float waveMemberInterval = 1f;

    [Tooltip("Thời gian nghỉ (giây) giữa Wave này và Wave tiếp theo.")]
    [SerializeField] private float timeBetweenWaves = 5f;

    [Tooltip("Tổng số Wave tối đa. Đặt 0 nếu muốn chạy Wave liên tục không giới hạn số đợt.")]
    [SerializeField] private int totalWaves = 5;

    [Header("5. Cấu Hình Random / Thời Gian (Dùng Khi Spawn Mode = Random)")]
    [Tooltip("Khoảng thời gian (giây) giữa mỗi lần spawn khi chạy ở chế độ Random.")]
    [SerializeField] private float spawnInterval = 3f;

    [Header("6. Mục Tiêu Player & Giới Hạn Quái")]
    [Tooltip("Transform của Player để gán mục tiêu ngay khi quái vừa được spawn ra.")]
    [SerializeField] private Transform playerTarget;

    [Tooltip("Số lượng quái tối đa tồn tại đồng thời trong gameplay (mặc định 100).")]
    [SerializeField] private int maxEnemies = 100;

    [Header("7. Vùng Quét Hình Vuông Đếm Quái (Box Scan Zone)")]
    [Tooltip("Tâm vùng quét tùy chỉnh (kéo một Empty Object vào đây để đặt vùng quét ở đấu trường). Nếu để trống sẽ lấy vị trí của Spawner.")]
    [SerializeField] private Transform scanZoneCenterOverride;

    [Tooltip("Dịch chuyển tâm vùng quét so với vật gốc (m).")]
    [SerializeField] private Vector3 scanZoneOffset = Vector3.zero;

    [Tooltip("Kích thước toàn phần (Rộng X, Cao Y, Dài Z) của vùng quét hình vuông/hộp chữ nhật (m).")]
    [SerializeField] private Vector3 scanBoxSize = new Vector3(30f, 12f, 30f);

    [Tooltip("Chọn Layer của quái vật để quét chính xác và tối ưu hiệu năng.")]
    [SerializeField] private LayerMask enemyLayer = ~0;

    [Tooltip("Nếu bật, chỉ đếm các đối tượng có gắn AI quái (MeleeEnemyAI, RangedEnemyAI) hoặc do Spawner sinh ra, tránh đếm nhầm tường/đồ vật.")]
    [SerializeField] private bool filterOnlyValidEnemyComponents = true;

    [Tooltip("Chu kỳ quét lại số lượng quái và cập nhật UI (giây).")]
    [SerializeField] private float zoneScanInterval = 0.15f;

    [Header("8. Hiển Thị UI TextMeshPro")]
    [Tooltip("Kéo thả TextMeshProUGUI (UI) hoặc TextMeshPro (3D) để hiển thị số lượng quái hiện tại trong vùng quét.")]
    [SerializeField] private TMP_Text enemyCountText;

    [Tooltip("Định dạng hiển thị số quái ({0} = số quái trong vùng quét). Ví dụ: 'Quái còn lại: {0}'")]
    [SerializeField] private string enemyCountFormat = "Quái hiện tại: {0}";

    [Tooltip("Kéo thả TextMeshProUGUI (UI) hoặc TextMeshPro (3D) để hiển thị Wave hiện tại.")]
    [SerializeField] private TMP_Text currentWaveText;

    [Tooltip("Định dạng hiển thị Wave khi có giới hạn ({0} = Wave hiện tại, {1} = Tổng số Wave).")]
    [SerializeField] private string waveLimitedFormat = "Wave: {0} / {1}";

    [Tooltip("Định dạng hiển thị Wave khi chạy vô tận Total Waves = 0 ({0} = Wave hiện tại).")]
    [SerializeField] private string waveEndlessFormat = "Wave: {0}";

    [Tooltip("Nội dung hiển thị khi đã hoàn thành toàn bộ các Wave.")]
    [SerializeField] private string waveCompletedText = "Hoàn thành tất cả Wave!";

    private readonly List<SpawnedEnemyTracker> _activeEnemies = new List<SpawnedEnemyTracker>();
    private readonly HashSet<Transform> _countedEnemyRoots = new HashSet<Transform>();

    private float _spawnTimer;
    private float _waveBreakTimer;
    private float _zoneScanTimer;
    private int _nextSpawnPointIndex;
    private int _currentWaveIndex;
    private int _spawnedInCurrentWave;
    private int _enemiesInScanZone;
    private int _lastDisplayedEnemyCount = -1;
    private int _lastDisplayedWave = -1;
    private bool _lastDisplayedCompletedState;
    private bool _isInWaveBreak;
    private bool _alternateToggle;
    private bool _allWavesCompleted;

    private void Awake()
    {
        maxEnemies = Mathf.Max(0, maxEnemies);
        spawnInterval = Mathf.Max(0.05f, spawnInterval);
        enemiesPerWave = Mathf.Max(1, enemiesPerWave);
        waveMemberInterval = Mathf.Max(0.05f, waveMemberInterval);
        timeBetweenWaves = Mathf.Max(0f, timeBetweenWaves);
        totalWaves = Mathf.Max(0, totalWaves);
        zoneScanInterval = Mathf.Max(0.05f, zoneScanInterval);
        scanBoxSize = new Vector3(
            Mathf.Max(0.5f, scanBoxSize.x),
            Mathf.Max(0.5f, scanBoxSize.y),
            Mathf.Max(0.5f, scanBoxSize.z)
        );

        ResetWaves();
    }

    private void Start()
    {
        if (spawnOnStart && autoSpawnEnabled)
        {
            if (spawnMode == SpawnMode.Wave)
            {
                if (TrySpawnEnemyForWave())
                {
                    _spawnTimer = waveMemberInterval;
                }
            }
            else
            {
                TrySpawnEnemy();
                _spawnTimer = spawnInterval;
            }
        }

        ScanEnemiesInBoxZone();
        RefreshUI(forceUpdate: true);
    }

    private void Update()
    {
        CleanupDestroyedEnemies();

        _zoneScanTimer -= Time.deltaTime;
        if (_zoneScanTimer <= 0f)
        {
            _zoneScanTimer = zoneScanInterval;
            ScanEnemiesInBoxZone();
            RefreshUI(forceUpdate: false);
        }

        if (!autoSpawnEnabled)
        {
            return;
        }

        if (_activeEnemies.Count >= maxEnemies)
        {
            return;
        }

        if (spawnMode == SpawnMode.Wave)
        {
            UpdateWaveMode();
        }
        else
        {
            UpdateRandomMode();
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

    public int EnemiesInScanZone => _enemiesInScanZone;
    public int CurrentWave => _currentWaveIndex;
    public bool IsAllWavesCompleted => _allWavesCompleted;

    public void SetSpawningEnabled(bool enabled)
    {
        if (enabled && spawnMode == SpawnMode.Wave && _allWavesCompleted)
        {
            ResetWaves();
        }
        autoSpawnEnabled = enabled;
        RefreshUI(forceUpdate: true);
    }

    public void SetSpawnTypeMode(EnemyTypeSlot mode)
    {
        spawnTypeMode = mode;
    }

    public void ResetWaves()
    {
        _currentWaveIndex = 1;
        _spawnedInCurrentWave = 0;
        _isInWaveBreak = false;
        _allWavesCompleted = false;
        _spawnTimer = waveMemberInterval;
        _waveBreakTimer = timeBetweenWaves;
        RefreshUI(forceUpdate: true);
    }

    private void UpdateWaveMode()
    {
        if (_allWavesCompleted || (totalWaves > 0 && _currentWaveIndex > totalWaves))
        {
            _allWavesCompleted = true;
            autoSpawnEnabled = false;
            RefreshUI(forceUpdate: true);
            return;
        }

        if (_isInWaveBreak)
        {
            _waveBreakTimer -= Time.deltaTime;
            if (_waveBreakTimer <= 0f)
            {
                _isInWaveBreak = false;
                _spawnedInCurrentWave = 0;
                _currentWaveIndex++;
                _spawnTimer = 0f;

                if (totalWaves > 0 && _currentWaveIndex > totalWaves)
                {
                    _allWavesCompleted = true;
                    autoSpawnEnabled = false;
                    RefreshUI(forceUpdate: true);
                    return;
                }

                RefreshUI(forceUpdate: true);
            }
            else
            {
                return;
            }
        }

        if (_spawnedInCurrentWave >= enemiesPerWave)
        {
            if (totalWaves > 0 && _currentWaveIndex >= totalWaves)
            {
                _allWavesCompleted = true;
                autoSpawnEnabled = false;
                RefreshUI(forceUpdate: true);
                return;
            }

            _isInWaveBreak = true;
            _waveBreakTimer = timeBetweenWaves;
            return;
        }

        _spawnTimer -= Time.deltaTime;
        if (_spawnTimer <= 0f)
        {
            _spawnTimer = waveMemberInterval;
            TrySpawnEnemyForWave();
        }
    }

    private void UpdateRandomMode()
    {
        _spawnTimer -= Time.deltaTime;
        if (_spawnTimer <= 0f)
        {
            _spawnTimer = spawnInterval;
            TrySpawnEnemy();
        }
    }

    public bool TrySpawnEnemyForWave()
    {
        if (spawnMode == SpawnMode.Wave)
        {
            if (_allWavesCompleted || (totalWaves > 0 && _currentWaveIndex > totalWaves))
            {
                return false;
            }

            if (_spawnedInCurrentWave >= enemiesPerWave)
            {
                return false;
            }
        }

        if (TrySpawnEnemy())
        {
            if (spawnMode == SpawnMode.Wave)
            {
                _spawnedInCurrentWave++;
                if (_spawnedInCurrentWave >= enemiesPerWave && totalWaves > 0 && _currentWaveIndex >= totalWaves)
                {
                    _allWavesCompleted = true;
                    autoSpawnEnabled = false;
                }
            }

            ScanEnemiesInBoxZone();
            RefreshUI(forceUpdate: true);
            return true;
        }

        return false;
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

    private Vector3 GetScanBoxWorldCenter()
    {
        Transform anchor = scanZoneCenterOverride != null ? scanZoneCenterOverride : transform;
        return anchor.position + anchor.TransformDirection(scanZoneOffset);
    }

    private Quaternion GetScanBoxWorldRotation()
    {
        return scanZoneCenterOverride != null ? scanZoneCenterOverride.rotation : transform.rotation;
    }

    private void ScanEnemiesInBoxZone()
    {
        _countedEnemyRoots.Clear();

        Vector3 center = GetScanBoxWorldCenter();
        Vector3 halfExtents = scanBoxSize * 0.5f;
        Quaternion orientation = GetScanBoxWorldRotation();

        int hitCount = Physics.OverlapBoxNonAlloc(
            center,
            halfExtents,
            BoxScanBuffer,
            orientation,
            enemyLayer,
            QueryTriggerInteraction.Ignore
        );

        for (int i = 0; i < hitCount; i++)
        {
            Collider col = BoxScanBuffer[i];
            if (col == null) continue;

            Transform enemyRoot = ResolveUniqueEnemyRoot(col);
            if (enemyRoot != null && enemyRoot.gameObject.activeInHierarchy)
            {
                _countedEnemyRoots.Add(enemyRoot);
            }
        }

        _enemiesInScanZone = _countedEnemyRoots.Count;
    }

    private Transform ResolveUniqueEnemyRoot(Collider col)
    {
        SpawnedEnemyTracker tracker = col.GetComponentInParent<SpawnedEnemyTracker>();
        if (tracker != null) return tracker.transform;

        MeleeEnemyAI melee = col.GetComponentInParent<MeleeEnemyAI>();
        if (melee != null) return melee.transform;

        RangedEnemyAI ranged = col.GetComponentInParent<RangedEnemyAI>();
        if (ranged != null) return ranged.transform;

        if (filterOnlyValidEnemyComponents)
        {
            return null;
        }

        return col.attachedRigidbody != null ? col.attachedRigidbody.transform : col.transform.root;
    }

    private void RefreshUI(bool forceUpdate)
    {
        if (enemyCountText != null)
        {
            if (forceUpdate || _lastDisplayedEnemyCount != _enemiesInScanZone)
            {
                _lastDisplayedEnemyCount = _enemiesInScanZone;
                string format = string.IsNullOrEmpty(enemyCountFormat) ? "{0}" : enemyCountFormat;
                enemyCountText.text = string.Format(format, _enemiesInScanZone);
            }
        }

        if (currentWaveText != null)
        {
            if (forceUpdate || _lastDisplayedWave != _currentWaveIndex || _lastDisplayedCompletedState != _allWavesCompleted)
            {
                _lastDisplayedWave = _currentWaveIndex;
                _lastDisplayedCompletedState = _allWavesCompleted;

                if (spawnMode == SpawnMode.Wave && _allWavesCompleted && _enemiesInScanZone == 0 && !string.IsNullOrWhiteSpace(waveCompletedText))
                {
                    currentWaveText.text = waveCompletedText;
                }
                else if (totalWaves > 0)
                {
                    int clampedWave = Mathf.Clamp(_currentWaveIndex, 1, totalWaves);
                    string format = string.IsNullOrEmpty(waveLimitedFormat) ? "Wave: {0}/{1}" : waveLimitedFormat;
                    currentWaveText.text = string.Format(format, clampedWave, totalWaves);
                }
                else
                {
                    string format = string.IsNullOrEmpty(waveEndlessFormat) ? "Wave: {0}" : waveEndlessFormat;
                    currentWaveText.text = string.Format(format, _currentWaveIndex);
                }
            }
        }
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

    private void OnDrawGizmosSelected()
    {
        Vector3 center = GetScanBoxWorldCenter();
        Quaternion rot = GetScanBoxWorldRotation();

        Matrix4x4 prevMatrix = Gizmos.matrix;
        Gizmos.matrix = Matrix4x4.TRS(center, rot, Vector3.one);

        // Vẽ khối hộp hình vuông quét quái (màu xanh ngọc bán trong suốt + khung viền)
        Gizmos.color = new Color(0f, 0.85f, 1f, 0.12f);
        Gizmos.DrawCube(Vector3.zero, scanBoxSize);

        Gizmos.color = new Color(0f, 0.9f, 1f, 0.95f);
        Gizmos.DrawWireCube(Vector3.zero, scanBoxSize);

        Gizmos.matrix = prevMatrix;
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