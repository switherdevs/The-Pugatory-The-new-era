using UnityEngine;

/// <summary>
/// Simple straight-line projectile for ranged enemies. Requires a Collider (isTrigger = true)
/// and a Rigidbody (isKinematic = true, useGravity = false) on the prefab so trigger events
/// fire reliably against static level/player colliders.
/// </summary>
[DisallowMultipleComponent]
public class EnemyProjectile : MonoBehaviour
{
    [SerializeField] private float lifeTime = 5f;

    private Vector3 velocity;
    private float damage;
    private float timer;

    public void Launch(Vector3 direction, float speed, float damageAmount)
    {
        velocity = direction.normalized * speed;
        damage = damageAmount;
    }

    public void Launch(object[] args)
    {
        if (args == null || args.Length < 3)
        {
            return;
        }

        if (args[0] is Vector3 dir && args[1] is float speed && args[2] is float dmg)
        {
            Launch(dir, speed, dmg);
        }
    }

    private void Update()
    {
        transform.position += velocity * Time.deltaTime;

        timer += Time.deltaTime;
        if (timer >= lifeTime)
        {
            Destroy(gameObject);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        other.SendMessage("TakeDamage", damage, SendMessageOptions.DontRequireReceiver);
        Destroy(gameObject);
    }
}