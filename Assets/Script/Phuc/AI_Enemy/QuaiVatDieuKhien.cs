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
    private int soLanBiKetKhiTruyDuoi = 0;
    private float thoiDiemChuyenTimKiemKhiBiChan = 0f;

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
        soLanBiKetKhiTruyDuoi = 0;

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
            boDiChuyen.DungDiChuyen();
            boTimDuong.ResetTheoDoiKet();
            return true;
        }

        Vector3 dichThucTe = new Vector3(diemDich.x, transform.position.y, diemDich.z);
        Vector3 huongDi = boTimDuong != null
            ? boTimDuong.LayHuongDiDen(dichThucTe)
            : (dichThucTe - transform.position).normalized;

        if (huongDi.sqrMagnitude <= 0.001f)
        {
            Vector3 huongThang = dichThucTe - transform.position;
            huongThang.y = 0f;
            if (huongThang.sqrMagnitude > 0.01f)
            {
                huongDi = huongThang.normalized;
            }
            else
            {
                boDiChuyen.DungDiChuyen();
                return false;
            }
        }

        if (boTimDuong != null)
        {
            if (!boTimDuong.CoHuongDiAnToanKhongVuc(huongDi, out Vector3 huongAnToanVuc))
            {
                boDiChuyen.DungDiChuyen();
                if (kiemTraKet && boTimDuong.CapNhatVaKiemTraBiKet(true, dichThucTe, out bool doiDiem))
                {
                    if (doiDiem && chiSoDiemTuanTraHienTai >= 0)
                    {
                        boTimDuong.DanhDauDiemTuanTraTamBoQua(chiSoDiemTuanTraHienTai);
                        chuyenDiemTuanTra = true;
                    }
                }
                return false;
            }
            huongDi = huongAnToanVuc;
        }

        float heSoTocDo = 1f;
        if (boTimDuong != null)
        {
            huongDi = boTimDuong.ApDungNeTranhDongDoiVaNhuongDuong(
                huongDi,
                tocDo,
                trangThaiHienTai == TrangThaiAI.TruyDuoi,
                out heSoTocDo
            );

            if (huongDi.sqrMagnitude <= 0.001f)
            {
                Vector3 huongThang = dichThucTe - transform.position;
                huongThang.y = 0f;
                if (huongThang.sqrMagnitude > 0.01f &&
                    boTimDuong.CoHuongDiAnToanKhongVuc(huongThang.normalized, out Vector3 huongThangAnToan))
                {
                    huongDi = huongThangAnToan;
                    heSoTocDo = Mathf.Max(0.45f, heSoTocDo);
                }
                else
                {
                    boDiChuyen.DungDiChuyen();
                    return false;
                }
            }
            else if (!boTimDuong.CoHuongDiAnToanKhongVuc(huongDi, out Vector3 huongSauNeAnToan))
            {
                boDiChuyen.DungDiChuyen();
                return false;
            }
            else
            {
                huongDi = huongSauNeAnToan;
            }
        }

        float tocDoThucTe = tocDo * heSoTocDo;
        if (tocDoThucTe <= 0.01f)
        {
            boDiChuyen.DungDiChuyen();
            if (xoayVeHuongDich)
            {
                boDiChuyen.XoayVeHuong(dichThucTe);
            }
            return true;
        }

        boDiChuyen.DatDiChuyen(huongDi, tocDoThucTe);

        if (kiemTraKet && boTimDuong != null)
        {
            if (boTimDuong.CapNhatVaKiemTraBiKet(true, dichThucTe, out bool doiDiem))
            {
                if (doiDiem && chiSoDiemTuanTraHienTai >= 0)
                {
                    boTimDuong.DanhDauDiemTuanTraTamBoQua(chiSoDiemTuanTraHienTai);
                    chuyenDiemTuanTra = true;
                }
            }
        }

        return true;
    }

    private void XuLyNghiNgoi()
    {
        if (boTimDuong != null) boTimDuong.ResetTheoDoiKet();
        if (boDiChuyen != null) boDiChuyen.DungDiChuyen();
    }

    private void XuLyTuanTra()
    {
        if (boTimDuong != null && boTimDuong.DangTamNgungDoHetDiem)
        {
            if (boDiChuyen != null) boDiChuyen.DungDiChuyen();
            return;
        }

        if (dangDiVeDiemCuoiKhiMatDau && boPhatHien != null)
        {
            Vector3 diemCuoi = boPhatHien.ViTriCuoiCungThayMucTieu;
            Vector3 diemCuoiHopLe = boTimDuong != null ? boTimDuong.ChuanHoaDichTheoMatDat(diemCuoi, false) : new Vector3(diemCuoi.x, transform.position.y, diemCuoi.z);
            if (boTimDuong == null || boTimDuong.DaToiDiem(diemCuoiHopLe))
            {
                dangDiVeDiemCuoiKhiMatDau = false;
            }
            else
            {
                bool diDuoc = ApDungLenhDiChuyenDuyNhat(diemCuoiHopLe, tocDoTuanTra, out _, xoayVeHuongDich: true, kiemTraKet: true, chiSoDiemTuanTraHienTai: -1);
                if (!diDuoc && boTimDuong != null && boTimDuong.KhongCoDuongToiDich)
                {
                    dangDiVeDiemCuoiKhiMatDau = false;
                }
                return;
            }
        }

        if (boBaoDong != null && boBaoDong.CoNhiemVuBaoDongHoatDong)
        {
            if (boBaoDong.NhiemVuHienTai == QuaiVatBaoDong.NhiemVuBaoDong.KiemTraDongDoi)
            {
                if (boTimDuong != null && boTimDuong.DaToiDiem(boBaoDong.DiemNhiemVuDaChot))
                {
                    boDiChuyen?.DungDiChuyen();
                    boBaoDong.DanhDauDaToiDiemQuanSatDongDoi();
                    return;
                }

                if (!boBaoDong.DangQuanSatTaiCho)
                {
                    bool diDuoc = ApDungLenhDiChuyenDuyNhat(boBaoDong.DiemNhiemVuDaChot, tocDoTruyDuoi, out _, xoayVeHuongDich: true, kiemTraKet: true, chiSoDiemTuanTraHienTai: -1);
                    if (!diDuoc && boTimDuong != null && boTimDuong.KhongCoDuongToiDich)
                    {
                        boBaoDong.HuyNhiemVuBaoDong();
                    }
                    return;
                }

                boDiChuyen?.DungDiChuyen();
                return;
            }

            if (boBaoDong.NhiemVuHienTai == QuaiVatBaoDong.NhiemVuBaoDong.TimKiemKhuVuc)
            {
                if (boTimDuong != null && boTimDuong.DaToiDiem(boBaoDong.DiemNhiemVuDaChot))
                {
                    boDiChuyen?.DungDiChuyen();
                    return;
                }

                bool diDuoc = ApDungLenhDiChuyenDuyNhat(boBaoDong.DiemNhiemVuDaChot, tocDoTruyDuoi, out _, xoayVeHuongDich: true, kiemTraKet: true, chiSoDiemTuanTraHienTai: -1);
                if (!diDuoc && boTimDuong != null && boTimDuong.KhongCoDuongToiDich)
                {
                    boBaoDong.HuyNhiemVuBaoDong();
                }
                return;
            }
        }

        if (!LayDiemTuanTraHienTai(out Vector3 viTriDich, out int chiSoDiem))
        {
            TaoDanhSachDiemTuanTraTuDong();
            if (!LayDiemTuanTraHienTai(out viTriDich, out chiSoDiem))
            {
                trangThaiHienTai = TrangThaiAI.NghiNgoi;
                DongBoTrangThaiDropdown();
                if (boDiChuyen != null) boDiChuyen.DungDiChuyen();
                return;
            }
        }

        if (boTimDuong != null && boTimDuong.DaToiDiem(viTriDich))
        {
            boDiChuyen.DungDiChuyen();
            boTimDuong.ResetTheoDoiKet();
            boDemThoiGianNghi = Mathf.Max(0.1f, thoiGianDungTaiDiem) * Random.Range(0.7f, 1.35f);
            ChuyenSangDiemTuanTraKeTiep();
            trangThaiHienTai = TrangThaiAI.NghiNgoi;
            DongBoTrangThaiDropdown();
            return;
        }

        ApDungLenhDiChuyenDuyNhat(viTriDich, tocDoTuanTra, out bool chuyenDiem, xoayVeHuongDich: true, kiemTraKet: true, chiSoDiemTuanTraHienTai: chiSoDiem);
        if (chuyenDiem)
        {
            if (!ChuyenSangDiemTuanTraHopLeKeTiep())
            {
                boTimDuong?.KichHoatTamNgungKhiHetDiemTuanTra();
                boDiChuyen.DungDiChuyen();
                trangThaiHienTai = TrangThaiAI.NghiNgoi;
                DongBoTrangThaiDropdown();
            }
        }
    }

    private void XuLyTruyDuoi()
    {
        if (boPhatHien == null || boPhatHien.MucTieuHienTai == null)
        {
            soLanBiKetKhiTruyDuoi = 0;
            if (boTimDuong != null) boTimDuong.ResetTheoDoiKet();
            trangThaiHienTai = TrangThaiAI.TuanTra;
            DongBoTrangThaiDropdown();
            return;
        }

        Transform mucTieu = boPhatHien.MucTieuHienTai;
        bool hoTroTamXa = boTanCong != null && boTanCong.LoaiTanCong != QuaiVatTanCong.KieuTanCong.CanChien;
        bool quaiCanChienThuan = boTanCong == null || boTanCong.LoaiTanCong == QuaiVatTanCong.KieuTanCong.CanChien;

        if (boTanCong != null && boTanCong.DaVaoVungTranhCanChien(mucTieu))
        {
            soLanBiKetKhiTruyDuoi = 0;
            if (boTimDuong != null) boTimDuong.ResetTheoDoiKet();
            if (boDiChuyen != null)
            {
                boDiChuyen.DungDiChuyen();
                boDiChuyen.XoayVeHuong(mucTieu.position);
            }
            boTanCong.ThuTanCong(mucTieu, boTimDuong);
            return;
        }

        bool dungChienThuatTamXa = boTanCong != null &&
                                  (boTanCong.LaQuaiTamXaUuTien() || boTanCong.DangOVungChienDauTamXa(mucTieu, boTimDuong));

        if (dungChienThuatTamXa && boTimDuong != null)
        {
            if (boTimDuong.CoTheBanTrungMucTieu(mucTieu, boTanCong, transform.position))
            {
                if (boDiChuyen != null)
                {
                    boDiChuyen.DungDiChuyen();
                    boDiChuyen.XoayVeHuong(mucTieu.position);
                }
                boTanCong.ThuTanCong(mucTieu, boTimDuong);
                return;
            }

            if (boTimDuong.ThuTimViTriBanTrungMucTieu(mucTieu, boTanCong, boTanCong.TamDanhTamXa, out Vector3 viTriBanTrung))
            {
                if (!boTimDuong.DaToiDiem(viTriBanTrung))
                {
                    bool diDuocBan = ApDungLenhDiChuyenDuyNhat(viTriBanTrung, tocDoTruyDuoi, out _, xoayVeHuongDich: true, kiemTraKet: true, chiSoDiemTuanTraHienTai: -1);
                    if (diDuocBan) return;
                }
            }

            if (boTimDuong.ThuTimHoacGiuViTriNup(mucTieu, boTanCong, boTanCong.TamDanhTamXa, boTanCong.MinimumSafeDistance, out Vector3 viTriBan))
            {
                if (!boTimDuong.DaToiDiem(viTriBan))
                {
                    bool diDuocNup = ApDungLenhDiChuyenDuyNhat(viTriBan, tocDoTruyDuoi, out _, xoayVeHuongDich: true, kiemTraKet: true, chiSoDiemTuanTraHienTai: -1);
                    if (diDuocNup) return;
                    boTimDuong.HuyViTriNupHienTai(0.4f);
                }
                else if (boTimDuong.CoTheBanTrungMucTieu(mucTieu, boTanCong, transform.position))
                {
                    if (boDiChuyen != null)
                    {
                        boDiChuyen.DungDiChuyen();
                        boDiChuyen.XoayVeHuong(mucTieu.position);
                    }
                    if (!boTanCong.ThuTanCong(mucTieu, boTimDuong))
                    {
                        boTimDuong.HuyViTriNupHienTai(0.35f);
                    }
                    return;
                }
            }

            Vector3 diemTienGanPlayer = boTimDuong.ChuanHoaDichTheoMatDat(mucTieu.position, boPhatHien.MucTieuDangTrenKhong);
            ApDungLenhDiChuyenDuyNhat(diemTienGanPlayer, tocDoTruyDuoi, out _, xoayVeHuongDich: true, kiemTraKet: true, chiSoDiemTuanTraHienTai: -1);
            return;
        }

        Vector3 diemTheoDoi = boPhatHien.TocDoMucTieu > 4.5f
            ? boPhatHien.LayViTriMucTieuDuDoanNgan(0.2f)
            : mucTieu.position;

        Vector3 dichHopLe = boTimDuong != null
            ? boTimDuong.ChuanHoaDichTheoMatDat(diemTheoDoi, boPhatHien.MucTieuDangTrenKhong)
            : new Vector3(diemTheoDoi.x, transform.position.y, diemTheoDoi.z);

        if (boTimDuong != null)
        {
            dichHopLe = boTimDuong.TinhDiemTruyDuoiCoGianCach(mucTieu, dichHopLe);
        }

        Vector3 dichCuoiCung = dichHopLe;
        if (Time.time < thoiDiemChuyenTimKiemKhiBiChan && boTimDuong != null && boTimDuong.LayDiemTimKiemQuanhKhuVuc(dichHopLe, out Vector3 diemTim))
        {
            dichCuoiCung = diemTim;
        }

        bool diDuoc = ApDungLenhDiChuyenDuyNhat(dichCuoiCung, tocDoTruyDuoi, out _, xoayVeHuongDich: true, kiemTraKet: true, chiSoDiemTuanTraHienTai: -1);

        if (boTimDuong != null && boTimDuong.KhongCoDuongToiDich)
        {
            if (boTanCong != null && boTanCong.CoTheTanCongMucTieu(mucTieu, boTimDuong))
            {
                boDiChuyen?.DungDiChuyen();
                boDiChuyen?.XoayVeHuong(mucTieu.position);
                boTanCong.ThuTanCong(mucTieu, boTimDuong);
                return;
            }

            if (boTimDuong.CoDiemTiepCanGanNhat && !boTimDuong.DaToiDiem(boTimDuong.DiemTiepCanGanNhat))
            {
                if (ApDungLenhDiChuyenDuyNhat(boTimDuong.DiemTiepCanGanNhat, tocDoTruyDuoi, out _, xoayVeHuongDich: true, kiemTraKet: true, chiSoDiemTuanTraHienTai: -1))
                {
                    return;
                }
            }

            if (boTimDuong.LayDiemTimKiemQuanhKhuVuc(dichHopLe, out Vector3 diemVongKhuVuc) && !boTimDuong.DaToiDiem(diemVongKhuVuc))
            {
                if (ApDungLenhDiChuyenDuyNhat(diemVongKhuVuc, tocDoTruyDuoi, out _, xoayVeHuongDich: true, kiemTraKet: true, chiSoDiemTuanTraHienTai: -1))
                {
                    return;
                }
            }

            if (quaiCanChienThuan)
            {
                Vector3 huongDuPhong = boTimDuong.HuongDiHienTai;
                if (huongDuPhong.sqrMagnitude <= 0.001f)
                {
                    Vector3 huongTrucTiep = mucTieu.position - transform.position;
                    huongTrucTiep.y = 0f;
                    if (huongTrucTiep.sqrMagnitude > 0.01f &&
                        boTimDuong.CoHuongDiAnToanKhongVuc(huongTrucTiep.normalized, out Vector3 huongTrucTiepAnToan))
                    {
                        huongDuPhong = huongTrucTiepAnToan;
                    }
                }

                if (huongDuPhong.sqrMagnitude > 0.001f && boDiChuyen != null)
                {
                    boDiChuyen.DatDiChuyen(huongDuPhong.normalized, tocDoTruyDuoi);
                    boDiChuyen.XoayVeHuong(mucTieu.position);
                }
                else if (boDiChuyen != null)
                {
                    boDiChuyen.DungDiChuyen();
                    boDiChuyen.XoayVeHuong(mucTieu.position);
                }
                return;
            }

            if (!hoTroTamXa)
            {
                return;
            }
        }

        if (!diDuoc && boTimDuong != null && !boTimDuong.DangBiDongDoiChanDuong && !boTimDuong.DangNhuongDuongChoDongDoi)
        {
            boTimDuong.VoHieuHoaTuyenDuongHienTai(ghiNhanDiemLoi: true, thoiGianChoTinhLai: 0.1f);
            if (boTimDuong.CapNhatVaKiemTraBiKet(true, dichHopLe, out bool biKetLau))
            {
                soLanBiKetKhiTruyDuoi++;
                if (biKetLau || soLanBiKetKhiTruyDuoi >= 2)
                {
                    soLanBiKetKhiTruyDuoi = 0;
                    thoiDiemChuyenTimKiemKhiBiChan = Time.time + 1.5f;
                }
            }
        }
        else if (diDuoc)
        {
            soLanBiKetKhiTruyDuoi = 0;
        }
    }

    private void XuLyTanCong()
    {
        soLanBiKetKhiTruyDuoi = 0;
        if (boTimDuong != null) boTimDuong.ResetTheoDoiKet();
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

    private int LayTongSoDiemTuanTra()
    {
        if (cacDiemTuanTra != null && cacDiemTuanTra.Length > 0) return cacDiemTuanTra.Length;
        return cacDiemTuDong != null ? cacDiemTuDong.Length : 0;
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
                if (cacDiemTuanTra[idx] != null && (boTimDuong == null || !boTimDuong.LaDiemTuanTraTamBoQua(idx)))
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
            for (int i = 0; i < cacDiemTuDong.Length; i++)
            {
                int idx = (chiSoDiemTuanTra + i) % cacDiemTuDong.Length;
                if (boTimDuong == null || !boTimDuong.LaDiemTuanTraTamBoQua(idx))
                {
                    chiSoDiemTuanTra = idx;
                    chiSoTraVe = idx;
                    diem = cacDiemTuDong[idx];
                    return true;
                }
            }
            return false;
        }

        return false;
    }

    private bool ChuyenSangDiemTuanTraHopLeKeTiep()
    {
        int tong = LayTongSoDiemTuanTra();
        if (tong <= 0) return false;

        for (int i = 1; i <= tong; i++)
        {
            int idx = (chiSoDiemTuanTra + i) % tong;
            if (boTimDuong == null || !boTimDuong.LaDiemTuanTraTamBoQua(idx))
            {
                chiSoDiemTuanTra = idx;
                return true;
            }
        }

        return false;
    }

    private void ChuyenSangDiemTuanTraKeTiep()
    {
        int tong = LayTongSoDiemTuanTra();
        if (tong <= 0) return;
        chiSoDiemTuanTra = (chiSoDiemTuanTra + 1) % tong;
    }

    private void OnDrawGizmos()
    {
        if (!hienThiDuongDiTrongScene) return;

        Vector3 goc = Application.isPlaying ? viTriGocKhoiTao : transform.position;
        int soDiem = Mathf.Max(2, soDiemTuanTraTuDong);
        float banKinh = Mathf.Max(1f, banKinhTuanTraTuDong);

        bool dungDiemGan = cacDiemTuanTra != null && cacDiemTuanTra.Length > 0;
        Gizmos.color = Color.cyan;

        if (dungDiemGan)
        {
            Vector3? diemTruoc = null;
            Vector3? diemDau = null;

            for (int i = 0; i < cacDiemTuanTra.Length; i++)
            {
                Transform pt = cacDiemTuanTra[i];
                if (pt == null) continue;

                Gizmos.DrawSphere(pt.position + Vector3.up * 0.25f, 0.22f);
                if (!diemDau.HasValue) diemDau = pt.position;
                if (diemTruoc.HasValue)
                {
                    Gizmos.DrawLine(diemTruoc.Value + Vector3.up * 0.25f, pt.position + Vector3.up * 0.25f);
                }
                diemTruoc = pt.position;
            }

            if (diemTruoc.HasValue && diemDau.HasValue)
            {
                Gizmos.DrawLine(diemTruoc.Value + Vector3.up * 0.25f, diemDau.Value + Vector3.up * 0.25f);
            }
        }
        else
        {
            Vector3[] pts = cacDiemTuDong != null && cacDiemTuDong.Length > 0 ? cacDiemTuDong : null;
            for (int i = 0; i < soDiem; i++)
            {
                float g1 = (360f / soDiem) * i * Mathf.Deg2Rad;
                float g2 = (360f / soDiem) * ((i + 1) % soDiem) * Mathf.Deg2Rad;

                Vector3 p1 = pts != null && i < pts.Length
                    ? pts[i]
                    : goc + new Vector3(Mathf.Cos(g1) * banKinh, 0f, Mathf.Sin(g1) * banKinh);

                int nextIdx = (i + 1) % soDiem;
                Vector3 p2 = pts != null && nextIdx < pts.Length
                    ? pts[nextIdx]
                    : goc + new Vector3(Mathf.Cos(g2) * banKinh, 0f, Mathf.Sin(g2) * banKinh);

                Gizmos.DrawSphere(p1 + Vector3.up * 0.25f, 0.2f);
                Gizmos.DrawLine(p1 + Vector3.up * 0.25f, p2 + Vector3.up * 0.25f);
            }
        }

        Vector3 huongVe = Vector3.zero;
        if (boTimDuong != null && boTimDuong.HuongDiHienTai.sqrMagnitude > 0.001f)
        {
            huongVe = boTimDuong.HuongDiHienTai.normalized;
        }
        else if (Application.isPlaying && trangThaiHienTai != TrangThaiAI.NghiNgoi)
        {
            huongVe = transform.forward;
        }

        if (huongVe.sqrMagnitude > 0.001f)
        {
            Gizmos.color = Color.green;
            Vector3 batDau = transform.position + Vector3.up * 0.6f;
            Gizmos.DrawLine(batDau, batDau + huongVe * 1.8f);
        }
    }
}