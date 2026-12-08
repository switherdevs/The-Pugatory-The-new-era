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
    [SerializeField] private float banKinhTuanTraTuDong = 8f;
    [Min(2)]
    [SerializeField] private int soDiemTuanTraTuDong = 6;
    [SerializeField] private float tocDoTuanTra = 3.8f;
    [SerializeField] private float thoiGianDungTaiDiem = 1.2f;

    [Header("2. Truy Duoi (Chase)")]
    [SerializeField] private float tocDoTruyDuoi = 6.5f;

    [Header("3. Tham Chieu Component (De Trong Se Tu Tim)")]
    [SerializeField] private QuaiVatDiChuyen boDiChuyen;
    [SerializeField] private QuaiVatPhatHien boPhatHien;
    [SerializeField] private QuaiVatTimDuong boTimDuong;
    [SerializeField] private QuaiVatTanCong boTanCong;
    [SerializeField] private QuaiVatBaoDong boBaoDong;
    [SerializeField] private HealthSystem heThongMau;

    private TrangThaiAI trangThaiHienTai = TrangThaiAI.TuanTra;
    private TrangThaiAI trangThaiDropdownTruocDo = TrangThaiAI.TuanTra;
    private Vector3 viTriGocKhoiTao;
    private Vector3[] cacDiemTuDong;
    private int chiSoDiemTuanTra = 0;
    private float boDemThoiGianNghi = 0f;
    private bool dangDiVeDiemCuoiKhiMatDau = false;

    private Vector3 viTriFrameTruoc = Vector3.zero;
    private bool daCoViTriFrameTruoc = false;
    private float thoiGianBiChanTuanTra = 0f;
    private Vector3 huongBeTuongTuanTra = Vector3.zero;
    private float thoiDiemHetHanBeTuong = 0f;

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
        if (heThongMau == null) heThongMau = GetComponent<HealthSystem>();
    }

    private void Awake()
    {
        DamBaoThamChieu();
        viTriGocKhoiTao = transform.position;
        viTriFrameTruoc = transform.position;
        daCoViTriFrameTruoc = true;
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

    private void KiemTraKeoHoacDichChuyenTrongScene()
    {
        if (!daCoViTriFrameTruoc)
        {
            viTriFrameTruoc = transform.position;
            daCoViTriFrameTruoc = true;
            return;
        }

        float delta = Vector3.Distance(viTriFrameTruoc, transform.position);
        if (delta > 2.5f)
        {
            boTimDuong?.DongBoViTriVoiTheThuc();
            huongBeTuongTuanTra = Vector3.zero;
            thoiDiemHetHanBeTuong = 0f;
            thoiGianBiChanTuanTra = 0f;
            if (trangThaiHienTai == TrangThaiAI.TuanTra)
            {
                ChuyenSangDiemTuanTraKeTiep();
            }
        }

        viTriFrameTruoc = transform.position;
    }

    private void Update()
    {
        DamBaoThamChieu();
        KiemTraKeoHoacDichChuyenTrongScene();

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

    private bool ApDungLenhDiChuyenDuyNhat(Vector3 diemDich, float tocDo, bool cheDoTuanTraTranhTuong = false)
    {
        if (boDiChuyen == null) return false;

        if (boTimDuong != null && boTimDuong.DaToiDiem(diemDich))
        {
            boTimDuong.DungAgent();
            boDiChuyen.DungDiChuyen();
            return true;
        }

        if (boTimDuong != null && boTimDuong.Agent != null && boTimDuong.Agent.enabled)
        {
            boTimDuong.DatDichAgent(diemDich, tocDo);

            if (boTimDuong.Agent.isOnNavMesh)
            {
                bool dangHuongLenCao = diemDich.y > transform.position.y + 0.35f;
                if (boTimDuong.DuongDiBiChanHoacKhongHopLe && !dangHuongLenCao)
                {
                    if (cheDoTuanTraTranhTuong)
                    {
                        Vector3 huongTranh = boTimDuong.HuongDiHienTai.sqrMagnitude > 0.001f
                            ? boTimDuong.HuongDiHienTai
                            : (diemDich - transform.position);
                        if (boTimDuong.TinhHuongTranhTuongVaGiuKhoangCach(huongTranh, out Vector3 huongBe) &&
                            boTimDuong.CoHuongDiAnToanKhongVuc(huongBe, out Vector3 huongAnToanChan, out bool xuongThapChan))
                        {
                            huongBeTuongTuanTra = huongAnToanChan;
                            thoiDiemHetHanBeTuong = Time.time + 1.2f;
                            boDiChuyen.DatDiChuyen(huongAnToanChan, tocDo, xuongThapChan);
                            return true;
                        }
                    }

                    boTimDuong.DungAgent();
                    boDiChuyen.DungDiChuyen();
                    return false;
                }

                Vector3 huongAgent = boTimDuong.HuongDiHienTai;
                if (huongAgent.sqrMagnitude <= 0.001f && dangHuongLenCao)
                {
                    Vector3 fallbackLenCao = diemDich - transform.position;
                    fallbackLenCao.y = 0f;
                    if (fallbackLenCao.sqrMagnitude > 0.01f) huongAgent = fallbackLenCao.normalized;
                }

                if (huongAgent.sqrMagnitude > 0.001f)
                {
                    if (cheDoTuanTraTranhTuong)
                    {
                        if (Time.time < thoiDiemHetHanBeTuong && huongBeTuongTuanTra.sqrMagnitude > 0.001f)
                        {
                            if (boTimDuong.CoHuongDiAnToanKhongVuc(huongBeTuongTuanTra, out Vector3 huongDuyTri, out bool xuongDuyTri))
                            {
                                boDiChuyen.DatDiChuyen(huongDuyTri, tocDo, xuongDuyTri);
                                return true;
                            }
                        }

                        if (boTimDuong.TinhHuongTranhTuongVaGiuKhoangCach(huongAgent, out Vector3 huongDaBe))
                        {
                            if (huongDaBe != huongAgent.normalized)
                            {
                                huongBeTuongTuanTra = huongDaBe;
                                thoiDiemHetHanBeTuong = Time.time + 1.0f;
                            }
                            huongAgent = huongDaBe;
                        }
                    }

                    if (boTimDuong.CoHuongDiAnToanKhongVuc(huongAgent, out Vector3 huongAnToan, out bool canXuongThap))
                    {
                        boDiChuyen.DatDiChuyen(huongAnToan, tocDo, canXuongThap);
                        return true;
                    }
                    boTimDuong.DungAgent();
                    boDiChuyen.DungDiChuyen();
                    return false;
                }
                return true;
            }
        }

        Vector3 huongThang = diemDich - transform.position;
        huongThang.y = 0f;
        if (huongThang.sqrMagnitude <= 0.01f)
        {
            boDiChuyen.DungDiChuyen();
            return false;
        }

        Vector3 dir = huongThang.normalized;
        if (cheDoTuanTraTranhTuong && boTimDuong != null && boTimDuong.TinhHuongTranhTuongVaGiuKhoangCach(dir, out Vector3 huongBeFallback))
        {
            dir = huongBeFallback;
        }

        bool choPhepXuong = false;
        if (boTimDuong != null && !boTimDuong.CoHuongDiAnToanKhongVuc(dir, out dir, out choPhepXuong))
        {
            boDiChuyen.DungDiChuyen();
            return false;
        }

        boDiChuyen.DatDiChuyen(dir, tocDo, choPhepXuong);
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
            Vector3 diemCuoiHopLe = boTimDuong != null ? boTimDuong.ChuanHoaDichTheoMatDat(diemCuoi, diemCuoi.y > transform.position.y + 0.5f) : diemCuoi;
            if (boTimDuong == null || boTimDuong.DaToiDiem(diemCuoiHopLe))
            {
                dangDiVeDiemCuoiKhiMatDau = false;
            }
            else
            {
                ApDungLenhDiChuyenDuyNhat(diemCuoiHopLe, tocDoTuanTra, cheDoTuanTraTranhTuong: true);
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
                    ApDungLenhDiChuyenDuyNhat(boBaoDong.DiemNhiemVuDaChot, tocDoTruyDuoi, cheDoTuanTraTranhTuong: false);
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

                ApDungLenhDiChuyenDuyNhat(boBaoDong.DiemNhiemVuDaChot, tocDoTruyDuoi, cheDoTuanTraTranhTuong: false);
                return;
            }
        }

        if (!LayDiemTuanTraHienTai(out Vector3 viTriDich))
        {
            TaoDanhSachDiemTuanTraTuDong();
            if (!LayDiemTuanTraHienTai(out viTriDich))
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
            thoiGianBiChanTuanTra = 0f;
            huongBeTuongTuanTra = Vector3.zero;
            boTimDuong.DungAgent();
            boDiChuyen.DungDiChuyen();
            boDemThoiGianNghi = Mathf.Max(0.1f, thoiGianDungTaiDiem) * Random.Range(0.7f, 1.35f);
            ChuyenSangDiemTuanTraKeTiep();
            trangThaiHienTai = TrangThaiAI.NghiNgoi;
            DongBoTrangThaiDropdown();
            return;
        }

        bool diChuyenDuoc = ApDungLenhDiChuyenDuyNhat(viTriDich, tocDoTuanTra, cheDoTuanTraTranhTuong: true);
        float tocDoThuc = boDiChuyen != null && boDiChuyen.TryGetComponent<Rigidbody>(out Rigidbody rb)
            ? new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z).magnitude
            : 0f;

        if (!diChuyenDuoc || tocDoThuc < 0.25f)
        {
            thoiGianBiChanTuanTra += Time.deltaTime;
            if (thoiGianBiChanTuanTra >= 0.45f)
            {
                thoiGianBiChanTuanTra = 0f;
                ChuyenSangDiemTuanTraKeTiep();
                if (boTimDuong != null && boTimDuong.TinhHuongTranhTuongVaGiuKhoangCach(transform.forward, out Vector3 huongMoi))
                {
                    huongBeTuongTuanTra = huongMoi;
                    thoiDiemHetHanBeTuong = Time.time + 1.2f;
                }
            }
        }
        else
        {
            thoiGianBiChanTuanTra = 0f;
        }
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
                int dieuHuongKhoangCach = boTanCong.TinhDieuHuongKhoangCachTamXa(mucTieu, out Vector3 diemMucTieuKhoangCach);
                if (dieuHuongKhoangCach != 0)
                {
                    bool mucTieuCaoHonKhoangCach = diemMucTieuKhoangCach.y > transform.position.y + 0.5f || boPhatHien.MucTieuDangTrenKhong;
                    Vector3 dichKhoangCach = boTimDuong.ChuanHoaDichTheoMatDat(diemMucTieuKhoangCach, mucTieuCaoHonKhoangCach);
                    ApDungLenhDiChuyenDuyNhat(dichKhoangCach, tocDoTruyDuoi, cheDoTuanTraTranhTuong: false);
                }
                else
                {
                    boTimDuong.DungAgent();
                    boDiChuyen?.DungDiChuyen();
                }

                boDiChuyen?.XoayVeHuong(mucTieu.position);
                boTanCong.ThuTanCong(mucTieu, boTimDuong);
                return;
            }

            if (boTimDuong.ThuTimViTriBanTrungMucTieu(mucTieu, boTanCong, boTanCong.TamDanhTamXa, out Vector3 viTriBanTrung))
            {
                ApDungLenhDiChuyenDuyNhat(viTriBanTrung, tocDoTruyDuoi, cheDoTuanTraTranhTuong: false);
                return;
            }
        }

        Vector3 diemTheoDoi = boPhatHien.TocDoMucTieu > 4.5f
            ? boPhatHien.LayViTriMucTieuDuDoanNgan(0.2f)
            : mucTieu.position;
        diemTheoDoi.y = boPhatHien.DoCaoMucTieuY;

        bool mucTieuCaoHon = diemTheoDoi.y > transform.position.y + 0.5f || boPhatHien.MucTieuDangTrenKhong;
        Vector3 dichHopLe = boTimDuong != null
            ? boTimDuong.ChuanHoaDichTheoMatDat(diemTheoDoi, mucTieuCaoHon)
            : diemTheoDoi;

        ApDungLenhDiChuyenDuyNhat(dichHopLe, tocDoTruyDuoi, cheDoTuanTraTranhTuong: false);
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

    private bool LayDiemTuanTraHienTai(out Vector3 diem)
    {
        diem = transform.position;

        if (cacDiemTuanTra != null && cacDiemTuanTra.Length > 0)
        {
            for (int i = 0; i < cacDiemTuanTra.Length; i++)
            {
                int idx = (chiSoDiemTuanTra + i) % cacDiemTuanTra.Length;
                if (cacDiemTuanTra[idx] != null)
                {
                    chiSoDiemTuanTra = idx;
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