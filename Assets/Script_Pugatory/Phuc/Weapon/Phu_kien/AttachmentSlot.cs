/// <summary>
/// Nam loai slot gan tren vu khi. Moi slot chi chua duy nhat mot loai phu kien (khong cho
/// hai bien the canh tranh cung ton tai tren mot khau sung).
/// </summary>
public enum AttachmentSlot
{
    /// <summary>Ong ngam / kinh ngam (Scope).</summary>
    Optic = 0,

    /// <summary>Bang dan mo rong (ExtendedMag).</summary>
    Magazine = 1,

    /// <summary>Bong sung / stock (Stock).</summary>
    Stock = 2,

    /// <summary>Dau nac / giam thanh (Suppressor).</summary>
    Muzzle = 3,

    /// <summary>Slot thu 5: tay nam truoc (Foregrip) - giam do tan ra cua tam ngam.</summary>
    Underbarrel = 4
}

/// <summary>
/// Thong tin hien thi cho tung slot, dung chung cho UI va logic.
/// </summary>
public static class AttachmentSlotInfo
{
    public const int SlotCount = 5;

    public static readonly AttachmentSlot[] AllSlots =
    {
        AttachmentSlot.Optic,
        AttachmentSlot.Magazine,
        AttachmentSlot.Stock,
        AttachmentSlot.Muzzle,
        AttachmentSlot.Underbarrel
    };

    private static readonly string[] DisplayNames =
    {
        "OPTIC",
        "MAGAZINE",
        "STOCK",
        "MUZZLE",
        "UNDERBARREL"
    };

    private static readonly string[] Numerals = { "I", "II", "III", "IV", "V" };

    public static string GetDisplayName(AttachmentSlot slot)
    {
        int index = (int)slot;
        return index >= 0 && index < DisplayNames.Length ? DisplayNames[index] : "MODULE";
    }

    public static string GetNumeral(AttachmentSlot slot)
    {
        int index = (int)slot;
        return index >= 0 && index < Numerals.Length ? Numerals[index] : "?";
    }
}
