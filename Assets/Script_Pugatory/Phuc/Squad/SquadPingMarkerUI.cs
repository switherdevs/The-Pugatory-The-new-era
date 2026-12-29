using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// FR-03 marker for the Double-X DesignatedPoint: a 3D ring + post at the hit surface plus a HUD
/// label that shows the distance back to the Player. Fully null-safe: every visual is optional and
/// every audio clip defaults to silent (pingErrorClip = null is legal per decision J).
/// Lifetime is owned by SquadManager.DesignatedPoint; this component only mirrors it.
///
/// Visual direction (shared with SquadWheelChatUI, ui-ux-pro-max style domain "hud-sci-fi-fui"):
/// iron/slate plate with a 2 px brass frame, uppercase monospace-style labels, world-anchored and
/// clamped inside the viewport so the plate never leaves the screen at any resolution.
/// </summary>
public class SquadPingMarkerUI : MonoBehaviour
{
    private static SquadPingMarkerUI s_instance;
    private static float s_errorFeedbackUntil;

    public static SquadPingMarkerUI Instance => s_instance;

    private SquadManager manager;
    private Transform ringRoot;
    private MeshRenderer ringRenderer;
    private Material ringMaterial;
    private Text hudLabel;
    private Canvas canvas;
    private Text hudStateLabel;
    private RectTransform hudRoot;
    private Image hudBorder;
    private Image hudFill;

    private int shownVersion = -1;
    private bool visible;
    private AudioSource audioSource;

    // Grimdark palette shared with SquadWheelChatUI (iron body, muted brass accent).
    private static readonly Color PointColor = new Color(0.847f, 0.678f, 0.298f, 1f);
    private static readonly Color RallyColor = new Color(0.427f, 0.647f, 0.404f, 1f);
    private static readonly Color MoveColor = new Color(0.373f, 0.545f, 0.706f, 1f);
    private static readonly Color ErrorColor = new Color(0.741f, 0.267f, 0.227f, 1f);
    private static readonly Color PanelColor = new Color(0.055f, 0.063f, 0.075f, 0.86f);
    private static readonly Color FrameIdle = new Color(0.310f, 0.263f, 0.176f, 0.90f);
    private static readonly Color TextIdle = new Color(0.855f, 0.847f, 0.804f, 0.95f);
    private static readonly Color TimerIdle = new Color(0.620f, 0.647f, 0.686f, 0.90f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_instance = null;
        s_errorFeedbackUntil = 0f;
    }

    private void Awake()
    {
        s_instance = this;
    }

    private void OnDestroy()
    {
        if (s_instance == this) s_instance = null;
        if (ringMaterial != null) Destroy(ringMaterial);
    }

    /// <summary>
    /// FR-02 failure path: null-safe error feedback. Never overwrites a live DesignatedPoint and
    /// never throws when the clip is missing or the UI is absent.
    /// </summary>
    public static void ReportError()
    {
        s_errorFeedbackUntil = Time.time + 0.6f;
        if (s_instance == null) return;

        SquadConfig cfg = SquadConfig.Active;
        if (cfg != null && cfg.pingErrorClip != null && s_instance.audioSource != null)
        {
            s_instance.audioSource.PlayOneShot(cfg.pingErrorClip, Mathf.Clamp01(cfg.pingErrorVolume));
        }
    }

    public static bool ErrorFeedbackActive => Time.time < s_errorFeedbackUntil;

    private void LateUpdate()
    {
        if (manager == null) manager = SquadManager.Instance;

        SquadConfig cfg = SquadConfig.Active;
        float life = Mathf.Max(0f, cfg.pingMarkerLifetime);

        // Decision D: the point expires on its own lifetime; no valid ping may be overwritten.
        if (SquadManager.HasDesignatedPoint && life > 0f && SquadManager.DesignatedAge > life)
        {
            SquadManager.ClearDesignatedPoint();
        }

        if (!SquadManager.HasDesignatedPoint)
        {
            if (visible) HideMarker();
            UpdateHud(0f);
            return;
        }

        if (SquadManager.DesignatedPointVersion != shownVersion || !visible)
        {
            shownVersion = SquadManager.DesignatedPointVersion;
            ShowMarker(SquadManager.DesignatedPoint, SquadManager.DesignatedPointNormal);
        }

        float distance = 0f;
        if (manager != null && manager.PlayerTransform != null)
        {
            distance = Vector3.Distance(manager.PlayerTransform.position, SquadManager.DesignatedPoint);
        }
        UpdateHud(distance);
    }

    private void ShowMarker(Vector3 point, Vector3 normal)
    {
        EnsureVisuals();

        if (ringRoot != null)
        {
            ringRoot.position = point + normal * 0.05f;
            ringRoot.rotation = Quaternion.FromToRotation(Vector3.up, normal);
            ringRoot.gameObject.SetActive(true);
        }
        if (ringRenderer != null)
        {
            ringRenderer.sharedMaterial = ringMaterial;
        }
        visible = true;
    }

    private void HideMarker()
    {
        if (ringRoot != null) ringRoot.gameObject.SetActive(false);
        visible = false;
    }

    private void UpdateHud(float distance)
    {
        if (hudLabel == null) return;

        // The wheel is a modal overlay that dims the whole Game view; the world-anchored ping plate
        // would otherwise be drawn under (or, when clamped, across) the wheel plates. Yield to it.
        if (SquadWheelChatUI.IsOpen)
        {
            if (hudRoot != null) hudRoot.gameObject.SetActive(false);
            return;
        }

        if (!SquadManager.HasDesignatedPoint)
        {
            bool error = Time.time < s_errorFeedbackUntil;
            hudLabel.text = error ? "DIEM KHONG HOP LE" : string.Empty;
            if (hudStateLabel != null) hudStateLabel.text = string.Empty;
            if (hudBorder != null) hudBorder.color = error ? ErrorColor : FrameIdle;
            if (hudLabel != null) hudLabel.color = error ? ErrorColor : TextIdle;
            if (hudRoot != null) hudRoot.gameObject.SetActive(error);
            return;
        }

        if (hudRoot != null) hudRoot.gameObject.SetActive(true);

        string state = "DIEM CHI DINH";
        Color tint = PointColor;
        SquadCommand order = SquadManager.DesignatedOrder;
        if (order == SquadCommand.Rally)
        {
            state = "TAP HOP";
            tint = RallyColor;
        }
        else if (order == SquadCommand.MoveToArea)
        {
            state = "DANG DI CHUYEN TOI";
            tint = MoveColor;
        }
        else if (order == SquadCommand.DefenseSquare)
        {
            state = "THU VUONG";
            tint = RallyColor;
        }

        hudLabel.color = tint;
        if (ringMaterial != null) ringMaterial.color = tint;
        if (hudBorder != null) hudBorder.color = new Color(tint.r, tint.g, tint.b, 0.85f);
        hudLabel.text = state + " " + Mathf.RoundToInt(distance) + "m";
        if (hudStateLabel != null) hudStateLabel.text = Mathf.CeilToInt(SquadManager.DesignatedRemaining) + "s";

        // World-anchored plate follows the marker, clamped to the screen so it never leaves view.
        if (ringRoot != null && Camera.main != null && hudRoot != null)
        {
            Vector3 screen = Camera.main.WorldToScreenPoint(ringRoot.position);
            if (screen.z > 0f)
            {
                float halfW = hudRoot.sizeDelta.x * 0.5f;
                float halfH = hudRoot.sizeDelta.y * 0.5f;
                Vector2 clamped = new Vector2(
                    Mathf.Clamp(screen.x, halfW + 8f, Mathf.Max(halfW + 8f, Screen.width - halfW - 8f)),
                    Mathf.Clamp(screen.y, halfH + 8f, Mathf.Max(halfH + 8f, Screen.height - halfH - 8f)));
                hudRoot.position = clamped;
            }
        }
    }

    private void EnsureVisuals()
    {
        if (ringRoot != null) return;

        if (audioSource == null)
        {
            audioSource = gameObject.GetComponent<AudioSource>();
            if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
        }

        if (ringMaterial == null)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            ringMaterial = new Material(shader != null ? shader : Shader.Find("Standard"));
            ringMaterial.color = PointColor;
        }

        GameObject ringGo = new GameObject("SquadPingRing");
        ringRoot = ringGo.transform;

        // Ring: a flattened cylinder reads as a bright circle on the ground without any custom mesh.
        GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        disc.name = "Disc";
        disc.transform.SetParent(ringRoot, false);
        disc.transform.localScale = new Vector3(1.1f, 0.02f, 1.1f);
        Collider discCollider = disc.GetComponent<Collider>();
        if (discCollider != null) Destroy(discCollider);
        ringRenderer = disc.GetComponent<MeshRenderer>();
        if (ringRenderer != null) ringRenderer.sharedMaterial = ringMaterial;

        // Post: a thin vertical pole so the marker is visible from far away (FR-03).
        GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cube);
        post.name = "Post";
        post.transform.SetParent(ringRoot, false);
        post.transform.localPosition = new Vector3(0f, 1.4f, 0f);
        post.transform.localScale = new Vector3(0.12f, 2.8f, 0.12f);
        Collider postCollider = post.GetComponent<Collider>();
        if (postCollider != null) Destroy(postCollider);
        MeshRenderer postRenderer = post.GetComponent<MeshRenderer>();
        if (postRenderer != null) postRenderer.sharedMaterial = ringMaterial;

        EnsureHud();
        ringGo.SetActive(false);
    }

    private void EnsureHud()
    {
        if (canvas != null) return;

        GameObject canvasGo = new GameObject("SquadPingHudCanvas");
        canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 480;
        CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
        // 1 canvas unit == 1 screen pixel so the clamp math and the plate share one space.
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        scaler.scaleFactor = 1f;

        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        GameObject rootGo = new GameObject("PingPlate");
        rootGo.transform.SetParent(canvasGo.transform, false);
        hudRoot = rootGo.AddComponent<RectTransform>();
        // Top-left corner, out of the wheel's centre band and off the weapon HUD plate that sits
        // bottom-left (measured overlap of the old (140, 90) placement: x[20,260] y[61,119] on top
        // of the weapon panel x[15,272] y[8,210]).
        hudRoot.anchorMin = new Vector2(0f, 1f);
        hudRoot.anchorMax = new Vector2(0f, 1f);
        hudRoot.pivot = new Vector2(0.5f, 0.5f);
        hudRoot.sizeDelta = new Vector2(240f, 58f);
        hudRoot.anchoredPosition = new Vector2(140f, -52f);

        // 2 px brass frame (parent image) + inset iron fill (child) — no sprite assets required.
        hudBorder = rootGo.AddComponent<Image>();
        hudBorder.color = FrameIdle;
        hudBorder.raycastTarget = false;

        GameObject fillGo = new GameObject("PlateFill");
        fillGo.transform.SetParent(rootGo.transform, false);
        RectTransform fillRt = fillGo.AddComponent<RectTransform>();
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = Vector2.one;
        fillRt.offsetMin = new Vector2(2f, 2f);
        fillRt.offsetMax = new Vector2(-2f, -2f);
        hudFill = fillGo.AddComponent<Image>();
        hudFill.color = PanelColor;
        hudFill.raycastTarget = false;

        hudLabel = CreateHudText(fillGo.transform, "PingLabel", font, 18, new Vector2(0f, 6f), new Vector2(240f, 30f));
        hudStateLabel = CreateHudText(fillGo.transform, "PingTimer", font, 13, new Vector2(0f, -16f), new Vector2(240f, 20f));
        hudStateLabel.color = TimerIdle;

        hudRoot.gameObject.SetActive(false);
    }

    private static Text CreateHudText(Transform parent, string name, Font font, int size, Vector2 offset, Vector2 sizeDelta)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = offset;
        rt.sizeDelta = sizeDelta;
        Text t = go.AddComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = TextIdle;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
    }
}
