using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Test helper: dat len Player hoac bat ki GameObject nao.
/// Bat phim T trong game de spawn pickup cua phu kien ngau nhien truoc mat.
/// Bat phim Y de them tat ca phu kien thang vao inventory.
/// 
/// Can gan cac AttachmentDefinition vao testAttachments array qua Inspector.
/// </summary>
public class AttachmentTestSpawner : MonoBehaviour
{
    [Header("Danh sach phu kien de test")]
    [SerializeField] private AttachmentDefinition[] testAttachments;

    [Header("Phim test (New Input System)")]
    [SerializeField] private InputActionReference spawnAction;
    [SerializeField] private InputActionReference addAction;

    private int spawnIndex = 0;

    private InputAction runtimeSpawnAction;
    private InputAction runtimeAddAction;

    private void Awake()
    {
        if (spawnAction == null || spawnAction.action == null)
        {
            runtimeSpawnAction = new InputAction("SpawnPickup", InputActionType.Button, "<Keyboard>/t");
            runtimeSpawnAction.Enable();
        }
        if (addAction == null || addAction.action == null)
        {
            runtimeAddAction = new InputAction("AddInventory", InputActionType.Button, "<Keyboard>/y");
            runtimeAddAction.Enable();
        }
    }

    private void OnDestroy()
    {
        runtimeSpawnAction?.Dispose();
        runtimeAddAction?.Dispose();
    }

    private void Update()
    {
        bool spawnPressed = false;
        if (spawnAction != null && spawnAction.action != null)
            spawnPressed = spawnAction.action.WasPressedThisFrame();
        else if (runtimeSpawnAction != null)
            spawnPressed = runtimeSpawnAction.WasPressedThisFrame();

        bool addPressed = false;
        if (addAction != null && addAction.action != null)
            addPressed = addAction.action.WasPressedThisFrame();
        else if (runtimeAddAction != null)
            addPressed = runtimeAddAction.WasPressedThisFrame();

        if (spawnPressed)
        {
            SpawnNextPickup();
        }

        if (addPressed)
        {
            AddAllToInventory();
        }
    }

    private void SpawnNextPickup()
    {
        if (testAttachments == null || testAttachments.Length == 0)
        {
            Debug.LogWarning("[AttachmentTestSpawner] Chua gan testAttachments trong Inspector.");
            return;
        }

        AttachmentDefinition def = testAttachments[spawnIndex % testAttachments.Length];
        spawnIndex++;

        Camera cam = Camera.main;
        Vector3 pos = cam != null
            ? cam.transform.position + cam.transform.forward * 2f
            : transform.position + transform.forward * 2f;

        GameObject pickup = AttachmentPickupRegistry.CreatePickup(def, pos);
        Debug.Log($"[AttachmentTestSpawner] Da spawn pickup: {def.displayName} tai {pos}");
    }

    private void AddAllToInventory()
    {
        AttachmentInventory inv = AttachmentInventory.Instance;
        if (inv == null)
        {
            Debug.LogWarning("[AttachmentTestSpawner] Khong tim thay AttachmentInventory trong scene.");
            return;
        }

        if (testAttachments == null || testAttachments.Length == 0)
        {
            Debug.LogWarning("[AttachmentTestSpawner] Chua gan testAttachments trong Inspector.");
            return;
        }

        int added = 0;
        foreach (var def in testAttachments)
        {
            if (def != null && inv.AddAttachment(def)) added++;
        }
        Debug.Log($"[AttachmentTestSpawner] Da them {added} phu kien vao inventory.");
    }

    private void OnGUI()
    {
        int nextIdx = testAttachments != null ? spawnIndex % testAttachments.Length : 0;
        string nextName = (testAttachments != null && testAttachments.Length > 0 && testAttachments[nextIdx] != null)
            ? testAttachments[nextIdx].displayName : "(Chua co)";

        string invCount = AttachmentInventory.Instance != null
            ? $"{AttachmentInventory.Instance.Count}"
            : "N/A";

        GUI.Box(new Rect(10, 10, 300, 90), "");
        GUI.Label(new Rect(15, 15, 290, 20), $"[T] Spawn pickup: {nextName}");
        GUI.Label(new Rect(15, 35, 290, 20), $"[Y] Them tat ca vao inventory");
        GUI.Label(new Rect(15, 55, 290, 20), $"[P] Bat/tat UI phu kien");
        GUI.Label(new Rect(15, 75, 290, 20), $"Inventory: {invCount} phu kien");
    }
}
