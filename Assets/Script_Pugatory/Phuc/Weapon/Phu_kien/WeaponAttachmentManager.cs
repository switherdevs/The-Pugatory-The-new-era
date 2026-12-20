using System;
using UnityEngine;

public class WeaponAttachmentManager : MonoBehaviour
{
    [Serializable]
    public class AttachmentSlotData
    {
        public string slotName;
        public Transform mountPoint;
        public WeaponAttachment prefab;
        public bool isEquipped;

        [NonSerialized] public WeaponAttachment instance;
    }

    [SerializeField] private bool testGame;
    [SerializeField] private AttachmentSlotData[] slots;

    private void Awake()
    {
        RefreshAttachments();
    }

    public void RefreshAttachments()
    {
        if (slots == null) return;

        for (int i = 0; i < slots.Length; i++)
        {
            AttachmentSlotData slot = slots[i];
            if (slot == null) continue;

            bool shouldShow = testGame || slot.isEquipped;

            if (shouldShow)
            {
                if (slot.instance == null)
                {
                    if (slot.prefab == null || slot.mountPoint == null) continue;
                    slot.instance = Instantiate(slot.prefab, slot.mountPoint);
                }

                slot.instance.Equip();
            }
            else if (slot.instance != null)
            {
                slot.instance.Unequip();
            }
        }
    }

    public void SetSlotEquipped(int slotIndex, bool equipped)
    {
        if (slots == null || slotIndex < 0 || slotIndex >= slots.Length || slots[slotIndex] == null) return;

        slots[slotIndex].isEquipped = equipped;
        RefreshAttachments();
    }
}