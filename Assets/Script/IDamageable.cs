using UnityEngine;

/// <summary>
/// Implement this on anything that can receive damage from enemies (typically the Player).
/// Decouples enemy attack scripts from any specific health/HP implementation.
/// </summary>
public interface IDamageable
{
    void TakeDamage(float amount, Vector3 hitPoint);
}
