using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// Owns the X key: Tap X toggles gaze selection of teammates, Double-Tap X (release -> press
/// within doubleTapXWindow) fires a raycast ping that designates a point, Hold X opens the radial
/// Wheel Chat. Fully suppressed while AttachmentMenuGate is open.
///
/// Phase 3 timing (locked): release -> press &lt;= doubleTapXWindow = ping; hold &gt;= holdThreshold
/// = Wheel. A single tap is ambiguous until the window expires, so ToggleGazeSelection is deferred
/// to the end of the window and never double-fires with a ping.
/// </summary>
public class SquadInput : MonoBehaviour
{
    private float holdThreshold = 0.3f;
    private float gazeRange = 30f;
    private float holdTimer;
    private bool holding;
    private bool wheelOpened;

    // ---- Phase 3: Double-X ----
    private float pressStartTime;
    private bool doubleTapArmed;
    private bool pendingGazeTap;
    private float pendingGazeReleaseTime;

    // Ping surface mask: Default(0) | Ground(7) | Wall(15). No TagManager edits.
    private const int PingMask = (1 << 0) | (1 << 7) | (1 << 15);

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
        pendingGazeTap = false;
        doubleTapArmed = false;
    }

    private void CancelHold()
    {
        holding = false;
        wheelOpened = false;
        holdTimer = 0f;
    }

    private float DoubleTapWindow => Mathf.Max(0.05f, SquadConfig.Active.doubleTapXWindow);

    private void Update()
    {
        if (Keyboard.current == null) return;

        bool gateBlocked = AttachmentMenuGate.IsOpen;

        if (SquadWheelChatUI.IsOpen)
        {
            // Wheel Chat UI drives its own confirm/cancel; X release closes it.
            pendingGazeTap = false;
            doubleTapArmed = false;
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
            pendingGazeTap = false;
            doubleTapArmed = false;
            return;
        }

        // Deferred single tap: only toggle gaze once the Double-X window has fully expired.
        if (pendingGazeTap && Time.time - pendingGazeReleaseTime > DoubleTapWindow)
        {
            pendingGazeTap = false;
            ToggleGazeSelection();
        }

        var xKey = Keyboard.current.xKey;

        if (xKey.wasPressedThisFrame)
        {
            holding = true;
            wheelOpened = false;
            holdTimer = 0f;
            pressStartTime = Time.time;

            // release -> press within the window = second tap of a Double-X.
            if (pendingGazeTap && Time.time - pendingGazeReleaseTime <= DoubleTapWindow)
            {
                pendingGazeTap = false;
                doubleTapArmed = true;
            }
            else
            {
                doubleTapArmed = false;
            }
        }

        if (holding && xKey.isPressed)
        {
            holdTimer += Time.deltaTime;
            if (!wheelOpened && holdTimer >= holdThreshold)
            {
                // A long hold is a Wheel request, never a ping.
                doubleTapArmed = false;
                pendingGazeTap = false;
                SquadWheelChatUI.Instance?.Open();
                wheelOpened = SquadWheelChatUI.IsOpen;
            }
        }

        if (holding && xKey.wasReleasedThisFrame)
        {
            if (!wheelOpened && !SquadWheelChatUI.IsOpen)
            {
                if (doubleTapArmed)
                {
                    doubleTapArmed = false;
                    pendingGazeTap = false;
                    TryDoubleXPing();
                }
                else if (Time.time - pressStartTime <= DoubleTapWindow)
                {
                    // First tap: hold the gaze toggle until the window expires.
                    pendingGazeTap = true;
                    pendingGazeReleaseTime = Time.time;
                }
                else
                {
                    ToggleGazeSelection();
                }
            }
            CancelHold();
        }
    }

    /// <summary>
    /// FR-02: raycast from the camera centre onto Default|Ground|Wall within pingMaxDistance, then
    /// require the hit to sit on walkable NavMesh. Anything else is an invalid ping: null-safe
    /// error feedback and the previous DesignatedPoint is NOT overwritten.
    /// </summary>
    private void TryDoubleXPing()
    {
        SquadConfig cfg = SquadConfig.Active;
        float maxDist = Mathf.Max(1f, cfg.pingMaxDistance);
        float navRadius = Mathf.Max(0.25f, cfg.pingNavSampleRadius);

        Camera cam = Camera.main;
        if (cam == null)
        {
            SquadPingMarkerUI.ReportError();
            return;
        }

        Ray ray = new Ray(cam.transform.position, cam.transform.forward);
        if (!Physics.Raycast(ray, out RaycastHit hit, maxDist, PingMask, QueryTriggerInteraction.Ignore))
        {
            SquadPingMarkerUI.ReportError();
            return;
        }

        if (!NavMesh.SamplePosition(hit.point, out NavMeshHit navHit, navRadius, NavMesh.AllAreas))
        {
            SquadPingMarkerUI.ReportError();
            return;
        }

        SquadManager.SetDesignatedPoint(navHit.position, hit.normal);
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
