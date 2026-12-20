// Partition: A  |  Owner: cb-coder-1  |  Ticket: BUILD-MIL-001
// Shortcut: CharacterController forward knockback is applied over several frames via controller.Move;
// full rigid-body knockback needs a Rigidbody or a dedicated motor hook. Upgrade path: expose an IMotorHook.
// Upgrade path: add audio/VFX slots and a trap "armed" state when visual feedback is requested.
using UnityEngine;

namespace AiWork.PartitionA.Traps
{
    /// <summary>
    /// Launch trap: detects the player entering its trigger zone and launches the player upward
    /// (plus optional forward knockback). Works with Rigidbody and CharacterController/IronStormMovement
    /// without breaking existing player movement. Enforces a cooldown. Draws scene Gizmos.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public sealed class LaunchTrap : MonoBehaviour
    {
        [Header("Impulse")]
        [Tooltip("Upward launch speed applied to the player.")]
        [SerializeField] private float upwardForce = 22f;
        [Tooltip("Forward knockback speed applied to the player (0 = pure vertical launch).")]
        [SerializeField] private float forwardForce = 6f;
        [Tooltip("Seconds before the trap can launch again.")]
        [SerializeField] private float cooldownSeconds = 2f;
        [Tooltip("Tag used to identify the player.")]
        [SerializeField] private string playerTag = "Player";
        [Tooltip("Draw trap bounds and launch direction in the Scene view.")]
        [SerializeField] private bool showGizmos = true;

        [Header("Visual")]
        [SerializeField] private Color gizmoColor = Color.yellow;

        private float _nextTime;
        private Collider _trigger;
        private CharacterController _playerCC;
        private Vector3 _pendingImpulse;
        private float _impulseSecondsLeft;

        private void Awake()
        {
            _trigger = GetComponent<Collider>();
            if (_trigger == null) _trigger = gameObject.AddComponent<BoxCollider>();
            _trigger.isTrigger = true;

            if (string.IsNullOrWhiteSpace(playerTag)) playerTag = "Player";
            if (upwardForce <= 0f) upwardForce = 5f;
            if (cooldownSeconds < 0f) cooldownSeconds = 0f;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!other.CompareTag(playerTag)) return;
            if (Time.time < _nextTime) return;
            _nextTime = Time.time + cooldownSeconds;

            Vector3 dir = transform.forward * forwardForce + Vector3.up * upwardForce;

            var rb = other.GetComponent<Rigidbody>();
            if (rb != null && !rb.isKinematic)
            {
                rb.AddForce(dir, ForceMode.Impulse);
                _playerCC = null;
                return;
            }

            var cc = other.GetComponent<CharacterController>();
            if (cc != null && cc.enabled)
            {
                // Vertical impulse through the existing motor API (does not fight IronStormMovement).
                var motor = other.GetComponent<IronStormMovement>();
                motor?.SetVerticalVelocity(upwardForce);
                // Forward knockback applied over several frames so CharacterController actually moves.
                _playerCC = cc;
                _pendingImpulse = transform.forward * forwardForce * 8f;
                _impulseSecondsLeft = 0.35f;
                return;
            }

            // Last-resort, non-physical nudge. Safe fallback, never the primary path.
            other.transform.position += dir * Time.deltaTime;
            _playerCC = null;
        }

        private void Update()
        {
            if (_playerCC == null || _impulseSecondsLeft <= 0f || !_playerCC.enabled) return;
            _impulseSecondsLeft -= Time.deltaTime;
            if (_impulseSecondsLeft <= 0f)
            {
                _playerCC = null;
                return;
            }
            _playerCC.Move(_pendingImpulse * Time.deltaTime);
        }

        private void OnDrawGizmosSelected()
        {
            if (!showGizmos) return;
            Gizmos.color = gizmoColor;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireSphere(Vector3.zero, 1.4f);
            Gizmos.color = new Color(gizmoColor.r, gizmoColor.g, gizmoColor.b, 0.35f);
            Gizmos.DrawLine(Vector3.zero, Vector3.forward * forwardForce * 0.08f + Vector3.up * upwardForce * 0.08f);
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
