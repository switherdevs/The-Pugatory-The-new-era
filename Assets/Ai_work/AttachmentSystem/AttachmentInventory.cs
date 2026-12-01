using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Singleton: quan ly inventory phu kien cua nguoi choi.
/// Dat component nay len Player hoac mot GameObject persistent.
/// </summary>
public class AttachmentInventory : MonoBehaviour
{
    public static AttachmentInventory Instance { get; private set; }

    [Header("So o toi da cho phu kien (0 = khong gioi han)")]
    [SerializeField] private int maxCapacity = 0;

    // Danh sach phu kien trong tui (co the trung loai)
    private List<AttachmentDefinition> items = new List<AttachmentDefinition>();

    public IReadOnlyList<AttachmentDefinition> Items => items;
    public int Count => items.Count;

    // Su kien thong bao UI cap nhat
    public event System.Action OnInventoryChanged;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// Them phu kien vao inventory. Tra ve true neu thanh cong.
    public bool AddAttachment(AttachmentDefinition def)
    {
        if (def == null) return false;
        if (maxCapacity > 0 && items.Count >= maxCapacity) return false;
        items.Add(def);
        OnInventoryChanged?.Invoke();
        return true;
    }

    /// Xoa phu kien tai index khoi inventory.
    public AttachmentDefinition RemoveAt(int index)
    {
        if (index < 0 || index >= items.Count) return null;
        AttachmentDefinition def = items[index];
        items.RemoveAt(index);
        OnInventoryChanged?.Invoke();
        return def;
    }

    /// Xoa mot instance cu the cua AttachmentDefinition khoi inventory.
    public bool Remove(AttachmentDefinition def)
    {
        int idx = items.IndexOf(def);
        if (idx < 0) return false;
        items.RemoveAt(idx);
        OnInventoryChanged?.Invoke();
        return true;
    }

    /// Kiem tra co the them khong.
    public bool CanAdd() => maxCapacity <= 0 || items.Count < maxCapacity;
}
