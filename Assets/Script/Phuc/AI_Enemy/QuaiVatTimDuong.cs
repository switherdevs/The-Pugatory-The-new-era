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

    public enum CheDoHienThiGizmosDuongDi
    {
        TatCaQuai,
        ChiQuaiDuocChon,
        TatHet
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

    private struct HuongThatBaiTam
    {
        public Vector3 huongNgang;
        public float hetHan;
    }

    [Header("1. Layer Tuong & Vat Can (Chan Duong / Che Tam Nhin)")]
    [SerializeField] private LayerMask lopTuongVatCan = 0;

    [Header("2. Thong So Ne Tuong & Cap Nhat Duong Di")]
    [SerializeField] private float khoangCachKiemTraVatCan = 1.8f;
    [SerializeField] private float banKinhKiemTra = 0.45f;
    [SerializeField] private float doCaoKiemTra = 0.8f;
    [SerializeField] private float tanSuatCapNhatDuongDi = 0.12f;
    [SerializeField] private float gocQuetNeVatCan = 45f;
    [SerializeField] private float nguongToiDich = 0.6f;

    [Header("3. Phat Hien Vuc & Kiem Tra Mat Dat Phia Truoc")]
    [SerializeField] private bool kiemTraMatDatPhiaTruoc = true;
    [SerializeField] private LayerMask lopMatDatHopLe = ~0;
    [SerializeField] private float khoangCachDiemKiemTraMatDat = 1.2f;
    [SerializeField] private float chieuCaoDiemKiemTraMatDat = 1.2f;
    [SerializeField] private float khoangCachRaycastMatDat = 6.0f;
    [SerializeField] private float nguongChenhLechTangThap = 1.2f;
    [SerializeField] private float doDocToiDaMatDat = 55f;

    [Header("4. Pathfinding A* & Tu Do Loi Mo Nha (Bounds)")]
    [SerializeField] private bool suDungPathfindingVaVaoNha = true;
    [SerializeField] private float kichThuocOLuoiAStar = 0.75f;
    [SerializeField] private float banKinhLuoiAStar = 24f;
    [SerializeField] private int gioiHanNutAStar = 1200;
    [SerializeField] private float nguongDichChuyenTinhLaiDuong = 1.5f;
    [SerializeField] private float thoiGianChoTinhLaiDuong = 0.3f;
    [SerializeField] private int soDiemQuetVienNha = 28;

    [Header("5. Chong Mac Ket Khi Di Chuyen / Tuan Tra / Truy Duoi")]
    [SerializeField] private bool batChongMacKet = true;
    [SerializeField] private float thoiGianPhatHienMacKet = 1.5f;
    [SerializeField] private float quangDuongToiThieuKhongKet = 0.35f;
    [SerializeField] private int soLanThuTimDuongKhiKet = 2;
    [SerializeField] private float thoiGianBoQuaDiemLoi = 12f;
    [SerializeField] private float thoiGianChoThuLaiKhiHetDiem = 4.0f;

    [Header("6. Tim Vi Tri Ban & Nup Sau Tuong (Cho Quai Tam Xa)")]
    [SerializeField] private bool uuTienNupSauTuong = true;
    [SerializeField] private float banKinhTimViTriNup = 8.5f;
    [SerializeField] private int soHuongQuetViTriNup = 14;
    [SerializeField] private float thoiGianChoDoiViTriNup = 2.5f;
    [SerializeField] private float doCaoKiemTraNup = 1.0f;

    [Header("7. Local Avoidance & Nhuong Duong Dong Doi")]
    [SerializeField] private bool batNeTranhDongDoi = true;
    [SerializeField] private LayerMask lopDongDoiQuaiVat = 0;
    [SerializeField] private float banKinhPhatHienDongDoi = 3.2f;
    [SerializeField] private float khoangCachAnToanDongDoi = 1.35f;
    [SerializeField] private float thoiGianDuDoanVaCham = 0.75f;
    [SerializeField] private float tanSuatCapNhatDongDoi = 0.1f;
    [SerializeField] private float thoiGianGiuQuyenNhuongDuong = 0.65f;
    [Range(0.25f, 0.9f)]
    [SerializeField] private float heSoTocDoKhiNhuongDuong = 0.55f;
    [SerializeField] private float thoiGianTamDungChoToiDa = 0.65f;

    [Header("8. Hien Thi Vung Quet & Duong Di Trong Scene (Gizmos)")]
    [SerializeField] private bool batDebugDuongDi = true;
    [SerializeField] private CheDoHienThiGizmosDuongDi cheDoHienThiGizmos = CheDoHienThiGizmosDuongDi.TatCaQuai;
    [SerializeField] private bool hienThiVungNeTuongTrongScene = false;
    [SerializeField] private HealthSystem heThongMauCuaQuai;
    [SerializeField] private QuaiVatChieuCao boChieuCao;

    private static readonly int[] DirsX = { 1, -1, 0, 0, 1, 1, -1, -1 };
    private static readonly int[] DirsZ = { 0, 0, 1, -1, 1, -1, 1, -1 };
    private static readonly float[] DirCost = { 1f, 1f, 1f, 1f, 1.414f, 1.414f, 1.414f, 1.414f };
    private static readonly Collider[] OverlapNhaBuffer = new Collider[48];
    private static readonly Collider[] OverlapDongDoiBuffer = new Collider[24];
    private static readonly RaycastHit[] RaycastMatDatBuffer = new RaycastHit[16];

    private Vector3 huongDiHienTai = Vector3.zero;
    private Vector3 huongDieuChinhCuoi = Vector3.zero;
    private Vector3 huongNeDongDoiHienTai = Vector3.zero;
    private float heSoTocDoDieuChinhHienTai = 1f;
    private bool dangBiDongDoiChanDuong = false;
    private bool dangNhuongDuongChoDongDoi = false;
    private bool dangYeuCauTimLaiDuong = false;
    private bool dangBiKetHienTai = false;
    private float thoiDiemCapNhatDongDoiFloat = 0f;
    private int dongDoiDangGiuQuyenId = 0;
    private float thoiDiemHetHanQuyenNhuong = 0f;
    private float thoiDiemBatDauChoNhuong = 0f;
    private int soLanBiChanBoiDongDoiLienTiep = 0;

    private Vector3 viTriNupHienTai = Vector3.zero;
    private Vector3 viTriPlayerKhiChonNup = Vector3.zero;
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

    private readonly List<Vector3> duongDiHienTai = new List<Vector3>(64);
    private readonly List<Vector3> doanToiCuaTam = new List<Vector3>(32);
    private readonly List<Vector3> doanVaoTrongTam = new List<Vector3>(32);
    private readonly List<NutAStar> openBuffer = new List<NutAStar>(256);
    private readonly List<Vector3> rawPathBuffer = new List<Vector3>(64);
    private readonly List<HuongThatBaiTam> cacHuongThatBai = new List<HuongThatBaiTam>(8);
    private readonly HashSet<long> oLuoiThatBaiTam = new HashSet<long>();
    private float thoiDiemXoaOLuoiThatBai = 0f;

    private bool[,] walkCacheBuffer;
    private bool[,] visitedCacheBuffer;
    private bool[,] closedBuffer;
    private float[,] gScoreBuffer;
    private int cachedGridSize = -1;

    private int chiSoNutHienTai = 0;
    private Vector3 dichDaLapDuong = Vector3.zero;
    private Vector3 mucTieuDebugHienTai = Vector3.zero;
    private bool coMucTieuDebug = false;
    private bool coDuongDiHopLe = false;
    private bool khongCoDuongToiDich = false;
    private Vector3 diemTiepCanGanNhat = Vector3.zero;
    private bool coDiemTiepCanGanNhat = false;
    private Vector3 diemTimKiemKhuVuc = Vector3.zero;
    private bool coDiemTimKiemKhuVuc = false;
    private float thoiDiemDoiDiemTimKiem = 0f;
    private float thoiDiemCoTheTinhLaiDuong = 0f;
    private int soLanTinhLaiLienTiep = 0;
    private float thoiDiemResetDemTinhLai = 0f;

    private Vector3 viTriMocKiemTraKet = Vector3.zero;
    private float thoiDiemBatDauTheoDoiKet = 0f;
    private bool dangTheoDoiKet = false;
    private int soLanDaThuKhiKet = 0;
    private float thoiDiemHetHanTamNgungDoLoi = 0f;
    private readonly Dictionary<int, float> diemTuanTraTamBoQua = new Dictionary<int, float>();

    public Vector3 HuongDiHienTai => huongDieuChinhCuoi.sqrMagnitude > 0.0001f ? huongDieuChinhCuoi : huongDiHienTai;
    public float HeSoTocDoDieuChinhHienTai => heSoTocDoDieuChinhHienTai;
    public bool DangBiDongDoiChanDuong => dangBiDongDoiChanDuong;
    public bool DangNhuongDuongChoDongDoi => dangNhuongDuongChoDongDoi;
    public bool DangBiChanDuong => dangBiChanDuong;
    public bool UuTienNupSauTuong => uuTienNupSauTuong;
    public bool CoViTriNupHopLe => coViTriNupHopLe;
    public Vector3 ViTriNupHienTai => viTriNupHienTai;
    public TrangThaiMatDatPhiaTruoc TrangThaiMatDatHienTai => trangThaiMatDatHienTai;
    public bool KhongCoDuongToiDich => khongCoDuongToiDich;
    public bool CoDiemTiepCanGanNhat => coDiemTiepCanGanNhat;
    public Vector3 DiemTiepCanGanNhat => diemTiepCanGanNhat;
    public bool DangTamNgungDoHetDiem => Time.time < thoiDiemHetHanTamNgungDoLoi;
    public float BanKinhKiemTraThanQuai => LayBanKinhThanThucTe();

    public int LayMaskTuongVatCan() => lopTuongVatCan.value;

    public int LayMaskMatDatHopLe() => lopMatDatHopLe.value != 0 ? lopMatDatHopLe.value : ~0;

    private bool CoCauHinhTuongVatCan() => lopTuongVatCan.value != 0;

    private float LayBanKinhThanThucTe()
    {
        if (boChieuCao != null)
        {
            return Mathf.Max(0.22f, boChieuCao.LayBanKinhThanThucTe());
        }

        float r = Mathf.Max(0.22f, banKinhKiemTra);
        if (cacColliderCuaQuai != null)
        {
            for (int i = 0; i < cacColliderCuaQuai.Length; i++)
            {
                Collider col = cacColliderCuaQuai[i];
                if (col == null || !col.enabled || col.isTrigger) continue;
                float rCol = Mathf.Max(col.bounds.extents.x, col.bounds.extents.z);
                if (rCol > 0.05f)
                {
                    r = Mathf.Max(r, rCol);
                }
            }
        }
        return r;
    }

    private float LayChieuCaoThanKiemTra()
    {
        if (boChieuCao != null)
        {
            return Mathf.Max(1.0f, boChieuCao.LayChieuCaoThanThucTe());
        }

        float h = Mathf.Max(1.0f, doCaoKiemTra * 1.4f);
        if (cacColliderCuaQuai != null)
        {
            for (int i = 0; i < cacColliderCuaQuai.Length; i++)
            {
                Collider col = cacColliderCuaQuai[i];
                if (col == null || !col.enabled || col.isTrigger) continue;
                float topOffset = col.bounds.max.y - transform.position.y;
                if (topOffset > 0.2f)
                {
                    h = Mathf.Max(h, topOffset);
                }
            }
        }
        return h;
    }

    private void DamBaoBoNhoAStar(int gridSize)
    {
        if (cachedGridSize == gridSize && walkCacheBuffer != null) return;
        cachedGridSize = gridSize;
        walkCacheBuffer = new bool[gridSize, gridSize];
        visitedCacheBuffer = new bool[gridSize, gridSize];
        closedBuffer = new bool[gridSize, gridSize];
        gScoreBuffer = new float[gridSize, gridSize];
    }

    private static long MaHoaOLuoi(int gx, int gz) => ((long)gx << 32) ^ (uint)gz;

    private void DonDepDuLieuThatBaiTam()
    {
        for (int i = cacHuongThatBai.Count - 1; i >= 0; i--)
        {
            if (Time.time >= cacHuongThatBai[i].hetHan)
            {
                cacHuongThatBai.RemoveAt(i);
            }
        }

        if (oLuoiThatBaiTam.Count > 0 && Time.time >= thoiDiemXoaOLuoiThatBai)
        {
            oLuoiThatBaiTam.Clear();
        }
    }

    public void GhiNhanHuongThatBaiTam(Vector3 huong, float thoiGianGhiNhan = 1.6f)
    {
        Vector3 ngang = new Vector3(huong.x, 0f, huong.z);
        if (ngang.sqrMagnitude <= 0.0001f) return;
        ngang.Normalize();

        float hetHanMoi = Time.time + Mathf.Max(0.3f, thoiGianGhiNhan);
        for (int i = 0; i < cacHuongThatBai.Count; i++)
        {
            if (Vector3.Dot(cacHuongThatBai[i].huongNgang, ngang) >= 0.85f)
            {
                HuongThatBaiTam capNhat = cacHuongThatBai[i];
                capNhat.huongNgang = ngang;
                capNhat.hetHan = Mathf.Max(capNhat.hetHan, hetHanMoi);
                cacHuongThatBai[i] = capNhat;
                return;
            }
        }

        if (cacHuongThatBai.Count >= 8) cacHuongThatBai.RemoveAt(0);
        cacHuongThatBai.Add(new HuongThatBaiTam { huongNgang = ngang, hetHan = hetHanMoi });
    }

    private bool LaHuongBiGhiNhanThatBai(Vector3 huong)
    {
        Vector3 ngang = new Vector3(huong.x, 0f, huong.z);
        if (ngang.sqrMagnitude <= 0.0001f) return false;
        ngang.Normalize();

        for (int i = 0; i < cacHuongThatBai.Count; i++)
        {
            if (Time.time < cacHuongThatBai[i].hetHan && Vector3.Dot(cacHuongThatBai[i].huongNgang, ngang) >= 0.82f)
            {
                return true;
            }
        }
        return false;
    }

    private void GhiNhanOLuoiThatBaiTam(int gx, int gz, float thoiGian = 2.0f)
    {
        oLuoiThatBaiTam.Add(MaHoaOLuoi(gx, gz));
        thoiDiemXoaOLuoiThatBai = Mathf.Max(thoiDiemXoaOLuoiThatBai, Time.time + Mathf.Max(0.4f, thoiGian));
    }

    public void VoHieuHoaTuyenDuongHienTai(bool ghiNhanDiemLoi = true, float thoiGianChoTinhLai = 0.12f)
    {
        if (ghiNhanDiemLoi && coDuongDiHopLe && chiSoNutHienTai < duongDiHienTai.Count)
        {
            Vector3 huongLoi = duongDiHienTai[chiSoNutHienTai] - transform.position;
            huongLoi.y = 0f;
            if (huongLoi.sqrMagnitude > 0.01f)
            {
                GhiNhanHuongThatBaiTam(huongLoi, 1.5f);
            }
        }

        coDuongDiHopLe = false;
        duongDiHienTai.Clear();
        chiSoNutHienTai = 0;
        huongDiHienTai = Vector3.zero;
        huongDieuChinhCuoi = Vector3.zero;
        dangYeuCauTimLaiDuong = true;
        thoiDiemCoTheTinhLaiDuong = Time.time + Mathf.Max(0.05f, thoiGianChoTinhLai);
    }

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
        gocLechQuetRieng = Random.Range(0f, 360f);
        chieuQuetUuTien = Random.value < 0.5f ? -1 : 1;
        thoiDiemCapNhatTiepTheo = Time.time + Random.Range(0f, Mathf.Max(0.05f, tanSuatCapNhatDuongDi));
        thoiDiemCapNhatDongDoiFloat = Time.time + Random.Range(0f, Mathf.Max(0.04f, tanSuatCapNhatDongDoi));
        thoiDiemTimKiemNupTiepTheo = Time.time + Random.Range(0.05f, 0.5f);
        thoiDiemCoTheTinhLaiDuong = Time.time + Random.Range(0f, Mathf.Max(0.05f, thoiGianChoTinhLaiDuong));
        viTriMocKiemTraKet = transform.position;
        thoiDiemBatDauTheoDoiKet = Time.time;
    }

    private void OnValidate()
    {
        khoangCachKiemTraVatCan = Mathf.Max(0.2f, khoangCachKiemTraVatCan);
        banKinhKiemTra = Mathf.Max(0.08f, banKinhKiemTra);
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
        banKinhLuoiAStar = Mathf.Clamp(banKinhLuoiAStar, 5f, 60f);
        gioiHanNutAStar = Mathf.Clamp(gioiHanNutAStar, 200, 4000);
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
        banKinhPhatHienDongDoi = Mathf.Max(0.8f, banKinhPhatHienDongDoi);
        khoangCachAnToanDongDoi = Mathf.Max(0.4f, khoangCachAnToanDongDoi);
        thoiGianDuDoanVaCham = Mathf.Clamp(thoiGianDuDoanVaCham, 0.15f, 2.5f);
        tanSuatCapNhatDongDoi = Mathf.Clamp(tanSuatCapNhatDongDoi, 0.04f, 0.5f);
        thoiGianGiuQuyenNhuongDuong = Mathf.Clamp(thoiGianGiuQuyenNhuongDuong, 0.2f, 2.5f);
        thoiGianTamDungChoToiDa = Mathf.Clamp(thoiGianTamDungChoToiDa, 0.2f, 2.0f);
    }

    public Vector3 TinhDiemTruyDuoiCoGianCach(Transform mucTieu, Vector3 diemGoc)
    {
        if (mucTieu == null) return diemGoc;

        Vector3 huongTuMucTieu = transform.position - mucTieu.position;
        huongTuMucTieu.y = 0f;
        if (huongTuMucTieu.sqrMagnitude <= 0.04f)
        {
            float rad = (gocLechQuetRieng + (GetInstanceID() % 7) * 51.4f) * Mathf.Deg2Rad;
            huongTuMucTieu = new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad));
        }
        else
        {
            huongTuMucTieu.Normalize();
        }

        int slotLech = ((GetInstanceID() & 1) == 0 ? 1 : -1) * (1 + (Mathf.Abs(GetInstanceID()) % 2));
        Vector3 huongGian = Quaternion.AngleAxis(slotLech * 22f, Vector3.up) * huongTuMucTieu;
        huongGian.y = 0f;
        huongGian.Normalize();

        float banKinhGian = Mathf.Max(0.75f, khoangCachAnToanDongDoi * 0.95f);
        Vector3 diemGian = diemGoc + huongGian * banKinhGian;
        diemGian.y = diemGoc.y;

        if (DiemNupKhongNamTrongVatCan(diemGian) && CoDoanDuongKhongXuyenTuong(diemGoc, diemGian))
        {
            return diemGian;
        }

        return diemGoc;
    }

    public Vector3 ApDungNeTranhDongDoiVaNhuongDuong(
        Vector3 huongDuong,
        float tocDoCoSo,
        bool dangTruyDuoi,
        out float heSoTocDo)
    {
        heSoTocDo = 1f;
        dangBiDongDoiChanDuong = false;
        dangNhuongDuongChoDongDoi = false;

        Vector3 huongGoc = new Vector3(huongDuong.x, 0f, huongDuong.z);
        if (huongGoc.sqrMagnitude <= 0.0001f)
        {
            huongDieuChinhCuoi = Vector3.zero;
            huongNeDongDoiHienTai = Vector3.zero;
            heSoTocDoDieuChinhHienTai = 1f;
            return Vector3.zero;
        }
        huongGoc.Normalize();

        if (!batNeTranhDongDoi)
        {
            huongDieuChinhCuoi = huongGoc;
            huongNeDongDoiHienTai = Vector3.zero;
            heSoTocDoDieuChinhHienTai = 1f;
            return huongGoc;
        }

        if (Time.time < thoiDiemCapNhatDongDoiFloat && huongDieuChinhCuoi.sqrMagnitude > 0.0001f)
        {
            heSoTocDo = heSoTocDoDieuChinhHienTai;
            dangBiDongDoiChanDuong = heSoTocDoDieuChinhHienTai < 0.99f;
            dangNhuongDuongChoDongDoi = dangBiDongDoiChanDuong;
            return huongDieuChinhCuoi;
        }

        thoiDiemCapNhatDongDoiFloat = Time.time + Mathf.Max(0.04f, tanSuatCapNhatDongDoi) * Random.Range(0.85f, 1.15f);

        float rQuet = Mathf.Max(banKinhPhatHienDongDoi, khoangCachAnToanDongDoi + tocDoCoSo * thoiGianDuDoanVaCham);
        int maskQuet = lopDongDoiQuaiVat.value != 0 ? lopDongDoiQuaiVat.value : ~0;
        int soHit = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up * Mathf.Max(0.4f, doCaoKiemTra), rQuet, OverlapDongDoiBuffer, maskQuet, QueryTriggerInteraction.Ignore);

        Vector3 lucTach = Vector3.zero;
        bool coXungDotTrucTiep = false;
        bool phaiNhuongDuong = false;
        int idDongDoiCan = 0;
        bool nguocChieuVoiDongDoi = false;

        for (int i = 0; i < soHit; i++)
        {
            Collider col = OverlapDongDoiBuffer[i];
            if (col == null || LaColliderCuaChinhQuai(col)) continue;

            QuaiVatTimDuong dongDoi = col.GetComponentInParent<QuaiVatTimDuong>();
            if (dongDoi == null || dongDoi == this) continue;
            if (dongDoi.heThongMauCuaQuai != null && dongDoi.heThongMauCuaQuai.DaChet) continue;

            Vector3 lech = transform.position - dongDoi.transform.position;
            lech.y = 0f;
            float kc = lech.magnitude;
            if (kc <= 0.0001f) continue;

            Vector3 huongTuDongDoi = lech / kc;
            Vector3 huongDongDoi = dongDoi.huongDiHienTai;
            huongDongDoi.y = 0f;
            float tocDoDongDoi = huongDongDoi.sqrMagnitude > 0.001f ? tocDoCoSo * dongDoi.heSoTocDoDieuChinhHienTai : 0f;
            if (huongDongDoi.sqrMagnitude > 0.001f) huongDongDoi.Normalize();

            Vector3 vanTocTa = huongGoc * tocDoCoSo;
            Vector3 vanTocBan = huongDongDoi * tocDoDongDoi;
            Vector3 vanTocTuongDoi = vanTocTa - vanTocBan;
            Vector3 viTriTuongDoi = dongDoi.transform.position - transform.position;
            viTriTuongDoi.y = 0f;
            Vector3 huongToiBan = viTriTuongDoi.sqrMagnitude > 0.0001f ? viTriTuongDoi.normalized : -huongTuDongDoi;

            float tocDoTiepCan = Vector3.Dot(vanTocTuongDoi, huongToiBan);
            bool sapVaCham = kc < khoangCachAnToanDongDoi * 1.15f;
            if (!sapVaCham && tocDoTiepCan > 0.05f)
            {
                Vector3 diemChamTa = transform.position + vanTocTa * thoiGianDuDoanVaCham;
                Vector3 diemChamBan = dongDoi.transform.position + vanTocBan * thoiGianDuDoanVaCham;
                diemChamTa.y = 0f;
                diemChamBan.y = 0f;
                if (Vector3.Distance(diemChamTa, diemChamBan) < khoangCachAnToanDongDoi * 1.05f)
                {
                    sapVaCham = true;
                }
            }

            if (kc < khoangCachAnToanDongDoi)
            {
                float mucDo = (khoangCachAnToanDongDoi - kc) / khoangCachAnToanDongDoi;
                lucTach += huongTuDongDoi * (mucDo * 1.65f);
            }

            bool dangDiNguocChieu = Vector3.Dot(huongGoc, huongDongDoi) < -0.35f && Vector3.Dot(huongGoc, huongToiBan) > 0.45f;
            bool dangChanTruocMat = Vector3.Dot(huongGoc, huongToiBan) > 0.55f && kc < khoangCachAnToanDongDoi * 1.55f;

            if (sapVaCham || dangDiNguocChieu || dangChanTruocMat)
            {
                coXungDotTrucTiep = true;
                int banId = dongDoi.GetInstanceID();

                if (Time.time < thoiDiemHetHanQuyenNhuong && dongDoiDangGiuQuyenId == banId)
                {
                    phaiNhuongDuong = true;
                    idDongDoiCan = banId;
                    if (dangDiNguocChieu) nguocChieuVoiDongDoi = true;
                }
                else
                {
                    bool banUuTienHon = QuyetDinhDongDoiCoQuyenDiTruoc(dongDoi, dangTruyDuoi, dangDiNguocChieu);
                    if (banUuTienHon)
                    {
                        phaiNhuongDuong = true;
                        idDongDoiCan = banId;
                        dongDoiDangGiuQuyenId = banId;
                        thoiDiemHetHanQuyenNhuong = Time.time + Mathf.Max(0.2f, thoiGianGiuQuyenNhuongDuong) * Random.Range(0.9f, 1.2f);
                        if (dangDiNguocChieu) nguocChieuVoiDongDoi = true;
                    }
                }

                Vector3 huongBenPhai = Vector3.Cross(Vector3.up, huongGoc).normalized;
                float dauBen = Vector3.Dot(huongBenPhai, huongTuDongDoi) >= 0f ? 1f : -1f;
                lucTach += huongBenPhai * (dauBen * 0.95f);
            }
        }

        if (!coXungDotTrucTiep && lucTach.sqrMagnitude <= 0.0001f)
        {
            soLanBiChanBoiDongDoiLienTiep = 0;
            dangNhuongDuongChoDongDoi = false;
            huongNeDongDoiHienTai = Vector3.zero;
            heSoTocDo = 1f;
            huongDieuChinhCuoi = huongGoc;
            heSoTocDoDieuChinhHienTai = 1f;
            return huongGoc;
        }

        Vector3 huongNe = huongGoc + lucTach * 0.75f;
        huongNe.y = 0f;
        if (huongNe.sqrMagnitude > 0.001f) huongNe.Normalize();
        else huongNe = huongGoc;

        bool giuTienTrienDuong = Vector3.Dot(huongNe, huongGoc) >= 0.45f;
        int maskTuong = LayMaskTuongVatCan();
        float kcKiemTra = Mathf.Max(0.75f, khoangCachKiemTraVatCan * 0.7f);
        bool huongNeAnToan = giuTienTrienDuong &&
                             (!CoCauHinhTuongVatCan() ||
                              (!BiChanTheoHuong(transform.position + Vector3.up * doCaoKiemTra, huongNe, kcKiemTra, maskTuong) &&
                               CoDoanDuongKhongXuyenTuong(transform.position, transform.position + huongNe * kcKiemTra))) &&
                             KiemTraMatDatTheoHuongDi(huongNe) != TrangThaiMatDatPhiaTruoc.NguyHiemVuc;

        if (!huongNeAnToan)
        {
            huongNe = huongGoc;
            phaiNhuongDuong = true;
        }

        if (phaiNhuongDuong)
        {
            if (soLanBiChanBoiDongDoiLienTiep == 0)
            {
                thoiDiemBatDauChoNhuong = Time.time;
            }
            soLanBiChanBoiDongDoiLienTiep++;

            float thoiGianChoHienTai = Time.time - thoiDiemBatDauChoNhuong;
            if (thoiGianChoHienTai >= thoiGianTamDungChoToiDa && huongNe.sqrMagnitude > 0.001f)
            {
                thoiDiemBatDauChoNhuong = Time.time;
                thoiDiemHetHanQuyenNhuong = Time.time + 0.25f;
                dangNhuongDuongChoDongDoi = false;
                dangBiDongDoiChanDuong = false;
                heSoTocDo = 0.75f;
            }
            else
            {
                dangNhuongDuongChoDongDoi = true;
                dangBiDongDoiChanDuong = true;
                heSoTocDo = (thoiGianChoHienTai < thoiGianTamDungChoToiDa * 0.5f && nguocChieuVoiDongDoi && idDongDoiCan != 0)
                    ? 0.15f
                    : Mathf.Max(0.25f, heSoTocDoKhiNhuongDuong);
            }
        }
        else
        {
            soLanBiChanBoiDongDoiLienTiep = 0;
            dangNhuongDuongChoDongDoi = false;
            dangBiDongDoiChanDuong = coXungDotTrucTiep;
            heSoTocDo = coXungDotTrucTiep ? 0.85f : 1f;
        }

        huongNeDongDoiHienTai = huongNe;
        huongDieuChinhCuoi = huongNe;
        heSoTocDoDieuChinhHienTai = heSoTocDo;
        return huongNe;
    }

    private bool QuyetDinhDongDoiCoQuyenDiTruoc(QuaiVatTimDuong dongDoi, bool taDangTruyDuoi, bool dangDiNguocChieu)
    {
        if (dongDoi.soLanBiChanBoiDongDoiLienTiep != soLanBiChanBoiDongDoiLienTiep)
        {
            return dongDoi.soLanBiChanBoiDongDoiLienTiep < soLanBiChanBoiDongDoiLienTiep;
        }

        if (taDangTruyDuoi != dongDoi.dangBiDongDoiChanDuong)
        {
            return !dongDoi.dangBiDongDoiChanDuong;
        }

        if (dangDiNguocChieu)
        {
            return dongDoi.GetInstanceID() < GetInstanceID();
        }

        return dongDoi.GetInstanceID() < GetInstanceID();
    }

    public bool DaToiDiem(Vector3 viTriDich)
    {
        Vector3 lech = viTriDich - transform.position;
        lech.y = 0f;
        return lech.sqrMagnitude <= nguongToiDich * nguongToiDich;
    }

    public Vector3 ChuanHoaDichTheoMatDat(Vector3 viTriMucTieu, bool mucTieuTrenKhong = false)
    {
        int maskDat = LayMaskMatDatHopLe();
        int maskKhongTuong = CoCauHinhTuongVatCan() ? (~LayMaskTuongVatCan() & maskDat) : maskDat;
        if (maskKhongTuong == 0) maskKhongTuong = maskDat;

        float caoDiem = mucTieuTrenKhong ? Mathf.Max(2.5f, viTriMucTieu.y - transform.position.y + 2f) : 2.5f;
        Vector3 diemCao = new Vector3(viTriMucTieu.x, Mathf.Max(viTriMucTieu.y, transform.position.y) + caoDiem, viTriMucTieu.z);
        float doDaiTia = Mathf.Max(4f, diemCao.y - transform.position.y + Mathf.Max(2f, khoangCachRaycastMatDat));

        int soHit = Physics.RaycastNonAlloc(diemCao, Vector3.down, RaycastMatDatBuffer, doDaiTia, maskKhongTuong, QueryTriggerInteraction.Ignore);
        bool coDat = false;
        Vector3 diemDatTotNhat = viTriMucTieu;
        float chenhYBeNhat = float.MaxValue;

        for (int i = 0; i < soHit; i++)
        {
            RaycastHit hit = RaycastMatDatBuffer[i];
            if (hit.collider == null || LaColliderCuaChinhQuai(hit.collider)) continue;
            if (Vector3.Angle(hit.normal, Vector3.up) > doDocToiDaMatDat) continue;

            float chenhY = Mathf.Abs(hit.point.y - transform.position.y);
            if (chenhY < chenhYBeNhat)
            {
                chenhYBeNhat = chenhY;
                diemDatTotNhat = new Vector3(viTriMucTieu.x, hit.point.y, viTriMucTieu.z);
                coDat = true;
            }
        }

        if (!coDat)
        {
            diemDatTotNhat = new Vector3(viTriMucTieu.x, transform.position.y, viTriMucTieu.z);
        }

        if (!DiemNupKhongNamTrongVatCan(diemDatTotNhat))
        {
            Vector3 huongLui = transform.position - diemDatTotNhat;
            huongLui.y = 0f;
            if (huongLui.sqrMagnitude > 0.001f)
            {
                huongLui.Normalize();
                float rBuoc = Mathf.Max(0.55f, LayBanKinhThanThucTe() * 2.0f);
                for (int k = 1; k <= 5; k++)
                {
                    Vector3 thu = diemDatTotNhat + huongLui * (rBuoc * k);
                    thu.y = diemDatTotNhat.y;
                    if (DiemNupKhongNamTrongVatCan(thu) && CoDoanDuongKhongXuyenTuong(transform.position, thu))
                    {
                        return thu;
                    }
                }
            }
        }

        return diemDatTotNhat;
    }

    public bool LayDiemTimKiemQuanhKhuVuc(Vector3 viTriTam, out Vector3 diemTimKiem)
    {
        DonDepDuLieuThatBaiTam();
        diemTimKiem = viTriTam;
        if (coDiemTimKiemKhuVuc && Time.time < thoiDiemDoiDiemTimKiem && DiemNupKhongNamTrongVatCan(diemTimKiemKhuVuc))
        {
            diemTimKiem = diemTimKiemKhuVuc;
            return true;
        }

        float banKinhQuet = Mathf.Clamp(banKinhLuoiAStar * 0.45f, 3.0f, 10.5f);
        for (int i = 0; i < 16; i++)
        {
            float goc = (gocLechQuetRieng + i * 22.5f * chieuQuetUuTien) * Mathf.Deg2Rad;
            float r = banKinhQuet * (0.35f + 0.65f * ((i % 3) / 2f));
            Vector3 ungVien = viTriTam + new Vector3(Mathf.Cos(goc) * r, 0f, Mathf.Sin(goc) * r);
            Vector3 chuanHoa = ChuanHoaDichTheoMatDat(ungVien, false);

            Vector3 huongToiUngVien = chuanHoa - transform.position;
            huongToiUngVien.y = 0f;
            if (huongToiUngVien.sqrMagnitude > 0.01f && LaHuongBiGhiNhanThatBai(huongToiUngVien))
            {
                continue;
            }

            if (DiemNupKhongNamTrongVatCan(chuanHoa) && ThuChayAStar(transform.position, chuanHoa, out _))
            {
                diemTimKiemKhuVuc = chuanHoa;
                coDiemTimKiemKhuVuc = true;
                thoiDiemDoiDiemTimKiem = Time.time + 1.4f;
                diemTimKiem = diemTimKiemKhuVuc;
                return true;
            }
        }

        coDiemTimKiemKhuVuc = false;
        return false;
    }

    public Vector3 LayHuongDiDen(Vector3 viTriDich)
    {
        mucTieuDebugHienTai = viTriDich;
        coMucTieuDebug = true;

        if (heThongMauCuaQuai != null && heThongMauCuaQuai.DaChet)
        {
            huongDiHienTai = Vector3.zero;
            huongDieuChinhCuoi = Vector3.zero;
            huongNeDongDoiHienTai = Vector3.zero;
            heSoTocDoDieuChinhHienTai = 1f;
            dangYeuCauTimLaiDuong = false;
            return Vector3.zero;
        }

        DonDepDuLieuThatBaiTam();

        if (Time.time >= thoiDiemCapNhatTiepTheo)
        {
            float nhip = Mathf.Max(0.05f, tanSuatCapNhatDuongDi);
            thoiDiemCapNhatTiepTheo = Time.time + nhip * Random.Range(0.85f, 1.15f);
            huongDiHienTai = TinhHuongTheoDuongHoacAnToan(viTriDich);
            huongDieuChinhCuoi = huongDiHienTai;
        }

        return huongDiHienTai;
    }

    public bool LaDiemTuanTraTamBoQua(int chiSoDiem)
    {
        if (chiSoDiem < 0) return false;
        if (diemTuanTraTamBoQua.TryGetValue(chiSoDiem, out float thoiDiemHetHan))
        {
            if (Time.time < thoiDiemHetHan) return true;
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
        dangBiKetHienTai = false;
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
            dangBiKetHienTai = false;
            return false;
        }

        if (dangNhuongDuongChoDongDoi || dangBiDongDoiChanDuong)
        {
            viTriMocKiemTraKet = transform.position;
            thoiDiemBatDauTheoDoiKet = Time.time;
            dangBiKetHienTai = false;
            return false;
        }

        if (!dangTheoDoiKet)
        {
            dangTheoDoiKet = true;
            dangBiKetHienTai = false;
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
            dangBiKetHienTai = false;
            return false;
        }

        dangBiKetHienTai = true;
        if (huongDiHienTai.sqrMagnitude > 0.001f)
        {
            GhiNhanHuongThatBaiTam(huongDiHienTai, 1.8f);
        }

        soLanDaThuKhiKet++;
        chieuQuetUuTien = -chieuQuetUuTien;
        coDiemTimKiemKhuVuc = false;
        thoiDiemCoTheTinhLaiDuong = 0f;
        coDuongDiHopLe = false;
        duongDiHienTai.Clear();
        chiSoNutHienTai = 0;
        dangYeuCauTimLaiDuong = true;
        LapKeHoachDuongDi(diemDichHienTai, force: true);

        if (soLanDaThuKhiKet >= Mathf.Max(1, soLanThuTimDuongKhiKet) || khongCoDuongToiDich)
        {
            soLanDaThuKhiKet = 0;
            dangTheoDoiKet = false;
            canChuyenDiemTuanTra = true;
        }

        return true;
    }

    private bool XacThucTuyenDuongHopLe(List<Vector3> tuyenDuong, int viTriBatDau)
    {
        if (tuyenDuong == null || tuyenDuong.Count == 0 || viTriBatDau >= tuyenDuong.Count)
        {
            return false;
        }

        Vector3 diemTruoc = transform.position;
        for (int i = viTriBatDau; i < tuyenDuong.Count; i++)
        {
            Vector3 wp = tuyenDuong[i];
            if (!DiemNupKhongNamTrongVatCan(wp) || !CoDoanDuongKhongXuyenTuong(diemTruoc, wp))
            {
                return false;
            }
            diemTruoc = wp;
        }

        return true;
    }

    private bool CoDoanDuongKhongXuyenTuong(Vector3 diemA, Vector3 diemB)
    {
        if (!CoCauHinhTuongVatCan()) return true;

        Vector3 lech = diemB - diemA;
        lech.y = 0f;
        float kc = lech.magnitude;
        if (kc <= 0.01f) return true;

        Vector3 huong = lech / kc;
        float rKiemTra = LayBanKinhThanThucTe();
        float yThap = Mathf.Min(diemA.y, diemB.y) + Mathf.Max(0.35f, doCaoKiemTra * 0.65f);
        float yCao = Mathf.Max(diemA.y, diemB.y) + LayChieuCaoThanKiemTra();
        int maskTuong = LayMaskTuongVatCan();

        int soBuocKiemTra = Mathf.Clamp(Mathf.CeilToInt(kc / Mathf.Max(0.35f, rKiemTra)), 1, 8);
        for (int s = 1; s <= soBuocKiemTra; s++)
        {
            Vector3 diemMau = Vector3.Lerp(diemA, diemB, (float)s / soBuocKiemTra);
            if (!DiemNupKhongNamTrongVatCan(diemMau)) return false;
        }

        Vector3 p1 = new Vector3(diemA.x, yThap, diemA.z);
        Vector3 p2 = new Vector3(diemA.x, yCao, diemA.z);
        if (Physics.CapsuleCast(p1, p2, rKiemTra, huong, out _, kc, maskTuong, QueryTriggerInteraction.Ignore))
        {
            return false;
        }

        Vector3 pMidA = new Vector3(diemA.x, Mathf.Min(diemA.y, diemB.y) + Mathf.Max(0.45f, doCaoKiemTra), diemA.z);
        return !Physics.SphereCast(pMidA, rKiemTra, huong, out _, kc, maskTuong, QueryTriggerInteraction.Ignore);
    }

    private Vector3 TinhHuongTheoDuongHoacAnToan(Vector3 viTriDich)
    {
        if (!suDungPathfindingVaVaoNha)
        {
            return TinhHuongAnToan(viTriDich);
        }

        if (Time.time >= thoiDiemResetDemTinhLai)
        {
            soLanTinhLaiLienTiep = 0;
        }

        bool dichThayDoiLon = Vector3.Distance(
            new Vector3(dichDaLapDuong.x, 0f, dichDaLapDuong.z),
            new Vector3(viTriDich.x, 0f, viTriDich.z)
        ) > Mathf.Max(0.2f, nguongDichChuyenTinhLaiDuong);

        bool duongHetHanHoacChuaCo = !coDuongDiHopLe || duongDiHienTai.Count == 0 || chiSoNutHienTai >= duongDiHienTai.Count;
        bool tuyenDuongBiLoiGiuaChung = false;

        if (!duongHetHanHoacChuaCo)
        {
            while (chiSoNutHienTai < duongDiHienTai.Count)
            {
                Vector3 nutTam = duongDiHienTai[chiSoNutHienTai];
                Vector3 huongNut = nutTam - transform.position;
                huongNut.y = 0f;
                float kcNut = huongNut.magnitude;

                if (kcNut <= Mathf.Max(nguongToiDich, kichThuocOLuoiAStar * 0.65f))
                {
                    chiSoNutHienTai++;
                    continue;
                }

                if (kcNut > 0.05f && CoCauHinhTuongVatCan())
                {
                    int maskTuong = LayMaskTuongVatCan();
                    float kcDo = Mathf.Min(kcNut, Mathf.Max(khoangCachKiemTraVatCan, kichThuocOLuoiAStar * 1.35f));
                    if (BiChanTheoHuong(transform.position + Vector3.up * doCaoKiemTra, huongNut / kcNut, kcDo, maskTuong) ||
                        !CoDoanDuongKhongXuyenTuong(transform.position, nutTam))
                    {
                        tuyenDuongBiLoiGiuaChung = true;
                        GhiNhanHuongThatBaiTam(huongNut / kcNut, 1.5f);
                    }
                }
                break;
            }

            duongHetHanHoacChuaCo = chiSoNutHienTai >= duongDiHienTai.Count;
        }

        if (!duongHetHanHoacChuaCo && !tuyenDuongBiLoiGiuaChung && !XacThucTuyenDuongHopLe(duongDiHienTai, chiSoNutHienTai))
        {
            tuyenDuongBiLoiGiuaChung = true;
        }

        if (tuyenDuongBiLoiGiuaChung)
        {
            VoHieuHoaTuyenDuongHienTai(ghiNhanDiemLoi: true, thoiGianChoTinhLai: 0.08f);
            duongHetHanHoacChuaCo = true;
        }

        bool choPhepTinhLai = Time.time >= thoiDiemCoTheTinhLaiDuong || tuyenDuongBiLoiGiuaChung;
        if ((duongHetHanHoacChuaCo || dichThayDoiLon) && choPhepTinhLai)
        {
            if (soLanTinhLaiLienTiep < 5)
            {
                soLanTinhLaiLienTiep++;
                thoiDiemResetDemTinhLai = Time.time + 1.5f;
                float choToiThieu = tuyenDuongBiLoiGiuaChung ? 0.14f : Mathf.Max(0.05f, thoiGianChoTinhLaiDuong);
                thoiDiemCoTheTinhLaiDuong = Time.time + choToiThieu * Random.Range(0.9f, 1.15f);
                dangYeuCauTimLaiDuong = true;
                LapKeHoachDuongDi(viTriDich, force: tuyenDuongBiLoiGiuaChung);
            }
        }

        if (coDuongDiHopLe && duongDiHienTai.Count > 0 && chiSoNutHienTai < duongDiHienTai.Count)
        {
            Vector3 diemBuocTiep = duongDiHienTai[chiSoNutHienTai];
            Vector3 huongBuoc = diemBuocTiep - transform.position;
            huongBuoc.y = 0f;
            if (huongBuoc.sqrMagnitude > 0.001f)
            {
                huongBuoc.Normalize();
                int maskTuong = LayMaskTuongVatCan();
                float kcDo = Mathf.Min(khoangCachKiemTraVatCan, Vector3.Distance(transform.position, diemBuocTiep));
                if ((!CoCauHinhTuongVatCan() || !BiChanTheoHuong(transform.position + Vector3.up * doCaoKiemTra, huongBuoc, kcDo, maskTuong)) &&
                    CoDoanDuongKhongXuyenTuong(transform.position, diemBuocTiep))
                {
                    dangBiChanDuong = false;
                    dangYeuCauTimLaiDuong = false;
                    return huongBuoc;
                }

                VoHieuHoaTuyenDuongHienTai(ghiNhanDiemLoi: true, thoiGianChoTinhLai: 0.1f);
            }
        }

        // Neu A* khong tim thay duong xa hoac o ngay sat muc tieu khong co vat can chan, dung TinhHuongAnToan de tranh bi dung im o diem gan
        Vector3 huongAnToan = TinhHuongAnToan(viTriDich);
        if (huongAnToan.sqrMagnitude > 0.001f)
        {
            return huongAnToan;
        }

        dangBiChanDuong = true;
        return Vector3.zero;
    }

    private void LapKeHoachDuongDi(Vector3 viTriDich, bool force)
    {
        dichDaLapDuong = viTriDich;
        khongCoDuongToiDich = false;
        coDiemTiepCanGanNhat = false;
        dangYeuCauTimLaiDuong = true;

        if (ThuTimNhaBaoQuanh(viTriDich, out Bounds boundsNha) && ThuTimLoiMoQuanhNha(boundsNha, viTriDich, out Vector3 diemCua, out Vector3 diemVaoTrong))
        {
            if (ThuChayAStar(transform.position, diemCua, out List<Vector3> a))
            {
                doanToiCuaTam.Clear();
                for (int i = 0; i < a.Count; i++) doanToiCuaTam.Add(a[i]);

                if (ThuChayAStar(diemVaoTrong, viTriDich, out List<Vector3> b))
                {
                    doanVaoTrongTam.Clear();
                    for (int i = 0; i < b.Count; i++) doanVaoTrongTam.Add(b[i]);

                    duongDiHienTai.Clear();
                    duongDiHienTai.AddRange(doanToiCuaTam);
                    duongDiHienTai.Add(diemVaoTrong);
                    for (int i = 0; i < doanVaoTrongTam.Count; i++)
                    {
                        duongDiHienTai.Add(doanVaoTrongTam[i]);
                    }

                    if (duongDiHienTai.Count > 0 && XacThucTuyenDuongHopLe(duongDiHienTai, 0))
                    {
                        chiSoNutHienTai = 0;
                        coDuongDiHopLe = true;
                        dangYeuCauTimLaiDuong = false;
                        return;
                    }
                }
            }
        }

        if (ThuChayAStar(transform.position, viTriDich, out List<Vector3> duongThangAStar))
        {
            duongDiHienTai.Clear();
            for (int i = 0; i < duongThangAStar.Count; i++)
            {
                duongDiHienTai.Add(duongThangAStar[i]);
            }

            if (duongDiHienTai.Count > 0 && XacThucTuyenDuongHopLe(duongDiHienTai, 0))
            {
                chiSoNutHienTai = 0;
                coDuongDiHopLe = true;
                dangYeuCauTimLaiDuong = false;
                return;
            }
        }

        coDuongDiHopLe = false;
        duongDiHienTai.Clear();
        khongCoDuongToiDich = true;

        if (ThuTimDiemTiepCanGanNhat(viTriDich, out Vector3 diemGanNhat))
        {
            diemTiepCanGanNhat = diemGanNhat;
            coDiemTiepCanGanNhat = true;
            if (ThuChayAStar(transform.position, diemGanNhat, out List<Vector3> duongTiepCan) && duongTiepCan.Count > 0)
            {
                for (int i = 0; i < duongTiepCan.Count; i++) duongDiHienTai.Add(duongTiepCan[i]);
                if (XacThucTuyenDuongHopLe(duongDiHienTai, 0))
                {
                    chiSoNutHienTai = 0;
                    coDuongDiHopLe = true;
                }
                else
                {
                    duongDiHienTai.Clear();
                }
            }
        }
    }

    private bool ThuTimNhaBaoQuanh(Vector3 diemKiemTra, out Bounds boundsNha)
    {
        boundsNha = default;
        if (!CoCauHinhTuongVatCan()) return false;
        int maskTuong = LayMaskTuongVatCan();

        float banKinhQuetNha = Mathf.Clamp(banKinhLuoiAStar * 0.55f, 5.0f, 18f);
        int soCol = Physics.OverlapSphereNonAlloc(diemKiemTra + Vector3.up * 0.5f, banKinhQuetNha, OverlapNhaBuffer, maskTuong, QueryTriggerInteraction.Ignore);
        bool timThay = false;
        Bounds hopTong = default;
        int soTuongHopLe = 0;

        for (int i = 0; i < soCol; i++)
        {
            Collider c = OverlapNhaBuffer[i];
            if (c == null || LaColliderCuaChinhQuai(c)) continue;

            Bounds b = c.bounds;
            if (Mathf.Max(b.size.x, b.size.z) >= 1.8f)
            {
                if (!timThay) { hopTong = b; timThay = true; }
                else hopTong.Encapsulate(b);
                soTuongHopLe++;
            }
        }

        if (!timThay || soTuongHopLe == 0) return false;
        if (hopTong.size.x < 2.5f && hopTong.size.z < 2.5f) return false;

        hopTong.Expand(new Vector3(1.5f, 0.8f, 1.5f));
        if (!hopTong.Contains(diemKiemTra + Vector3.up * 0.4f)) return false;

        boundsNha = hopTong;
        return true;
    }

    private bool ThuTimLoiMoQuanhNha(Bounds boundsNha, Vector3 viTriPlayer, out Vector3 diemLoiMoTotNhat, out Vector3 diemVaoTrongTotNhat)
    {
        diemLoiMoTotNhat = Vector3.zero;
        diemVaoTrongTotNhat = Vector3.zero;
        if (!CoCauHinhTuongVatCan()) return false;
        int maskTuong = LayMaskTuongVatCan();

        int soDiem = Mathf.Max(28, soDiemQuetVienNha);
        float totNhat = float.MaxValue;
        bool coLoiMo = false;
        float yKiemTra = transform.position.y + Mathf.Max(0.25f, doCaoKiemTra);
        float banKinhQuaCua = LayBanKinhThanThucTe();

        float minX = boundsNha.min.x;
        float maxX = boundsNha.max.x;
        float minZ = boundsNha.min.z;
        float maxZ = boundsNha.max.z;

        for (int i = 0; i < soDiem; i++)
        {
            float t = (float)i / soDiem;
            Vector3 diemVien;
            if (t < 0.25f) diemVien = new Vector3(Mathf.Lerp(minX, maxX, t / 0.25f), yKiemTra, minZ);
            else if (t < 0.5f) diemVien = new Vector3(maxX, yKiemTra, Mathf.Lerp(minZ, maxZ, (t - 0.25f) / 0.25f));
            else if (t < 0.75f) diemVien = new Vector3(Mathf.Lerp(maxX, minX, (t - 0.5f) / 0.25f), yKiemTra, maxZ);
            else diemVien = new Vector3(minX, yKiemTra, Mathf.Lerp(maxZ, minZ, (t - 0.75f) / 0.25f));

            Vector3 huongVaoTrong = viTriPlayer - diemVien;
            huongVaoTrong.y = 0f;
            if (huongVaoTrong.sqrMagnitude <= 0.01f) continue;
            huongVaoTrong.Normalize();

            Vector3 diemNgoai = diemVien - huongVaoTrong * Mathf.Max(1.0f, banKinhQuaCua * 2.0f);
            Vector3 diemTrong = diemVien + huongVaoTrong * Mathf.Max(1.1f, banKinhQuaCua * 2.1f);

            Vector3 diemNgoaiDat = new Vector3(diemNgoai.x, transform.position.y, diemNgoai.z);
            Vector3 diemTrongDat = new Vector3(diemTrong.x, transform.position.y, diemTrong.z);

            if (!DiemNupKhongNamTrongVatCan(diemNgoaiDat) || !DiemNupKhongNamTrongVatCan(diemTrongDat)) continue;

            float kcQuaCua = Vector3.Distance(diemNgoaiDat, diemTrongDat);
            bool thongQuaCua = !Physics.SphereCast(
                new Vector3(diemNgoaiDat.x, yKiemTra, diemNgoaiDat.z),
                banKinhQuaCua,
                huongVaoTrong,
                out _,
                kcQuaCua,
                maskTuong,
                QueryTriggerInteraction.Ignore
            );
            if (!thongQuaCua) continue;

            float chiPhi = Vector3.Distance(transform.position, diemNgoaiDat) * 1.15f +
                           Vector3.Distance(diemTrongDat, viTriPlayer) * 1.25f +
                           Vector3.Distance(diemVien, viTriPlayer) * 0.25f;

            if (chiPhi < totNhat)
            {
                totNhat = chiPhi;
                diemLoiMoTotNhat = diemNgoaiDat;
                diemVaoTrongTotNhat = diemTrongDat;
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

        if (!CoCauHinhTuongVatCan()) return false;
        int maskTuong = LayMaskTuongVatCan();
        float rThan = LayBanKinhThanThucTe();
        float doDaiKhaoSat = Mathf.Min(kcToiDich, banKinhLuoiAStar * 0.85f);

        if (Physics.SphereCast(
            transform.position + Vector3.up * doCaoKiemTra,
            rThan,
            huongToiDich,
            out RaycastHit hit,
            doDaiKhaoSat,
            maskTuong,
            QueryTriggerInteraction.Ignore))
        {
            Vector3 diemLui = hit.point - huongToiDich * Mathf.Max(1.0f, rThan * 2.0f);
            diemLui.y = transform.position.y;
            if (DiemNupKhongNamTrongVatCan(diemLui) && CoDoanDuongKhongXuyenTuong(transform.position, diemLui))
            {
                diemGanNhat = diemLui;
                return true;
            }
        }

        return false;
    }

    private bool ThuChayAStar(Vector3 diemBatDau, Vector3 diemKetThuc, out List<Vector3> ketQuaDuong)
    {
        ketQuaDuong = rawPathBuffer;
        ketQuaDuong.Clear();

        float cellSize = Mathf.Clamp(kichThuocOLuoiAStar, 0.35f, 2.5f);
        float radius = Mathf.Clamp(banKinhLuoiAStar, 5f, 60f);
        int halfExtent = Mathf.Clamp(Mathf.CeilToInt(radius / cellSize), 4, 52);
        int gridSize = halfExtent * 2 + 1;
        int maxNodes = Mathf.Clamp(gioiHanNutAStar, 200, 4000);

        DamBaoBoNhoAStar(gridSize);

        Vector3 origin = new Vector3(
            Mathf.Round(diemBatDau.x / cellSize) * cellSize,
            diemBatDau.y,
            Mathf.Round(diemBatDau.z / cellSize) * cellSize
        );

        int startX = halfExtent;
        int startZ = halfExtent;

        int rawGoalX = Mathf.RoundToInt((diemKetThuc.x - origin.x) / cellSize) + halfExtent;
        int rawGoalZ = Mathf.RoundToInt((diemKetThuc.z - origin.z) / cellSize) + halfExtent;

        if (rawGoalX < 0 || rawGoalX >= gridSize || rawGoalZ < 0 || rawGoalZ >= gridSize)
        {
            return false;
        }

        int goalX = rawGoalX;
        int goalZ = rawGoalZ;

        if (startX == goalX && startZ == goalZ)
        {
            if (DiemNupKhongNamTrongVatCan(diemKetThuc) && CoDoanDuongKhongXuyenTuong(diemBatDau, diemKetThuc))
            {
                ketQuaDuong.Add(diemKetThuc);
                return true;
            }
            return false;
        }

        bool coTuong = CoCauHinhTuongVatCan();
        int maskTuong = LayMaskTuongVatCan();
        float checkRadius = LayBanKinhThanThucTe();
        float yThap = diemBatDau.y + Mathf.Max(0.35f, doCaoKiemTra * 0.65f);
        float yCao = diemBatDau.y + LayChieuCaoThanKiemTra();
        int maskDat = LayMaskMatDatHopLe();
        float rayStartY = diemBatDau.y + Mathf.Max(0.2f, chieuCaoDiemKiemTraMatDat);
        float rayLen = Mathf.Max(0.5f, khoangCachRaycastMatDat);

        for (int z = 0; z < gridSize; z++)
        {
            for (int x = 0; x < gridSize; x++)
            {
                visitedCacheBuffer[x, z] = false;
                closedBuffer[x, z] = false;
                gScoreBuffer[x, z] = float.MaxValue;
            }
        }

        bool LaOThong(int gx, int gz)
        {
            if (gx < 0 || gx >= gridSize || gz < 0 || gz >= gridSize) return false;
            if (visitedCacheBuffer[gx, gz]) return walkCacheBuffer[gx, gz];

            visitedCacheBuffer[gx, gz] = true;

            if (oLuoiThatBaiTam.Count > 0 && oLuoiThatBaiTam.Contains(MaHoaOLuoi(gx, gz)))
            {
                walkCacheBuffer[gx, gz] = false;
                return false;
            }

            float wx = origin.x + (gx - halfExtent) * cellSize;
            float wz = origin.z + (gz - halfExtent) * cellSize;

            bool blocked = false;
            if (coTuong)
            {
                blocked = Physics.CheckSphere(new Vector3(wx, yThap, wz), checkRadius, maskTuong, QueryTriggerInteraction.Ignore) ||
                          Physics.CheckSphere(new Vector3(wx, yCao, wz), checkRadius, maskTuong, QueryTriggerInteraction.Ignore);
            }

            if (!blocked && kiemTraMatDatPhiaTruoc)
            {
                int soHit = Physics.RaycastNonAlloc(new Vector3(wx, rayStartY, wz), Vector3.down, RaycastMatDatBuffer, rayLen, maskDat, QueryTriggerInteraction.Ignore);
                bool hasGround = false;
                for (int i = 0; i < soHit; i++)
                {
                    RaycastHit h = RaycastMatDatBuffer[i];
                    if (h.collider != null && !LaColliderCuaChinhQuai(h.collider) && Vector3.Angle(h.normal, Vector3.up) <= doDocToiDaMatDat)
                    {
                        hasGround = true;
                        break;
                    }
                }
                if (!hasGround) blocked = true;
            }

            walkCacheBuffer[gx, gz] = !blocked;
            return !blocked;
        }

        if (!LaOThong(goalX, goalZ))
        {
            return false;
        }

        openBuffer.Clear();
        gScoreBuffer[startX, startZ] = 0f;
        openBuffer.Add(new NutAStar
        {
            x = startX,
            z = startZ,
            g = 0f,
            h = Mathf.Abs(goalX - startX) + Mathf.Abs(goalZ - startZ),
            parentIndex = -1
        });

        int expanded = 0;

        while (openBuffer.Count > 0 && expanded < maxNodes)
        {
            int bestIdx = 0;
            float bestF = openBuffer[0].f;
            for (int i = 1; i < openBuffer.Count; i++)
            {
                if (openBuffer[i].f < bestF)
                {
                    bestF = openBuffer[i].f;
                    bestIdx = i;
                }
            }

            NutAStar current = openBuffer[bestIdx];
            openBuffer.RemoveAt(bestIdx);

            if (closedBuffer[current.x, current.z]) continue;
            closedBuffer[current.x, current.z] = true;
            expanded++;

            if (current.x == goalX && current.z == goalZ)
            {
                int cx = current.x;
                int cz = current.z;
                while (!(cx == startX && cz == startZ))
                {
                    ketQuaDuong.Add(new Vector3(
                        origin.x + (cx - halfExtent) * cellSize,
                        diemBatDau.y,
                        origin.z + (cz - halfExtent) * cellSize
                    ));
                    int px = cx;
                    int pz = cz;
                    float minNeighborG = gScoreBuffer[cx, cz];
                    int bestPx = cx;
                    int bestPz = cz;
                    for (int d = 0; d < 8; d++)
                    {
                        int nbx = px + DirsX[d];
                        int nbz = pz + DirsZ[d];
                        if (nbx >= 0 && nbx < gridSize && nbz >= 0 && nbz < gridSize && closedBuffer[nbx, nbz])
                        {
                            float expectedG = gScoreBuffer[nbx, nbz] + DirCost[d];
                            if (expectedG <= minNeighborG + 0.001f && gScoreBuffer[nbx, nbz] < gScoreBuffer[bestPx, bestPz])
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

                ketQuaDuong.Reverse();
                if (ketQuaDuong.Count == 0)
                {
                    ketQuaDuong.Add(diemKetThuc);
                }
                else
                {
                    Vector3 wpCuoi = ketQuaDuong[ketQuaDuong.Count - 1];
                    if (DiemNupKhongNamTrongVatCan(diemKetThuc) && CoDoanDuongKhongXuyenTuong(wpCuoi, diemKetThuc))
                    {
                        ketQuaDuong[ketQuaDuong.Count - 1] = diemKetThuc;
                    }
                }

                return XacThucTuyenDuongHopLe(ketQuaDuong, 0);
            }

            for (int d = 0; d < 8; d++)
            {
                int nx = current.x + DirsX[d];
                int nz = current.z + DirsZ[d];
                if (nx < 0 || nx >= gridSize || nz < 0 || nz >= gridSize) continue;
                if (closedBuffer[nx, nz] || !LaOThong(nx, nz)) continue;

                if (d >= 4)
                {
                    if (!LaOThong(current.x + DirsX[d], current.z) || !LaOThong(current.x, current.z + DirsZ[d]))
                    {
                        continue;
                    }
                }

                float tentativeG = current.g + DirCost[d];
                if (tentativeG < gScoreBuffer[nx, nz])
                {
                    gScoreBuffer[nx, nz] = tentativeG;
                    float h = Mathf.Sqrt((goalX - nx) * (goalX - nx) + (goalZ - nz) * (goalZ - nz));
                    openBuffer.Add(new NutAStar
                    {
                        x = nx,
                        z = nz,
                        g = tentativeG,
                        h = h,
                        parentIndex = expanded - 1
                    });
                }
            }
        }

        if (expanded > 0)
        {
            GhiNhanOLuoiThatBaiTam(goalX, goalZ, 1.8f);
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

        int maskDat = LayMaskMatDatHopLe();
        float doDaiTia = Mathf.Max(0.2f, khoangCachRaycastMatDat);

        int soHit = Physics.RaycastNonAlloc(diemXuatPhat, Vector3.down, RaycastMatDatBuffer, doDaiTia, maskDat, QueryTriggerInteraction.Ignore);
        bool timThayMatDatHopLe = false;
        RaycastHit hitHopLe = default;
        float khoangCachGanNhat = float.MaxValue;

        for (int i = 0; i < soHit; i++)
        {
            RaycastHit hit = RaycastMatDatBuffer[i];
            if (hit.collider == null || LaColliderCuaChinhQuai(hit.collider)) continue;
            if (Vector3.Angle(hit.normal, Vector3.up) > doDocToiDaMatDat) continue;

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

        int maskTuong = LayMaskTuongVatCan();
        return !Physics.Raycast(diemBatDau, huong / khoangCach, khoangCach, maskTuong, QueryTriggerInteraction.Ignore);
    }

    public void HuyViTriNupHienTai(float thoiGianChoTruocKhiTimLai = 0.4f)
    {
        coViTriNupHopLe = false;
        thoiDiemTimKiemNupTiepTheo = Time.time + Mathf.Max(0.1f, thoiGianChoTruocKhiTimLai) * Random.Range(0.8f, 1.2f);
    }

    /// <summary>
    /// Tim hoac giu vi tri chien dau hop le cho quai tam xa:
    /// Bat buoc kiem tra duong ban thuc te tu it nhat 1 FirePoint (qua boTanCong) den Player + duong A* hop le.
    /// </summary>
    public bool ThuTimHoacGiuViTriNup(Transform mucTieu, QuaiVatTanCong boTanCong, float tamBanToiDa, float khoangCachAnToan, out Vector3 viTriChienDauKetQua)
    {
        viTriChienDauKetQua = viTriNupHienTai;
        if (!uuTienNupSauTuong || mucTieu == null || boTanCong == null)
        {
            coViTriNupHopLe = false;
            return false;
        }

        float playerDichChuyenTuLucChon = Vector3.Distance(
            new Vector3(mucTieu.position.x, 0f, mucTieu.position.z),
            new Vector3(viTriPlayerKhiChonNup.x, 0f, viTriPlayerKhiChonNup.z)
        );

        if (coViTriNupHopLe)
        {
            bool conDuongBan = KiemTraViTriCoGocBanHopLe(viTriNupHienTai, mucTieu, boTanCong, tamBanToiDa, khoangCachAnToan);
            if (conDuongBan && playerDichChuyenTuLucChon <= 2.2f)
            {
                viTriChienDauKetQua = viTriNupHienTai;
                return true;
            }

            if (Time.time < thoiDiemCoTheDoiViTriNup && conDuongBan && DiemNupKhongNamTrongVatCan(viTriNupHienTai))
            {
                viTriChienDauKetQua = viTriNupHienTai;
                return true;
            }

            coViTriNupHopLe = false;
        }

        if (Time.time < thoiDiemTimKiemNupTiepTheo)
        {
            return false;
        }

        thoiDiemTimKiemNupTiepTheo = Time.time + Random.Range(0.35f, 0.75f);

        // 1. Kiem tra vi tri hien tai cua quai truoc
        if (KiemTraViTriCoGocBanHopLe(transform.position, mucTieu, boTanCong, tamBanToiDa, khoangCachAnToan))
        {
            viTriNupHienTai = transform.position;
            viTriPlayerKhiChonNup = mucTieu.position;
            coViTriNupHopLe = true;
            thoiDiemCoTheDoiViTriNup = Time.time + Mathf.Max(0.3f, thoiGianChoDoiViTriNup);
            viTriChienDauKetQua = viTriNupHienTai;
            return true;
        }

        float diemTotNhat = float.MinValue;
        Vector3 ungVienTotNhat = Vector3.zero;
        bool timThay = false;

        int soHuong = Mathf.Max(4, soHuongQuetViTriNup);
        float banKinhMax = Mathf.Max(1.5f, banKinhTimViTriNup);
        float[] cacBanKinhQuai = { banKinhMax * 0.45f, banKinhMax * 0.75f, banKinhMax };

        // Quet xung quanh quai
        for (int b = 0; b < cacBanKinhQuai.Length; b++)
        {
            float r = cacBanKinhQuai[b];
            for (int i = 0; i < soHuong; i++)
            {
                float gocRad = (gocLechQuetRieng + (360f / soHuong) * i * chieuQuetUuTien) * Mathf.Deg2Rad;
                Vector3 ungVien = transform.position + new Vector3(Mathf.Cos(gocRad) * r, 0f, Mathf.Sin(gocRad) * r);
                DanhGiaUngVienViTriBan(ungVien, mucTieu, boTanCong, tamBanToiDa, khoangCachAnToan, ref diemTotNhat, ref ungVienTotNhat, ref timThay);
            }
        }

        // Quet xung quanh Player trong tam ban de vong qua nha / tim goc ban thoang
        float[] cacBanKinhPlayer = { Mathf.Min(tamBanToiDa * 0.75f, Mathf.Max(khoangCachAnToan + 1.5f, 6.0f)), Mathf.Min(tamBanToiDa * 0.92f, 10.5f) };
        for (int b = 0; b < cacBanKinhPlayer.Length; b++)
        {
            float rP = cacBanKinhPlayer[b];
            for (int i = 0; i < soHuong; i++)
            {
                float gocRad = (gocLechQuetRieng + (360f / soHuong) * i * -chieuQuetUuTien) * Mathf.Deg2Rad;
                Vector3 ungVien = mucTieu.position + new Vector3(Mathf.Cos(gocRad) * rP, 0f, Mathf.Sin(gocRad) * rP);
                DanhGiaUngVienViTriBan(ungVien, mucTieu, boTanCong, tamBanToiDa, khoangCachAnToan, ref diemTotNhat, ref ungVienTotNhat, ref timThay);
            }
        }

        if (timThay)
        {
            viTriNupHienTai = ungVienTotNhat;
            viTriPlayerKhiChonNup = mucTieu.position;
            coViTriNupHopLe = true;
            thoiDiemCoTheDoiViTriNup = Time.time + Mathf.Max(0.25f, thoiGianChoDoiViTriNup) * Random.Range(0.85f, 1.2f);
            viTriChienDauKetQua = viTriNupHienTai;
            return true;
        }

        coViTriNupHopLe = false;
        return false;
    }

    private void DanhGiaUngVienViTriBan(
        Vector3 diemUngVien,
        Transform mucTieu,
        QuaiVatTanCong boTanCong,
        float tamBanToiDa,
        float khoangCachAnToan,
        ref float diemTotNhat,
        ref Vector3 ungVienTotNhat,
        ref bool timThay)
    {
        if (!ThuChuanHoaDiemNupTrenMatDat(diemUngVien, out Vector3 diemChuan)) return;
        if (!DiemNupKhongNamTrongVatCan(diemChuan)) return;
        if (KiemTraMatDatTaiDiem(diemChuan) == TrangThaiMatDatPhiaTruoc.NguyHiemVuc) return;

        Vector3 lechPlayer = diemChuan - mucTieu.position;
        lechPlayer.y = 0f;
        float kcPlayer = lechPlayer.magnitude;
        if (kcPlayer > tamBanToiDa || kcPlayer < Mathf.Max(0.5f, khoangCachAnToan * 0.7f)) return;

        // Bat buoc co it nhat 1 FirePoint co duong ban thuc te den Player tu vi tri ung vien
        if (!boTanCong.CoItNhatMotFirePointBanDuoc(diemChuan, mucTieu, this)) return;

        // Bat buoc co duong A* hop le va khong xuyen tuong den vi tri ung vien
        if (!CoDoanDuongKhongXuyenTuong(transform.position, diemChuan)) return;
        if (suDungPathfindingVaVaoNha && !ThuChayAStar(transform.position, diemChuan, out _)) return;

        float kcTuQuai = Vector3.Distance(new Vector3(diemChuan.x, 0f, diemChuan.z), new Vector3(transform.position.x, 0f, transform.position.z));
        float diemDanhGia = 120f - kcTuQuai * 3.0f - Mathf.Abs(kcPlayer - tamBanToiDa * 0.65f) * 1.5f + Random.Range(-3f, 3f);

        if (diemDanhGia > diemTotNhat)
        {
            diemTotNhat = diemDanhGia;
            ungVienTotNhat = diemChuan;
            timThay = true;
        }
    }

    private bool KiemTraViTriCoGocBanHopLe(Vector3 diemChienDau, Transform mucTieu, QuaiVatTanCong boTanCong, float tamBanToiDa, float khoangCachAnToan)
    {
        if (mucTieu == null || boTanCong == null) return false;
        if (!DiemNupKhongNamTrongVatCan(diemChienDau)) return false;

        Vector3 lech = diemChienDau - mucTieu.position;
        lech.y = 0f;
        float kc = lech.magnitude;
        if (kc > tamBanToiDa * 1.05f || kc < Mathf.Max(0.4f, khoangCachAnToan * 0.65f)) return false;

        return boTanCong.CoItNhatMotFirePointBanDuoc(diemChienDau, mucTieu, this);
    }

    private TrangThaiMatDatPhiaTruoc KiemTraMatDatTaiDiem(Vector3 diemKiemTra)
    {
        if (!kiemTraMatDatPhiaTruoc) return TrangThaiMatDatPhiaTruoc.CoMatDat;

        int maskDat = LayMaskMatDatHopLe();
        Vector3 start = diemKiemTra + Vector3.up * Mathf.Max(0.3f, chieuCaoDiemKiemTraMatDat);
        float len = Mathf.Max(0.5f, khoangCachRaycastMatDat);
        int soHit = Physics.RaycastNonAlloc(start, Vector3.down, RaycastMatDatBuffer, len, maskDat, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < soHit; i++)
        {
            RaycastHit h = RaycastMatDatBuffer[i];
            if (h.collider != null && !LaColliderCuaChinhQuai(h.collider) && Vector3.Angle(h.normal, Vector3.up) <= doDocToiDaMatDat)
            {
                return TrangThaiMatDatPhiaTruoc.CoMatDat;
            }
        }

        return TrangThaiMatDatPhiaTruoc.NguyHiemVuc;
    }

    private bool LaColliderCuaChinhQuai(Collider col)
    {
        if (col == null) return false;
        if (boChieuCao != null && boChieuCao.LaColliderCuaChinhQuai(col)) return true;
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
        int maskDat = LayMaskMatDatHopLe();
        int maskKhongTuong = CoCauHinhTuongVatCan() ? (~LayMaskTuongVatCan() & maskDat) : maskDat;
        if (maskKhongTuong == 0) maskKhongTuong = maskDat;

        if (Physics.Raycast(diemCao, Vector3.down, out RaycastHit hit, 6.0f, maskKhongTuong, QueryTriggerInteraction.Ignore))
        {
            if (Mathf.Abs(hit.point.y - transform.position.y) <= 2.5f)
            {
                diemTrenMatDat = new Vector3(diemGoc.x, hit.point.y, diemGoc.z);
                return true;
            }
        }

        return false;
    }

    private bool DiemNupKhongNamTrongVatCan(Vector3 diemNup)
    {
        if (!CoCauHinhTuongVatCan()) return true;
        int maskTuong = LayMaskTuongVatCan();

        float banKinh = LayBanKinhThanThucTe();
        Vector3 tamThap = diemNup + Vector3.up * Mathf.Max(0.35f, doCaoKiemTra * 0.65f);
        Vector3 tamCao = diemNup + Vector3.up * LayChieuCaoThanKiemTra();
        return !Physics.CheckSphere(tamThap, banKinh, maskTuong, QueryTriggerInteraction.Ignore) &&
               !Physics.CheckSphere(tamCao, banKinh, maskTuong, QueryTriggerInteraction.Ignore);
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
        if (!CoCauHinhTuongVatCan())
        {
            dangBiChanDuong = false;
            return huongGoc;
        }

        int maskTuong = LayMaskTuongVatCan();
        Vector3 diemXuatPhat = transform.position + Vector3.up * doCaoKiemTra;

        if (!LaHuongBiGhiNhanThatBai(huongGoc) &&
            !BiChanTheoHuong(diemXuatPhat, huongGoc, khoangCachKiemTraVatCan, maskTuong) &&
            KiemTraMatDatTheoHuongDi(huongGoc) != TrangThaiMatDatPhiaTruoc.NguyHiemVuc)
        {
            dangBiChanDuong = false;
            return huongGoc;
        }

        float g1 = gocQuetNeVatCan * chieuQuetUuTien;
        float g2 = -gocQuetNeVatCan * chieuQuetUuTien;
        float[] cacGocThu = { g1, g2, g1 * 1.75f, g2 * 1.75f, 90f * chieuQuetUuTien, -90f * chieuQuetUuTien };

        for (int i = 0; i < cacGocThu.Length; i++)
        {
            Vector3 huongThu = Quaternion.AngleAxis(cacGocThu[i], Vector3.up) * huongGoc;
            huongThu.y = 0f;
            huongThu.Normalize();

            if (LaHuongBiGhiNhanThatBai(huongThu)) continue;

            if (!BiChanTheoHuong(diemXuatPhat, huongThu, khoangCachKiemTraVatCan * 0.9f, maskTuong) &&
                KiemTraMatDatTheoHuongDi(huongThu) != TrangThaiMatDatPhiaTruoc.NguyHiemVuc)
            {
                dangBiChanDuong = false;
                return huongThu;
            }
        }

        GhiNhanHuongThatBaiTam(huongGoc, 1.5f);
        dangBiChanDuong = true;
        return Vector3.zero;
    }

    private bool BiChanTheoHuong(Vector3 diemXuatPhat, Vector3 huong, float khoangCach, int maskTuong)
    {
        float r = LayBanKinhThanThucTe();
        float yThap = transform.position.y + Mathf.Max(0.35f, doCaoKiemTra * 0.65f);
        float yCao = transform.position.y + LayChieuCaoThanKiemTra();
        Vector3 p1 = new Vector3(diemXuatPhat.x, yThap, diemXuatPhat.z);
        Vector3 p2 = new Vector3(diemXuatPhat.x, yCao, diemXuatPhat.z);

        return Physics.CapsuleCast(p1, p2, r, huong, out _, khoangCach, maskTuong, QueryTriggerInteraction.Ignore) ||
               Physics.SphereCast(diemXuatPhat, r, huong, out _, khoangCach, maskTuong, QueryTriggerInteraction.Ignore);
    }

    private bool CoQuyenVeGizmos(bool dangChon)
    {
        if (!batDebugDuongDi) return false;
        if (cheDoHienThiGizmos == CheDoHienThiGizmosDuongDi.TatHet) return false;
        if (cheDoHienThiGizmos == CheDoHienThiGizmosDuongDi.TatCaQuai) return true;
        return dangChon;
    }

    private void OnDrawGizmos() => VeGizmosDuongDi(dangChon: false);

    private void OnDrawGizmosSelected() => VeGizmosDuongDi(dangChon: true);

    private void VeGizmosDuongDi(bool dangChon)
    {
        if (!CoQuyenVeGizmos(dangChon)) return;

        float banKinhHienThi = LayBanKinhThanThucTe();
        float kcDo = Mathf.Max(0.2f, khoangCachKiemTraVatCan);

        if (hienThiVungNeTuongTrongScene)
        {
            Vector3 goc = transform.position + Vector3.up * doCaoKiemTra;
            Vector3 huong = HuongDiHienTai.sqrMagnitude > 0.001f ? HuongDiHienTai.normalized : transform.forward;
            Gizmos.color = dangBiChanDuong ? Color.red : new Color(0.2f, 0.9f, 1f, 0.85f);
            Gizmos.DrawLine(goc, goc + huong * kcDo);
            Gizmos.DrawWireSphere(goc + huong * kcDo, banKinhHienThi);

            if (kiemTraMatDatPhiaTruoc)
            {
                Vector3 huongNgang = new Vector3(huong.x, 0f, huong.z);
                if (huongNgang.sqrMagnitude <= 0.001f) huongNgang = Vector3.forward;
                huongNgang.Normalize();

                Vector3 diemTruoc = transform.position + huongNgang * Mathf.Max(0.1f, khoangCachDiemKiemTraMatDat);
                Vector3 tiaStart = Application.isPlaying && diemKiemTraMatDatCuoi != Vector3.zero
                    ? diemKiemTraMatDatCuoi
                    : new Vector3(diemTruoc.x, transform.position.y + Mathf.Max(0.1f, chieuCaoDiemKiemTraMatDat), diemTruoc.z);

                Gizmos.color = trangThaiMatDatHienTai == TrangThaiMatDatPhiaTruoc.NguyHiemVuc
                    ? Color.red
                    : (trangThaiMatDatHienTai == TrangThaiMatDatPhiaTruoc.CoTheRoiTangThap ? Color.yellow : Color.green);
                Gizmos.DrawLine(tiaStart, tiaStart + Vector3.down * Mathf.Max(0.2f, khoangCachRaycastMatDat));

                if (coDiemChamMatDat)
                {
                    Gizmos.DrawSphere(diemChamMatDatCuoi, 0.12f);
                }
            }
        }

        Color mauTuyenDuong = Color.green;
        if (dangBiKetHienTai || dangBiChanDuong || (!coDuongDiHopLe && coMucTieuDebug))
        {
            mauTuyenDuong = Color.red;
        }
        else if (dangYeuCauTimLaiDuong)
        {
            mauTuyenDuong = new Color(1f, 0.55f, 0f);
        }

        if (Application.isPlaying && coDuongDiHopLe && duongDiHienTai.Count > 0)
        {
            Gizmos.color = mauTuyenDuong;
            Vector3 diemTruoc = transform.position + Vector3.up * 0.3f;
            int batDau = Mathf.Clamp(chiSoNutHienTai, 0, duongDiHienTai.Count - 1);

            for (int i = batDau; i < duongDiHienTai.Count; i++)
            {
                Vector3 nut = duongDiHienTai[i] + Vector3.up * 0.3f;
                Gizmos.DrawLine(diemTruoc, nut);

                if (i == batDau)
                {
                    Gizmos.color = Color.yellow;
                    Gizmos.DrawSphere(nut, 0.18f);
                    Gizmos.color = mauTuyenDuong;
                }
                else if (i == duongDiHienTai.Count - 1)
                {
                    Gizmos.color = Color.cyan;
                    Gizmos.DrawWireSphere(nut, 0.22f);
                    Gizmos.color = mauTuyenDuong;
                }
                else
                {
                    Gizmos.DrawSphere(nut, 0.12f);
                }

                diemTruoc = nut;
            }
        }

        if (Application.isPlaying && coMucTieuDebug)
        {
            Gizmos.color = Color.blue;
            Gizmos.DrawWireSphere(mucTieuDebugHienTai + Vector3.up * 0.35f, 0.32f);
            if (coDiemTiepCanGanNhat)
            {
                Gizmos.color = Color.yellow;
                Gizmos.DrawWireSphere(diemTiepCanGanNhat + Vector3.up * 0.35f, 0.24f);
            }
        }

        if (Application.isPlaying && (dangBiDongDoiChanDuong || dangNhuongDuongChoDongDoi) && huongNeDongDoiHienTai.sqrMagnitude > 0.001f)
        {
            Gizmos.color = new Color(0.75f, 0.25f, 1f);
            Vector3 batDauNe = transform.position + Vector3.up * 0.55f;
            Gizmos.DrawLine(batDauNe, batDauNe + huongNeDongDoiHienTai.normalized * 1.6f);
        }

        if (uuTienNupSauTuong && coViTriNupHopLe)
        {
            Gizmos.color = Color.blue;
            Gizmos.DrawWireSphere(viTriNupHienTai + Vector3.up * 0.35f, 0.38f);
        }
    }
}