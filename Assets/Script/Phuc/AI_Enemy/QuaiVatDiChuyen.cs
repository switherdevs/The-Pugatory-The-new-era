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

    [Header("2. Ho Tro Buoc Len Bac Them (QuaiVatChieuCao)")]
    [Tooltip("Tham chieu QuaiVatChieuCao (de trong se tu tim tren object).")]
    [SerializeField] private QuaiVatChieuCao boChieuCao;

    [Tooltip("Toc do noi suy van toc theo truc Y khi buoc len bac them hop le (met/giay).")]
    [SerializeField] private float tocDoBuocBac = 7.5f;

    [Tooltip("He so van toc ngang khi dang buoc len bac them de giu do muot va tranh giat.")]
    [Range(0.4f, 1f)]
    [SerializeField] private float heSoTocDoTrenBac = 0.85f;

    private Rigidbody khoiVatLy;
    private Vector3 huongDiChuyenMongMuon;
    private Vector3 huongDiChuyenOnDinh;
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
        if (boChieuCao == null)
        {
            boChieuCao = GetComponent<QuaiVatChieuCao>();
        }

        if (khoiVatLy != null)
        {
            khoiVatLy.constraints |= RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        }
    }

    private void OnValidate()
    {
        tocDoXoay = Mathf.Max(0.1f, tocDoXoay);
        doMuonVanToc = Mathf.Max(0.01f, doMuonVanToc);
        tocDoBuocBac = Mathf.Max(0.5f, tocDoBuocBac);
    }

    private void FixedUpdate()
    {
        if (khoiVatLy == null || khoiVatLy.isKinematic) return;

        if (heThongMau != null && heThongMau.DaChet)
        {
            huongDiChuyenMongMuon = Vector3.zero;
            huongDiChuyenOnDinh = Vector3.zero;
            tocDoHienTai = 0f;
            khoiVatLy.linearVelocity = new Vector3(0f, khoiVatLy.linearVelocity.y, 0f);
            enabled = false;
            return;
        }

        Vector3 huongPhang = new Vector3(huongDiChuyenMongMuon.x, 0f, huongDiChuyenMongMuon.z);
        float tocDoThucTe = tocDoHienTai;
        float vanTocY = khoiVatLy.linearVelocity.y;

        if (huongPhang.sqrMagnitude > 0.0001f)
        {
            huongPhang.Normalize();
            huongDiChuyenOnDinh = huongDiChuyenOnDinh.sqrMagnitude > 0.001f
                ? Vector3.Slerp(huongDiChuyenOnDinh, huongPhang, Mathf.Clamp01(tocDoXoay * 1.5f * Time.fixedDeltaTime)).normalized
                : huongPhang;

            if (boChieuCao != null && tocDoThucTe > 0.01f)
            {
                if (boChieuCao.KiemTraCoTheBuocLenBacThem(huongPhang, out Vector3 diemMatBac, out _))
                {
                    float chenhCao = diemMatBac.y - boChieuCao.FootPoint.y;
                    if (chenhCao > 0.02f && chenhCao <= boChieuCao.ChieuCaoBuocLenToiDa)
                    {
                        float vanTocNangCanThiet = Mathf.Clamp(chenhCao / Mathf.Max(0.04f, Time.fixedDeltaTime * 3.5f), 0.5f, tocDoBuocBac);
                        vanTocY = Mathf.Max(vanTocY, vanTocNangCanThiet);
                        tocDoThucTe *= heSoTocDoTrenBac;
                    }
                }
            }
        }
        else
        {
            huongPhang = Vector3.zero;
            tocDoThucTe = 0f;
            tocDoHienTai = 0f;
        }

        Vector3 vanTocMucTieu = huongPhang * tocDoThucTe;
        Vector3 vanTocMoi = Vector3.SmoothDamp(
            new Vector3(khoiVatLy.linearVelocity.x, 0f, khoiVatLy.linearVelocity.z),
            vanTocMucTieu,
            ref vanTocHienTaiSmooth,
            Mathf.Max(0.01f, doMuonVanToc)
        );

        khoiVatLy.linearVelocity = new Vector3(vanTocMoi.x, vanTocY, vanTocMoi.z);

        if (huongDiChuyenOnDinh.sqrMagnitude > 0.001f && tocDoThucTe > 0.01f)
        {
            Quaternion gocMucTieu = Quaternion.LookRotation(huongDiChuyenOnDinh, Vector3.up);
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