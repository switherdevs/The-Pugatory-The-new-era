using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class QuaiVatTanCong : MonoBehaviour
{
    public enum KieuTanCong
    {
        CanChien,
        TamXa,
        CaHai
    }

    public enum CheDoChonFirePoint
    {
        Sequential,
        Random,
        Simultaneous,
        BurstGroups
    }

    [Header("1. Kieu Tan Cong & Thong So Chung")]
    [Tooltip("Chon kieu tan cong cua quai vat.")]
    [SerializeField] private KieuTanCong kieuTanCong = KieuTanCong.CanChien;

    [Tooltip("Sat thuong gay ra moi lan tan cong.")]
    [SerializeField] private float satThuong = 15f;

    [Tooltip("Thoi gian cho giua cac lan tan cong (giay).")]
    [SerializeField] private float thoiGianHoiChieu = 1.5f;

    [Tooltip("Tham chieu HealthSystem cua quai (de trong se tu tim tren object).")]
    [SerializeField] private HealthSystem heThongMauCuaQuai;

    [Tooltip("Tham chieu QuaiVatChieuCao cua quai (de trong se tu tim tren object).")]
    [SerializeField] private QuaiVatChieuCao boChieuCao;

    [Header("2. Fire Points & Che Do Khai Hoa (Can Chien & Tam Xa)")]
    [Tooltip("Danh sach cac Fire Point cho don danh can chien hoac projectile.")]
    [SerializeField] private Transform[] firePoints;

    [Tooltip("Che do khai hoa: Sequential (lan luot), Random (ngau nhien), Simultaneous (cung luc), BurstGroups (theo nhom).")]
    [SerializeField] private CheDoChonFirePoint cheDoChonFirePoint = CheDoChonFirePoint.Sequential;

    [Tooltip("Khoang thoi gian giua cac lan ban lien tiep trong che do Sequential (giay).")]
    [SerializeField] private float khoangCachGiuaCacLanBanSequential = 0.15f;

    [Tooltip("So luong Fire Point trong moi nhom khai hoa cho che do BurstGroups.")]
    [Min(1)]
    [SerializeField] private int soFirePointMoiNhomBurst = 2;

    [Tooltip("Thoi gian nghi giua cac nhom khai hoa trong che do BurstGroups (giay).")]
    [SerializeField] private float thoiGianNghiGiuaCacNhomBurst = 0.25f;

    [Header("3. Thiet Lap Can Chien (Melee) & Vung Tranh Nguoi Choi")]
    [Tooltip("Tam danh can chien (met).")]
    [SerializeField] private float tamDanhCanChien = 2.2f;

    [Tooltip("Vung tranh nguoi choi cho quai can chien: khi vao trong pham vi nay, quai dung lai de tan cong thay vi ui vao nguoi choi.")]
    [SerializeField] private float vungTranhNguoiChoiCanChien = 2.0f;

    [Tooltip("Khong cho phep quai can chien tiep tuc lao/ui vao muc tieu khi da o trong vung tranh/tam danh.")]
    [SerializeField] private bool dungYenKhiTrongVungTranhCanChien = true;

    [Header("4. Thiet Lap Tam Xa (Ranged) & Giu Khoang Cach")]
    [Tooltip("Tam ban tam xa (met).")]
    [SerializeField] private float tamDanhTamXa = 12f;

    [Tooltip("Khoang cach ly tuong giua quai va muc tieu khi chien dau tam xa (Preferred Combat Distance).")]
    [SerializeField] private float preferredCombatDistance = 8.0f;

    [Tooltip("Khoang cach toi thieu can duy tri de tranh bi nguoi choi ap sat (Minimum Safe Distance).")]
    [SerializeField] private float minimumSafeDistance = 4.5f;

    [Tooltip("Vung dem tre (Distance Buffer / Hysteresis) de tranh doi vi tri lien tuc khi nguoi choi nhich nhe.")]
    [SerializeField] private float distanceBuffer = 1.0f;

    [Tooltip("Prefab vien dan co gan DamageDealer.")]
    [SerializeField] private DamageDealer prefabDan;

    [Tooltip("Diem sinh dan (de trong se chon tu Fire Points hoac vi tri quai + do lech).")]
    [SerializeField] private Transform diemBanDan;

    [Tooltip("Do lech vi tri sinh dan neu khong gan Diem Ban Dan hay Fire Point.")]
    [SerializeField] private Vector3 doLechDiemBan = new Vector3(0f, 1.2f, 0.8f);

    [Tooltip("Toc do bay cua vien dan (met/giay).")]
    [SerializeField] private float tocDoDan = 22f;

    [Tooltip("LayerMask tuong/vat can chan duong ban (uu tien dung mask nay; neu = 0 se dung mask tu boTimDuong).")]
    [SerializeField] private LayerMask lopMaskTuongChanBan = 0;

    [Tooltip("Do cao diem ngam tinh tu chan muc tieu (met).")]
    [SerializeField] private float doCaoDiemNgam = 1f;

    [Header("5. Hien Thi Tam Danh Trong Scene")]
    [Tooltip("Bat/tat hien thi tam danh can chien / tam xa va diem ban dan trong Scene view.")]
    [SerializeField] private bool hienThiTamDanhTrongScene = true;

    private static readonly RaycastHit[] RaycastBanBuffer = new RaycastHit[16];

    private float thoiDiemCoTheTanCongTiepTheo = 0f;
    private int chiSoFirePointHienTai = 0;
    private int dieuHuongGiuKhoangCachHienTai = 0;
    private Vector3 diemMucTieuKhoangCachDaChot = Vector3.zero;
    private bool coDiemMucTieuKhoangCachDaChot = false;
    private Coroutine coroutineKhaiHoaDangChay;
    private bool dangKhaiHoa = false;
    private Collider[] cacColliderCuaQuai;

    public KieuTanCong LoaiTanCong => kieuTanCong;
    public float TamDanhCanChien => tamDanhCanChien;
    public float TamDanhTamXa => tamDanhTamXa;

    public float TamTanCongLonNhat
    {
        get
        {
            switch (kieuTanCong)
            {
                case KieuTanCong.CanChien:
                    return tamDanhCanChien;
                case KieuTanCong.TamXa:
                    return tamDanhTamXa;
                case KieuTanCong.CaHai:
                    return Mathf.Max(tamDanhCanChien, tamDanhTamXa);
                default:
                    return tamDanhCanChien;
            }
        }
    }

    public float PreferredCombatDistance => preferredCombatDistance;
    public float MinimumSafeDistance => minimumSafeDistance;
    public float DistanceBuffer => distanceBuffer;
    public float VungTranhNguoiChoiCanChien => Mathf.Max(0.1f, vungTranhNguoiChoiCanChien);

    private void Awake()
    {
        if (heThongMauCuaQuai == null)
        {
            heThongMauCuaQuai = GetComponent<HealthSystem>();
        }
        if (boChieuCao == null)
        {
            boChieuCao = GetComponent<QuaiVatChieuCao>();
        }
        cacColliderCuaQuai = GetComponentsInChildren<Collider>(true);
    }

    private void OnDisable()
    {
        DungKhaiHoaAnToan();
    }

    private void OnValidate()
    {
        satThuong = Mathf.Max(0f, satThuong);
        thoiGianHoiChieu = Mathf.Max(0.05f, thoiGianHoiChieu);
        khoangCachGiuaCacLanBanSequential = Mathf.Max(0f, khoangCachGiuaCacLanBanSequential);
        soFirePointMoiNhomBurst = Mathf.Max(1, soFirePointMoiNhomBurst);
        thoiGianNghiGiuaCacNhomBurst = Mathf.Max(0f, thoiGianNghiGiuaCacNhomBurst);
        tamDanhCanChien = Mathf.Max(0.2f, tamDanhCanChien);
        vungTranhNguoiChoiCanChien = Mathf.Clamp(vungTranhNguoiChoiCanChien, 0.1f, tamDanhCanChien);
        tamDanhTamXa = Mathf.Max(0.5f, tamDanhTamXa);
        minimumSafeDistance = Mathf.Clamp(minimumSafeDistance, 0.5f, tamDanhTamXa);
        preferredCombatDistance = Mathf.Clamp(preferredCombatDistance, minimumSafeDistance, tamDanhTamXa);
        distanceBuffer = Mathf.Max(0f, distanceBuffer);
        tocDoDan = Mathf.Max(0.1f, tocDoDan);
        doCaoDiemNgam = Mathf.Max(0f, doCaoDiemNgam);
    }

    public void DungKhaiHoaAnToan()
    {
        if (coroutineKhaiHoaDangChay != null)
        {
            StopCoroutine(coroutineKhaiHoaDangChay);
            coroutineKhaiHoaDangChay = null;
        }
        dangKhaiHoa = false;
    }

    public bool DaVaoVungTranhCanChien(Transform mucTieu)
    {
        if (mucTieu == null) return false;
        if (kieuTanCong != KieuTanCong.CanChien && kieuTanCong != KieuTanCong.CaHai) return false;
        if (!dungYenKhiTrongVungTranhCanChien) return false;

        float khoangCach = Vector3.Distance(transform.position, mucTieu.position);
        float nguongTranh = Mathf.Min(tamDanhCanChien, vungTranhNguoiChoiCanChien);
        return khoangCach <= nguongTranh;
    }

    // Chi quai TamXa thuan tuy moi uu tien chien thuat tam xa / nup tuong mac dinh.
    // Kieu CaHai chi su dung chien thuat tam xa khi he thong xac dinh dang o che do tam xa (ngoai tam can chien va co goc ban).
    public bool LaQuaiTamXaUuTien()
    {
        return kieuTanCong == KieuTanCong.TamXa;
    }

    public bool DangOVungChienDauTamXa(Transform mucTieu, QuaiVatTimDuong boTimDuong)
    {
        if (mucTieu == null) return false;
        if (kieuTanCong == KieuTanCong.CanChien) return false;

        float kc = Vector3.Distance(transform.position, mucTieu.position);
        if (kc > tamDanhTamXa) return false;

        if (kieuTanCong == KieuTanCong.TamXa) return true;

        // Voi CaHai: neu da trong tam can chien thi uu tien can chien
        if (kc <= tamDanhCanChien) return false;

        return CoItNhatMotFirePointBanDuoc(transform.position, mucTieu, boTimDuong);
    }

    public int TinhDieuHuongKhoangCachTamXa(Transform mucTieu, out Vector3 diemMucTieuKhoangCach)
    {
        diemMucTieuKhoangCach = transform.position;
        if (mucTieu == null || kieuTanCong == KieuTanCong.CanChien)
        {
            dieuHuongGiuKhoangCachHienTai = 0;
            coDiemMucTieuKhoangCachDaChot = false;
            return 0;
        }

        Vector3 ngang = mucTieu.position - transform.position;
        ngang.y = 0f;
        float khoangCach = ngang.magnitude;
        if (khoangCach <= 0.001f)
        {
            dieuHuongGiuKhoangCachHienTai = 0;
            coDiemMucTieuKhoangCachDaChot = false;
            diemMucTieuKhoangCach = transform.position;
            return 0;
        }

        Vector3 huongToiMucTieu = ngang / khoangCach;
        float minNguong = Mathf.Max(0.2f, minimumSafeDistance);
        float lyTuong = Mathf.Clamp(preferredCombatDistance, minNguong, tamDanhTamXa);
        float dem = Mathf.Max(0.25f, distanceBuffer);

        int dieuHuongMoi = dieuHuongGiuKhoangCachHienTai;

        if (dieuHuongGiuKhoangCachHienTai == -1)
        {
            if (khoangCach >= minNguong + dem)
            {
                dieuHuongMoi = 0;
            }
        }
        else if (dieuHuongGiuKhoangCachHienTai == 1)
        {
            if (khoangCach <= lyTuong - dem)
            {
                dieuHuongMoi = 0;
            }
        }
        else
        {
            if (khoangCach < minNguong - dem * 0.5f)
            {
                dieuHuongMoi = -1;
            }
            else if (khoangCach > lyTuong + dem * 0.5f)
            {
                dieuHuongMoi = 1;
            }
        }

        if (dieuHuongMoi != dieuHuongGiuKhoangCachHienTai)
        {
            dieuHuongGiuKhoangCachHienTai = dieuHuongMoi;
            if (dieuHuongMoi == -1)
            {
                diemMucTieuKhoangCachDaChot = transform.position - huongToiMucTieu * Mathf.Max(dem, lyTuong - khoangCach);
                diemMucTieuKhoangCachDaChot.y = transform.position.y;
                coDiemMucTieuKhoangCachDaChot = true;
            }
            else if (dieuHuongMoi == 1)
            {
                diemMucTieuKhoangCachDaChot = mucTieu.position - huongToiMucTieu * lyTuong;
                diemMucTieuKhoangCachDaChot.y = transform.position.y;
                coDiemMucTieuKhoangCachDaChot = true;
            }
            else
            {
                coDiemMucTieuKhoangCachDaChot = false;
            }
        }

        if (dieuHuongGiuKhoangCachHienTai == 0)
        {
            diemMucTieuKhoangCach = transform.position;
            return 0;
        }

        if (!coDiemMucTieuKhoangCachDaChot)
        {
            diemMucTieuKhoangCachDaChot = dieuHuongGiuKhoangCachHienTai == -1
                ? transform.position - huongToiMucTieu * Mathf.Max(dem, lyTuong - khoangCach)
                : mucTieu.position - huongToiMucTieu * lyTuong;
            diemMucTieuKhoangCachDaChot.y = transform.position.y;
            coDiemMucTieuKhoangCachDaChot = true;
        }

        float doLechDichSoVoiMucTieu = Vector3.Distance(
            new Vector3(diemMucTieuKhoangCachDaChot.x, 0f, diemMucTieuKhoangCachDaChot.z),
            new Vector3(mucTieu.position.x, 0f, mucTieu.position.z)
        );
        if (dieuHuongGiuKhoangCachHienTai == 1 && Mathf.Abs(doLechDichSoVoiMucTieu - lyTuong) > dem * 1.25f)
        {
            diemMucTieuKhoangCachDaChot = mucTieu.position - huongToiMucTieu * lyTuong;
            diemMucTieuKhoangCachDaChot.y = transform.position.y;
        }

        diemMucTieuKhoangCach = diemMucTieuKhoangCachDaChot;
        return dieuHuongGiuKhoangCachHienTai;
    }

    public bool CoItNhatMotFirePointBanDuoc(Vector3 viTriQuaiGiaDinh, Transform mucTieu, QuaiVatTimDuong boTimDuong)
    {
        if (mucTieu == null) return false;
        Vector3 diemNgam = LayDiemNgamMucTieu(mucTieu);
        Vector3 doLechQuai = viTriQuaiGiaDinh - transform.position;

        List<Transform> cacDiem = LayDanhSachFirePointHopLe();
        if (cacDiem.Count == 0)
        {
            Vector3 xuatPhat = LayViTriDuPhong() + doLechQuai;
            return DuongBanKhongBiChan(xuatPhat, diemNgam, mucTieu, boTimDuong);
        }

        for (int i = 0; i < cacDiem.Count; i++)
        {
            Vector3 xuatPhat = cacDiem[i].position + doLechQuai;
            if (DuongBanKhongBiChan(xuatPhat, diemNgam, mucTieu, boTimDuong))
            {
                return true;
            }
        }

        return false;
    }

    public bool CoTheTanCongMucTieu(Transform mucTieu, QuaiVatTimDuong boTimDuong)
    {
        if (heThongMauCuaQuai != null && heThongMauCuaQuai.DaChet) return false;
        if (mucTieu == null) return false;

        float khoangCach = Vector3.Distance(transform.position, mucTieu.position);

        if ((kieuTanCong == KieuTanCong.CanChien || kieuTanCong == KieuTanCong.CaHai) && khoangCach <= tamDanhCanChien)
        {
            return true;
        }

        if ((kieuTanCong == KieuTanCong.TamXa || kieuTanCong == KieuTanCong.CaHai) && khoangCach <= tamDanhTamXa)
        {
            return CoItNhatMotFirePointBanDuoc(transform.position, mucTieu, boTimDuong);
        }

        return false;
    }

    public bool ThuTanCong(Transform mucTieu, QuaiVatTimDuong boTimDuong)
    {
        if (heThongMauCuaQuai != null && heThongMauCuaQuai.DaChet)
        {
            DungKhaiHoaAnToan();
            return false;
        }

        if (!isActiveAndEnabled || dangKhaiHoa) return false;
        if (mucTieu == null || Time.time < thoiDiemCoTheTanCongTiepTheo)
        {
            return false;
        }

        float khoangCach = Vector3.Distance(transform.position, mucTieu.position);

        if ((kieuTanCong == KieuTanCong.CanChien || kieuTanCong == KieuTanCong.CaHai) && khoangCach <= tamDanhCanChien)
        {
            thoiDiemCoTheTanCongTiepTheo = Time.time + Mathf.Max(0.1f, thoiGianHoiChieu);
            coroutineKhaiHoaDangChay = StartCoroutine(CoRoutineKhaiHoaCanChien(mucTieu));
            return true;
        }

        if ((kieuTanCong == KieuTanCong.TamXa || kieuTanCong == KieuTanCong.CaHai) && khoangCach <= tamDanhTamXa && prefabDan != null)
        {
            if (CoItNhatMotFirePointBanDuoc(transform.position, mucTieu, boTimDuong))
            {
                thoiDiemCoTheTanCongTiepTheo = Time.time + Mathf.Max(0.1f, thoiGianHoiChieu);
                coroutineKhaiHoaDangChay = StartCoroutine(CoRoutineKhaiHoaTamXa(mucTieu, boTimDuong));
                return true;
            }
        }

        return false;
    }

    public Transform LayFirePointKeTiep()
    {
        List<Transform> hopLe = LayDanhSachFirePointHopLe();
        if (hopLe.Count == 0)
        {
            return null;
        }

        if (cheDoChonFirePoint == CheDoChonFirePoint.Random)
        {
            int idx = Random.Range(0, hopLe.Count);
            return hopLe[idx];
        }

        int chiSo = chiSoFirePointHienTai % hopLe.Count;
        Transform fp = hopLe[chiSo];
        chiSoFirePointHienTai = (chiSo + 1) % hopLe.Count;
        return fp;
    }

    private List<Transform> LayDanhSachFirePointHopLe()
    {
        List<Transform> ketQua = new List<Transform>();
        if (firePoints == null) return ketQua;

        for (int i = 0; i < firePoints.Length; i++)
        {
            if (firePoints[i] != null)
            {
                ketQua.Add(firePoints[i]);
            }
        }

        return ketQua;
    }

    private Vector3 LayViTriDuPhong()
    {
        if (diemBanDan != null)
        {
            return diemBanDan.position;
        }

        return transform.position + transform.TransformDirection(doLechDiemBan);
    }

    private IEnumerator CoRoutineKhaiHoaCanChien(Transform mucTieu)
    {
        dangKhaiHoa = true;
        List<Transform> cacDiem = LayDanhSachFirePointHopLe();

        if (cacDiem.Count == 0)
        {
            GaySatThuongCanChienTaiDiem(mucTieu, LayViTriDuPhong());
            KetThucCoroutineKhaiHoa();
            yield break;
        }

        if (cheDoChonFirePoint == CheDoChonFirePoint.Simultaneous)
        {
            for (int i = 0; i < cacDiem.Count; i++)
            {
                if (!KiemTraConHoatDong(mucTieu)) break;
                GaySatThuongCanChienTaiDiem(mucTieu, cacDiem[i].position);
            }
        }
        else if (cheDoChonFirePoint == CheDoChonFirePoint.BurstGroups)
        {
            int kichThuocNhom = Mathf.Max(1, soFirePointMoiNhomBurst);
            for (int i = 0; i < cacDiem.Count; i += kichThuocNhom)
            {
                int ketThuc = Mathf.Min(i + kichThuocNhom, cacDiem.Count);
                for (int j = i; j < ketThuc; j++)
                {
                    if (!KiemTraConHoatDong(mucTieu)) break;
                    GaySatThuongCanChienTaiDiem(mucTieu, cacDiem[j].position);
                }

                if (!KiemTraConHoatDong(mucTieu)) break;
                if (ketThuc < cacDiem.Count && thoiGianNghiGiuaCacNhomBurst > 0f)
                {
                    yield return new WaitForSeconds(thoiGianNghiGiuaCacNhomBurst);
                }
            }
        }
        else if (cheDoChonFirePoint == CheDoChonFirePoint.Random)
        {
            Transform fp = LayFirePointKeTiep();
            if (fp != null && KiemTraConHoatDong(mucTieu))
            {
                GaySatThuongCanChienTaiDiem(mucTieu, fp.position);
            }
        }
        else
        {
            int soBuoc = cacDiem.Count;
            for (int b = 0; b < soBuoc; b++)
            {
                if (!KiemTraConHoatDong(mucTieu)) break;
                Transform fp = LayFirePointKeTiep();
                if (fp != null)
                {
                    GaySatThuongCanChienTaiDiem(mucTieu, fp.position);
                }

                if (b < soBuoc - 1 && khoangCachGiuaCacLanBanSequential > 0f)
                {
                    yield return new WaitForSeconds(khoangCachGiuaCacLanBanSequential);
                }
            }
        }

        KetThucCoroutineKhaiHoa();
    }

    private IEnumerator CoRoutineKhaiHoaTamXa(Transform mucTieu, QuaiVatTimDuong boTimDuong)
    {
        dangKhaiHoa = true;
        List<Transform> cacDiem = LayDanhSachFirePointHopLe();

        if (cacDiem.Count == 0)
        {
            Vector3 diemXuatPhat = LayViTriDuPhong();
            Vector3 diemNgam = LayDiemNgamMucTieu(mucTieu);
            if (KiemTraConHoatDong(mucTieu) && DuongBanKhongBiChan(diemXuatPhat, diemNgam, mucTieu, boTimDuong))
            {
                ThucHienTamXa(diemXuatPhat, diemNgam);
            }
            KetThucCoroutineKhaiHoa();
            yield break;
        }

        if (cheDoChonFirePoint == CheDoChonFirePoint.Simultaneous)
        {
            for (int i = 0; i < cacDiem.Count; i++)
            {
                if (!KiemTraConHoatDong(mucTieu)) break;
                Vector3 diemXuatPhat = cacDiem[i].position;
                Vector3 diemNgam = LayDiemNgamMucTieu(mucTieu);
                if (DuongBanKhongBiChan(diemXuatPhat, diemNgam, mucTieu, boTimDuong))
                {
                    ThucHienTamXa(diemXuatPhat, diemNgam);
                }
            }
        }
        else if (cheDoChonFirePoint == CheDoChonFirePoint.BurstGroups)
        {
            int kichThuocNhom = Mathf.Max(1, soFirePointMoiNhomBurst);
            for (int i = 0; i < cacDiem.Count; i += kichThuocNhom)
            {
                int ketThuc = Mathf.Min(i + kichThuocNhom, cacDiem.Count);
                for (int j = i; j < ketThuc; j++)
                {
                    if (!KiemTraConHoatDong(mucTieu)) break;
                    Vector3 diemXuatPhat = cacDiem[j].position;
                    Vector3 diemNgam = LayDiemNgamMucTieu(mucTieu);
                    if (DuongBanKhongBiChan(diemXuatPhat, diemNgam, mucTieu, boTimDuong))
                    {
                        ThucHienTamXa(diemXuatPhat, diemNgam);
                    }
                }

                if (!KiemTraConHoatDong(mucTieu)) break;
                if (ketThuc < cacDiem.Count && thoiGianNghiGiuaCacNhomBurst > 0f)
                {
                    yield return new WaitForSeconds(thoiGianNghiGiuaCacNhomBurst);
                }
            }
        }
        else if (cheDoChonFirePoint == CheDoChonFirePoint.Random)
        {
            Transform fp = LayFirePointKeTiep();
            if (fp != null && KiemTraConHoatDong(mucTieu))
            {
                Vector3 diemXuatPhat = fp.position;
                Vector3 diemNgam = LayDiemNgamMucTieu(mucTieu);
                if (DuongBanKhongBiChan(diemXuatPhat, diemNgam, mucTieu, boTimDuong))
                {
                    ThucHienTamXa(diemXuatPhat, diemNgam);
                }
            }
        }
        else
        {
            int soBuoc = cacDiem.Count;
            for (int b = 0; b < soBuoc; b++)
            {
                if (!KiemTraConHoatDong(mucTieu)) break;
                Transform fp = LayFirePointKeTiep();
                if (fp != null)
                {
                    Vector3 diemXuatPhat = fp.position;
                    Vector3 diemNgam = LayDiemNgamMucTieu(mucTieu);
                    if (DuongBanKhongBiChan(diemXuatPhat, diemNgam, mucTieu, boTimDuong))
                    {
                        ThucHienTamXa(diemXuatPhat, diemNgam);
                    }
                }

                if (b < soBuoc - 1 && khoangCachGiuaCacLanBanSequential > 0f)
                {
                    yield return new WaitForSeconds(khoangCachGiuaCacLanBanSequential);
                }
            }
        }

        KetThucCoroutineKhaiHoa();
    }

    private void KetThucCoroutineKhaiHoa()
    {
        dangKhaiHoa = false;
        coroutineKhaiHoaDangChay = null;
    }

    private bool KiemTraConHoatDong(Transform mucTieu)
    {
        if (!isActiveAndEnabled) return false;
        if (heThongMauCuaQuai != null && heThongMauCuaQuai.DaChet) return false;
        if (mucTieu == null) return false;
        return true;
    }

    private Vector3 LayDiemNgamMucTieu(Transform mucTieu)
    {
        return mucTieu.position + Vector3.up * doCaoDiemNgam;
    }

    private void GaySatThuongCanChienTaiDiem(Transform mucTieu, Vector3 viTriDiemDanh)
    {
        if (mucTieu == null) return;
        float khoangCachTuFirePoint = Vector3.Distance(viTriDiemDanh, mucTieu.position);
        float tamChoPhep = Mathf.Max(tamDanhCanChien + 1.5f, Vector3.Distance(transform.position, viTriDiemDanh) + tamDanhCanChien);
        if (khoangCachTuFirePoint > tamChoPhep)
        {
            return;
        }

        HealthSystem mauMucTieu = mucTieu.GetComponentInChildren<HealthSystem>();
        if (mauMucTieu != null && !mauMucTieu.DaChet)
        {
            mauMucTieu.NhanSatThuong(satThuong);
        }
    }

    private bool LaColliderCuaChinhQuaiHoacMucTieu(Collider col, Transform mucTieu)
    {
        if (col == null) return true;
        if (col.transform == transform || col.transform.IsChildOf(transform)) return true;
        if (cacColliderCuaQuai != null)
        {
            for (int i = 0; i < cacColliderCuaQuai.Length; i++)
            {
                if (cacColliderCuaQuai[i] == col) return true;
            }
        }
        if (mucTieu != null && (col.transform == mucTieu || col.transform.IsChildOf(mucTieu) || col.transform.root == mucTieu.root))
        {
            return true;
        }
        return false;
    }

    private bool DuongBanKhongBiChan(Vector3 diemBatDau, Vector3 diemKetThuc, Transform mucTieu, QuaiVatTimDuong boTimDuong)
    {
        Vector3 huong = diemKetThuc - diemBatDau;
        float khoangCach = huong.magnitude;
        if (khoangCach <= 0.01f) return true;
        huong /= khoangCach;

        int maskChanBan = lopMaskTuongChanBan.value != 0
            ? lopMaskTuongChanBan.value
            : (boTimDuong != null ? boTimDuong.LayMaskTuongVatCan() : 0);

        if (maskChanBan == 0) return true;

        int soHit = Physics.RaycastNonAlloc(diemBatDau, huong, RaycastBanBuffer, khoangCach, maskChanBan, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < soHit; i++)
        {
            RaycastHit hit = RaycastBanBuffer[i];
            if (hit.collider == null || hit.collider.isTrigger) continue;
            if (LaColliderCuaChinhQuaiHoacMucTieu(hit.collider, mucTieu)) continue;
            return false;
        }

        return true;
    }

    private void ThucHienTamXa(Vector3 diemXuatPhat, Vector3 diemNgam)
    {
        if (prefabDan == null) return;

        Vector3 huongBan = diemNgam - diemXuatPhat;
        if (huongBan.sqrMagnitude <= 0.0001f)
        {
            huongBan = transform.forward;
        }
        else
        {
            huongBan.Normalize();
        }

        Quaternion gocBan = Quaternion.LookRotation(huongBan, Vector3.up);
        DamageDealer danMoi = Instantiate(prefabDan, diemXuatPhat, gocBan);
        if (danMoi != null)
        {
            danMoi.SetDamage(satThuong);
            danMoi.SetOwner(transform.root);

            if (danMoi.TryGetComponent(out Rigidbody rbDan) && !rbDan.isKinematic)
            {
                rbDan.linearVelocity = huongBan * tocDoDan;
            }
        }
    }

    private void OnDrawGizmos()
    {
        if (!hienThiTamDanhTrongScene) return;

        Vector3 goc = transform.position + Vector3.up * 0.5f;

        if (kieuTanCong == KieuTanCong.CanChien || kieuTanCong == KieuTanCong.CaHai)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(goc, Mathf.Max(0.1f, tamDanhCanChien));

            if (dungYenKhiTrongVungTranhCanChien)
            {
                Gizmos.color = new Color(1f, 0.35f, 0.35f, 0.7f);
                Gizmos.DrawWireSphere(goc, Mathf.Max(0.1f, Mathf.Min(tamDanhCanChien, vungTranhNguoiChoiCanChien)));
            }
        }

        if (kieuTanCong == KieuTanCong.TamXa || kieuTanCong == KieuTanCong.CaHai)
        {
            Gizmos.color = new Color(1f, 0.25f, 0.8f, 0.9f);
            Gizmos.DrawWireSphere(goc, Mathf.Max(0.1f, tamDanhTamXa));

            Gizmos.color = new Color(0.2f, 1f, 0.5f, 0.75f);
            Gizmos.DrawWireSphere(goc, Mathf.Max(0.1f, preferredCombatDistance));

            Gizmos.color = new Color(1f, 0.85f, 0.1f, 0.75f);
            Gizmos.DrawWireSphere(goc, Mathf.Max(0.1f, minimumSafeDistance));

            Vector3 diemBan = LayViTriDuPhong();
            Gizmos.color = Color.magenta;
            Gizmos.DrawSphere(diemBan, 0.14f);
        }

        if (firePoints != null)
        {
            Gizmos.color = Color.yellow;
            for (int i = 0; i < firePoints.Length; i++)
            {
                if (firePoints[i] != null)
                {
                    Gizmos.DrawSphere(firePoints[i].position, 0.12f);
                }
            }
        }
    }
}