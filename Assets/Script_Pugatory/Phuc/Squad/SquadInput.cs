using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Owns the X key: Tap X toggles gaze selection of teammates, Hold X opens the radial Wheel Chat.
/// Fully suppressed while AttachmentMenuGate is open.
/// </summary>
public class SquadInput : MonoBehaviour
{
    private float holdThreshold = 0.3f;
    private float gazeRange = 30f;
    private float holdTimer;
    private bool holding;
    private bool wheelOpened;

    private void Awake()
    {
        SquadConfig cfg = SquadConfig.Active;
        holdThreshold = Mathf.Max(0f, cfg.holdThreshold);
        gazeRange = Mathf.Max(0f, cfg.gazeRange);
    }

    private void OnEnable()
    {
        SquadManager.SetSquadOwnsX(true);
    }

    private void OnDisable()
    {
        SquadManager.SetSquadOwnsX(false);
        CancelHold();
    }

    private void CancelHold()
    {
        holding = false;
        wheelOpened = false;
        holdTimer = 0f;
    }

    private void Update()
    {
        if (Keyboard.current == null) return;

        bool gateBlocked = AttachmentMenuGate.IsOpen;

        if (SquadWheelChatUI.IsOpen)
        {
            // Wheel Chat UI drives its own confirm/cancel; X release closes it.
            if (Keyboard.current.xKey.wasReleasedThisFrame)
            {
                SquadWheelChatUI.Instance?.ConfirmAndClose();
                CancelHold();
            }
            return;
        }

        if (gateBlocked)
        {
            CancelHold();
            return;
        }

        var xKey = Keyboard.current.xKey;

        if (xKey.wasPressedThisFrame)
        {
            holding = true;
            wheelOpened = false;
            holdTimer = 0f;
        }

        if (holding && xKey.isPressed)
        {
            holdTimer += Time.deltaTime;
            if (!wheelOpened && holdTimer >= holdThreshold)
            {
                SquadWheelChatUI.Instance?.Open();
                wheelOpened = SquadWheelChatUI.IsOpen;
            }
        }

        if (holding && xKey.wasReleasedThisFrame)
        {
            if (!wheelOpened && !SquadWheelChatUI.IsOpen)
            {
                ToggleGazeSelection();
            }
            CancelHold();
        }
    }

    private void ToggleGazeSelection()
    {
        if (SquadManager.Instance == null) return;
        Camera cam = Camera.main;
        if (cam == null) return;

        int allyLayer = LayerMask.NameToLayer("Ally");
        if (allyLayer < 0) return;

        Ray ray = new Ray(cam.transform.position, cam.transform.forward);
        if (Physics.Raycast(ray, out RaycastHit hit, gazeRange, 1 << allyLayer, QueryTriggerInteraction.Ignore))
        {
            SquadTeammate mate = hit.collider.GetComponentInParent<SquadTeammate>();
            if (mate != null)
            {
                SquadManager.Instance.ToggleSelect(mate);
            }
        }
    }
}
