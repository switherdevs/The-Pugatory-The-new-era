/// <summary>
/// Cong trang thai toan cuc cho menu phu kien.
/// Khi menu mo: khoa doi vu khi, khoa ban, khoa aim - nhung TUYET DOI khong dong toi Cursor.lockState
/// hay Cursor.visible (guardrail: khong chiem cursor OS).
/// </summary>
public static class AttachmentMenuGate
{
    private static bool isOpen;

    public static bool IsOpen => isOpen;

    public static void SetOpen(bool open)
    {
        isOpen = open;
    }

    public static void Reset()
    {
        isOpen = false;
    }
}
