using UnityEngine;

public class QuaiVatDieuKhien : MonoBehaviour
{
    public enum TrangThaiAI
    {
        NghiNgoi,
        TuanTra,
        TruyDuoi,
        TanCong
    }

    [Header("0. Trang Thai Hien Tai Cua Quai (Dropdown)")]
    [SerializeField] private TrangThaiAI trangThaiHienThiInspector = TrangThaiAI.TuanTra;

    [Header("1. Tuan Tra Tu Dong & Thu Cong (Patrol)")]
    [SerializeField] private Transform[] cacDiemTuanTra;
    [SerializeField] private float banKinhTuanTraTuDong = 5f;
    [Min(2)]
    [SerializeField] private int soDiemTuanTraTuDong = 4;
    [SerializeField] private float tocDoTuanTra = 3.5f;
    [SerializeField] private float thoiGianDungTaiDiem = 1.5f;

    [Header("2. Truy Duoi (Chase)")]
    [SerializeField] private float tocDoTruyDuoi = 6f;

    [Header("3. Hien Thi Duong Di Trong Scene")]
    [SerializeField] private bool hienThiDuongDiTrongScene = true;

    [Header("4. Tham Chieu Component (De Trong Se Tu Tim)")]
    [SerializeField] private QuaiVatDiChuyen boDiChuyen;
    [SerializeField] private QuaiVatPhatHien boPhatHien;
    [SerializeField] private QuaiVatTimDuong boTimDuong;
    [SerializeField] private QuaiVatTanCong boTanCong;
    [SerializeField] private QuaiVatBaoDong boBaoDong;
    [SerializeField] private QuaiVatChieuCao boChieuCao;
    [SerializeField] private HealthSystem heThongMau;

    private TrangThaiAI trangThaiHienTai = TrangThaiAI.TuanTra;
    private TrangThaiAI trangThaiDropdownTruocDo = TrangThaiAI.TuanTra;
    private Vector3 viTriGocKhoiTao;
    private Vector3[] cacDiemTuDong;
    private int chiSoDiemTuanTra = 0;
    private float boDemThoiGianNghi = 0f;
    private bool dangDiVeDiemCuoiKhiMatDau = false;

    public TrangThaiAI TrangThaiHienTai => trangThaiHienTai;

    private void DongBoTrangThaiDropdown()
    {
        trangThaiHienThiInspector = trangThaiHienTai;
        trangThaiDropdownTruocDo = trangThaiHienTai;
    }

    private void DamBaoThamChieu()
    {
        if (boDiChuyen == null) boDiChuyen = GetComponent<QuaiVatDiChuyen>();
        if (boPhatHien == null) boPhatHien = GetComponent<QuaiVatPhatHien>();
        if (boTimDuong == null) boTimDuong = GetComponent<QuaiVatTimDuong>();
        if (boTanCong == null) boTanCong = GetComponent<QuaiVatTanCong>();
        if (boBaoDong == null) boBaoDong = GetComponent<QuaiVatBaoDong>();
        if (boChieuCao == null) boChieuCao = GetComponent<QuaiVatChieuCao>();
        if (heThongMau == null) heThongMau = GetComponent<HealthSystem>();
    }

    private void Awake()
    {
        DamBaoThamChieu();
        viTriGocKhoiTao = transform.position;
        TaoDanhSachDiemTuanTraTuDong();
        trangThaiHienTai = TrangThaiAI.TuanTra;
        DongBoTrangThaiDropdown();
    }

    private void OnValidate()
    {
        banKinhTuanTraTuDong = Mathf.Max(1f, banKinhTuanTraTuDong);
        soDiemTuanTraTuDong = Mathf.Max(2, soDiemTuanTraTuDong);
        tocDoTuanTra = Mathf.Max(0.1f, tocDoTuanTra);
        thoiGianDungTaiDiem = Mathf.Max(0.1f, thoiGianDungTaiDiem);
        tocDoTruyDuoi = Mathf.Max(0.1f, tocDoTruyDuoi);

        if (Application.isPlaying && trangThaiHienThiInspector != trangThaiDropdownTruocDo)
        {
            trangThaiHienTai = trangThaiHienThiInspector;
            trangThaiDropdownTruocDo = trangThaiHienThiInspector;
            if (trangThaiHienTai == TrangThaiAI.NghiNgoi)
            {
                boDemThoiGianNghi = Mathf.Max(0.2f, thoiGianDungTaiDiem);
            }
            else if (trangThaiHienTai == TrangThaiAI.TuanTra)
            {
                dangDiVeDiemCuoiKhiMatDau = false;
                boTimDuong?.ResetTheoDoiKet();
            }
        }
    }

    private void OnEnable()
    {
        if (heThongMau != null)
        {
            heThongMau.onChet.AddListener(XuLyKhiQuaiChet);
        }
    }

    private void OnDisable()
    {
        if (heThongMau != null)
        {
            heThongMau.onChet.RemoveListener(XuLyKhiQuaiChet);
        }

        if (boTanCong != null)
        {
            boTanCong.DungKhaiHoaAnToan();
        }
    }

    private void XuLyKhiQuaiChet()
    {
        trangThaiHienTai = TrangThaiAI.NghiNgoi;
        DongBoTrangThaiDropdown();
        dangDiVeDiemCuoiKhiMatDau = false;

        if (boTanCong != null)
        {
            boTanCong.DungKhaiHoaAnToan();
            boTanCong.enabled = false;
        }

        if (boBaoDong != null)
        {
            boBaoDong.HuyNhiemVuBaoDong();
            boBaoDong.enabled = false;
        }

        boTimDuong?.DungAgent();
        if (boDiChuyen != null)
        {
            boDiChuyen.DungDiChuyen();
            boDiChuyen.enabled = false;
        }

        if (boPhatHien != null) boPhatHien.enabled = false;
        if (boTimDuong != null) boTimDuong.enabled = false;

        enabled = false;
    }

    private void Update()
    {
        DamBaoThamChieu();

        if (heThongMau != null && heThongMau.DaChet)
        {
            XuLyKhiQuaiChet();
            return;
        }

        bool coMucTieuHienTai = boPhatHien != null && boPhatHien.DaPhatHienMucTieu && boPhatHien.MucTieuHienTai != null;
        bool coGhiNhoViTri = boPhatHien != null && boPhatHien.CoViTriGhiNho;

        if (coMucTieuHienTai)
        {
            dangDiVeDiemCuoiKhiMatDau = false;
            if (boBaoDong != null && boBaoDong.CoNhiemVuBaoDongHoatDong)
            {
                boBaoDong.HuyNhiemVuBaoDong();
            }

            bool laQuaiTamXa = boTanCong != null && boTanCong.LoaiTanCong == QuaiVatTanCong.KieuTanCong.TamXa;
            if (laQuaiTamXa)
            {
                bool banTrungDuoc = boTimDuong != null && boTimDuong.CoTheBanTrungMucTieu(boPhatHien.MucTieuHienTai, boTanCong, transform.position);
                trangThaiHienTai = banTrungDuoc ? TrangThaiAI.TanCong : TrangThaiAI.TruyDuoi;
            }
            else if (boTanCong != null && boTanCong.CoTheTanCongMucTieu(boPhatHien.MucTieuHienTai, boTimDuong))
            {
                trangThaiHienTai = TrangThaiAI.TanCong;
            }
            else
            {
                trangThaiHienTai = TrangThaiAI.TruyDuoi;
            }
        }
        else if (dangDiVeDiemCuoiKhiMatDau)
        {
            trangThaiHienTai = TrangThaiAI.TuanTra;
        }
        else if (coGhiNhoViTri || trangThaiHienTai == TrangThaiAI.TruyDuoi || trangThaiHienTai == TrangThaiAI.TanCong)
        {
            dangDiVeDiemCuoiKhiMatDau = true;
            trangThaiHienTai = TrangThaiAI.TuanTra;
        }
        else if (trangThaiHienTai == TrangThaiAI.NghiNgoi)
        {
            boDemThoiGianNghi -= Time.deltaTime;
            if (boDemThoiGianNghi <= 0f)
            {
                trangThaiHienTai = TrangThaiAI.TuanTra;
            }
        }
        else if (trangThaiHienTai != TrangThaiAI.TuanTra)
        {
            trangThaiHienTai = TrangThaiAI.TuanTra;
        }

        DongBoTrangThaiDropdown();
        ThucThiTrangThai();
    }

    private void ThucThiTrangThai()
    {
        switch (trangThaiHienTai)
        {
            case TrangThaiAI.NghiNgoi:
                XuLyNghiNgoi();
                break;

            case TrangThaiAI.TuanTra:
                XuLyTuanTra();
                break;

            case TrangThaiAI.TruyDuoi:
                XuLyTruyDuoi();
                break;

            case TrangThaiAI.TanCong:
                XuLyTanCong();
                break;
        }
    }

    private bool ApDungLenhDiChuyenDuyNhat(
        Vector3 diemDich,
        float tocDo,
        out bool chuyenDiemTuanTra,
        bool xoayVeHuongDich = true,
        bool kiemTraKet = false,
        int chiSoDiemTuanTraHienTai = -1)
    {
        chuyenDiemTuanTra = false;
        if (boDiChuyen == null) return false;

        if (boTimDuong != null && boTimDuong.DaToiDiem(diemDich))
        {
            boTimDuong.DungAgent();
            boDiChuyen.DungDiChuyen();
            return true;
        }

        if (boTimDuong != null && boTimDuong.Agent != null && boTimDuong.Agent.enabled && boTimDuong.Agent.isOnNavMesh)
        {
            boTimDuong.DatDichAgent(diemDich, tocDo);
            Vector3 huongAgent = boTimDuong.HuongDiHienTai;
            if (huongAgent.sqrMagnitude > 0.001f)
            {
                if (boTimDuong.CoHuongDiAnToanKhongVuc(huongAgent, out Vector3 huongAnToan))
                {
                    boDiChuyen.DatDiChuyen(huongAnToan, tocDo);
                    return true;
                }
                boTimDuong.DungAgent();
                boDiChuyen.DungDiChuyen();
                return false;
            }
            return true;
        }

        Vector3 huongThang = diemDich - transform.position;
        huongThang.y = 0f;
        if (huongThang.sqrMagnitude <= 0.01f)
        {
            boDiChuyen.DungDiChuyen();
            return false;
        }

        Vector3 dir = huongThang.normalized;
        if (boTimDuong != null && !boTimDuong.CoHuongDiAnToanKhongVuc(dir, out dir))
        {
            boDiChuyen.DungDiChuyen();
            return false;
        }

        boDiChuyen.DatDiChuyen(dir, tocDo);
        return true;
    }

    private void XuLyNghiNgoi()
    {
        boTimDuong?.DungAgent();
        if (boDiChuyen != null) boDiChuyen.DungDiChuyen();
    }

    private void XuLyTuanTra()
    {
        if (dangDiVeDiemCuoiKhiMatDau && boPhatHien != null)
        {
            Vector3 diemCuoi = boPhatHien.ViTriCuoiCungThayMucTieu;
            Vector3 diemCuoiHopLe = boTimDuong != null ? boTimDuong.ChuanHoaDichTheoMatDat(diemCuoi, false) : diemCuoi;
            if (boTimDuong == null || boTimDuong.DaToiDiem(diemCuoiHopLe))
            {
                dangDiVeDiemCuoiKhiMatDau = false;
            }
            else
            {
                ApDungLenhDiChuyenDuyNhat(diemCuoiHopLe, tocDoTuanTra, out _);
                return;
            }
        }

        if (boBaoDong != null && boBaoDong.CoNhiemVuBaoDongHoatDong)
        {
            if (boBaoDong.NhiemVuHienTai == QuaiVatBaoDong.NhiemVuBaoDong.KiemTraDongDoi)
            {
                if (boTimDuong != null && boTimDuong.DaToiDiem(boBaoDong.DiemNhiemVuDaChot))
                {
                    boTimDuong?.DungAgent();
                    boDiChuyen?.DungDiChuyen();
                    boBaoDong.DanhDauDaToiDiemQuanSatDongDoi();
                    return;
                }

                if (!boBaoDong.DangQuanSatTaiCho)
                {
                    ApDungLenhDiChuyenDuyNhat(boBaoDong.DiemNhiemVuDaChot, tocDoTruyDuoi, out _);
                    return;
                }

                boTimDuong?.DungAgent();
                boDiChuyen?.DungDiChuyen();
                return;
            }

            if (boBaoDong.NhiemVuHienTai == QuaiVatBaoDong.NhiemVuBaoDong.TimKiemKhuVuc)
            {
                if (boTimDuong != null && boTimDuong.DaToiDiem(boBaoDong.DiemNhiemVuDaChot))
                {
                    boTimDuong?.DungAgent();
                    boDiChuyen?.DungDiChuyen();
                    return;
                }

                ApDungLenhDiChuyenDuyNhat(boBaoDong.DiemNhiemVuDaChot, tocDoTruyDuoi, out _);
                return;
            }
        }

        if (!LayDiemTuanTraHienTai(out Vector3 viTriDich, out _))
        {
            TaoDanhSachDiemTuanTraTuDong();
            if (!LayDiemTuanTraHienTai(out viTriDich, out _))
            {
                trangThaiHienTai = TrangThaiAI.NghiNgoi;
                DongBoTrangThaiDropdown();
                boTimDuong?.DungAgent();
                if (boDiChuyen != null) boDiChuyen.DungDiChuyen();
                return;
            }
        }

        if (boTimDuong != null && boTimDuong.DaToiDiem(viTriDich))
        {
            boTimDuong.DungAgent();
            boDiChuyen.DungDiChuyen();
            boDemThoiGianNghi = Mathf.Max(0.1f, thoiGianDungTaiDiem) * Random.Range(0.7f, 1.35f);
            ChuyenSangDiemTuanTraKeTiep();
            trangThaiHienTai = TrangThaiAI.NghiNgoi;
            DongBoTrangThaiDropdown();
            return;
        }

        ApDungLenhDiChuyenDuyNhat(viTriDich, tocDoTuanTra, out _);
    }

    private void XuLyTruyDuoi()
    {
        if (boPhatHien == null || boPhatHien.MucTieuHienTai == null)
        {
            boTimDuong?.DungAgent();
            trangThaiHienTai = TrangThaiAI.TuanTra;
            DongBoTrangThaiDropdown();
            return;
        }

        Transform mucTieu = boPhatHien.MucTieuHienTai;
        bool laQuaiTamXa = boTanCong != null && boTanCong.LoaiTanCong == QuaiVatTanCong.KieuTanCong.TamXa;

        if (laQuaiTamXa && boTimDuong != null)
        {
            if (boTimDuong.CoTheBanTrungMucTieu(mucTieu, boTanCong, transform.position))
            {
                boTimDuong.DungAgent();
                boDiChuyen?.DungDiChuyen();
                boDiChuyen?.XoayVeHuong(mucTieu.position);
                boTanCong.ThuTanCong(mucTieu, boTimDuong);
                return;
            }

            if (boTimDuong.ThuTimViTriBanTrungMucTieu(mucTieu, boTanCong, boTanCong.TamDanhTamXa, out Vector3 viTriBanTrung))
            {
                ApDungLenhDiChuyenDuyNhat(viTriBanTrung, tocDoTruyDuoi, out _);
                return;
            }
        }

        Vector3 diemTheoDoi = boPhatHien.TocDoMucTieu > 4.5f
            ? boPhatHien.LayViTriMucTieuDuDoanNgan(0.2f)
            : mucTieu.position;

        Vector3 dichHopLe = boTimDuong != null
            ? boTimDuong.ChuanHoaDichTheoMatDat(diemTheoDoi, boPhatHien.MucTieuDangTrenKhong)
            : diemTheoDoi;

        ApDungLenhDiChuyenDuyNhat(dichHopLe, tocDoTruyDuoi, out _);
    }

    private void XuLyTanCong()
    {
        boTimDuong?.DungAgent();
        if (boDiChuyen != null) boDiChuyen.DungDiChuyen();

        if (boPhatHien == null || boPhatHien.MucTieuHienTai == null)
        {
            trangThaiHienTai = TrangThaiAI.TuanTra;
            DongBoTrangThaiDropdown();
            return;
        }

        if (boDiChuyen != null) boDiChuyen.XoayVeHuong(boPhatHien.MucTieuHienTai.position);
        if (boTanCong != null) boTanCong.ThuTanCong(boPhatHien.MucTieuHienTai, boTimDuong);
    }

    private void TaoDanhSachDiemTuanTraTuDong()
    {
        int soDiem = Mathf.Max(2, soDiemTuanTraTuDong);
        float banKinh = Mathf.Max(1f, banKinhTuanTraTuDong);
        float gocKhoiDau = Random.Range(0f, 360f);
        int chieu = Random.value < 0.5f ? -1 : 1;
        cacDiemTuDong = new Vector3[soDiem];

        for (int i = 0; i < soDiem; i++)
        {
            float goc = (gocKhoiDau + (360f / soDiem) * i * chieu) * Mathf.Deg2Rad;
            Vector3 diemUngVien = viTriGocKhoiTao + new Vector3(Mathf.Cos(goc) * banKinh, 0f, Mathf.Sin(goc) * banKinh);
            cacDiemTuDong[i] = boTimDuong != null ? boTimDuong.ChuanHoaDichTheoMatDat(diemUngVien, false) : diemUngVien;
        }

        chiSoDiemTuanTra = Random.Range(0, soDiem);
    }

    private bool LayDiemTuanTraHienTai(out Vector3 diem, out int chiSoTraVe)
    {
        diem = transform.position;
        chiSoTraVe = -1;

        if (cacDiemTuanTra != null && cacDiemTuanTra.Length > 0)
        {
            for (int i = 0; i < cacDiemTuanTra.Length; i++)
            {
                int idx = (chiSoDiemTuanTra + i) % cacDiemTuanTra.Length;
                if (cacDiemTuanTra[idx] != null)
                {
                    chiSoDiemTuanTra = idx;
                    chiSoTraVe = idx;
                    diem = cacDiemTuanTra[idx].position;
                    return true;
                }
            }
            return false;
        }

        if (cacDiemTuDong == null || cacDiemTuDong.Length == 0)
        {
            TaoDanhSachDiemTuanTraTuDong();
        }

        if (cacDiemTuDong != null && cacDiemTuDong.Length > 0)
        {
            chiSoTraVe = chiSoDiemTuanTra;
            diem = cacDiemTuDong[chiSoDiemTuanTra];
            return true;
        }

        return false;
    }

    private void ChuyenSangDiemTuanTraKeTiep()
    {
        int tong = cacDiemTuanTra != null && cacDiemTuanTra.Length > 0
            ? cacDiemTuanTra.Length
            : (cacDiemTuDong != null ? cacDiemTuDong.Length : 0);
        if (tong <= 0) return;
        chiSoDiemTuanTra = (chiSoDiemTuanTra + 1) % tong;
    }

    private void OnDrawGizmos()
    {
        if (!hienThiDuongDiTrongScene) return;

        Vector3 goc = Application.isPlaying ? viTriGocKhoiTao : transform.position;
        int soDiem = Mathf.Max(2, soDiemTuanTraTuDong);
        float banKinh = Mathf.Max(1f, banKinhTuanTraTuDong);

        Gizmos.color = Color.cyan;
        for (int i = 0; i < soDiem; i++)
        {
            float g1 = (360f / soDiem) * i * Mathf.Deg2Rad;
            float g2 = (360f / soDiem) * ((i + 1) % soDiem) * Mathf.Deg2Rad;
            Vector3 p1 = goc + new Vector3(Mathf.Cos(g1) * banKinh, 0f, Mathf.Sin(g1) * banKinh);
            Vector3 p2 = goc + new Vector3(Mathf.Cos(g2) * banKinh, 0f, Mathf.Sin(g2) * banKinh);
            Gizmos.DrawSphere(p1 + Vector3.up * 0.25f, 0.2f);
            Gizmos.DrawLine(p1 + Vector3.up * 0.25f, p2 + Vector3.up * 0.25f);
        }

        if (boTimDuong != null && boTimDuong.HuongDiHienTai.sqrMagnitude > 0.001f)
        {
            Gizmos.color = Color.green;
            Vector3 batDau = transform.position + Vector3.up * 0.6f;
            Gizmos.DrawLine(batDau, batDau + boTimDuong.HuongDiHienTai.normalized * 1.8f);
        }
    }
}