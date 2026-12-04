using UnityEngine;

public class ScopeAttachment : WeaponAttachment
{
    [SerializeField] private float zoomFovMultiplier = 0.65f;

    public float ZoomFovMultiplier => zoomFovMultiplier;

    public override void Equip()
    {
        gameObject.SetActive(true);
    }

    public override void Unequip()
    {
        gameObject.SetActive(false);
    }
}