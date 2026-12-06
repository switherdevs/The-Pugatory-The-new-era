using System.Collections.Generic;
using UnityEngine;

public class QuaiVatTimDuong : MonoBehaviour
{
    public enum TrangThaiMatDatPhiaTruoc
    {
        CoMatDat,
        CoTheRoiTangThap,
        NguyHiemVuc
    }

    private struct NutAStar
    {
        public int x;
        public int z;
        public float g;
        public float h;
        public int parentIndex;
        public float f => g + h;
    }

    [Header("1. Lop Tuong & Vat Can")]
    [Tooltip("Nhap chi so Layer (0..31) cua tuong va vat can chan duong di.")]
    [SerializeField] private int lopTuongVatCan = 0;

    [Header("2. Thong So Ne Tuong & Cap Nhat Duong Di")]
    [Tooltip("Khoang cach kiem tra vat can phia truoc (met).")]
    [SerializeField] private float khoangCachKiemTraVatCan = 1.8f;

    [Tooltip("Ban kinh kiem tra vat can de tranh quet lot khe nho (met).")]
    [SerializeField] private float banKinhKiemTra = 0.4f;

    [Tooltip("Do cao tia kiem tra tinh tu chan quai (met).")]
    [SerializeField] private float doCaoKiemTra = 0.8f;

    [Tooltip("Tan suat cap nhat huong di chuyen / tim duong (giay).")]
    [SerializeField] private float tanSuatCapNhatDuongDi = 0.15f;

    [Tooltip("Goc quet re trai/phai khi gap vat can chan duong (do).")]
    [SerializeField] private float gocQuetNeVatCan = 45f;

    [Tooltip("Khoang cach coi nhu da toi diem dich (met).")]
    [SerializeField] private float nguongToiDich = 0.6f;

    [Header("3. Phat Hien Vuc & Kiem Tra Mat Dat Phia Truoc")]
    [Tooltip("Bat/tat kiem tra mat dat phia truoc theo huong di chuyen de tranh vuc va ho tro roi tang thap.")]
    [SerializeField] private bool kiemTraMatDatPhiaTruoc = true;

    [Tooltip("LayerMask xac dinh cac mat dat hop le ma quai co thể dung hoac roi xuong.")]
    [SerializeField] private LayerMask lopMatDatHopLe = ~0;

    [Tooltip("Khoang cach diem kiem tra nam phia truoc quai theo huong di chuyen (met).")]
    [SerializeField] private float khoangCachDiemKiemTraMatDat = 1.2f;

    [Tooltip("Chieu cao diem xuat phat tia Raycast huong xuong (met).")]
    [SerializeField] private float chieuCaoDiemKiemTraMatDat = 1.2f;

    [Tooltip("Khoang cach Raycast huong xuong de tim mat dat (met).")]
    [SerializeField] private float khoangCachRaycastMatDat = 6.0f;

    [Tooltip("Do chenh lech do cao (met) duoc coi la tang thap hon tang hien tai.")]
    [SerializeField] private float nguongChenhLechTangThap = 1.2f;

    [Tooltip("Do doc toi da (do) cua be mat de duoc coi la mat dat thay vi tuong dung.")]
    [SerializeField] private float doDocToiDaMatDat = 55f;

    [Header("4. Pathfinding A* & Tu Do Loi Mo Nha (Bounds)")]
    [Tooltip("Bat/tat tim duong A* qua vat can va tu dong do loi mo quanh Bounds nha khi Player o trong nha.")]
    [SerializeField] private bool suDungPathfindingVaVaoNha = true;

    [Tooltip("Kich thuoc moi o luoi A* (met).")]
    [SerializeField] private float kichThuocOLuoiAStar = 0.75f;

    [Tooltip("Ban kinh vung quet A* xung quanh quai/dich (met).")]
    [SerializeField] private float banKinhLuoiAStar = 16f;

    [Tooltip("So buoc mo rong toi da cua thuat toan A* moi lan tim duong.")]
    [SerializeField] private int gioiHanNutAStar = 650;

    [Tooltip("Khoang cach dich thay doi toi thieu (met) de tinh lai duong di A* khi Player di chuyen.")]
    [SerializeField] private float nguongDichChuyenTinhLaiDuong = 1.5f;

    [Tooltip("Thoi gian cho toi thieu giua hai lan tinh lai duong A* (giay).")]
    [SerializeField] private float thoiGianChoTinhLaiDuong = 0.35f;

    [Tooltip("So diem quet quanh chu vi Bounds nha de tim loi mo/cua hop le.")]
    [SerializeField] private int soDiemQuetVienNha = 24;

    [Header("5. Chong Mac Ket Khi Di Chuyen / Tuan Tra")]
    [Tooltip("Bat/tat theo doi chuyen dong thuc te de phat hien mac ket.")]
    [SerializeField] private bool batChongMacKet = true;

    [Tooltip("Thoi gian (giay) quai co lenh di nhung di chuyen it hon nguong de coi la bi ket.")]
    [SerializeField] private float thoiGianPhatHienMacKet = 1.8f;

    [Tooltip("Quang duong toi thieu (met) quai can di duoc trong thoi gian kiem tra ket.")]
    [SerializeField] private float quangDuongToiThieuKhongKet = 0.35f;

    [Tooltip("So lan thu tim duong lai khi bi ket truoc khi doi diem tuan tra.")]
    [SerializeField] private int soLanThuTimDuongKhiKet = 2;

    [Tooltip("Thoi gian (giay) tam bo qua mot diem tuan tra khong the tiep can.")]
    [SerializeField] private float thoiGianBoQuaDiemLoi = 12f;

    [Tooltip("Thoi gian cho (giay) thu lai khi tat ca diem tuan tra deu khong tiep can duoc.")]
    [SerializeField] private float thoiGianChoThuLaiKhiHetDiem = 4.0f;

    [Header("6. Tim & Nup Sau Tuong (Cho Quai Tam Xa)")]
    [Tooltip("Bat/tat hanh vi uu tien tim vi tri nup sau tuong cho quai tam xa.")]
    [SerializeField] private bool uuTienNupSauTuong = true;

    [Tooltip("Ban kinh tim kiem vi tri nup xung quanh quai (met).")]
    [SerializeField] private float banKinhTimViTriNup = 7.5f;

    [Tooltip("So huong ung vien quet quanh quai khi tim vi tri nup.")]
    [SerializeField] private int soHuongQuetViTriNup = 12;

    [Tooltip("Thoi gian cho toi thieu (giay) truoc khi cho phep doi sang vi tri nup khac.")]
    [SerializeField] private float thoiGianChoDoiViTriNup = 2.5f;

    [Tooltip("Do cao diem che chan/kiem tra goc ban khi nup sau tuong (met).")]
    [SerializeField] private float doCaoKiemTraNup = 1.0f;

    [Header("7. Hien Thi Vung Quet Vat Can Trong Scene")]
    [Tooltip("Bat/tat hien thi tia kiem tra vat can, goc quet ne, mat dat phia truoc va duong A* trong Scene view.")]
    [SerializeField] private bool hienThiVungNeTuongTrongScene = true;

    [Tooltip("Tham chieu HealthSystem cua quai (de trong se tu tim tren object).")]
    [SerializeField] private HealthSystem heThongMauCuaQuai;

    private Vector3 huongDiHienTai = Vector3.zero;
    private Vector3 viTriNupHienTai = Vector3.zero;
    private bool dangBiChanDuong = false;
    private bool coViTriNupHopLe = false;
    private float thoiDiemCapNhatTiepTheo = 0f;
    private float thoiDiemCoTheDoiViTriNup = 0f;
    private float thoiDiemTimKiemNupTiepTheo = 0f;
    private float gocLechQuetRieng = 0f;
    private int chieuQuetUuTien = 1;
    private Collider[] cacColliderCuaQuai;
    private TrangThaiMatDatPhiaTruoc trangThaiMatDatHienTai = TrangThaiMatDatPhiaTruoc.CoMatDat;
    private Vector3 diemKiemTraMatDatCuoi = Vector3.zero;
    private Vector3 diemChamMatDatCuoi = Vector3.zero;
    private bool coDiemChamMatDat = false;

    private readonly List<Vector3> duongDiHienTai = new List<Vector3>();
    private int chiSoNutHienTai = 0;
    private Vector3 dichDaLapDuong = Vector3.zero;
    private bool coDuongDiHopLe = false;
    private bool khongCoDuongToiDich = false;
    private Vector3 diemTiepCanGanNhat = Vector3.zero;
    private bool coDiemTiepCanGanNhat = false;
    private float thoiDiemCoTheTinhLaiDuong = 0f;

    private Vector3 viTriMocKiemTraKet = Vector3.zero;
    private float thoiDiemBatDauTheoDoiKet = 0f;
    private bool dangTheoDoiKet = false;
    private int soLanDaThuKhiKet = 0;
    private float thoiDiemHetHanTamNgungDoLoi = 0f;
    private readonly Dictionary<int, float> diemTuanTraTamBoQua = new Dictionary<int, float>();

    public Vector3 HuongDiHienTai => huongDiHienTai;
    public bool DangBiChanDuong => dangBiChanDuong;
    public bool UuTienNupSauTuong => uuTienNupSauTuong;
    public bool CoViTriNupHopLe => coViTriNupHopLe;
    public Vector3 ViTriNupHienTai => viTriNupHienTai;
    public TrangThaiMatDatPhiaTruoc TrangThaiMatDatHienTai => trangThaiMatDatHienTai;
    public bool KhongCoDuongToiDich => khongCoDuongToiDich;
    public bool CoDiemTiepCanGanNhat => coDiemTiepCanGanNhat;
    public Vector3 DiemTiepCanGanNhat => diemTiepCanGanNhat;
    public bool DangTamNgungDoHetDiem => Time.time < thoiDiemHetHanTamNgungDoLoi;

    private void Awake()
    {
        if (heThongMauCuaQuai == null)
        {
            heThongMauCuaQuai = GetComponent<HealthSystem>();
        }

        cacColliderCuaQuai = GetComponentsInChildren<Collider>(true);
        gocLechQuetRieng = UnityEngine.Random.Range(0f, 360f);
        chieuQuetUuTien = UnityEngine.Random.value < 0.5f ? -1 : 1;
        thoiDiemCapNhatTiepTheo = Time.time + UnityEngine.Random.Range(0f, Mathf.Max(0.05f, tanSuatCapNhatDuongDi));
        thoiDiemTimKiemNupTiepTheo = Time.time + UnityEngine.Random.Range(0.05f, 0.75f);
        thoiDiemCoTheTinhLaiDuong = Time.time + UnityEngine.Random.Range(0f, Mathf.Max(0.05f, thoiGianChoTinhLaiDuong));
        viTriMocKiemTraKet = transform.position;
        thoiDiemBatDauTheoDoiKet = Time.time;
    }

    private void OnValidate()
    {
        khoangCachKiemTraVatCan = Mathf.Max(0.2f, khoangCachKiemTraVatCan);
        banKinhKiemTra = Mathf.Max(0.05f, banKinhKiemTra);
        doCaoKiemTra = Mathf.Max(0f, doCaoKiemTra);
        tanSuatCapNhatDuongDi = Mathf.Max(0.05f, tanSuatCapNhatDuongDi);
        gocQuetNeVatCan = Mathf.Clamp(gocQuetNeVatCan, 10f, 90f);
        nguongToiDich = Mathf.Max(0.1f, nguongToiDich);
        khoangCachDiemKiemTraMatDat = Mathf.Max(0.1f, khoangCachDiemKiemTraMatDat);
        chieuCaoDiemKiemTraMatDat = Mathf.Max(0.1f, chieuCaoDiemKiemTraMatDat);
        khoangCachRaycastMatDat = Mathf.Max(0.2f, khoangCachRaycastMatDat);
        nguongChenhLechTangThap = Mathf.Max(0.1f, nguongChenhLechTangThap);
        doDocToiDaMatDat = Mathf.Clamp(doDocToiDaMatDat, 5f, 89f);
        kichThuocOLuoiAStar = Mathf.Clamp(kichThuocOLuoiAStar, 0.35f, 2.5f);
        banKinhLuoiAStar = Mathf.Clamp(banKinhLuoiAStar, 5f, 45f);
        gioiHanNutAStar = Mathf.Clamp(gioiHanNutAStar, 150, 2500);
        nguongDichChuyenTinhLaiDuong = Mathf.Max(0.2f, nguongDichChuyenTinhLaiDuong);
        thoiGianChoTinhLaiDuong = Mathf.Max(0.05f, thoiGianChoTinhLaiDuong);
        soDiemQuetVienNha = Mathf.Clamp(soDiemQuetVienNha, 8, 48);
        thoiGianPhatHienMacKet = Mathf.Max(0.4f, thoiGianPhatHienMacKet);
        quangDuongToiThieuKhongKet = Mathf.Max(0.05f, quangDuongToiThieuKhongKet);
        soLanThuTimDuongKhiKet = Mathf.Clamp(soLanThuTimDuongKhiKet, 1, 6);
        thoiGianBoQuaDiemLoi = Mathf.Max(1f, thoiGianBoQuaDiemLoi);
        thoiGianChoThuLaiKhiHetDiem = Mathf.Max(0.5f, thoiGianChoThuLaiKhiHetDiem);
        banKinhTimViTriNup = Mathf.Max(1.5f, banKinhTimViTriNup);
        soHuongQuetViTriNup = Mathf.Clamp(soHuongQuetViTriNup, 4, 24);
        thoiGianChoDoiViTriNup = Mathf.Max(0.2f, thoiGianChoDoiViTriNup);
        doCaoKiemTraNup = Mathf.Max(0.2f, doCaoKiemTraNup);
    }

    public bool DaToiDiem(Vector3 viTriDich)
    {
        Vector3 lech = viTriDich - transform.position;
        lech.y = 0f;
        return lech.sqrMagnitude <= nguongToiDich * nguongToiDich;
    }

    public Vector3 LayHuongDiDen(Vector3 viTriDich)
    {
        if (heThongMauCuaQuai != null && heThongMauCuaQuai.DaChet)
        {
            huongDiHienTai = Vector3.zero;
            return Vector3.zero;
        }

        if (Time.time >= thoiDiemCapNhatTiepTheo)
        {
            float nhip = Mathf.Max(0.05f, tanSuatCapNhatDuongDi);
            thoiDiemCapNhatTiepTheo = Time.time + nhip * UnityEngine.Random.Range(0.8f, 1.25f);
            huongDiHienTai = TinhHuongTheoDuongHoacAnToan(viTriDich);
        }

        return huongDiHienTai;
    }

    public bool LaDiemTuanTraTamBoQua(int chiSoDiem)
    {
        if (chiSoDiem < 0) return false;
        if (diemTuanTraTamBoQua.TryGetValue(chiSoDiem, out float thoiDiemHetHan))
        {
            if (Time.time < thoiDiemHetHan)
            {
                return true;
            }
            diemTuanTraTamBoQua.Remove(chiSoDiem);
        }
        return false;
    }

    public void DanhDauDiemTuanTraTamBoQua(int chiSoDiem)
    {
        if (chiSoDiem < 0) return;
        diemTuanTraTamBoQua[chiSoDiem] = Time.time + Mathf.Max(1f, thoiGianBoQuaDiemLoi);
        ResetTheoDoiKet();
    }

    public void KichHoatTamNgungKhiHetDiemTuanTra()
    {
        thoiDiemHetHanTamNgungDoLoi = Time.time + Mathf.Max(0.5f, thoiGianChoThuLaiKhiHetDiem);
        ResetTheoDoiKet();
    }

    public void ResetTheoDoiKet()
    {
        dangTheoDoiKet = false;
        soLanDaThuKhiKet = 0;
        viTriMocKiemTraKet = transform.position;
        thoiDiemBatDauTheoDoiKet = Time.time;
    }

    public bool CapNhatVaKiemTraBiKet(bool dangCoLenhDiChuyen, Vector3 diemDichHienTai, out bool canChuyenDiemTuanTra)
    {
        canChuyenDiemTuanTra = false;
        if (!batChongMacKet || !dangCoLenhDiChuyen)
        {
            dangTheoDoiKet = false;
            return false;
        }

        if (!dangTheoDoiKet)
        {
            dangTheoDoiKet = true;
            viTriMocKiemTraKet = transform.position;
            thoiDiemBatDauTheoDoiKet = Time.time;
            return false;
        }

        float daTroiQua = Time.time - thoiDiemBatDauTheoDoiKet;
        if (daTroiQua < Mathf.Max(0.4f, thoiGianPhatHienMacKet))
        {
            return false;
        }

        Vector3 lech = transform.position - viTriMocKiemTraKet;
        lech.y = 0f;
        float quangDuongDiDuoc = lech.magnitude;

        viTriMocKiemTraKet = transform.position;
        thoiDiemBatDauTheoDoiKet = Time.time;

        if (quangDuongDiDuoc >= Mathf.Max(0.05f, quangDuongToiThieuKhongKet))
        {
            soLanDaThuKhiKet = 0;
            return false;
        }

        soLanDaThuKhiKet++;
        thoiDiemCoTheTinhLaiDuong = 0f;
        coDuongDiHopLe = false;
        duongDiHienTai.Clear();
        chiSoNutHienTai = 0;
        LapKeHoachDuongDi(diemDichHienTai, force: true);

        if (soLanDaThuKhiKet >= Mathf.Max(1, soLanThuTimDuongKhiKet) || khongCoDuongToiDich)
        {
            soLanDaThuKhiKet = 0;
            dangTheoDoiKet = false;
            canChuyenDiemTuanTra = true;
        }

        return true;
    }

    private Vector3 TinhHuongTheoDuongHoacAnToan(Vector3 viTriDich)
    {
        if (!suDungPathfindingVaVaoNha)
        {
            return TinhHuongAnToan(viTriDich);
        }

        bool dichThayDoiLon = Vector3.Distance(
            new Vector3(dichDaLapDuong.x, 0f, dichDaLapDuong.z),
            new Vector3(viTriDich.x, 0f, viTriDich.z)
        ) > Mathf.Max(0.2f, nguongDichChuyenTinhLaiDuong);

        bool duongHetHanHoacChuaCo = !coDuongDiHopLe || duongDiHienTai.Count == 0 || chiSoNutHienTai >= duongDiHienTai.Count;
        bool nutHienTaiBiChan = false;
        if (!duongHetHanHoacChuaCo)
        {
            Vector3 nutTam = duongDiHienTai[chiSoNutHienTai];
            Vector3 huongNut = nutTam - transform.position;
            huongNut.y = 0f;
            float kcNut = huongNut.magnitude;
            if (kcNut <= nguongToiDich)
            {
                chiSoNutHienTai++;
                duongHetHanHoacChuaCo = chiSoNutHienTai >= duongDiHienTai.Count;
            }
            else if (kcNut > 0.05f)
            {
                int maskTuong = 1 << Mathf.Clamp(lopTuongVatCan, 0, 31);
                if (BiChanTheoHuong(transform.position + Vector3.up * doCaoKiemTra, huongNut / kcNut, Mathf.Min(kcNut, khoangCachKiemTraVatCan), maskTuong))
                {
                    nutHienTaiBiChan = true;
                }
            }
        }

        if ((duongHetHanHoacChuaCo || dichThayDoiLon || nutHienTaiBiChan) && Time.time >= thoiDiemCoTheTinhLaiDuong)
        {
            thoiDiemCoTheTinhLaiDuong = Time.time + Mathf.Max(0.05f, thoiGianChoTinhLaiDuong) * UnityEngine.Random.Range(0.85f, 1.2f);
            LapKeHoachDuongDi(viTriDich, force: false);
        }

        if (coDuongDiHopLe && duongDiHienTai.Count > 0 && chiSoNutHienTai < duongDiHienTai.Count)
        {
            Vector3 diemBuocTiep = duongDiHienTai[chiSoNutHienTai];
            Vector3 huongBuoc = diemBuocTiep - transform.position;
            huongBuoc.y = 0f;
            if (huongBuoc.sqrMagnitude > 0.001f)
            {
                huongBuoc.Normalize();
                int maskTuong = 1 << Mathf.Clamp(lopTuongVatCan, 0, 31);
                if (!BiChanTheoHuong(transform.position + Vector3.up * doCaoKiemTra, huongBuoc, Mathf.Min(khoangCachKiemTraVatCan, Vector3.Distance(transform.position, diemBuocTiep)), maskTuong))
                {
                    dangBiChanDuong = false;
                    return huongBuoc;
                }
            }
        }

        return TinhHuongAnToan(viTriDich);
    }

    private void LapKeHoachDuongDi(Vector3 viTriDich, bool force)
    {
        dichDaLapDuong = viTriDich;
        khongCoDuongToiDich = false;
        coDiemTiepCanGanNhat = false;

        if (ThuTimNhaBaoQuanh(viTriDich, out Bounds boundsNha) && ThuTimLoiMoQuanhNha(boundsNha, viTriDich, out Vector3 diemCua))
        {
            if (ThuChayAStar(transform.position, diemCua, out List<Vector3> doanToiCua))
            {
                duongDiHienTai.Clear();
                duongDiHienTai.AddRange(doanToiCua);
                if (ThuChayAStar(diemCua, viTriDich, out List<Vector3> doanVaoTrong))
                {
                    for (int i = 0; i < doanVaoTrong.Count; i++)
                    {
                        duongDiHienTai.Add(doanVaoTrong[i]);
                    }
                    chiSoNutHienTai = 0;
                    coDuongDiHopLe = duongDiHienTai.Count > 0;
                    return;
                }

                chiSoNutHienTai = 0;
                coDuongDiHopLe = duongDiHienTai.Count > 0;
                return;
            }
        }

        if (ThuChayAStar(transform.position, viTriDich, out List<Vector3> duongThangAStar))
        {
            duongDiHienTai.Clear();
            duongDiHienTai.AddRange(duongThangAStar);
            chiSoNutHienTai = 0;
            coDuongDiHopLe = duongDiHienTai.Count > 0;
            return;
        }

        coDuongDiHopLe = false;
        duongDiHienTai.Clear();
        khongCoDuongToiDich = true;

        if (ThuTimDiemTiepCanGanNhat(viTriDich, out Vector3 diemGanNhat))
        {
            diemTiepCanGanNhat = diemGanNhat;
            coDiemTiepCanGanNhat = true;
        }
    }

    private bool ThuTimNhaBaoQuanh(Vector3 diemKiemTra, out Bounds boundsNha)
    {
        boundsNha = default;
        int maskTuong = 1 << Mathf.Clamp(lopTuongVatCan, 0, 31);
        if (maskTuong == 1) return false;

        Collider[] cols = Physics.OverlapSphere(diemKiemTra + Vector3.up * 0.5f, 3.0f, maskTuong, QueryTriggerInteraction.Ignore);
        bool timThay = false;
        Bounds hopTong = default;

        for (int i = 0; i < cols.Length; i++)
        {
            Collider c = cols[i];
            if (c == null || LaColliderCuaChinhQuai(c)) continue;

            Bounds b = c.bounds;
            if (b.size.x >= 2.5f || b.size.z >= 2.5f)
            {
                if (!timThay)
                {
                    hopTong = b;
                    timThay = true;
                }
                else
                {
                    hopTong.Encapsulate(b);
                }
            }
        }

        if (!timThay) return false;

        hopTong.Expand(new Vector3(1.2f, 0.5f, 1.2f));
        if (!hopTong.Contains(diemKiemTra + Vector3.up * 0.4f)) return false;

        boundsNha = hopTong;
        return true;
    }

    private bool ThuTimLoiMoQuanhNha(Bounds boundsNha, Vector3 viTriPlayer, out Vector3 diemLoiMoTotNhat)
    {
        diemLoiMoTotNhat = Vector3.zero;
        int maskTuong = 1 << Mathf.Clamp(lopTuongVatCan, 0, 31);
        if (maskTuong == 1) return false;

        int soDiem = Mathf.Max(8, soDiemQuetVienNha);
        float totNhat = float.MaxValue;
        bool coLoiMo = false;
        float yKiemTra = transform.position.y + Mathf.Max(0.25f, doCaoKiemTra);

        float minX = boundsNha.min.x;
        float maxX = boundsNha.max.x;
        float minZ = boundsNha.min.z;
        float maxZ = boundsNha.max.z;

        for (int i = 0; i < soDiem; i++)
        {
            float t = (float)i / soDiem;
            Vector3 diemVien;
            if (t < 0.25f)
            {
                float u = t / 0.25f;
                diemVien = new Vector3(Mathf.Lerp(minX, maxX, u), yKiemTra, minZ);
            }
            else if (t < 0.5f)
            {
                float u = (t - 0.25f) / 0.25f;
                diemVien = new Vector3(maxX, yKiemTra, Mathf.Lerp(minZ, maxZ, u));
            }
            else if (t < 0.75f)
            {
                float u = (t - 0.5f) / 0.25f;
                diemVien = new Vector3(Mathf.Lerp(maxX, minX, u), yKiemTra, maxZ);
            }
            else
            {
                float u = (t - 0.75f) / 0.25f;
                diemVien = new Vector3(minX, yKiemTra, Mathf.Lerp(maxZ, minZ, u));
            }

            Vector3 huongVaoTrong = (viTriPlayer - diemVien);
            huongVaoTrong.y = 0f;
            if (huongVaoTrong.sqrMagnitude <= 0.01f) continue;
            huongVaoTrong.Normalize();

            Vector3 diemNgoai = diemVien - huongVaoTrong * Mathf.Max(0.6f, banKinhKiemTra * 1.4f);
            Vector3 diemTrong = diemVien + huongVaoTrong * Mathf.Max(0.8f, banKinhKiemTra * 1.6f);

            if (!DiemNupKhongNamTrongVatCan(new Vector3(diemNgoai.x, transform.position.y, diemNgoai.z))) continue;
            if (!DiemNupKhongNamTrongVatCan(new Vector3(diemTrong.x, transform.position.y, diemTrong.z))) continue;

            float kcQuaCua = Vector3.Distance(diemNgoai, diemTrong);
            bool thongQuaCua = !Physics.SphereCast(
                new Vector3(diemNgoai.x, yKiemTra, diemNgoai.z),
                Mathf.Max(0.15f, banKinhKiemTra * 0.75f),
                huongVaoTrong,
                out _,
                kcQuaCua,
                maskTuong,
                QueryTriggerInteraction.Ignore
            );

            if (!thongQuaCua) continue;

            float chiPhi = Vector3.Distance(transform.position, diemNgoai) + Vector3.Distance(diemTrong, viTriPlayer);
            if (chiPhi < totNhat)
            {
                totNhat = chiPhi;
                diemLoiMoTotNhat = new Vector3(diemNgoai.x, transform.position.y, diemNgoai.z);
                coLoiMo = true;
            }
        }

        return coLoiMo;
    }

    private bool ThuTimDiemTiepCanGanNhat(Vector3 viTriDich, out Vector3 diemGanNhat)
    {
        diemGanNhat = transform.position;
        Vector3 huongToiDich = viTriDich - transform.position;
        huongToiDich.y = 0f;
        float kcToiDich = huongToiDich.magnitude;
        if (kcToiDich <= 0.2f) return false;
        huongToiDich.Normalize();

        int maskTuong = 1 << Mathf.Clamp(lopTuongVatCan, 0, 31);
        float doDaiKhaoSat = Mathf.Min(kcToiDich, banKinhLuoiAStar * 0.75f);
        if (Physics.SphereCast(
            transform.position + Vector3.up * doCaoKiemTra,
            Mathf.Max(0.15f, banKinhKiemTra),
            huongToiDich,
            out RaycastHit hit,
            doDaiKhaoSat,
            maskTuong,
            QueryTriggerInteraction.Ignore))
        {
            Vector3 diemLui = hit.point - huongToiDich * Mathf.Max(0.8f, banKinhKiemTra * 1.5f);
            diemLui.y = transform.position.y;
            if (DiemNupKhongNamTrongVatCan(diemLui))
            {
                diemGanNhat = diemLui;
                return true;
            }
        }

        return false;
    }

    private bool ThuChayAStar(Vector3 diemBatDau, Vector3 diemKetThuc, out List<Vector3> ketQuaDuong)
    {
        ketQuaDuong = new List<Vector3>();
        float cellSize = Mathf.Clamp(kichThuocOLuoiAStar, 0.35f, 2.5f);
        float radius = Mathf.Clamp(banKinhLuoiAStar, 5f, 45f);
        int halfExtent = Mathf.Clamp(Mathf.CeilToInt(radius / cellSize), 4, 40);
        int gridSize = halfExtent * 2 + 1;
        int maxNodes = Mathf.Clamp(gioiHanNutAStar, 150, 2500);

        Vector3 origin = new Vector3(
            Mathf.Round(diemBatDau.x / cellSize) * cellSize,
            diemBatDau.y,
            Mathf.Round(diemBatDau.z / cellSize) * cellSize
        );

        int startX = halfExtent;
        int startZ = halfExtent;

        int goalX = Mathf.RoundToInt((diemKetThuc.x - origin.x) / cellSize) + halfExtent;
        int goalZ = Mathf.RoundToInt((diemKetThuc.z - origin.z) / cellSize) + halfExtent;
        goalX = Mathf.Clamp(goalX, 0, gridSize - 1);
        goalZ = Mathf.Clamp(goalZ, 0, gridSize - 1);

        if (startX == goalX && startZ == goalZ)
        {
            ketQuaDuong.Add(diemKetThuc);
            return true;
        }

        int maskTuong = 1 << Mathf.Clamp(lopTuongVatCan, 0, 31);
        float checkRadius = Mathf.Max(0.2f, banKinhKiemTra * 1.05f);
        float checkY = diemBatDau.y + Mathf.Max(0.4f, doCaoKiemTra);

        bool[,] walkCache = new bool[gridSize, gridSize];
        bool[,] visitedCache = new bool[gridSize, gridSize];

        bool LaOThong(int gx, int gz)
        {
            if (gx < 0 || gx >= gridSize || gz < 0 || gz >= gridSize) return false;
            if (visitedCache[gx, gz]) return walkCache[gx, gz];

            visitedCache[gx, gz] = true;
            Vector3 worldPos = new Vector3(
                origin.x + (gx - halfExtent) * cellSize,
                checkY,
                origin.z + (gz - halfExtent) * cellSize
            );

            bool blocked = maskTuong != 1 && Physics.CheckSphere(worldPos, checkRadius, maskTuong, QueryTriggerInteraction.Ignore);
            if (!blocked && kiemTraMatDatPhiaTruoc)
            {
                int maskDat = lopMatDatHopLe.value != 0 ? lopMatDatHopLe.value : ~0;
                Vector3 rayStart = new Vector3(worldPos.x, diemBatDau.y + Mathf.Max(0.2f, chieuCaoDiemKiemTraMatDat), worldPos.z);
                RaycastHit[] hits = Physics.RaycastAll(rayStart, Vector3.down, Mathf.Max(0.5f, khoangCachRaycastMatDat), maskDat, QueryTriggerInteraction.Ignore);
                bool hasGround = false;
                for (int i = 0; i < hits.Length; i++)
                {
                    if (hits[i].collider != null && !LaColliderCuaChinhQuai(hits[i].collider) && Vector3.Angle(hits[i].normal, Vector3.up) <= doDocToiDaMatDat)
                    {
                        hasGround = true;
                        break;
                    }
                }
                if (!hasGround) blocked = true;
            }

            walkCache[gx, gz] = !blocked;
            return !blocked;
        }

        if (!LaOThong(goalX, goalZ))
        {
            int bestGx = goalX;
            int bestGz = goalZ;
            float bestDist = float.MaxValue;
            for (int dz = -2; dz <= 2; dz++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    int nx = goalX + dx;
                    int nz = goalZ + dz;
                    if (LaOThong(nx, nz))
                    {
                        float d = dx * dx + dz * dz;
                        if (d < bestDist)
                        {
                            bestDist = d;
                            bestGx = nx;
                            bestGz = nz;
                        }
                    }
                }
            }
            if (bestDist < float.MaxValue)
            {
                goalX = bestGx;
                goalZ = bestGz;
            }
            else
            {
                return false;
            }
        }

        List<NutAStar> open = new List<NutAStar>(128);
        bool[,] closed = new bool[gridSize, gridSize];
        float[,] gScore = new float[gridSize, gridSize];

        for (int z = 0; z < gridSize; z++)
        {
            for (int x = 0; x < gridSize; x++)
            {
                gScore[x, z] = float.MaxValue;
            }
        }

        gScore[startX, startZ] = 0f;
        open.Add(new NutAStar
        {
            x = startX,
            z = startZ,
            g = 0f,
            h = Mathf.Abs(goalX - startX) + Mathf.Abs(goalZ - startZ),
            parentIndex = -1
        });

        int[] dirsX = { 1, -1, 0, 0, 1, 1, -1, -1 };
        int[] dirsZ = { 0, 0, 1, -1, 1, -1, 1, -1 };
        float[] dirCost = { 1f, 1f, 1f, 1f, 1.414f, 1.414f, 1.414f, 1.414f };

        int expanded = 0;
        int foundIndex = -1;
        int closestIndex = 0;
        float closestH = open[0].h;

        while (open.Count > 0 && expanded < maxNodes)
        {
            int bestIdx = 0;
            float bestF = open[0].f;
            for (int i = 1; i < open.Count; i++)
            {
                if (open[i].f < bestF)
                {
                    bestF = open[i].f;
                    bestIdx = i;
                }
            }

            NutAStar current = open[bestIdx];
            open.RemoveAt(bestIdx);

            if (current.x == goalX && current.z == goalZ)
            {
                foundIndex = expanded;
            }

            if (closed[current.x, current.z]) continue;
            closed[current.x, current.z] = true;

            if (current.h < closestH)
            {
                closestH = current.h;
                closestIndex = expanded;
            }

            int currentId = expanded;
            expanded++;

            if (current.x == goalX && current.z == goalZ)
            {
                List<Vector3> rawPath = new List<Vector3>();
                int cx = current.x;
                int cz = current.z;
                while (!(cx == startX && cz == startZ))
                {
                    rawPath.Add(new Vector3(
                        origin.x + (cx - halfExtent) * cellSize,
                        diemBatDau.y,
                        origin.z + (cz - halfExtent) * cellSize
                    ));
                    int px = cx;
                    int pz = cz;
                    float minNeighborG = gScore[cx, cz];
                    int bestPx = cx;
                    int bestPz = cz;
                    for (int d = 0; d < 8; d++)
                    {
                        int nbx = px + dirsX[d];
                        int nbz = pz + dirsZ[d];
                        if (nbx >= 0 && nbx < gridSize && nbz >= 0 && nbz < gridSize && closed[nbx, nbz])
                        {
                            float expectedG = gScore[nbx, nbz] + dirCost[d];
                            if (expectedG <= minNeighborG + 0.001f && gScore[nbx, nbz] < gScore[bestPx, bestPz])
                            {
                                bestPx = nbx;
                                bestPz = nbz;
                            }
                        }
                    }
                    if (bestPx == cx && bestPz == pz) break;
                    cx = bestPx;
                    cz = bestPz;
                }

                rawPath.Reverse();
                if (rawPath.Count == 0)
                {
                    rawPath.Add(diemKetThuc);
                }
                else
                {
                    rawPath[rawPath.Count - 1] = diemKetThuc;
                }
                ketQuaDuong = rawPath;
                return true;
            }

            for (int d = 0; d < 8; d++)
            {
                int nx = current.x + dirsX[d];
                int nz = current.z + dirsZ[d];
                if (nx < 0 || nx >= gridSize || nz < 0 || nz >= gridSize) continue;
                if (closed[nx, nz] || !LaOThong(nx, nz)) continue;

                if (d >= 4)
                {
                    if (!LaOThong(current.x + dirsX[d], current.z) || !LaOThong(current.x, current.z + dirsZ[d]))
                    {
                        continue;
                    }
                }

                float tentativeG = current.g + dirCost[d];
                if (tentativeG < gScore[nx, nz])
                {
                    gScore[nx, nz] = tentativeG;
                    float h = Mathf.Sqrt((goalX - nx) * (goalX - nx) + (goalZ - nz) * (goalZ - nz));
                    open.Add(new NutAStar
                    {
                        x = nx,
                        z = nz,
                        g = tentativeG,
                        h = h,
                        parentIndex = currentId
                    });
                }
            }
        }

        return false;
    }

    public TrangThaiMatDatPhiaTruoc KiemTraMatDatTheoHuongDi(Vector3 huongDiChuyen)
    {
        if (!kiemTraMatDatPhiaTruoc)
        {
            trangThaiMatDatHienTai = TrangThaiMatDatPhiaTruoc.CoMatDat;
            coDiemChamMatDat = false;
            return trangThaiMatDatHienTai;
        }

        Vector3 huongNgang = huongDiChuyen;
        huongNgang.y = 0f;
        if (huongNgang.sqrMagnitude <= 0.0001f)
        {
            huongNgang = transform.forward;
            huongNgang.y = 0f;
            if (huongNgang.sqrMagnitude <= 0.0001f) huongNgang = Vector3.forward;
        }
        huongNgang.Normalize();

        Vector3 diemPhiaTruoc = transform.position + huongNgang * Mathf.Max(0.1f, khoangCachDiemKiemTraMatDat);
        Vector3 diemXuatPhat = new Vector3(diemPhiaTruoc.x, transform.position.y + Mathf.Max(0.1f, chieuCaoDiemKiemTraMatDat), diemPhiaTruoc.z);
        diemKiemTraMatDatCuoi = diemXuatPhat;

        int maskDat = lopMatDatHopLe.value != 0 ? lopMatDatHopLe.value : ~0;
        float doDaiTia = Mathf.Max(0.2f, khoangCachRaycastMatDat);

        RaycastHit[] hits = Physics.RaycastAll(diemXuatPhat, Vector3.down, doDaiTia, maskDat, QueryTriggerInteraction.Ignore);
        bool timThayMatDatHopLe = false;
        RaycastHit hitHopLe = default;
        float khoangCachGanNhat = float.MaxValue;

        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit hit = hits[i];
            if (hit.collider == null || LaColliderCuaChinhQuai(hit.collider)) continue;

            float gocDoc = Vector3.Angle(hit.normal, Vector3.up);
            if (gocDoc > doDocToiDaMatDat) continue;

            if (hit.distance < khoangCachGanNhat)
            {
                khoangCachGanNhat = hit.distance;
                hitHopLe = hit;
                timThayMatDatHopLe = true;
            }
        }

        if (!timThayMatDatHopLe)
        {
            coDiemChamMatDat = false;
            trangThaiMatDatHienTai = TrangThaiMatDatPhiaTruoc.NguyHiemVuc;
            return trangThaiMatDatHienTai;
        }

        coDiemChamMatDat = true;
        diemChamMatDatCuoi = hitHopLe.point;

        float doLechDoCao = transform.position.y - hitHopLe.point.y;
        if (doLechDoCao > Mathf.Max(0.1f, nguongChenhLechTangThap))
        {
            trangThaiMatDatHienTai = TrangThaiMatDatPhiaTruoc.CoTheRoiTangThap;
            return trangThaiMatDatHienTai;
        }

        trangThaiMatDatHienTai = TrangThaiMatDatPhiaTruoc.CoMatDat;
        return trangThaiMatDatHienTai;
    }

    public bool CoDuongThangKhongBiChan(Vector3 diemBatDau, Vector3 diemKetThuc)
    {
        Vector3 huong = diemKetThuc - diemBatDau;
        float khoangCach = huong.magnitude;
        if (khoangCach <= 0.01f) return true;

        int maskTuong = 1 << Mathf.Clamp(lopTuongVatCan, 0, 31);
        return !Physics.Raycast(diemBatDau, huong / khoangCach, khoangCach, maskTuong, QueryTriggerInteraction.Ignore);
    }

    public void HuyViTriNupHienTai(float thoiGianChoTruocKhiTimLai = 0.6f)
    {
        coViTriNupHopLe = false;
        thoiDiemTimKiemNupTiepTheo = Time.time + Mathf.Max(0.1f, thoiGianChoTruocKhiTimLai) * UnityEngine.Random.Range(0.8f, 1.3f);
    }

    public bool ThuTimHoacGiuViTriNup(Transform mucTieu, float tamBanToiDa, out Vector3 viTriNupKetQua)
    {
        viTriNupKetQua = viTriNupHienTai;
        if (!uuTienNupSauTuong || mucTieu == null)
        {
            coViTriNupHopLe = false;
            return false;
        }

        if (coViTriNupHopLe)
        {
            if (KiemTraViTriNupConHopLe(viTriNupHienTai, mucTieu, tamBanToiDa))
            {
                viTriNupKetQua = viTriNupHienTai;
                return true;
            }

            if (Time.time < thoiDiemCoTheDoiViTriNup && DiemNupKhongNamTrongVatCan(viTriNupHienTai))
            {
                viTriNupKetQua = viTriNupHienTai;
                return true;
            }

            coViTriNupHopLe = false;
        }

        if (Time.time < thoiDiemTimKiemNupTiepTheo)
        {
            return false;
        }

        int maskTuong = 1 << Mathf.Clamp(lopTuongVatCan, 0, 31);
        if (maskTuong == 1)
        {
            coViTriNupHopLe = false;
            return false;
        }

        thoiDiemTimKiemNupTiepTheo = Time.time + UnityEngine.Random.Range(0.45f, 0.9f);

        float diemTotNhat = float.MinValue;
        Vector3 ungVienTotNhat = Vector3.zero;
        bool timThay = false;

        int soHuong = Mathf.Max(4, soHuongQuetViTriNup);
        float banKinhMax = Mathf.Max(1.5f, banKinhTimViTriNup);
        float[] cacBanKinh = { banKinhMax * 0.55f, banKinhMax * 0.85f, banKinhMax };

        for (int b = 0; b < cacBanKinh.Length; b++)
        {
            float r = cacBanKinh[b];
            for (int i = 0; i < soHuong; i++)
            {
                float gocRad = (gocLechQuetRieng + (360f / soHuong) * i * chieuQuetUuTien) * Mathf.Deg2Rad;
                Vector3 huong = new Vector3(Mathf.Cos(gocRad), 0f, Mathf.Sin(gocRad));
                Vector3 diemUngVien = transform.position + huong * r;

                if (!ThuChuanHoaDiemNupTrenMatDat(diemUngVien, out Vector3 diemNupChuan))
                {
                    continue;
                }

                if (!DiemNupKhongNamTrongVatCan(diemNupChuan))
                {
                    continue;
                }

                Vector3 lechTuQuai = diemNupChuan - transform.position;
                lechTuQuai.y = 0f;
                float kcTuQuai = lechTuQuai.magnitude;
                if (kcTuQuai <= 0.25f) continue;

                if (BiChanTheoHuong(transform.position + Vector3.up * doCaoKiemTra, lechTuQuai / kcTuQuai, kcTuQuai, maskTuong))
                {
                    continue;
                }

                Vector3 diemNupCao = diemNupChuan + Vector3.up * doCaoKiemTraNup;
                Vector3 diemNguoiChoiCao = mucTieu.position + Vector3.up * doCaoKiemTraNup;
                Vector3 tuNguoiChoiDenNup = diemNupCao - diemNguoiChoiCao;
                float kcTuNguoiChoi = tuNguoiChoiDenNup.magnitude;
                if (kcTuNguoiChoi <= 0.5f) continue;

                bool duocTuongChe = Physics.Raycast(
                    diemNguoiChoiCao,
                    tuNguoiChoiDenNup / kcTuNguoiChoi,
                    kcTuNguoiChoi,
                    maskTuong,
                    QueryTriggerInteraction.Ignore
                );
                if (!duocTuongChe) continue;

                bool trongTamBan = kcTuNguoiChoi <= tamBanToiDa;
                float chenhLechTamBan = Mathf.Abs(kcTuNguoiChoi - tamBanToiDa * 0.75f);
                float diemDanhGia = (trongTamBan ? 100f : 15f) - kcTuQuai * 2.5f - chenhLechTamBan * 1.5f + UnityEngine.Random.Range(-4f, 4f);

                if (diemDanhGia > diemTotNhat)
                {
                    diemTotNhat = diemDanhGia;
                    ungVienTotNhat = diemNupChuan;
                    timThay = true;
                }
            }
        }

        if (timThay)
        {
            viTriNupHienTai = ungVienTotNhat;
            coViTriNupHopLe = true;
            thoiDiemCoTheDoiViTriNup = Time.time + Mathf.Max(0.2f, thoiGianChoDoiViTriNup) * UnityEngine.Random.Range(0.85f, 1.25f);
            viTriNupKetQua = viTriNupHienTai;
            return true;
        }

        coViTriNupHopLe = false;
        return false;
    }

    private bool LaColliderCuaChinhQuai(Collider col)
    {
        if (col == null) return false;
        if (col.transform == transform || col.transform.IsChildOf(transform)) return true;

        if (cacColliderCuaQuai != null)
        {
            for (int i = 0; i < cacColliderCuaQuai.Length; i++)
            {
                if (cacColliderCuaQuai[i] == col) return true;
            }
        }

        return false;
    }

    private bool ThuChuanHoaDiemNupTrenMatDat(Vector3 diemGoc, out Vector3 diemTrenMatDat)
    {
        diemTrenMatDat = diemGoc;
        Vector3 diemCao = diemGoc + Vector3.up * 2.5f;
        int maskKhongTuong = ~(1 << Mathf.Clamp(lopTuongVatCan, 0, 31));

        if (Physics.Raycast(diemCao, Vector3.down, out RaycastHit hit, 6.0f, maskKhongTuong, QueryTriggerInteraction.Ignore))
        {
            if (Mathf.Abs(hit.point.y - transform.position.y) <= 2.5f)
            {
                diemTrenMatDat = new Vector3(diemGoc.x, hit.point.y, diemGoc.z);
                return true;
            }
            return false;
        }

        return false;
    }

    private bool DiemNupKhongNamTrongVatCan(Vector3 diemNup)
    {
        int maskTuong = 1 << Mathf.Clamp(lopTuongVatCan, 0, 31);
        if (maskTuong == 1) return true;

        float banKinh = Mathf.Max(0.25f, banKinhKiemTra * 1.15f);
        Vector3 tam = diemNup + Vector3.up * Mathf.Max(0.4f, doCaoKiemTra);
        return !Physics.CheckSphere(tam, banKinh, maskTuong, QueryTriggerInteraction.Ignore);
    }

    private bool KiemTraViTriNupConHopLe(Vector3 diemNup, Transform mucTieu, float tamBanToiDa)
    {
        if (mucTieu == null) return false;
        if (!DiemNupKhongNamTrongVatCan(diemNup)) return false;

        float kcNguoiChoi = Vector3.Distance(diemNup, mucTieu.position);
        if (kcNguoiChoi > tamBanToiDa * 1.1f) return false;

        int maskTuong = 1 << Mathf.Clamp(lopTuongVatCan, 0, 31);
        if (maskTuong == 1) return false;

        Vector3 lechTuQuai = diemNup - transform.position;
        lechTuQuai.y = 0f;
        float kcTuQuai = lechTuQuai.magnitude;
        if (kcTuQuai > 0.25f && BiChanTheoHuong(transform.position + Vector3.up * doCaoKiemTra, lechTuQuai / kcTuQuai, kcTuQuai, maskTuong))
        {
            return false;
        }

        Vector3 diemNupCao = diemNup + Vector3.up * doCaoKiemTraNup;
        Vector3 diemNguoiChoiCao = mucTieu.position + Vector3.up * doCaoKiemTraNup;
        Vector3 tuNguoiChoiDenNup = diemNupCao - diemNguoiChoiCao;
        float kc = tuNguoiChoiDenNup.magnitude;
        if (kc <= 0.1f) return false;

        return Physics.Raycast(
            diemNguoiChoiCao,
            tuNguoiChoiDenNup / kc,
            kc,
            maskTuong,
            QueryTriggerInteraction.Ignore
        );
    }

    private Vector3 TinhHuongAnToan(Vector3 viTriDich)
    {
        Vector3 huongGoc = viTriDich - transform.position;
        huongGoc.y = 0f;
        if (huongGoc.sqrMagnitude <= 0.001f)
        {
            dangBiChanDuong = false;
            return Vector3.zero;
        }

        huongGoc.Normalize();
        int maskTuong = 1 << Mathf.Clamp(lopTuongVatCan, 0, 31);
        Vector3 diemXuatPhat = transform.position + Vector3.up * doCaoKiemTra;

        if (!BiChanTheoHuong(diemXuatPhat, huongGoc, khoangCachKiemTraVatCan, maskTuong))
        {
            dangBiChanDuong = false;
            return huongGoc;
        }

        float g1 = gocQuetNeVatCan * chieuQuetUuTien;
        float g2 = -gocQuetNeVatCan * chieuQuetUuTien;
        float[] cacGocThu =
        {
            g1,
            g2,
            g1 * 2f,
            g2 * 2f,
            120f * chieuQuetUuTien,
            -120f * chieuQuetUuTien
        };

        for (int i = 0; i < cacGocThu.Length; i++)
        {
            Vector3 huongThu = Quaternion.AngleAxis(cacGocThu[i], Vector3.up) * huongGoc;
            huongThu.y = 0f;
            huongThu.Normalize();

            if (!BiChanTheoHuong(diemXuatPhat, huongThu, khoangCachKiemTraVatCan * 0.9f, maskTuong))
            {
                dangBiChanDuong = false;
                return huongThu;
            }
        }

        dangBiChanDuong = true;
        return Vector3.zero;
    }

    private bool BiChanTheoHuong(Vector3 diemXuatPhat, Vector3 huong, float khoangCach, int maskTuong)
    {
        return Physics.SphereCast(
            diemXuatPhat,
            Mathf.Max(0.05f, banKinhKiemTra),
            huong,
            out _,
            khoangCach,
            maskTuong,
            QueryTriggerInteraction.Ignore
        );
    }

    private void OnDrawGizmos()
    {
        if (!hienThiVungNeTuongTrongScene) return;

        Vector3 goc = transform.position + Vector3.up * doCaoKiemTra;
        Vector3 huong = huongDiHienTai.sqrMagnitude > 0.001f ? huongDiHienTai.normalized : transform.forward;
        float kc = Mathf.Max(0.2f, khoangCachKiemTraVatCan);

        Gizmos.color = dangBiChanDuong ? Color.red : new Color(0.2f, 0.9f, 1f, 0.9f);
        Gizmos.DrawLine(goc, goc + huong * kc);
        Gizmos.DrawWireSphere(goc + huong * kc, Mathf.Max(0.05f, banKinhKiemTra));

        Vector3 huongTrai = Quaternion.AngleAxis(-gocQuetNeVatCan, Vector3.up) * huong;
        Vector3 huongPhai = Quaternion.AngleAxis(gocQuetNeVatCan, Vector3.up) * huong;
        Gizmos.color = new Color(0.5f, 0.8f, 1f, 0.5f);
        Gizmos.DrawLine(goc, goc + huongTrai * (kc * 0.85f));
        Gizmos.DrawLine(goc, goc + huongPhai * (kc * 0.85f));

        if (kiemTraMatDatPhiaTruoc)
        {
            Vector3 huongNgang = huongDiHienTai.sqrMagnitude > 0.001f ? huongDiHienTai.normalized : transform.forward;
            huongNgang.y = 0f;
            if (huongNgang.sqrMagnitude <= 0.001f) huongNgang = Vector3.forward;
            huongNgang.Normalize();

            Vector3 diemTruoc = transform.position + huongNgang * Mathf.Max(0.1f, khoangCachDiemKiemTraMatDat);
            Vector3 tiaStart = Application.isPlaying && diemKiemTraMatDatCuoi != Vector3.zero
                ? diemKiemTraMatDatCuoi
                : new Vector3(diemTruoc.x, transform.position.y + Mathf.Max(0.1f, chieuCaoDiemKiemTraMatDat), diemTruoc.z);

            float doDaiTia = Mathf.Max(0.2f, khoangCachRaycastMatDat);
            Gizmos.color = trangThaiMatDatHienTai == TrangThaiMatDatPhiaTruoc.NguyHiemVuc
                ? Color.red
                : (trangThaiMatDatHienTai == TrangThaiMatDatPhiaTruoc.CoTheRoiTangThap ? Color.yellow : Color.green);
            Gizmos.DrawLine(tiaStart, tiaStart + Vector3.down * doDaiTia);
            Gizmos.DrawSphere(tiaStart, 0.12f);

            if (coDiemChamMatDat)
            {
                Gizmos.DrawSphere(diemChamMatDatCuoi, 0.14f);
            }
        }

        if (Application.isPlaying && coDuongDiHopLe && duongDiHienTai.Count > 0)
        {
            Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.9f);
            Vector3 prev = transform.position + Vector3.up * 0.3f;
            for (int i = chiSoNutHienTai; i < duongDiHienTai.Count; i++)
            {
                Vector3 curr = duongDiHienTai[i] + Vector3.up * 0.3f;
                Gizmos.DrawLine(prev, curr);
                Gizmos.DrawSphere(curr, 0.14f);
                prev = curr;
            }
        }

        if (uuTienNupSauTuong && coViTriNupHopLe)
        {
            Gizmos.color = Color.blue;
            Gizmos.DrawWireSphere(viTriNupHienTai + Vector3.up * 0.35f, 0.4f);
        }
    }
}