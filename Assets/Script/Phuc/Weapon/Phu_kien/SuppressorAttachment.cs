using UnityEngine;

public class SuppressorAttachment : WeaponAttachment
{
    [SerializeField] private float recoilMultiplier = 0.85f;
    [SerializeField] private bool suppressMuzzleFlash = true;

    public float RecoilMultiplier => recoilMultiplier;
    public bool SuppressMuzzleFlash => suppressMuzzleFlash;

    public override void Equip()
    {
        gameObject.SetActive(true);
    }

    public override void Unequip()
    {
        gameObject.SetActive(false);
    }
}