using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class QuaiVatDiChuyen : MonoBehaviour
{
    [Header("1. Thiet Lap Vat Ly Di Chuyen")]
    [Tooltip("Toc do xoay mat cua quai vat (do/giay).")]
    [SerializeField] private float tocDoXoay = 10f;

    [Tooltip("Thoi gian muot khi thay doi van toc (giay).")]
    [SerializeField] private float doMuonVanToc = 0.08f;

    [Tooltip("Tham chieu HealthSystem cua quai (de trong se tu tim tren object).")]
    [SerializeField] private HealthSystem heThongMau;

    private Rigidbody khoiVatLy;
    private Vector3 huongDiChuyenMongMuon;
    private float tocDoHienTai;
    private Vector3 vanTocHienTaiSmooth;

    public Vector3 HuongDiChuyenHienTai => huongDiChuyenMongMuon;

    private void Awake()
    {
        khoiVatLy = GetComponent<Rigidbody>();
        if (heThongMau == null)
        {
            heThongMau = GetComponent<HealthSystem>();
        }

        if (khoiVatLy != null)
        {
            khoiVatLy.constraints |= RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        }
    }

    private void FixedUpdate()
    {
        if (khoiVatLy == null || khoiVatLy.isKinematic) return;

        if (heThongMau != null && heThongMau.DaChet)
        {
            huongDiChuyenMongMuon = Vector3.zero;
            tocDoHienTai = 0f;
            khoiVatLy.linearVelocity = new Vector3(0f, khoiVatLy.linearVelocity.y, 0f);
            enabled = false;
            return;
        }

        Vector3 huongPhang = new Vector3(huongDiChuyenMongMuon.x, 0f, huongDiChuyenMongMuon.z);
        if (huongPhang.sqrMagnitude > 0.0001f)
        {
            huongPhang.Normalize();
        }
        else
        {
            huongPhang = Vector3.zero;
            tocDoHienTai = 0f;
        }

        Vector3 vanTocMucTieu = huongPhang * tocDoHienTai;
        Vector3 vanTocMoi = Vector3.SmoothDamp(
            new Vector3(khoiVatLy.linearVelocity.x, 0f, khoiVatLy.linearVelocity.z),
            vanTocMucTieu,
            ref vanTocHienTaiSmooth,
            Mathf.Max(0.01f, doMuonVanToc)
        );

        khoiVatLy.linearVelocity = new Vector3(vanTocMoi.x, khoiVatLy.linearVelocity.y, vanTocMoi.z);

        if (huongPhang.sqrMagnitude > 0.001f)
        {
            Quaternion gocMucTieu = Quaternion.LookRotation(huongPhang, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, gocMucTieu, Mathf.Clamp01(tocDoXoay * Time.fixedDeltaTime));
        }
    }

    public void DatDiChuyen(Vector3 huong, float tocDo)
    {
        if (heThongMau != null && heThongMau.DaChet) return;

        huongDiChuyenMongMuon = new Vector3(huong.x, 0f, huong.z);
        if (huongDiChuyenMongMuon.sqrMagnitude > 0.0001f)
        {
            huongDiChuyenMongMuon.Normalize();
        }
        else
        {
            huongDiChuyenMongMuon = Vector3.zero;
        }

        tocDoHienTai = Mathf.Max(0f, tocDo);
    }

    public void DungDiChuyen()
    {
        huongDiChuyenMongMuon = Vector3.zero;
        tocDoHienTai = 0f;
    }

    public void XoayVeHuong(Vector3 diemMucTieu)
    {
        if (heThongMau != null && heThongMau.DaChet) return;

        Vector3 huongNhin = diemMucTieu - transform.position;
        huongNhin.y = 0f;
        if (huongNhin.sqrMagnitude <= 0.0001f) return;

        Quaternion gocMucTieu = Quaternion.LookRotation(huongNhin.normalized, Vector3.up);
        transform.rotation = Quaternion.Slerp(transform.rotation, gocMucTieu, Mathf.Clamp01(tocDoXoay * Time.deltaTime));
    }
}