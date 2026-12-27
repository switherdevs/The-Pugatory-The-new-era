using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// Runtime radial Wheel Chat. Saves/restores OS cursor state on open/close, disable, and
/// PlayMode exit. While open, WeaponSystem/IronStormCamera are gated through IsOpen.
/// </summary>
public class SquadWheelChatUI : MonoBehaviour
{
    private static bool s_isOpen;
    private static bool s_hasSavedCursor;
    private static CursorLockMode s_savedLockState;
    private static bool s_savedVisible;

    public static bool IsOpen => s_isOpen;
    public static SquadWheelChatUI Instance { get; private set; }

    private Canvas canvas;
    private Text selectedText;
    private Text allLatchText;
    private RectTransform allLatchRect;
    private Image allLatchImage;
    private Image[] segmentImages;
    private Text[] segmentTexts;
    private SquadCommand[] segmentCommands;
    private SquadCommand hoveredCommand = SquadCommand.Follow;
    private bool hasHovered;
    private bool allLatchHovered;

    private static readonly Color SegNormal = new Color(0.10f, 0.12f, 0.16f, 0.88f);
    private static readonly Color SegHighlight = new Color(0.75f, 0.62f, 0.25f, 0.95f);
    private static readonly Color AllOnColor = new Color(0.22f, 0.68f, 0.36f, 0.95f);
    private static readonly Color AllOffColor = new Color(0.10f, 0.12f, 0.16f, 0.88f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        RestoreCursorState();
        s_isOpen = false;
        Instance = null;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void OnEnable()
    {
        Application.quitting += HandleQuitOrDisable;
    }

    private void OnDisable()
    {
        Application.quitting -= HandleQuitOrDisable;
        HandleQuitOrDisable();
    }

    private void OnDestroy()
    {
        HandleQuitOrDisable();
        if (Instance == this) Instance = null;
    }

    private void HandleQuitOrDisable()
    {
        if (s_isOpen || s_hasSavedCursor)
        {
            s_isOpen = false;
            if (canvas != null) canvas.gameObject.SetActive(false);
            RestoreCursorState();
        }
    }

    private static void SaveCursorState()
    {
        if (s_hasSavedCursor) return;
        s_savedLockState = Cursor.lockState;
        s_savedVisible = Cursor.visible;
        s_hasSavedCursor = true;
    }

    private static void RestoreCursorState()
    {
        if (!s_hasSavedCursor) return;
        Cursor.lockState = s_savedLockState;
        Cursor.visible = s_savedVisible;
        s_hasSavedCursor = false;
    }

    public void Open()
    {
        if (s_isOpen) return;
        if (AttachmentMenuGate.IsOpen) return;
        if (SquadManager.Instance == null) SquadManager.Instance?.ResolvePlayer();
        EnsureUI();
        EnsureEventSystem();

        SaveCursorState();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        s_isOpen = true;
        hoveredCommand = SquadCommand.Follow;
        hasHovered = false;
        allLatchHovered = false;
        if (canvas != null) canvas.gameObject.SetActive(true);
        RefreshHighlight();
    }

    public void ConfirmAndClose()
    {
        if (!s_isOpen) return;
        if (hasHovered && SquadManager.Instance != null)
        {
            SquadManager.Instance.DispatchCommand(hoveredCommand);
        }
        Close();
    }

    public void CancelAndClose()
    {
        if (!s_isOpen) return;
        Close();
    }

    private void Close()
    {
        s_isOpen = false;
        if (canvas != null) canvas.gameObject.SetActive(false);
        RestoreCursorState();
    }

    private void Update()
    {
        if (!s_isOpen) return;

        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            CancelAndClose();
            return;
        }
        if (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame)
        {
            CancelAndClose();
            return;
        }

        UpdateHoverFromMouse();

        // ALL is a latch: a left click toggles it and keeps the wheel open so a command can
        // still be confirmed afterwards.
        if (allLatchHovered && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            SquadManager.ToggleAllLatch();
        }

        RefreshHighlight();
    }

    private void UpdateHoverFromMouse()
    {
        if (Mouse.current == null || Screen.width <= 0 || Screen.height <= 0) return;

        Vector2 mousePos = Mouse.current.position.ReadValue();

        // ALL toggle is a rectangle hit-test, not an angle: the radial wheel math cannot reach it.
        bool overAll = allLatchRect != null &&
                       RectTransformUtility.RectangleContainsScreenPoint(allLatchRect, mousePos, null);
        allLatchHovered = overAll;
        if (overAll)
        {
            hasHovered = false;
            return;
        }

        Vector2 screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        Vector2 delta = mousePos - screenCenter;
        if (delta.sqrMagnitude < 40f * 40f)
        {
            hasHovered = false;
            return;
        }

        float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
        if (angle < 0f) angle += 360f;

        hasHovered = true;
        // 4 segments of 90 degrees starting at 45 deg so each sits at N/E/S/W.
        if (angle >= 45f && angle < 135f) hoveredCommand = SquadCommand.Follow;
        else if (angle >= 315f || angle < 45f) hoveredCommand = SquadCommand.Attack;
        else if (angle >= 135f && angle < 225f) hoveredCommand = SquadCommand.GiveWeapon;
        else hoveredCommand = SquadCommand.HoldPosition;
    }

    private void RefreshHighlight()
    {
        if (selectedText != null)
        {
            int count = SquadManager.Instance != null ? SquadManager.Instance.SelectedCount : 0;
            selectedText.text = "Da chon: " + count + " / " + SquadManager.TeammateCount;
        }

        if (allLatchText != null)
        {
            allLatchText.text = "ALL: " + (SquadManager.AllLatch ? "ON" : "OFF");
        }
        if (allLatchImage != null)
        {
            allLatchImage.color = SquadManager.AllLatch ? AllOnColor : (allLatchHovered ? SegHighlight : AllOffColor);
        }

        if (segmentImages == null) return;
        for (int i = 0; i < segmentImages.Length; i++)
        {
            bool active = hasHovered && segmentCommands[i] == hoveredCommand;
            if (segmentImages[i] != null) segmentImages[i].color = active ? SegHighlight : SegNormal;
        }
    }

    private void EnsureEventSystem()
    {
        if (EventSystem.current != null) return;
        EventSystem existing = FindFirstObjectByType<EventSystem>();
        if (existing != null) return;

        GameObject es = new GameObject("SquadEventSystem");
        es.AddComponent<EventSystem>();
        es.AddComponent<InputSystemUIInputModule>();
    }

    private void EnsureUI()
    {
        if (canvas != null) return;

        GameObject canvasGo = new GameObject("SquadWheelChatCanvas");
        canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;
        canvasGo.AddComponent<CanvasScaler>();
        canvasGo.AddComponent<GraphicRaycaster>();

        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        selectedText = CreateText(canvasGo.transform, "SelectedCount", font, 22, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -235f), new Vector2(360f, 40f));

        segmentCommands = new[] { SquadCommand.Follow, SquadCommand.Attack, SquadCommand.HoldPosition, SquadCommand.GiveWeapon };
        string[] labels = { "FOLLOW [W]", "ATTACK [D]", "HOLD [S]", "GIVE WEAPON [A]" };
        Vector2[] positions =
        {
            new Vector2(0f, 150f),
            new Vector2(190f, 0f),
            new Vector2(0f, -150f),
            new Vector2(-190f, 0f)
        };

        segmentImages = new Image[segmentCommands.Length];
        segmentTexts = new Text[segmentCommands.Length];

        for (int i = 0; i < segmentCommands.Length; i++)
        {
            GameObject seg = new GameObject("Segment_" + segmentCommands[i]);
            seg.transform.SetParent(canvasGo.transform, false);
            RectTransform rt = seg.AddComponent<RectTransform>();
            rt.sizeDelta = new Vector2(230f, 64f);
            rt.anchoredPosition = positions[i];

            Image img = seg.AddComponent<Image>();
            img.color = SegNormal;
            img.raycastTarget = true;
            segmentImages[i] = img;

            Text txt = CreateText(seg.transform, "Label", font, 20, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(220f, 56f));
            txt.text = labels[i];
            segmentTexts[i] = txt;
        }

        EnsureAllLatchControl(canvasGo.transform, font);

        canvasGo.SetActive(false);
    }

    /// <summary>
    /// Builds the ALL latch button above the wheel. Hit-tested with
    /// RectTransformUtility.RectangleContainsScreenPoint because the wheel hover uses
    /// angle-from-center math and never resolves a rectangular target.
    /// </summary>
    private void EnsureAllLatchControl(Transform parent, Font font)
    {
        GameObject go = new GameObject("AllLatchToggle");
        go.transform.SetParent(parent, false);
        allLatchRect = go.AddComponent<RectTransform>();
        allLatchRect.anchorMin = new Vector2(0.5f, 0.5f);
        allLatchRect.anchorMax = new Vector2(0.5f, 0.5f);
        allLatchRect.pivot = new Vector2(0.5f, 0.5f);
        allLatchRect.anchoredPosition = new Vector2(0f, 235f);
        allLatchRect.sizeDelta = new Vector2(190f, 48f);

        allLatchImage = go.AddComponent<Image>();
        allLatchImage.color = AllOffColor;
        allLatchImage.raycastTarget = true;

        allLatchText = CreateText(go.transform, "AllLatchLabel", font, 20,
            new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(180f, 40f));
        allLatchText.text = "ALL: OFF";
    }

    private static Text CreateText(Transform parent, string name, Font font, int size, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 sizeDelta)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = sizeDelta;
        Text t = go.AddComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = Color.white;
        t.raycastTarget = false;
        return t;
    }
}
