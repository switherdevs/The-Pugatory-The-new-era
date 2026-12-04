using UnityEngine;

public class ExtendedMagAttachment : WeaponAttachment
{
    [SerializeField] private int bonusAmmoCapacity = 10;

    public int BonusAmmoCapacity => bonusAmmoCapacity;

    public override void Equip()
    {
        gameObject.SetActive(true);
    }

    public override void Unequip()
    {
        gameObject.SetActive(false);
    }
}