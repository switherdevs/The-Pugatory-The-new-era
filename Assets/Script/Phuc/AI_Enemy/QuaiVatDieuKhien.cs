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

    [Header("1. Tuan Tra Tu Dong & Thu Cong (Patrol)")]
    [Tooltip("Danh sach cac diem tuan tra (neu de trong se tu tao cac diem quanh vi tri khoi dau).")]
    [SerializeField] private Transform[] cacDiemTuanTra;

    [Tooltip("Ban kinh tu tao diem tuan tra neu khong gan danh sach diem (met).")]
    [SerializeField] private float banKinhTuanTraTuDong = 5f;

    [Tooltip("So diem tu tao khi danh sach diem tuan tra trong.")]
    [Min(2)]
    [SerializeField] private int soDiemTuanTraTuDong = 4;

    [Tooltip("Toc do di chuyen khi tuan tra (met/giay).")]
    [SerializeField] private float tocDoTuanTra = 3.5f;

    [Tooltip("Thoi gian dung nghi tai moi diem tuan tra (giay).")]
    [SerializeField] private float thoiGianDungTaiDiem = 1.5f;

    [Header("2. Truy Duoi (Chase)")]
    [Tooltip("Toc do di chuyen khi truy duoi muc tieu (met/giay).")]
    [SerializeField] private float tocDoTruyDuoi = 6f;

    [Header("3. Hien Thi Duong Di Trong Scene")]
    [Tooltip("Bat/tat ve duong di tuan tra va huong di hien tai trong Scene view.")]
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
    private Vector3 viTriGocKhoiTao;
    private Vector3[] cacDiemTuDong;
    private int chiSoDiemTuanTra = 0;
    private float boDemThoiGianNghi = 0f;
    private bool dangDiVeDiemCuoiKhiMatDau = false;
    private int soLanBiKetKhiTruyDuoi = 0;
    private float thoiDiemChuyenTimKiemKhiBiChan = 0f;

    public TrangThaiAI TrangThaiHienTai => trangThaiHienTai;

    private void Awake()
    {
        if (boDiChuyen == null) boDiChuyen = GetComponent<QuaiVatDiChuyen>();
        if (boPhatHien == null) boPhatHien = GetComponent<QuaiVatPhatHien>();
        if (boTimDuong == null) boTimDuong = GetComponent<QuaiVatTimDuong>();
        if (boTanCong == null) boTanCong = GetComponent<QuaiVatTanCong>();
        if (boBaoDong == null) boBaoDong = GetComponent<QuaiVatBaoDong>();
        if (boChieuCao == null) boChieuCao = GetComponent<QuaiVatChieuCao>();
        if (heThongMau == null) heThongMau = GetComponent<HealthSystem>();

        viTriGocKhoiTao = transform.position;
        TaoDanhSachDiemTuanTraTuDong();
        trangThaiHienTai = TrangThaiAI.TuanTra;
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

        if (boPhatHien != null)
        {
            boPhatHien.enabled = false;
        }

        if (boTimDuong != null)
        {
            boTimDuong.enabled = false;
        }

        enabled = false;
    }

    private void Update()
    {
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
            if (boBaoDong != null)
            {
                boBaoDong.HuyNhiemVuBaoDong();
            }

            if (boTanCong != null && boTanCong.CoTheTanCongMucTieu(boPhatHien.MucTieuHienTai, boTimDuong))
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

        Vector3 dichThucTe = diemDich;
        Vector3 huongDi = boTimDuong != null
            ? boTimDuong.LayHuongDiDen(dichThucTe)
            : (dichThucTe - transform.position).normalized;

        if ((huongDi.sqrMagnitude <= 0.001f || (boTimDuong != null && boTimDuong.KhongCoDuongToiDich)) && boTimDuong != null && boTimDuong.CoDiemTiepCanGanNhat)
        {
            dichThucTe = boTimDuong.DiemTiepCanGanNhat;
            huongDi = boTimDuong.LayHuongDiDen(dichThucTe);
        }

        if (huongDi.sqrMagnitude <= 0.001f)
        {
            boDiChuyen.DungDiChuyen();
            if (boTimDuong != null && !boTimDuong.DangBiDongDoiChanDuong && !boTimDuong.DangNhuongDuongChoDongDoi)
            {
                Vector3 huongToiDich = dichThucTe - transform.position;
                huongToiDich.y = 0f;
                if (huongToiDich.sqrMagnitude > 0.01f)
                {
                    boTimDuong.GhiNhanHuongThatBaiTam(huongToiDich, 1.4f);
                }
            }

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
            return false;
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
                boDiChuyen.DungDiChuyen();
                return false;
            }

            QuaiVatTimDuong.TrangThaiMatDatPhiaTruoc trangThaiDat = boTimDuong.KiemTraMatDatTheoHuongDi(huongDi);
            if (trangThaiDat == QuaiVatTimDuong.TrangThaiMatDatPhiaTruoc.NguyHiemVuc)
            {
                bool coBacBuocLen = boChieuCao != null && boChieuCao.KiemTraCoTheBuocLenBacThem(huongDi, out _, out QuaiVatChieuCao.LoaiBacThem loaiBac)
                                     && loaiBac == QuaiVatChieuCao.LoaiBacThem.BacThemHopLe;
                if (!coBacBuocLen)
                {
                    boDiChuyen.DungDiChuyen();
                    boTimDuong.GhiNhanHuongThatBaiTam(huongDi, 1.6f);
                    boTimDuong.VoHieuHoaTuyenDuongHienTai(ghiNhanDiemLoi: true, thoiGianChoTinhLai: 0.12f);
                    return false;
                }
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
        if (boTimDuong != null)
        {
            boTimDuong.ResetTheoDoiKet();
        }

        if (boDiChuyen != null)
        {
            boDiChuyen.DungDiChuyen();
        }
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
            Vector3 diemCuoiHopLe = boTimDuong != null ? boTimDuong.ChuanHoaDichTheoMatDat(diemCuoi, false) : diemCuoi;
            if (boTimDuong == null || boTimDuong.DaToiDiem(diemCuoiHopLe))
            {
                dangDiVeDiemCuoiKhiMatDau = false;
            }
            else
            {
                Vector3 dichCuoi = diemCuoiHopLe;
                bool diDuoc = ApDungLenhDiChuyenDuyNhat(dichCuoi, tocDoTuanTra, out _, xoayVeHuongDich: true, kiemTraKet: true, chiSoDiemTuanTraHienTai: -1);
                if (!diDuoc && boTimDuong != null && boTimDuong.KhongCoDuongToiDich && !boTimDuong.CoDiemTiepCanGanNhat)
                {
                    if (!boTimDuong.LayDiemTimKiemQuanhKhuVuc(diemCuoiHopLe, out _))
                    {
                        dangDiVeDiemCuoiKhiMatDau = false;
                    }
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
                    ApDungLenhDiChuyenDuyNhat(boBaoDong.DiemNhiemVuDaChot, tocDoTruyDuoi, out _, xoayVeHuongDich: true, kiemTraKet: true, chiSoDiemTuanTraHienTai: -1);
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

                ApDungLenhDiChuyenDuyNhat(boBaoDong.DiemNhiemVuDaChot, tocDoTruyDuoi, out _, xoayVeHuongDich: true, kiemTraKet: true, chiSoDiemTuanTraHienTai: -1);
                return;
            }
        }

        if (!LayDiemTuanTraHienTai(out Vector3 viTriDich, out int chiSoDiem))
        {
            trangThaiHienTai = TrangThaiAI.NghiNgoi;
            if (boDiChuyen != null) boDiChuyen.DungDiChuyen();
            return;
        }

        if (boTimDuong != null && boTimDuong.DaToiDiem(viTriDich))
        {
            boDiChuyen.DungDiChuyen();
            boTimDuong.ResetTheoDoiKet();
            boDemThoiGianNghi = Mathf.Max(0.1f, thoiGianDungTaiDiem) * Random.Range(0.7f, 1.35f);
            ChuyenSangDiemTuanTraKeTiep();
            trangThaiHienTai = TrangThaiAI.NghiNgoi;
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
            return;
        }

        Transform mucTieu = boPhatHien.MucTieuHienTai;

        // Quai can chien hoac CaHai khi vao vung tranh can chien thi dung lai tan cong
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

        // Chi quai tam xa (hoac CaHai dang o che do tam xa) moi dung chien thuat tim vi tri ban / nup tuong
        bool dungChienThuatTamXa = boTanCong != null &&
                                  (boTanCong.LaQuaiTamXaUuTien() || boTanCong.DangOVungChienDauTamXa(mucTieu, boTimDuong));

        if (dungChienThuatTamXa && boTimDuong != null)
        {
            if (boTimDuong.ThuTimHoacGiuViTriNup(mucTieu, boTanCong, boTanCong.TamDanhTamXa, boTanCong.MinimumSafeDistance, out Vector3 viTriBan))
            {
                if (!boTimDuong.DaToiDiem(viTriBan))
                {
                    bool diDuocNup = ApDungLenhDiChuyenDuyNhat(viTriBan, tocDoTruyDuoi, out _, xoayVeHuongDich: true, kiemTraKet: true, chiSoDiemTuanTraHienTai: -1);
                    if (diDuocNup) return;
                    boTimDuong.HuyViTriNupHienTai(0.4f);
                }
                else
                {
                    if (boDiChuyen != null)
                    {
                        boDiChuyen.DungDiChuyen();
                        boDiChuyen.XoayVeHuong(mucTieu.position);
                    }
                    if (!boTanCong.ThuTanCong(mucTieu, boTimDuong))
                    {
                        // Neu da toi diem nhung goc ban bi thay doi, cho phep tim vi tri moi
                        boTimDuong.HuyViTriNupHienTai(0.35f);
                    }
                    return;
                }
            }

            int dieuHuong = boTanCong.TinhDieuHuongKhoangCachTamXa(mucTieu, out Vector3 diemMucTieuKhoangCach);
            if (dieuHuong == 0)
            {
                if (boDiChuyen != null)
                {
                    boDiChuyen.DungDiChuyen();
                    boDiChuyen.XoayVeHuong(mucTieu.position);
                }
                boTanCong.ThuTanCong(mucTieu, boTimDuong);
                return;
            }

            ApDungLenhDiChuyenDuyNhat(diemMucTieuKhoangCach, tocDoTruyDuoi, out _, xoayVeHuongDich: false, kiemTraKet: true, chiSoDiemTuanTraHienTai: -1);
            if (boDiChuyen != null)
            {
                boDiChuyen.XoayVeHuong(mucTieu.position);
            }
            return;
        }

        // Luong truy duoi chuan (bat buoc cho quai CanChien: A*, vong nha/vat can, ne dong doi, tiep can Player)
        Vector3 diemTheoDoi = boPhatHien.TocDoMucTieu > 4.5f
            ? boPhatHien.LayViTriMucTieuDuDoanNgan(0.2f)
            : mucTieu.position;

        Vector3 dichHopLe = boTimDuong != null
            ? boTimDuong.ChuanHoaDichTheoMatDat(diemTheoDoi, boPhatHien.MucTieuDangTrenKhong)
            : diemTheoDoi;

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
        if (!diDuoc && boTimDuong != null && !boTimDuong.DangBiDongDoiChanDuong && !boTimDuong.DangNhuongDuongChoDongDoi)
        {
            boTimDuong.VoHieuHoaTuyenDuongHienTai(ghiNhanDiemLoi: true, thoiGianChoTinhLai: 0.1f);
            if (boTimDuong.CapNhatVaKiemTraBiKet(true, dichHopLe, out bool biKetLau))
            {
                soLanBiKetKhiTruyDuoi++;
                if (biKetLau || soLanBiKetKhiTruyDuoi >= 2)
                {
                    soLanBiKetKhiTruyDuoi = 0;
                    thoiDiemChuyenTimKiemKhiBiChan = Time.time + 2.0f;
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
        if (boTimDuong != null)
        {
            boTimDuong.ResetTheoDoiKet();
        }

        if (boDiChuyen != null)
        {
            boDiChuyen.DungDiChuyen();
        }

        if (boPhatHien == null || boPhatHien.MucTieuHienTai == null)
        {
            trangThaiHienTai = TrangThaiAI.TuanTra;
            return;
        }

        if (boDiChuyen != null)
        {
            boDiChuyen.XoayVeHuong(boPhatHien.MucTieuHienTai.position);
        }

        if (boTanCong != null)
        {
            boTanCong.ThuTanCong(boPhatHien.MucTieuHienTai, boTimDuong);
        }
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
            cacDiemTuDong[i] = viTriGocKhoiTao + new Vector3(Mathf.Cos(goc) * banKinh, 0f, Mathf.Sin(goc) * banKinh);
        }

        chiSoDiemTuanTra = Random.Range(0, soDiem);
    }

    private int LayTongSoDiemTuanTra()
    {
        if (cacDiemTuanTra != null && cacDiemTuanTra.Length > 0)
        {
            return cacDiemTuanTra.Length;
        }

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