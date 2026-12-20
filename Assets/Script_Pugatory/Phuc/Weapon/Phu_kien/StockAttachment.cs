using UnityEngine;

public class StockAttachment : WeaponAttachment
{
    [SerializeField] private float stabilityBonus = 0.2f;

    public float StabilityBonus => stabilityBonus;

    public override void Equip()
    {
        gameObject.SetActive(true);
    }

    public override void Unequip()
    {
        gameObject.SetActive(false);
    }
}