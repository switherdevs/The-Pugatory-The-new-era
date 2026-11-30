using UnityEngine;

public class EnemySpawnTrigger : MonoBehaviour
{
    public enum TriggerMode
    {
        TriggerCollider,
        ButtonE
    }

    [Header("Trigger Mode (2 Types)")]
    [Tooltip("Select TriggerCollider (touch trigger once to spawn & hide) or ButtonE (press E to press button smoothly & spawn).")]
    [SerializeField] private TriggerMode triggerMode = TriggerMode.TriggerCollider;

    [Tooltip("Enable test mode so ButtonE can be pressed multiple times (and trigger won't permanently hide).")]
    [SerializeField] private bool testGame = false;

    [Header("Target Spawner & Override")]
    [Tooltip("EnemySpawner component to trigger.")]
    [SerializeField] private EnemySpawner targetSpawner;

    [Tooltip("Override spawn type on EnemySpawner when activated.")]
    [SerializeField] private EnemySpawner.EnemyTypeSlot overrideSpawnType = EnemySpawner.EnemyTypeSlot.AlternateBoth;

    [Tooltip("If true, applies Override Spawn Type to the targetSpawner upon activation.")]
    [SerializeField] private bool applyOverrideSpawnType = false;

    [Tooltip("Số quái spawn ngay lập tức khi kích hoạt (Đặt 0 nếu chỉ muốn bật cho Wave tự chạy theo lịch).")]
    [SerializeField] private int spawnBurstCount = 0;

    [Tooltip("Bật chế độ tự động chạy Wave / Random trên EnemySpawner sau khi kích hoạt.")]
    [SerializeField] private bool enableContinuousSpawnAfterTrigger = true;

    [Header("Player Detection")]
    [Tooltip("Tag assigned to the Player GameObject.")]
    [SerializeField] private string playerTag = "Player";

    [Header("Trigger Collider Settings")]
    [Tooltip("Optional specific Collider used as trigger. If empty, uses Collider on this GameObject.")]
    [SerializeField] private Collider triggerCollider;

    [Tooltip("If true, hides the trigger GameObject after the first touch (unless Test Game is enabled).")]
    [SerializeField] private bool hideOnFirstTouch = true;

    [Header("Button E Settings")]
    [Tooltip("Button Transform that moves smoothly inward/down when pressed.")]
    [SerializeField] private Transform buttonTransform;

    [Tooltip("Local position offset when the button is pressed inward.")]
    [SerializeField] private Vector3 buttonPressOffset = new Vector3(0f, 0f, -0.5f);

    [Tooltip("Smooth movement speed of the button (units per second).")]
    [SerializeField] private float buttonMoveSpeed = 4f;

    [Tooltip("Interaction key to press the button.")]
    [SerializeField] private KeyCode interactKey = KeyCode.E;

    [Tooltip("Max distance from the button/trigger position to allow pressing the button.")]
    [SerializeField] private float interactRange = 3f;

    [Tooltip("In Test Game mode, delay (seconds) before the button slides back out so you can press again.")]
    [SerializeField] private float testResetDelay = 0.6f;

    private bool _hasTriggered;
    private bool _buttonPressedState;
    private float _resetTimer;
    private Vector3 _buttonRestPos;
    private Vector3 _buttonPressedPos;
    private Transform _playerTransform;

    private void Awake()
    {
        spawnBurstCount = Mathf.Max(0, spawnBurstCount);
        buttonMoveSpeed = Mathf.Max(0.1f, buttonMoveSpeed);
        interactRange = Mathf.Max(0.1f, interactRange);
        testResetDelay = Mathf.Max(0.05f, testResetDelay);

        if (targetSpawner == null)
        {
            targetSpawner = GetComponent<EnemySpawner>();
        }

        if (triggerCollider == null)
        {
            triggerCollider = GetComponent<Collider>();
        }

        if (triggerMode == TriggerMode.TriggerCollider && triggerCollider != null)
        {
            triggerCollider.isTrigger = true;
        }

        if (buttonTransform != null)
        {
            _buttonRestPos = buttonTransform.localPosition;
            _buttonPressedPos = _buttonRestPos + buttonPressOffset;
        }
    }

    private void Update()
    {
        if (triggerMode != TriggerMode.ButtonE)
        {
            return;
        }

        HandleButtonInput();
        UpdateButtonVisual();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (triggerMode != TriggerMode.TriggerCollider)
        {
            return;
        }

        if (_hasTriggered && !testGame)
        {
            return;
        }

        if (!IsPlayerCollider(other))
        {
            return;
        }

        _hasTriggered = true;
        ActivateSpawn();

        if (hideOnFirstTouch && !testGame)
        {
            gameObject.SetActive(false);
        }
    }

    private void HandleButtonInput()
    {
        if (_buttonPressedState && testGame)
        {
            _resetTimer -= Time.deltaTime;
            if (_resetTimer <= 0f)
            {
                _buttonPressedState = false;
            }
        }

        if (_hasTriggered && !testGame)
        {
            return;
        }

        if (_buttonPressedState && !testGame)
        {
            return;
        }

        if (!Input.GetKeyDown(interactKey))
        {
            return;
        }

        if (!IsPlayerInInteractRange())
        {
            return;
        }

        _hasTriggered = true;
        _buttonPressedState = true;
        _resetTimer = testResetDelay;
        ActivateSpawn();
    }

    private void UpdateButtonVisual()
    {
        if (buttonTransform == null)
        {
            return;
        }

        Vector3 targetPos = _buttonPressedState ? _buttonPressedPos : _buttonRestPos;
        buttonTransform.localPosition = Vector3.MoveTowards(
            buttonTransform.localPosition,
            targetPos,
            buttonMoveSpeed * Time.deltaTime
        );
    }

    private void ActivateSpawn()
    {
        if (targetSpawner == null)
        {
            return;
        }

        if (applyOverrideSpawnType)
        {
            targetSpawner.SetSpawnTypeMode(overrideSpawnType);
        }

        if (enableContinuousSpawnAfterTrigger)
        {
            targetSpawner.SetSpawningEnabled(true);
        }

        for (int i = 0; i < spawnBurstCount; i++)
        {
            if (!targetSpawner.TrySpawnEnemyForWave())
            {
                break;
            }
        }
    }

    private bool IsPlayerInInteractRange()
    {
        if (_playerTransform == null || !_playerTransform.gameObject.activeInHierarchy)
        {
            FindPlayerByTag();
            if (_playerTransform == null)
            {
                return false;
            }
        }

        Vector3 anchor = buttonTransform != null ? buttonTransform.position : transform.position;
        return Vector3.Distance(anchor, _playerTransform.position) <= interactRange;
    }

    private bool IsPlayerCollider(Collider other)
    {
        if (other == null || string.IsNullOrEmpty(playerTag))
        {
            return false;
        }

        if (other.CompareTag(playerTag))
        {
            _playerTransform = other.transform;
            return true;
        }

        if (other.attachedRigidbody != null && other.attachedRigidbody.CompareTag(playerTag))
        {
            _playerTransform = other.attachedRigidbody.transform;
            return true;
        }

        Transform root = other.transform.root;
        if (root != null && root.CompareTag(playerTag))
        {
            _playerTransform = root;
            return true;
        }

        return false;
    }

    private void FindPlayerByTag()
    {
        if (string.IsNullOrEmpty(playerTag))
        {
            _playerTransform = null;
            return;
        }

        GameObject found = GameObject.FindGameObjectWithTag(playerTag);
        _playerTransform = found != null ? found.transform : null;
    }

    private void OnDrawGizmosSelected()
    {
        if (triggerMode == TriggerMode.ButtonE)
        {
            Gizmos.color = Color.yellow;
            Vector3 anchor = buttonTransform != null ? buttonTransform.position : transform.position;
            Gizmos.DrawWireSphere(anchor, interactRange);
        }
    }
}