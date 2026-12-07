using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public sealed class TagDropdownAttribute : PropertyAttribute
{
}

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

    private struct HuongThatBaiTam
    {
        public Vector3 huongNgang;
        public float hetHan;
    }

    [Header("1. NavMesh & Vat Can Chan Tam Nhin")]
    [SerializeField] private int navMeshAreaMask = NavMesh.AllAreas;
    [SerializeField] private float banKinhLayMauNavMesh = 1.25f;
    [SerializeField] private float doLechDoCaoNavMeshToiDa = 2.5f;
    [TagDropdown]
    [SerializeField] private string tagTuongVatCan = "Wall";
    [SerializeField] private float doCaoKiemTra = 0.8f;
    [SerializeField] private float nguongToiDich = 0.6f;

    [Header("2. Cap Nhat Duong Di & Tinh Lai Duong")]
    [SerializeField] private float tanSuatCapNhatDuongDi = 0.12f;
    [SerializeField] private float nguongDichChuyenTinhLaiDuong = 1.5f;
    [SerializeField] private float thoiGianChoTinhLaiDuong = 0.25f;

    [Header("3. Chong Mac Ket Khi Di Chuyen")]
    [SerializeField] private bool batChongMacKet = true;
    [SerializeField] private float thoiGianPhatHienMacKet = 1.5f;
    [SerializeField] private float quangDuongToiThieuKhongKet = 0.35f;
    [SerializeField] private int soLanThuTimDuongKhiKet = 2;
    [SerializeField] private float thoiGianBoQuaDiemLoi = 12f;
    [SerializeField] private float thoiGianChoThuLaiKhiHetDiem = 4.0f;

    [Header("4. Tim Vi Tri Ban & Nup Sau Tuong (Cho Quai Tam Xa)")]
    [SerializeField] private bool uuTienNupSauTuong = true;
    [SerializeField] private float banKinhTimViTriNup = 7.5f;
    [SerializeField] private int soHuongQuetViTriNup = 16;
    [SerializeField] private float thoiGianChoDoiViTriNup = 2.5f;

    [Header("5. Nhuong Duong & Dieu Chinh Toc Do Theo Khoang Cach")]
    [SerializeField] private bool batNeTranhDongDoi = true;
    [SerializeField] private LayerMask lopDongDoiQuaiVat = 0;
    [SerializeField] private float banKinhPhatHienDongDoi = 4.0f;
    [SerializeField] private float khoangCachLyTuongDongDoi = 2.0f;
    [Range(0.25f, 0.9f)]
    [SerializeField] private float heSoTocDoGiamToiDa = 0.45f;
    [Range(1.0f, 1.6f)]
    [SerializeField] private float heSoTocDoTangToiDa = 1.25f;
    [SerializeField] private float tanSuatCapNhatDongDoi = 0.08f;

    [Header("6. Do Vuc Sau Phia Truoc")]
    [SerializeField] private bool batDoVucPhiaTruoc = true;
    [SerializeField] private LayerMask lopMatDatVuc = ~0;
    [SerializeField] private float khoangCachDoPhiaTruoc = 0.75f;
    [SerializeField] private float doSauVucToiDa = 50f;
    [SerializeField] private float nguongChenhCaoTangThap = 1.6f;

    [Header("7. Hien Thi Gizmos & Tham Chieu")]
    [SerializeField] private bool batDebugDuongDi = true;
    [SerializeField] private CheDoHienThiGizmosDuongDi cheDoHienThiGizmos = CheDoHienThiGizmosDuongDi.TatCaQuai;
    [SerializeField] private HealthSystem heThongMauCuaQuai;
    [SerializeField] private QuaiVatChieuCao boChieuCao;

    private static readonly Collider[] OverlapDongDoiBuffer = new Collider[24];
    private static readonly RaycastHit[] RaycastTuongBuffer = new RaycastHit[16];
    private static readonly RaycastHit[] RaycastVucBuffer = new RaycastHit[16];
    private static readonly RaycastHit[] RaycastBanTrungBuffer = new RaycastHit[16];

    private NavMeshPath duongNavMesh;
    private readonly List<Vector3> duongDiHienTai = new List<Vector3>(64);
    private readonly List<HuongThatBaiTam> cacHuongThatBai = new List<HuongThatBaiTam>(8);
    private readonly Dictionary<int, float> diemTuanTraTamBoQua = new Dictionary<int, float>();

    private Collider[] cacColliderCuaQuai;
    private Vector3 huongDiHienTai = Vector3.zero;
    private Vector3 huongDieuChinhCuoi = Vector3.zero;
    private Vector3 huongNeDongDoiHienTai = Vector3.zero;
    private float heSoTocDoDieuChinhHienTai = 1f;
    private bool dangBiDongDoiChanDuong = false;
    private bool dangNhuongDuongChoDongDoi = false;
    private bool dangYeuCauTimLaiDuong = false;
    private bool dangBiKetHienTai = false;
    private bool dangBiChanDuong = false;

    private float thoiDiemCapNhatTiepTheo = 0f;
    private float thoiDiemCapNhatDongDoiFloat = 0f;
    private float thoiDiemCoTheTinhLaiDuong = 0f;
    private int soLanTinhLaiLienTiep = 0;
    private float thoiDiemResetDemTinhLai = 0f;

    private Vector3 viTriNupHienTai = Vector3.zero;
    private Vector3 viTriPlayerKhiChonNup = Vector3.zero;
    private bool coViTriNupHopLe = false;
    private float thoiDiemCoTheDoiViTriNup = 0f;
    private float thoiDiemTimKiemNupTiepTheo = 0f;
    private float gocLechQuetRieng = 0f;
    private int chieuQuetUuTien = 1;

    private int chiSoNutHienTai = 0;
    private Vector3 dichDaLapDuong = Vector3.zero;
    private Vector3 mucTieuDebugHienTai = Vector3.zero;
    private bool coMucTieuDebug = false;
    private bool coDuongDiHopLe = false;
    private bool duongBiCatKhongToiDich = false;
    private Vector3 diemTiepCanGanNhat = Vector3.zero;
    private bool coDiemTiepCanGanNhat = false;
    private Vector3 diemTimKiemKhuVuc = Vector3.zero;
    private bool coDiemTimKiemKhuVuc = false;
    private float thoiDiemDoiDiemTimKiem = 0f;

    private Vector3 viTriMocKiemTraKet = Vector3.zero;
    private float thoiDiemBatDauTheoDoiKet = 0f;
    private bool dangTheoDoiKet = false;
    private int soLanDaThuKhiKet = 0;
    private float thoiDiemHetHanTamNgungDoLoi = 0f;

    private TrangThaiMatDatPhiaTruoc trangThaiMatDatHienTai = TrangThaiMatDatPhiaTruoc.CoMatDat;
    private Vector3 diemDoVucGanNhat = Vector3.zero;
    private Vector3 diemHitDatVucGanNhat = Vector3.zero;
    private bool coHitDatVucGanNhat = false;

    public Vector3 HuongDiHienTai => huongDieuChinhCuoi.sqrMagnitude > 0.0001f ? huongDieuChinhCuoi : huongDiHienTai;
    public float HeSoTocDoDieuChinhHienTai => heSoTocDoDieuChinhHienTai;
    public bool DangBiDongDoiChanDuong => dangBiDongDoiChanDuong;
    public bool DangNhuongDuongChoDongDoi => dangNhuongDuongChoDongDoi;
    public bool DangBiChanDuong => dangBiChanDuong;
    public bool UuTienNupSauTuong => uuTienNupSauTuong;
    public bool CoViTriNupHopLe => coViTriNupHopLe;
    public Vector3 ViTriNupHienTai => viTriNupHienTai;
    public TrangThaiMatDatPhiaTruoc TrangThaiMatDatHienTai => trangThaiMatDatHienTai;
    public bool KhongCoDuongToiDich => duongBiCatKhongToiDich;
    public bool CoDiemTiepCanGanNhat => coDiemTiepCanGanNhat;
    public Vector3 DiemTiepCanGanNhat => diemTiepCanGanNhat;
    public bool DangTamNgungDoHetDiem => Time.time < thoiDiemHetHanTamNgungDoLoi;
    public float BanKinhKiemTraThanQuai => LayBanKinhThanThucTe();
    public string TagTuongVatCan => tagTuongVatCan;

    private int LayAreaMaskHopLe() => navMeshAreaMask != 0 ? navMeshAreaMask : NavMesh.AllAreas;

    public int LayMaskTuongVatCan() => CoCauHinhTuongVatCan() ? ~0 : 0;

    public int LayMaskMatDatHopLe() => lopMatDatVuc.value != 0 ? lopMatDatVuc.value : ~0;

    private bool CoCauHinhTuongVatCan() => !string.IsNullOrEmpty(tagTuongVatCan) && tagTuongVatCan != "Untagged";

    private float LayDoCaoChanQuai() => boChieuCao != null ? boChieuCao.FootPoint.y : transform.position.y;

    private float LayBanKinhThanThucTe()
    {
        if (boChieuCao != null)
        {
            return Mathf.Max(0.22f, boChieuCao.LayBanKinhThanThucTe());
        }

        float banKinhLonNhat = 0.45f;
        if (cacColliderCuaQuai != null)
        {
            for (int i = 0; i < cacColliderCuaQuai.Length; i++)
            {
                Collider col = cacColliderCuaQuai[i];
                if (col == null || !col.enabled || col.isTrigger) continue;
                float rCol = Mathf.Max(col.bounds.extents.x, col.bounds.extents.z);
                if (rCol > 0.05f)
                {
                    banKinhLonNhat = Mathf.Max(banKinhLonNhat, rCol);
                }
            }
        }
        return banKinhLonNhat;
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

    private bool LaColliderCuaMucTieu(Collider col, Transform mucTieu)
    {
        if (col == null || mucTieu == null) return false;
        return col.transform == mucTieu || col.transform.IsChildOf(mucTieu) || col.transform.root == mucTieu.root;
    }

    public bool CoTheBanTrungMucTieu(Transform mucTieu, QuaiVatTanCong boTanCong, Vector3 viTriQuaiGiaDinh)
    {
        if (mucTieu == null || boTanCong == null) return false;

        Vector3 doLechQuai = viTriQuaiGiaDinh - transform.position;
        Vector3 diemNgam = mucTieu.position + Vector3.up * 1.0f;
        Vector3 diemXuatPhat = viTriQuaiGiaDinh + Vector3.up * Mathf.Max(0.8f, doCaoKiemTra);

        Vector3 huong = diemNgam - diemXuatPhat;
        float khoangCach = huong.magnitude;
        if (khoangCach <= 0.05f) return true;
        huong /= khoangCach;

        int maskChan = ~0;
        int soHit = Physics.RaycastNonAlloc(diemXuatPhat, huong, RaycastBanTrungBuffer, khoangCach, maskChan, QueryTriggerInteraction.Ignore);

        float kcVatCanGanNhat = float.MaxValue;
        float kcMucTieuGanNhat = float.MaxValue;

        for (int i = 0; i < soHit; i++)
        {
            RaycastHit hit = RaycastBanTrungBuffer[i];
            if (hit.collider == null || hit.collider.isTrigger) continue;
            if (LaColliderCuaChinhQuai(hit.collider)) continue;

            if (LaColliderCuaMucTieu(hit.collider, mucTieu))
            {
                if (hit.distance < kcMucTieuGanNhat) kcMucTieuGanNhat = hit.distance;
            }
            else
            {
                if (hit.distance < kcVatCanGanNhat) kcVatCanGanNhat = hit.distance;
            }
        }

        if (kcVatCanGanNhat < kcMucTieuGanNhat - 0.1f)
        {
            return false;
        }

        return boTanCong.CoItNhatMotFirePointBanDuoc(viTriQuaiGiaDinh + doLechQuai * 0f, mucTieu, this);
    }

    public bool ThuTimViTriBanTrungMucTieu(Transform mucTieu, QuaiVatTanCong boTanCong, float tamBanToiDa, out Vector3 viTriBanHopLe)
    {
        viTriBanHopLe = Vector3.zero;
        if (mucTieu == null || boTanCong == null) return false;

        if (CoTheBanTrungMucTieu(mucTieu, boTanCong, transform.position))
        {
            viTriBanHopLe = transform.position;
            return true;
        }

        bool coBatDau = ThuLayDiemTrenNavMesh(transform.position, Mathf.Max(banKinhLayMauNavMesh, 1.5f), out Vector3 diemBatDau);
        if (!coBatDau) return false;

        float banKinhQuet = Mathf.Clamp(tamBanToiDa * 0.75f, 3.0f, 12.0f);
        float diemTotNhat = float.MinValue;
        Vector3 ungVienTotNhat = Vector3.zero;
        bool timThay = false;

        for (int i = 0; i < 20; i++)
        {
            float gocRad = (gocLechQuetRieng + i * 18f * chieuQuetUuTien) * Mathf.Deg2Rad;
            float r = banKinhQuet * (0.35f + 0.65f * ((i % 4) / 3f));
            Vector3 ungVien = transform.position + new Vector3(Mathf.Cos(gocRad) * r, 0f, Mathf.Sin(gocRad) * r);

            if (!ThuLayDiemTrenNavMesh(ungVien, Mathf.Max(banKinhLayMauNavMesh, 1.5f), out Vector3 diemNav)) continue;

            float kcMucTieu = Vector3.Distance(
                new Vector3(diemNav.x, 0f, diemNav.z),
                new Vector3(mucTieu.position.x, 0f, mucTieu.position.z)
            );
            if (kcMucTieu > tamBanToiDa) continue;

            if (!CoTheBanTrungMucTieu(mucTieu, boTanCong, diemNav)) continue;

            if (!ThuTinhDuongNavMesh(diemBatDau, diemNav, out _, out bool thongSuot) || !thongSuot) continue;

            float kcTuQuai = Vector3.Distance(
                new Vector3(diemNav.x, 0f, diemNav.z),
                new Vector3(transform.position.x, 0f, transform.position.z)
            );
            float diemSo = 150f - kcTuQuai * 2.5f - Mathf.Abs(kcMucTieu - boTanCong.PreferredCombatDistance) * 1.5f;
            if (diemSo > diemTotNhat)
            {
                diemTotNhat = diemSo;
                ungVienTotNhat = diemNav;
                timThay = true;
            }
        }

        if (timThay)
        {
            viTriBanHopLe = ungVienTotNhat;
            return true;
        }

        return false;
    }

    private TrangThaiMatDatPhiaTruoc DanhGiaMatDatTaiDiem(Vector3 diemKiemTra, float mocChanY, float doSauToiDa)
    {
        int maskDat = LayMaskMatDatHopLe();
        float yXuatPhat = mocChanY + 0.5f;
        float doDaiTia = Mathf.Max(1f, doSauToiDa + 0.5f);

        int soHit = Physics.RaycastNonAlloc(
            new Vector3(diemKiemTra.x, yXuatPhat, diemKiemTra.z),
            Vector3.down,
            RaycastVucBuffer,
            doDaiTia,
            maskDat,
            QueryTriggerInteraction.Ignore
        );

        bool coHit = false;
        float yDatCaoNhat = float.MinValue;
        Vector3 diemHitCaoNhat = diemKiemTra;

        for (int i = 0; i < soHit; i++)
        {
            RaycastHit hit = RaycastVucBuffer[i];
            if (hit.collider == null || hit.collider.isTrigger || LaColliderCuaChinhQuai(hit.collider)) continue;

            if (hit.point.y > yDatCaoNhat)
            {
                yDatCaoNhat = hit.point.y;
                diemHitCaoNhat = hit.point;
                coHit = true;
            }
        }

        if (!coHit)
        {
            coHitDatVucGanNhat = false;
            return TrangThaiMatDatPhiaTruoc.NguyHiemVuc;
        }

        float doSauThucTe = mocChanY - yDatCaoNhat;
        if (doSauThucTe > doSauToiDa)
        {
            coHitDatVucGanNhat = false;
            return TrangThaiMatDatPhiaTruoc.NguyHiemVuc;
        }

        coHitDatVucGanNhat = true;
        diemHitDatVucGanNhat = diemHitCaoNhat;

        if (doSauThucTe > Mathf.Max(0.4f, nguongChenhCaoTangThap))
        {
            return TrangThaiMatDatPhiaTruoc.CoTheRoiTangThap;
        }

        return TrangThaiMatDatPhiaTruoc.CoMatDat;
    }

    public TrangThaiMatDatPhiaTruoc KiemTraMatDatTheoHuongDi(Vector3 huongDiChuyen)
    {
        if (!batDoVucPhiaTruoc)
        {
            trangThaiMatDatHienTai = TrangThaiMatDatPhiaTruoc.CoMatDat;
            coHitDatVucGanNhat = false;
            return trangThaiMatDatHienTai;
        }

        Vector3 dir = new Vector3(huongDiChuyen.x, 0f, huongDiChuyen.z);
        if (dir.sqrMagnitude <= 0.0001f)
        {
            dir = new Vector3(transform.forward.x, 0f, transform.forward.z);
            if (dir.sqrMagnitude <= 0.0001f) dir = Vector3.forward;
        }
        dir.Normalize();

        float yChan = LayDoCaoChanQuai();
        float khoangCach = Mathf.Max(0.25f, khoangCachDoPhiaTruoc);
        float rThan = Mathf.Max(0.15f, LayBanKinhThanThucTe() * 0.5f);
        float doSauToiDa = Mathf.Max(2f, doSauVucToiDa);

        Vector3 diemGiua = new Vector3(transform.position.x, yChan, transform.position.z) + dir * khoangCach;
        diemDoVucGanNhat = diemGiua;

        TrangThaiMatDatPhiaTruoc kqGiua = DanhGiaMatDatTaiDiem(diemGiua, yChan, doSauToiDa);
        if (kqGiua == TrangThaiMatDatPhiaTruoc.NguyHiemVuc)
        {
            trangThaiMatDatHienTai = TrangThaiMatDatPhiaTruoc.NguyHiemVuc;
            return trangThaiMatDatHienTai;
        }

        Vector3 trucNgang = Vector3.Cross(Vector3.up, dir).normalized;
        Vector3 diemTrai = diemGiua - trucNgang * rThan;
        Vector3 diemPhai = diemGiua + trucNgang * rThan;

        TrangThaiMatDatPhiaTruoc kqTrai = DanhGiaMatDatTaiDiem(diemTrai, yChan, doSauToiDa);
        if (kqTrai == TrangThaiMatDatPhiaTruoc.NguyHiemVuc)
        {
            trangThaiMatDatHienTai = TrangThaiMatDatPhiaTruoc.NguyHiemVuc;
            return trangThaiMatDatHienTai;
        }

        TrangThaiMatDatPhiaTruoc kqPhai = DanhGiaMatDatTaiDiem(diemPhai, yChan, doSauToiDa);
        if (kqPhai == TrangThaiMatDatPhiaTruoc.NguyHiemVuc)
        {
            trangThaiMatDatHienTai = TrangThaiMatDatPhiaTruoc.NguyHiemVuc;
            return trangThaiMatDatHienTai;
        }

        if (kqGiua == TrangThaiMatDatPhiaTruoc.CoTheRoiTangThap ||
            kqTrai == TrangThaiMatDatPhiaTruoc.CoTheRoiTangThap ||
            kqPhai == TrangThaiMatDatPhiaTruoc.CoTheRoiTangThap)
        {
            trangThaiMatDatHienTai = TrangThaiMatDatPhiaTruoc.CoTheRoiTangThap;
            return trangThaiMatDatHienTai;
        }

        trangThaiMatDatHienTai = TrangThaiMatDatPhiaTruoc.CoMatDat;
        return trangThaiMatDatHienTai;
    }

    public bool CoHuongDiAnToanKhongVuc(Vector3 huongMongMuon, out Vector3 huongAnToan)
    {
        huongAnToan = Vector3.zero;
        Vector3 dir = new Vector3(huongMongMuon.x, 0f, huongMongMuon.z);
        if (dir.sqrMagnitude <= 0.0001f) return false;
        dir.Normalize();

        if (!batDoVucPhiaTruoc)
        {
            huongAnToan = dir;
            return true;
        }

        TrangThaiMatDatPhiaTruoc kqChinh = KiemTraMatDatTheoHuongDi(dir);
        if (kqChinh != TrangThaiMatDatPhiaTruoc.NguyHiemVuc)
        {
            huongAnToan = dir;
            return true;
        }

        GhiNhanHuongThatBaiTam(dir, 0.75f);

        for (int i = 1; i <= 8; i++)
        {
            float goc = i * 25f * chieuQuetUuTien;
            Vector3 huongLech = Quaternion.AngleAxis(goc, Vector3.up) * dir;
            huongLech.y = 0f;
            huongLech.Normalize();

            if (KiemTraMatDatTheoHuongDi(huongLech) != TrangThaiMatDatPhiaTruoc.NguyHiemVuc)
            {
                huongAnToan = huongLech;
                return true;
            }

            Vector3 huongDoi = Quaternion.AngleAxis(-goc, Vector3.up) * dir;
            huongDoi.y = 0f;
            huongDoi.Normalize();
            if (KiemTraMatDatTheoHuongDi(huongDoi) != TrangThaiMatDatPhiaTruoc.NguyHiemVuc)
            {
                huongAnToan = huongDoi;
                return true;
            }
        }

        return false;
    }

    private bool LaColliderTuongVatCan(Collider col, float mocChanY, Vector3 diemCham)
    {
        if (!CoCauHinhTuongVatCan() || col == null || col.isTrigger || LaColliderCuaChinhQuai(col))
        {
            return false;
        }

        bool coTagTuong = col.CompareTag(tagTuongVatCan);
        if (!coTagTuong && col.transform.root != null)
        {
            coTagTuong = col.transform.root.CompareTag(tagTuongVatCan);
        }
        if (!coTagTuong)
        {
            return false;
        }

        float nguongDuoiChan = mocChanY + 0.08f;
        if (diemCham.y <= nguongDuoiChan || col.bounds.max.y <= nguongDuoiChan)
        {
            return false;
        }

        return true;
    }

    private bool CoTuongVatCanTheoTia(Vector3 diemBatDau, Vector3 huong, float khoangCach)
    {
        if (!CoCauHinhTuongVatCan() || khoangCach <= 0.001f) return false;

        float yChan = LayDoCaoChanQuai();
        int soHit = Physics.RaycastNonAlloc(diemBatDau, huong, RaycastTuongBuffer, khoangCach, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < soHit; i++)
        {
            RaycastHit hit = RaycastTuongBuffer[i];
            if (LaColliderTuongVatCan(hit.collider, yChan, hit.point))
            {
                return true;
            }
        }
        return false;
    }

    private bool DiemNavMeshHopLeVoiGoc(Vector3 viTriGoc, Vector3 diemNav, float banKinhGioiHan, float lechYToiDa)
    {
        if (Mathf.Abs(diemNav.y - viTriGoc.y) > lechYToiDa)
        {
            return false;
        }

        float dx = diemNav.x - viTriGoc.x;
        float dz = diemNav.z - viTriGoc.z;
        float rMax = Mathf.Max(0.25f, banKinhGioiHan);
        return (dx * dx + dz * dz) <= (rMax * rMax);
    }

    private bool ThuLayDiemTrenNavMesh(Vector3 viTriGoc, float banKinhTim, out Vector3 diemNavMesh)
    {
        diemNavMesh = viTriGoc;
        float rTim = Mathf.Clamp(banKinhTim, 0.25f, Mathf.Max(1.0f, banKinhLayMauNavMesh * 1.5f));
        float lechYToiDa = Mathf.Max(0.5f, doLechDoCaoNavMeshToiDa);
        int mask = LayAreaMaskHopLe();

        Vector3[] cacDiemThu =
        {
            viTriGoc,
            viTriGoc + Vector3.up * 0.4f,
            viTriGoc + Vector3.down * 0.5f
        };

        bool coUngVienGanNhat = false;
        Vector3 ungVienGanNhat = viTriGoc;
        float doLechCaoTotNhat = float.MaxValue;

        for (int i = 0; i < cacDiemThu.Length; i++)
        {
            if (NavMesh.SamplePosition(cacDiemThu[i], out NavMeshHit hit, rTim, mask))
            {
                if (!DiemNavMeshHopLeVoiGoc(viTriGoc, hit.position, rTim * 1.25f, lechYToiDa))
                {
                    continue;
                }

                float lechY = Mathf.Abs(hit.position.y - viTriGoc.y);
                if (!coUngVienGanNhat || lechY < doLechCaoTotNhat)
                {
                    coUngVienGanNhat = true;
                    ungVienGanNhat = hit.position;
                    doLechCaoTotNhat = lechY;
                }
            }
        }

        if (coUngVienGanNhat)
        {
            diemNavMesh = ungVienGanNhat;
            return true;
        }

        return false;
    }

    private bool ThuTimDuongVongHopLe(Vector3 diemBatDauNav, Vector3 viTriDichGoc, out List<Vector3> duongVong, out Vector3 diemTiepCan)
    {
        duongVong = new List<Vector3>();
        diemTiepCan = Vector3.zero;

        float banKinhQuet = Mathf.Clamp(banKinhTimViTriNup * 1.1f, 3.5f, 10.0f);
        float diemTotNhat = float.MinValue;
        List<Vector3> ungVienPathTotNhat = null;
        Vector3 diemUngVienTotNhat = Vector3.zero;

        for (int i = 0; i < 20; i++)
        {
            float gocRad = (gocLechQuetRieng + i * 18f * chieuQuetUuTien) * Mathf.Deg2Rad;
            float r = banKinhQuet * (0.35f + 0.65f * ((i % 4) / 3f));
            Vector3 tamQuet = (i % 2 == 0)
                ? new Vector3(viTriDichGoc.x, viTriDichGoc.y, viTriDichGoc.z)
                : new Vector3(transform.position.x, diemBatDauNav.y, transform.position.z);

            Vector3 diemUngVien = tamQuet + new Vector3(Mathf.Cos(gocRad) * r, 0f, Mathf.Sin(gocRad) * r);

            if (!ThuLayDiemTrenNavMesh(diemUngVien, Mathf.Max(banKinhLayMauNavMesh, 1.5f), out Vector3 diemNav))
            {
                continue;
            }

            if (Mathf.Abs(diemNav.y - diemBatDauNav.y) > Mathf.Max(1.5f, doLechDoCaoNavMeshToiDa * 1.6f))
            {
                continue;
            }

            if (!ThuTinhDuongNavMesh(diemBatDauNav, diemNav, out List<Vector3> corners, out bool thongSuot) || !thongSuot || corners.Count == 0)
            {
                continue;
            }

            Vector3 huongBuoc = corners[0] - transform.position;
            huongBuoc.y = 0f;
            if (huongBuoc.sqrMagnitude > 0.01f && LaHuongBiGhiNhanThatBai(huongBuoc))
            {
                continue;
            }

            float kcToiMucTieu = Vector3.Distance(
                new Vector3(diemNav.x, 0f, diemNav.z),
                new Vector3(viTriDichGoc.x, 0f, viTriDichGoc.z)
            );
            float kcTuQuai = Vector3.Distance(
                new Vector3(diemNav.x, 0f, diemNav.z),
                new Vector3(transform.position.x, 0f, transform.position.z)
            );

            if (kcTuQuai < nguongToiDich * 0.8f) continue;

            float diemSo = 120f - kcToiMucTieu * 2.5f - kcTuQuai * 0.6f;
            if (diemSo > diemTotNhat)
            {
                diemTotNhat = diemSo;
                ungVienPathTotNhat = corners;
                diemUngVienTotNhat = diemNav;
            }
        }

        if (ungVienPathTotNhat != null && ungVienPathTotNhat.Count > 0)
        {
            duongVong = ungVienPathTotNhat;
            diemTiepCan = diemUngVienTotNhat;
            return true;
        }

        return false;
    }

    private Vector3 TinhHuongNgangDuPhong(Vector3 viTriDich)
    {
        Vector3 huongThang = viTriDich - transform.position;
        huongThang.y = 0f;
        if (huongThang.sqrMagnitude <= 0.001f)
        {
            return Vector3.zero;
        }

        huongThang.Normalize();

        for (int i = 1; i <= 8; i++)
        {
            float goc = i * 32f * chieuQuetUuTien;
            Vector3 huongLech = Quaternion.AngleAxis(goc, Vector3.up) * huongThang;
            huongLech.y = 0f;
            huongLech.Normalize();

            if (LaHuongBiGhiNhanThatBai(huongLech)) continue;
            if (batDoVucPhiaTruoc && KiemTraMatDatTheoHuongDi(huongLech) == TrangThaiMatDatPhiaTruoc.NguyHiemVuc) continue;

            Vector3 diemKiemTra = transform.position + huongLech * Mathf.Max(1.0f, banKinhLayMauNavMesh * 1.5f);
            if (ThuLayDiemTrenNavMesh(diemKiemTra, Mathf.Max(banKinhLayMauNavMesh, 1.25f), out _))
            {
                return huongLech;
            }
        }

        for (int i = 1; i <= 8; i++)
        {
            float goc = i * 32f * chieuQuetUuTien;
            Vector3 huongLech = Quaternion.AngleAxis(goc, Vector3.up) * huongThang;
            huongLech.y = 0f;
            huongLech.Normalize();

            if (!LaHuongBiGhiNhanThatBai(huongLech) &&
                (!batDoVucPhiaTruoc || KiemTraMatDatTheoHuongDi(huongLech) != TrangThaiMatDatPhiaTruoc.NguyHiemVuc))
            {
                return huongLech;
            }
        }

        return Vector3.zero;
    }

    private void Awake()
    {
        if (heThongMauCuaQuai == null) heThongMauCuaQuai = GetComponent<HealthSystem>();
        if (boChieuCao == null) boChieuCao = GetComponent<QuaiVatChieuCao>();

        duongNavMesh = new NavMeshPath();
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
        if (string.IsNullOrEmpty(tagTuongVatCan)) tagTuongVatCan = "Wall";
        banKinhLayMauNavMesh = Mathf.Clamp(banKinhLayMauNavMesh, 0.25f, 3.0f);
        doLechDoCaoNavMeshToiDa = Mathf.Clamp(doLechDoCaoNavMeshToiDa, 0.5f, 5.0f);
        doCaoKiemTra = Mathf.Max(0.1f, doCaoKiemTra);
        nguongToiDich = Mathf.Max(0.1f, nguongToiDich);
        tanSuatCapNhatDuongDi = Mathf.Max(0.05f, tanSuatCapNhatDuongDi);
        nguongDichChuyenTinhLaiDuong = Mathf.Max(0.2f, nguongDichChuyenTinhLaiDuong);
        thoiGianChoTinhLaiDuong = Mathf.Max(0.05f, thoiGianChoTinhLaiDuong);
        thoiGianPhatHienMacKet = Mathf.Max(0.4f, thoiGianPhatHienMacKet);
        quangDuongToiThieuKhongKet = Mathf.Max(0.05f, quangDuongToiThieuKhongKet);
        soLanThuTimDuongKhiKet = Mathf.Clamp(soLanThuTimDuongKhiKet, 1, 6);
        thoiGianBoQuaDiemLoi = Mathf.Max(1f, thoiGianBoQuaDiemLoi);
        thoiGianChoThuLaiKhiHetDiem = Mathf.Max(0.5f, thoiGianChoThuLaiKhiHetDiem);
        banKinhTimViTriNup = Mathf.Clamp(banKinhTimViTriNup, 1.5f, 12.0f);
        soHuongQuetViTriNup = Mathf.Clamp(soHuongQuetViTriNup, 4, 24);
        thoiGianChoDoiViTriNup = Mathf.Max(0.2f, thoiGianChoDoiViTriNup);
        banKinhPhatHienDongDoi = Mathf.Max(1.0f, banKinhPhatHienDongDoi);
        khoangCachLyTuongDongDoi = Mathf.Max(0.5f, khoangCachLyTuongDongDoi);
        tanSuatCapNhatDongDoi = Mathf.Clamp(tanSuatCapNhatDongDoi, 0.04f, 0.5f);
        khoangCachDoPhiaTruoc = Mathf.Max(0.2f, khoangCachDoPhiaTruoc);
        doSauVucToiDa = Mathf.Max(2f, doSauVucToiDa);
        nguongChenhCaoTangThap = Mathf.Clamp(nguongChenhCaoTangThap, 0.4f, doSauVucToiDa);
    }

    private void DonDepHuongThatBaiTam()
    {
        for (int i = cacHuongThatBai.Count - 1; i >= 0; i--)
        {
            if (Time.time >= cacHuongThatBai[i].hetHan)
            {
                cacHuongThatBai.RemoveAt(i);
            }
        }
    }

    public void GhiNhanHuongThatBaiTam(Vector3 huong, float thoiGianGhiNhan = 1.5f)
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
            if (Time.time < cacHuongThatBai[i].hetHan && Vector3.Dot(cacHuongThatBai[i].huongNgang, ngang) >= 0.85f)
            {
                return true;
            }
        }
        return false;
    }

    public void VoHieuHoaTuyenDuongHienTai(bool ghiNhanDiemLoi = true, float thoiGianChoTinhLai = 0.12f)
    {
        if (ghiNhanDiemLoi && coDuongDiHopLe && chiSoNutHienTai < duongDiHienTai.Count)
        {
            Vector3 huongLoi = duongDiHienTai[chiSoNutHienTai] - transform.position;
            huongLoi.y = 0f;
            if (huongLoi.sqrMagnitude > 0.01f)
            {
                GhiNhanHuongThatBaiTam(huongLoi, 0.9f);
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

    public bool DaToiDiem(Vector3 viTriDich)
    {
        Vector3 lech = viTriDich - transform.position;
        lech.y = 0f;
        return lech.sqrMagnitude <= nguongToiDich * nguongToiDich;
    }

    public Vector3 ChuanHoaDichTheoMatDat(Vector3 viTriMucTieu, bool mucTieuTrenKhong = false)
    {
        if (ThuLayDiemTrenNavMesh(viTriMucTieu, Mathf.Max(banKinhLayMauNavMesh, 1.5f), out Vector3 diemTheoCaoDoMucTieu))
        {
            return diemTheoCaoDoMucTieu;
        }

        Vector3 diemNeoDoCao = new Vector3(viTriMucTieu.x, transform.position.y, viTriMucTieu.z);
        if (ThuLayDiemTrenNavMesh(diemNeoDoCao, Mathf.Max(banKinhLayMauNavMesh, 1.5f), out Vector3 diemCungMatBang))
        {
            return diemCungMatBang;
        }

        return viTriMucTieu;
    }

    public bool LayDiemTimKiemQuanhKhuVuc(Vector3 viTriTam, out Vector3 diemTimKiem)
    {
        DonDepHuongThatBaiTam();
        diemTimKiem = viTriTam;

        if (coDiemTimKiemKhuVuc && Time.time < thoiDiemDoiDiemTimKiem)
        {
            if (ThuLayDiemTrenNavMesh(diemTimKiemKhuVuc, Mathf.Max(banKinhLayMauNavMesh, 1.5f), out Vector3 diemHopLe) &&
                Vector3.Distance(transform.position, diemHopLe) <= Mathf.Max(8.0f, banKinhTimViTriNup * 1.5f))
            {
                diemTimKiemKhuVuc = diemHopLe;
                diemTimKiem = diemHopLe;
                return true;
            }
            coDiemTimKiemKhuVuc = false;
        }

        float banKinhQuet = Mathf.Clamp(banKinhTimViTriNup * 0.85f, 2.5f, 7.5f);
        float khoangCachToiDaTuQuai = Mathf.Max(7.5f, banKinhTimViTriNup * 1.4f);

        for (int i = 0; i < 18; i++)
        {
            float gocRad = (gocLechQuetRieng + i * 20f * chieuQuetUuTien) * Mathf.Deg2Rad;
            float r = banKinhQuet * (0.4f + 0.6f * ((i % 3) / 2f));
            Vector3 tamQuet = (i % 2 == 0) ? viTriTam : transform.position;
            Vector3 ungVien = tamQuet + new Vector3(Mathf.Cos(gocRad) * r, 0f, Mathf.Sin(gocRad) * r);

            if (!ThuLayDiemTrenNavMesh(ungVien, Mathf.Max(banKinhLayMauNavMesh, 1.5f), out Vector3 diemNav))
            {
                continue;
            }

            if (!DiemNavMeshHopLeVoiGoc(transform.position, diemNav, khoangCachToiDaTuQuai, Mathf.Max(1.5f, doLechDoCaoNavMeshToiDa * 1.5f)))
            {
                continue;
            }

            Vector3 huongToiUngVien = diemNav - transform.position;
            huongToiUngVien.y = 0f;
            if (huongToiUngVien.sqrMagnitude > 0.01f && LaHuongBiGhiNhanThatBai(huongToiUngVien))
            {
                continue;
            }

            if (ThuTinhDuongNavMesh(transform.position, diemNav, out _, out bool thongSuot) && thongSuot)
            {
                diemTimKiemKhuVuc = diemNav;
                coDiemTimKiemKhuVuc = true;
                thoiDiemDoiDiemTimKiem = Time.time + 1.4f;
                diemTimKiem = diemNav;
                return true;
            }
        }

        coDiemTimKiemKhuVuc = false;
        return false;
    }

    public Vector3 TinhDiemTruyDuoiCoGianCach(Transform mucTieu, Vector3 diemGoc)
    {
        if (mucTieu == null) return diemGoc;

        Vector3 gocOnDinh = diemGoc;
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

        float banKinhGian = Mathf.Clamp(khoangCachLyTuongDongDoi * 0.6f, 0.6f, 1.5f);
        Vector3 diemGian = gocOnDinh + huongGian * banKinhGian;

        if (ThuLayDiemTrenNavMesh(diemGian, Mathf.Max(banKinhLayMauNavMesh, 1.5f), out Vector3 diemNavGian))
        {
            return diemNavGian;
        }

        return gocOnDinh;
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
            dangBiDongDoiChanDuong = dangNhuongDuongChoDongDoi;
            return huongDieuChinhCuoi;
        }

        thoiDiemCapNhatDongDoiFloat = Time.time + Mathf.Max(0.04f, tanSuatCapNhatDongDoi) * Random.Range(0.85f, 1.15f);

        float rQuet = Mathf.Max(banKinhPhatHienDongDoi, khoangCachLyTuongDongDoi * 1.6f);
        int maskQuet = lopDongDoiQuaiVat.value != 0 ? lopDongDoiQuaiVat.value : ~0;
        Vector3 tamQuet = transform.position + Vector3.up * Mathf.Max(0.4f, doCaoKiemTra);
        int soHit = Physics.OverlapSphereNonAlloc(tamQuet, rQuet, OverlapDongDoiBuffer, maskQuet, QueryTriggerInteraction.Ignore);

        float khoangCachGanNhatPhiaTruoc = float.MaxValue;
        float khoangCachXaNhatPhiaTruoc = 0f;
        bool coDongDoiPhiaTruoc = false;
        Vector3 lucTachNgang = Vector3.zero;
        bool dangChanTrucDien = false;

        for (int i = 0; i < soHit; i++)
        {
            Collider col = OverlapDongDoiBuffer[i];
            if (col == null || LaColliderCuaChinhQuai(col)) continue;

            QuaiVatTimDuong dongDoi = col.GetComponentInParent<QuaiVatTimDuong>();
            if (dongDoi == null || dongDoi == this) continue;
            if (dongDoi.heThongMauCuaQuai != null && dongDoi.heThongMauCuaQuai.DaChet) continue;
            if (Mathf.Abs(dongDoi.transform.position.y - transform.position.y) > Mathf.Max(1.0f, doLechDoCaoNavMeshToiDa)) continue;

            Vector3 lechTuBanToiTa = transform.position - dongDoi.transform.position;
            lechTuBanToiTa.y = 0f;
            float kc = lechTuBanToiTa.magnitude;
            if (kc <= 0.0001f) continue;

            Vector3 huongTuTaToiBan = dongDoi.transform.position - transform.position;
            huongTuTaToiBan.y = 0f;
            Vector3 huongToiBan = huongTuTaToiBan / kc;

            float doHuongTruoc = Vector3.Dot(huongGoc, huongToiBan);
            bool dongDoiDangDiTruoc = doHuongTruoc > 0.25f;

            if (dongDoiDangDiTruoc)
            {
                coDongDoiPhiaTruoc = true;
                if (kc < khoangCachGanNhatPhiaTruoc)
                {
                    khoangCachGanNhatPhiaTruoc = kc;
                }
                if (kc > khoangCachXaNhatPhiaTruoc)
                {
                    khoangCachXaNhatPhiaTruoc = kc;
                }
            }

            if (kc < khoangCachLyTuongDongDoi * 0.85f)
            {
                Vector3 huongTach = lechTuBanToiTa / kc;
                float mucDo = (khoangCachLyTuongDongDoi * 0.85f - kc) / Mathf.Max(0.1f, khoangCachLyTuongDongDoi * 0.85f);
                lucTachNgang += huongTach * (mucDo * 0.5f);
                if (doHuongTruoc > 0.55f)
                {
                    dangChanTrucDien = true;
                }
            }
        }

        float heSoDieuChinhTocDo = 1f;
        float kcLyTuong = Mathf.Max(0.5f, khoangCachLyTuongDongDoi);

        if (coDongDoiPhiaTruoc)
        {
            if (khoangCachGanNhatPhiaTruoc < kcLyTuong)
            {
                float tyLeGan = Mathf.Clamp01(khoangCachGanNhatPhiaTruoc / kcLyTuong);
                heSoDieuChinhTocDo = Mathf.Lerp(Mathf.Clamp(heSoTocDoGiamToiDa, 0.2f, 0.95f), 1f, tyLeGan);
                dangNhuongDuongChoDongDoi = true;
                dangBiDongDoiChanDuong = dangChanTrucDien || khoangCachGanNhatPhiaTruoc < kcLyTuong * 0.65f;
            }
            else if (khoangCachXaNhatPhiaTruoc > kcLyTuong * 1.15f)
            {
                float phamViTang = Mathf.Max(1.0f, rQuet - kcLyTuong * 1.15f);
                float tyLeXa = Mathf.Clamp01((khoangCachXaNhatPhiaTruoc - kcLyTuong * 1.15f) / phamViTang);
                heSoDieuChinhTocDo = Mathf.Lerp(1f, Mathf.Clamp(heSoTocDoTangToiDa, 1.0f, 1.75f), tyLeXa);
                dangNhuongDuongChoDongDoi = false;
                dangBiDongDoiChanDuong = false;
            }
        }
        else if (lucTachNgang.sqrMagnitude > 0.0001f)
        {
            heSoDieuChinhTocDo = Mathf.Clamp(heSoTocDoGiamToiDa, 0.35f, 0.95f);
            dangNhuongDuongChoDongDoi = true;
            dangBiDongDoiChanDuong = dangChanTrucDien;
        }

        Vector3 huongDieuChinh = huongGoc + lucTachNgang;
        huongDieuChinh.y = 0f;
        if (huongDieuChinh.sqrMagnitude > 0.0001f)
        {
            huongDieuChinh.Normalize();
        }
        else
        {
            huongDieuChinh = huongGoc;
        }

        huongNeDongDoiHienTai = huongDieuChinh;
        huongDieuChinhCuoi = huongDieuChinh;
        heSoTocDo = heSoDieuChinhTocDo;
        heSoTocDoDieuChinhHienTai = heSoDieuChinhTocDo;
        return huongDieuChinh;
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

        DonDepHuongThatBaiTam();

        bool dichDoiNhieu = Vector3.Distance(
            new Vector3(dichDaLapDuong.x, 0f, dichDaLapDuong.z),
            new Vector3(viTriDich.x, 0f, viTriDich.z)
        ) > Mathf.Max(0.2f, nguongDichChuyenTinhLaiDuong);

        if (Time.time >= thoiDiemCapNhatTiepTheo || dichDoiNhieu || huongDiHienTai.sqrMagnitude <= 0.0001f)
        {
            float nhip = Mathf.Max(0.05f, tanSuatCapNhatDuongDi);
            thoiDiemCapNhatTiepTheo = Time.time + nhip * Random.Range(0.85f, 1.15f);
            huongDiHienTai = TinhHuongTheoNavMesh(viTriDich);
            huongDieuChinhCuoi = huongDiHienTai;
        }

        return huongDiHienTai;
    }

    private Vector3 TinhHuongTheoNavMesh(Vector3 viTriDich)
    {
        if (Time.time >= thoiDiemResetDemTinhLai)
        {
            soLanTinhLaiLienTiep = 0;
        }

        bool dichThayDoiLon = Vector3.Distance(
            new Vector3(dichDaLapDuong.x, 0f, dichDaLapDuong.z),
            new Vector3(viTriDich.x, 0f, viTriDich.z)
        ) > Mathf.Max(0.2f, nguongDichChuyenTinhLaiDuong);

        bool duongHetHanHoacChuaCo = !coDuongDiHopLe || duongDiHienTai.Count == 0 || chiSoNutHienTai >= duongDiHienTai.Count;

        while (!duongHetHanHoacChuaCo && chiSoNutHienTai < duongDiHienTai.Count)
        {
            Vector3 lechNut = duongDiHienTai[chiSoNutHienTai] - transform.position;
            lechNut.y = 0f;
            if (lechNut.sqrMagnitude <= nguongToiDich * nguongToiDich)
            {
                chiSoNutHienTai++;
                duongHetHanHoacChuaCo = chiSoNutHienTai >= duongDiHienTai.Count;
                continue;
            }
            break;
        }

        bool choPhepLapLai = Time.time >= thoiDiemCoTheTinhLaiDuong || dichThayDoiLon;
        if ((duongHetHanHoacChuaCo || dichThayDoiLon || dangYeuCauTimLaiDuong) && choPhepLapLai && soLanTinhLaiLienTiep < 6)
        {
            soLanTinhLaiLienTiep++;
            thoiDiemResetDemTinhLai = Time.time + 1.5f;
            thoiDiemCoTheTinhLaiDuong = Time.time + Mathf.Max(0.05f, thoiGianChoTinhLaiDuong) * Random.Range(0.9f, 1.15f);
            LapKeHoachNavMesh(viTriDich);
        }

        if (coDuongDiHopLe && duongDiHienTai.Count > 0 && chiSoNutHienTai < duongDiHienTai.Count)
        {
            Vector3 diemBuocTiep = duongDiHienTai[chiSoNutHienTai];
            Vector3 huongBuoc = diemBuocTiep - transform.position;
            huongBuoc.y = 0f;
            if (huongBuoc.sqrMagnitude > 0.001f)
            {
                huongBuoc.Normalize();
                if (LaHuongBiGhiNhanThatBai(huongBuoc) && !dangBiDongDoiChanDuong)
                {
                    dangBiChanDuong = true;
                    return TinhHuongNgangDuPhong(viTriDich);
                }

                dangBiChanDuong = false;
                dangYeuCauTimLaiDuong = false;
                return huongBuoc;
            }
        }

        if (coDiemTiepCanGanNhat)
        {
            Vector3 lechTiepCan = diemTiepCanGanNhat - transform.position;
            lechTiepCan.y = 0f;
            if (lechTiepCan.sqrMagnitude > nguongToiDich * nguongToiDich)
            {
                Vector3 huongTiepCan = lechTiepCan.normalized;
                if (!LaHuongBiGhiNhanThatBai(huongTiepCan))
                {
                    dangBiChanDuong = false;
                    return huongTiepCan;
                }
            }
        }

        Vector3 huongDuPhong = TinhHuongNgangDuPhong(viTriDich);
        dangBiChanDuong = huongDuPhong.sqrMagnitude <= 0.0001f;
        return huongDuPhong;
    }

    private void LapKeHoachNavMesh(Vector3 viTriDich)
    {
        dichDaLapDuong = viTriDich;
        duongBiCatKhongToiDich = false;
        coDiemTiepCanGanNhat = false;
        dangYeuCauTimLaiDuong = true;

        bool coDiemBatDau = ThuLayDiemTrenNavMesh(transform.position, Mathf.Max(banKinhLayMauNavMesh, 1.5f), out Vector3 diemBatDau);
        bool coDiemDich = ThuLayDiemTrenNavMesh(viTriDich, Mathf.Max(banKinhLayMauNavMesh, 1.6f), out Vector3 diemDich);
        if (!coDiemDich)
        {
            Vector3 dichNeoCaoDo = new Vector3(viTriDich.x, transform.position.y, viTriDich.z);
            coDiemDich = ThuLayDiemTrenNavMesh(dichNeoCaoDo, Mathf.Max(banKinhLayMauNavMesh, 1.6f), out diemDich);
        }

        if (!coDiemBatDau)
        {
            coDuongDiHopLe = false;
            duongDiHienTai.Clear();
            duongBiCatKhongToiDich = true;
            dangYeuCauTimLaiDuong = false;
            return;
        }

        if (coDiemDich && ThuTinhDuongNavMesh(diemBatDau, diemDich, out List<Vector3> cacDiemCorner, out bool thongSuotToiDich))
        {
            if (!thongSuotToiDich)
            {
                duongBiCatKhongToiDich = true;

                if (cacDiemCorner.Count > 0)
                {
                    Vector3 diemCuoiNhanh = cacDiemCorner[cacDiemCorner.Count - 1];
                    float kcToiNhanh = Vector3.Distance(
                        new Vector3(diemCuoiNhanh.x, 0f, diemCuoiNhanh.z),
                        new Vector3(transform.position.x, 0f, transform.position.z)
                    );
                    if (kcToiNhanh > nguongToiDich * 0.8f)
                    {
                        diemTiepCanGanNhat = diemCuoiNhanh;
                        coDiemTiepCanGanNhat = true;
                        duongDiHienTai.Clear();
                        for (int i = 0; i < cacDiemCorner.Count; i++)
                        {
                            duongDiHienTai.Add(cacDiemCorner[i]);
                        }
                        chiSoNutHienTai = 0;
                        coDuongDiHopLe = duongDiHienTai.Count > 0;
                        dangYeuCauTimLaiDuong = false;
                        return;
                    }
                }

                if (ThuTimDuongVongHopLe(diemBatDau, viTriDich, out List<Vector3> duongVong, out Vector3 diemVong))
                {
                    diemTiepCanGanNhat = diemVong;
                    coDiemTiepCanGanNhat = true;
                    duongDiHienTai.Clear();
                    for (int i = 0; i < duongVong.Count; i++)
                    {
                        duongDiHienTai.Add(duongVong[i]);
                    }
                    chiSoNutHienTai = 0;
                    coDuongDiHopLe = duongDiHienTai.Count > 0;
                    dangYeuCauTimLaiDuong = false;
                    return;
                }

                coDuongDiHopLe = false;
                duongDiHienTai.Clear();
                dangYeuCauTimLaiDuong = false;
                return;
            }

            duongDiHienTai.Clear();
            for (int i = 0; i < cacDiemCorner.Count; i++)
            {
                duongDiHienTai.Add(cacDiemCorner[i]);
            }

            if (duongDiHienTai.Count > 0)
            {
                chiSoNutHienTai = 0;
                coDuongDiHopLe = true;
                duongBiCatKhongToiDich = false;
            }
            else
            {
                coDuongDiHopLe = false;
                duongBiCatKhongToiDich = true;
            }
        }
        else
        {
            duongBiCatKhongToiDich = true;
            if (ThuTimDuongVongHopLe(diemBatDau, viTriDich, out List<Vector3> duongVong, out Vector3 diemVong))
            {
                diemTiepCanGanNhat = diemVong;
                coDiemTiepCanGanNhat = true;
                duongDiHienTai.Clear();
                for (int i = 0; i < duongVong.Count; i++)
                {
                    duongDiHienTai.Add(duongVong[i]);
                }
                chiSoNutHienTai = 0;
                coDuongDiHopLe = duongDiHienTai.Count > 0;
            }
            else
            {
                coDuongDiHopLe = false;
                duongDiHienTai.Clear();
            }
        }

        dangYeuCauTimLaiDuong = false;
    }

    private bool ThuTinhDuongNavMesh(Vector3 diemBatDau, Vector3 diemDich, out List<Vector3> ketQuaCorner, out bool thongSuotToiDich)
    {
        ketQuaCorner = new List<Vector3>();
        thongSuotToiDich = false;

        if (duongNavMesh == null)
        {
            duongNavMesh = new NavMeshPath();
        }

        duongNavMesh.ClearCorners();
        bool tinhDuoc = NavMesh.CalculatePath(diemBatDau, diemDich, LayAreaMaskHopLe(), duongNavMesh);
        if (!tinhDuoc || duongNavMesh.corners == null || duongNavMesh.corners.Length == 0)
        {
            return false;
        }

        int batDau = duongNavMesh.corners.Length > 1 ? 1 : 0;
        for (int i = batDau; i < duongNavMesh.corners.Length; i++)
        {
            ketQuaCorner.Add(duongNavMesh.corners[i]);
        }

        if (ketQuaCorner.Count == 0)
        {
            ketQuaCorner.Add(diemDich);
        }

        thongSuotToiDich = duongNavMesh.status == NavMeshPathStatus.PathComplete;
        return ketQuaCorner.Count > 0;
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
            GhiNhanHuongThatBaiTam(huongDiHienTai, 1.2f);
        }

        soLanDaThuKhiKet++;
        chieuQuetUuTien = -chieuQuetUuTien;
        coDiemTimKiemKhuVuc = false;
        thoiDiemCoTheTinhLaiDuong = 0f;
        coDuongDiHopLe = false;
        duongDiHienTai.Clear();
        chiSoNutHienTai = 0;
        dangYeuCauTimLaiDuong = true;
        LapKeHoachNavMesh(diemDichHienTai);

        if (soLanDaThuKhiKet >= Mathf.Max(1, soLanThuTimDuongKhiKet) || duongBiCatKhongToiDich)
        {
            soLanDaThuKhiKet = 0;
            dangTheoDoiKet = false;
            canChuyenDiemTuanTra = true;
        }

        return true;
    }

    public bool CoDuongThangKhongBiChan(Vector3 diemBatDau, Vector3 diemKetThuc)
    {
        Vector3 huong = diemKetThuc - diemBatDau;
        float khoangCach = huong.magnitude;
        if (khoangCach <= 0.01f) return true;

        return !CoTuongVatCanTheoTia(diemBatDau, huong / khoangCach, khoangCach);
    }

    public void HuyViTriNupHienTai(float thoiGianChoTruocKhiTimLai = 0.4f)
    {
        coViTriNupHopLe = false;
        thoiDiemTimKiemNupTiepTheo = Time.time + Mathf.Max(0.1f, thoiGianChoTruocKhiTimLai) * Random.Range(0.8f, 1.2f);
    }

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

            if (Time.time < thoiDiemCoTheDoiViTriNup && conDuongBan)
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

        if (KiemTraViTriCoGocBanHopLe(transform.position, mucTieu, boTanCong, tamBanToiDa, khoangCachAnToan) &&
            ThuLayDiemTrenNavMesh(transform.position, banKinhLayMauNavMesh, out Vector3 diemHienTaiNav))
        {
            viTriNupHienTai = diemHienTaiNav;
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
        float banKinhMax = Mathf.Clamp(banKinhTimViTriNup, 1.5f, 10.0f);
        float[] cacBanKinhQuai = { banKinhMax * 0.45f, banKinhMax * 0.75f, banKinhMax };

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
        if (!ThuLayDiemTrenNavMesh(diemUngVien, banKinhLayMauNavMesh, out Vector3 diemNav)) return;

        float kcTuQuai = Vector3.Distance(
            new Vector3(diemNav.x, 0f, diemNav.z),
            new Vector3(transform.position.x, 0f, transform.position.z)
        );
        if (kcTuQuai > Mathf.Max(2.0f, banKinhTimViTriNup) + banKinhLayMauNavMesh ||
            Mathf.Abs(diemNav.y - transform.position.y) > doLechDoCaoNavMeshToiDa)
        {
            return;
        }

        Vector3 lechPlayer = diemNav - mucTieu.position;
        lechPlayer.y = 0f;
        float kcPlayer = lechPlayer.magnitude;
        if (kcPlayer > tamBanToiDa || kcPlayer < Mathf.Max(0.5f, khoangCachAnToan * 0.7f)) return;

        float diemDanhGia = 120f - kcTuQuai * 3.0f - Mathf.Abs(kcPlayer - tamBanToiDa * 0.65f) * 1.5f + Random.Range(-3f, 3f);
        if (diemDanhGia <= diemTotNhat && timThay) return;
        if (!boTanCong.CoItNhatMotFirePointBanDuoc(diemNav, mucTieu, this)) return;

        if (kcTuQuai > nguongToiDich &&
            (!ThuTinhDuongNavMesh(transform.position, diemNav, out _, out bool thongSuot) || !thongSuot))
        {
            return;
        }

        diemTotNhat = diemDanhGia;
        ungVienTotNhat = diemNav;
        timThay = true;
    }

    private bool KiemTraViTriCoGocBanHopLe(
        Vector3 diemChienDau,
        Transform mucTieu,
        QuaiVatTanCong boTanCong,
        float tamBanToiDa,
        float khoangCachAnToan)
    {
        if (mucTieu == null || boTanCong == null) return false;
        if (!ThuLayDiemTrenNavMesh(diemChienDau, banKinhLayMauNavMesh, out _)) return false;

        Vector3 lech = diemChienDau - mucTieu.position;
        lech.y = 0f;
        float kc = lech.magnitude;
        if (kc > tamBanToiDa * 1.05f || kc < Mathf.Max(0.4f, khoangCachAnToan * 0.65f)) return false;

        return boTanCong.CoItNhatMotFirePointBanDuoc(diemChienDau, mucTieu, this);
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

        Color mauTuyenDuong = Color.green;
        if (dangBiKetHienTai || dangBiChanDuong || (duongBiCatKhongToiDich && !coDuongDiHopLe))
        {
            mauTuyenDuong = Color.red;
        }
        else if (duongBiCatKhongToiDich || dangYeuCauTimLaiDuong)
        {
            mauTuyenDuong = new Color(1f, 0.55f, 0f);
        }

        if (Application.isPlaying && coDuongDiHopLe && duongDiHienTai.Count > 0)
        {
            Gizmos.color = mauTuyenDuong;
            Vector3 diemTruoc = transform.position + Vector3.up * 0.35f;
            int batDau = Mathf.Clamp(chiSoNutHienTai, 0, duongDiHienTai.Count - 1);

            for (int i = batDau; i < duongDiHienTai.Count; i++)
            {
                Vector3 nut = duongDiHienTai[i] + Vector3.up * 0.35f;
                Gizmos.DrawLine(diemTruoc, nut);

                if (i == batDau)
                {
                    Gizmos.color = Color.yellow;
                    Gizmos.DrawSphere(nut, 0.22f);
                    Gizmos.color = mauTuyenDuong;
                }
                else if (i == duongDiHienTai.Count - 1)
                {
                    Gizmos.color = Color.cyan;
                    Gizmos.DrawSphere(nut, 0.25f);
                    Gizmos.color = mauTuyenDuong;
                }
                else
                {
                    Gizmos.DrawSphere(nut, 0.14f);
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
                Gizmos.DrawWireSphere(diemTiepCanGanNhat + Vector3.up * 0.35f, 0.26f);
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

        if (Application.isPlaying && batDoVucPhiaTruoc && diemDoVucGanNhat != Vector3.zero)
        {
            Gizmos.color = trangThaiMatDatHienTai == TrangThaiMatDatPhiaTruoc.NguyHiemVuc
                ? Color.red
                : (trangThaiMatDatHienTai == TrangThaiMatDatPhiaTruoc.CoTheRoiTangThap ? new Color(1f, 0.55f, 0f) : Color.green);
            Vector3 dinhTia = new Vector3(diemDoVucGanNhat.x, LayDoCaoChanQuai() + 0.5f, diemDoVucGanNhat.z);
            Vector3 cuoiTia = coHitDatVucGanNhat
                ? diemHitDatVucGanNhat
                : dinhTia + Vector3.down * Mathf.Max(2f, doSauVucToiDa);
            Gizmos.DrawLine(dinhTia, cuoiTia);
            Gizmos.DrawWireSphere(cuoiTia, 0.14f);
        }
    }
}