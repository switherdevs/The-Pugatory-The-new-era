using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(Rigidbody))]
public class QuaiVatDiChuyen : MonoBehaviour
{
    [Header("1. Thiet Lap Vat Ly Di Chuyen")]
    [SerializeField] private float tocDoXoay = 12f;
    [SerializeField] private float doMuonVanToc = 0.05f;
    [SerializeField] private HealthSystem heThongMau;

    [Header("2. Ho Tro Buoc Len Bac & Xuong Cho Thap (QuaiVatChieuCao)")]
    [SerializeField] private QuaiVatChieuCao boChieuCao;
    [SerializeField] private float tocDoBuocBac = 10.5f;
    [SerializeField] private float lucDayNheLenCauThang = 14f;
    [Range(0.4f, 1f)]
    [SerializeField] private float heSoTocDoTrenBac = 0.95f;
    [SerializeField] private float tocDoXuongChoThap = 8.0f;

    private Rigidbody khoiVatLy;
    private NavMeshAgent agent;
    private Vector3 huongDiChuyenMongMuon;
    private Vector3 huongDiChuyenOnDinh;
    private float tocDoHienTai;
    private bool dangChoPhepXuongThap;
    private Vector3 vanTocHienTaiSmooth;
    private bool daXoayThuCongTrongFrame = false;

    public Vector3 HuongDiChuyenHienTai => huongDiChuyenMongMuon;

    private void Awake()
    {
        khoiVatLy = GetComponent<Rigidbody>();
        agent = GetComponent<NavMeshAgent>();
        if (heThongMau == null) heThongMau = GetComponent<HealthSystem>();
        if (boChieuCao == null) boChieuCao = GetComponent<QuaiVatChieuCao>();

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
        lucDayNheLenCauThang = Mathf.Max(0.5f, lucDayNheLenCauThang);
        tocDoXuongChoThap = Mathf.Max(0.5f, tocDoXuongChoThap);
    }

    private void LateUpdate()
    {
        daXoayThuCongTrongFrame = false;
    }

    private void FixedUpdate()
    {
        if (khoiVatLy == null || khoiVatLy.isKinematic) return;

        if (heThongMau != null && heThongMau.DaChet)
        {
            huongDiChuyenMongMuon = Vector3.zero;
            huongDiChuyenOnDinh = Vector3.zero;
            tocDoHienTai = 0f;
            dangChoPhepXuongThap = false;
            vanTocHienTaiSmooth = Vector3.zero;
            khoiVatLy.linearVelocity = new Vector3(0f, khoiVatLy.linearVelocity.y, 0f);
            enabled = false;
            return;
        }

        Vector3 huongPhang = new Vector3(huongDiChuyenMongMuon.x, 0f, huongDiChuyenMongMuon.z);
        float tocDoThucTe = tocDoHienTai;
        float vanTocY = khoiVatLy.linearVelocity.y;
        float thoiGianMuon = Mathf.Max(0.01f, doMuonVanToc);
        bool dangBuocLenBac = false;

        if (huongPhang.sqrMagnitude > 0.0001f)
        {
            huongPhang.Normalize();
            float doLechHuong = huongDiChuyenOnDinh.sqrMagnitude > 0.001f
                ? Vector3.Angle(huongDiChuyenOnDinh, huongPhang)
                : 0f;
            float heSoXoayHuong = doLechHuong > 75f ? 2.4f : 1.4f;

            huongDiChuyenOnDinh = huongDiChuyenOnDinh.sqrMagnitude > 0.001f
                ? Vector3.Slerp(huongDiChuyenOnDinh, huongPhang, Mathf.Clamp01(tocDoXoay * heSoXoayHuong * Time.fixedDeltaTime)).normalized
                : huongPhang;

            if (doLechHuong > 75f)
            {
                thoiGianMuon = Mathf.Min(thoiGianMuon, 0.035f);
            }

            if (boChieuCao != null && tocDoThucTe > 0.01f)
            {
                if (Mathf.Abs(vanTocY) <= 5.0f && boChieuCao.KiemTraCoTheBuocLenBacThem(huongPhang, out Vector3 diemMatBac, out _))
                {
                    float chenhCao = (diemMatBac.y + 0.03f) - boChieuCao.FootPoint.y;
                    if (chenhCao > 0.015f && chenhCao <= boChieuCao.ChieuCaoBuocLenToiDa + 0.05f)
                    {
                        float lucDayNhe = Mathf.Clamp(chenhCao * 28f, 3.5f, lucDayNheLenCauThang);
                        khoiVatLy.AddForce(Vector3.up * lucDayNhe, ForceMode.Acceleration);

                        float vanTocNangCanThiet = Mathf.Clamp(chenhCao / Mathf.Max(0.02f, Time.fixedDeltaTime * 2.2f), 1.2f, tocDoBuocBac);
                        vanTocY = Mathf.Max(vanTocY, vanTocNangCanThiet);
                        tocDoThucTe *= heSoTocDoTrenBac;
                        thoiGianMuon = Mathf.Min(thoiGianMuon, 0.02f);
                        dangBuocLenBac = true;
                    }
                }
                else if (boChieuCao.KiemTraCoTheXuongChoThapHon(huongPhang, out Vector3 diemDatThap, out _))
                {
                    float doSauBacXuong = boChieuCao.FootPoint.y - diemDatThap.y;
                    if (dangChoPhepXuongThap || (doSauBacXuong > 0.04f && doSauBacXuong <= 0.85f))
                    {
                        float vanTocHaCanThiet = -Mathf.Clamp(doSauBacXuong * 9f, 1.8f, tocDoXuongChoThap);
                        if (vanTocY > vanTocHaCanThiet)
                        {
                            vanTocY = Mathf.MoveTowards(vanTocY, vanTocHaCanThiet, tocDoXuongChoThap * 7f * Time.fixedDeltaTime);
                        }
                    }
                }
            }
        }
        else
        {
            huongPhang = Vector3.zero;
            tocDoThucTe = 0f;
            tocDoHienTai = 0f;
            dangChoPhepXuongThap = false;
            thoiGianMuon = Mathf.Min(thoiGianMuon, 0.035f);
        }

        Vector3 vanTocMucTieu = huongPhang * tocDoThucTe;
        Vector3 vanTocNgangHienTai = new Vector3(khoiVatLy.linearVelocity.x, 0f, khoiVatLy.linearVelocity.z);
        Vector3 vanTocMoi = dangBuocLenBac
            ? Vector3.MoveTowards(vanTocNgangHienTai, vanTocMucTieu, Mathf.Max(tocDoThucTe * 10f, 35f) * Time.fixedDeltaTime)
            : Vector3.SmoothDamp(vanTocNgangHienTai, vanTocMucTieu, ref vanTocHienTaiSmooth, thoiGianMuon);

        if (huongPhang.sqrMagnitude <= 0.0001f && vanTocMoi.sqrMagnitude <= 0.0025f)
        {
            vanTocMoi = Vector3.zero;
            vanTocHienTaiSmooth = Vector3.zero;
        }

        khoiVatLy.linearVelocity = new Vector3(vanTocMoi.x, vanTocY, vanTocMoi.z);

        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.nextPosition = transform.position;
        }

        if (!daXoayThuCongTrongFrame && huongDiChuyenOnDinh.sqrMagnitude > 0.001f && tocDoThucTe > 0.01f)
        {
            Quaternion gocMucTieu = Quaternion.LookRotation(huongDiChuyenOnDinh, Vector3.up);
            khoiVatLy.MoveRotation(Quaternion.Slerp(khoiVatLy.rotation, gocMucTieu, Mathf.Clamp01(tocDoXoay * Time.fixedDeltaTime)));
        }
    }

    public void DatDiChuyen(Vector3 huong, float tocDo, bool choPhepXuongThap = false)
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
        dangChoPhepXuongThap = choPhepXuongThap;
    }

    public void DungDiChuyen()
    {
        huongDiChuyenMongMuon = Vector3.zero;
        tocDoHienTai = 0f;
        dangChoPhepXuongThap = false;
        vanTocHienTaiSmooth = Vector3.zero;
        if (khoiVatLy != null && !khoiVatLy.isKinematic)
        {
            khoiVatLy.linearVelocity = new Vector3(0f, khoiVatLy.linearVelocity.y, 0f);
        }
    }

    public void XoayVeHuong(Vector3 diemMucTieu)
    {
        if (heThongMau != null && heThongMau.DaChet) return;

        Vector3 huongNhin = diemMucTieu - transform.position;
        huongNhin.y = 0f;
        if (huongNhin.sqrMagnitude <= 0.0001f) return;

        daXoayThuCongTrongFrame = true;
        huongDiChuyenOnDinh = huongNhin.normalized;
        Quaternion gocMucTieu = Quaternion.LookRotation(huongDiChuyenOnDinh, Vector3.up);
        transform.rotation = Quaternion.Slerp(transform.rotation, gocMucTieu, Mathf.Clamp01(tocDoXoay * Time.deltaTime));
    }
}