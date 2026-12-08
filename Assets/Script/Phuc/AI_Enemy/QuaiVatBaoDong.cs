using System.Collections.Generic;
using UnityEngine;

public class QuaiVatBaoDong : MonoBehaviour
{
    public enum NhiemVuBaoDong
    {
        KhongCo,
        KiemTraDongDoi,
        TimKiemKhuVuc
    }

    [Header("1. Thiet Lap Ban Kinh & Thoi Gian Bao Dong")]
    [SerializeField] private float banKinhBaoDong = 18f;
    [SerializeField] private float thoiGianDuyTriBaoDong = 6.0f;
    [SerializeField] private float thoiGianChongSpamBaoDong = 2.0f;

    [Header("2. Phan Bo Diem Tim Kiem Cho Nhom 2")]
    [SerializeField] private float banKinhTimKiemNhom2 = 6.5f;
    [SerializeField] private float banKinhQuanSatDongDoi = 2.2f;

    [Header("3. Hien Thi Vung Bao Dong Trong Scene")]
    [SerializeField] private bool hienThiBaoDongTrongScene = true;

    [Header("4. Tham Chieu Component (De Trong Se Tu Tim)")]
    [SerializeField] private QuaiVatDieuKhien boDieuKhien;
    [SerializeField] private QuaiVatPhatHien boPhatHien;
    [SerializeField] private QuaiVatTimDuong boTimDuong;
    [SerializeField] private HealthSystem heThongMau;

    private static readonly List<QuaiVatBaoDong> tatCaQuaiBaoDong = new List<QuaiVatBaoDong>();
    private static readonly HashSet<QuaiVatBaoDong> quaiDaDuocPhanCongTrongDot = new HashSet<QuaiVatBaoDong>();
    private static readonly List<QuaiVatBaoDong> ungVienTam = new List<QuaiVatBaoDong>(16);
    private static float thoiDiemChoPhepBaoDongPhatHienTiep = 0f;
    private static float thoiDiemChoPhepBaoDongBiThuongTiep = 0f;

    private NhiemVuBaoDong nhiemVuHienTai = NhiemVuBaoDong.KhongCo;
    private Vector3 diemNhiemVuDaChot = Vector3.zero;
    private bool coDiemNhiemVu = false;
    private float thoiDiemHetHanNhiemVu = 0f;
    private bool dangQuanSatTaiCho = false;
    private float thoiDiemKetThucQuanSat = 0f;
    private bool daPhatBaoDongChoMucTieuHienTai = false;

    public NhiemVuBaoDong NhiemVuHienTai => nhiemVuHienTai;
    public bool CoNhiemVuBaoDongHoatDong => nhiemVuHienTai != NhiemVuBaoDong.KhongCo && Time.time < thoiDiemHetHanNhiemVu;
    public Vector3 DiemNhiemVuDaChot => diemNhiemVuDaChot;
    public bool DangQuanSatTaiCho => dangQuanSatTaiCho;

    private void Awake()
    {
        if (boDieuKhien == null) boDieuKhien = GetComponent<QuaiVatDieuKhien>();
        if (boPhatHien == null) boPhatHien = GetComponent<QuaiVatPhatHien>();
        if (boTimDuong == null) boTimDuong = GetComponent<QuaiVatTimDuong>();
        if (heThongMau == null) heThongMau = GetComponent<HealthSystem>();
    }

    private void OnEnable()
    {
        if (!tatCaQuaiBaoDong.Contains(this))
        {
            tatCaQuaiBaoDong.Add(this);
        }

        if (heThongMau != null)
        {
            heThongMau.onChet.AddListener(XuLyKhiBiChet);
            heThongMau.onBiTrungDonChiTiet += XuLyKhiBiTrungDon;
        }
    }

    private void OnDisable()
    {
        tatCaQuaiBaoDong.Remove(this);
        quaiDaDuocPhanCongTrongDot.Remove(this);

        if (heThongMau != null)
        {
            heThongMau.onChet.RemoveListener(XuLyKhiBiChet);
            heThongMau.onBiTrungDonChiTiet -= XuLyKhiBiTrungDon;
        }

        HuyNhiemVuBaoDong();
    }

    private void XuLyKhiBiTrungDon(float satThuong, bool daChanBangGiap) => XuLyKhiBiSatThuong(satThuong);

    private void OnValidate()
    {
        banKinhBaoDong = Mathf.Max(1f, banKinhBaoDong);
        thoiGianDuyTriBaoDong = Mathf.Max(0.5f, thoiGianDuyTriBaoDong);
        thoiGianChongSpamBaoDong = Mathf.Max(0.1f, thoiGianChongSpamBaoDong);
        banKinhTimKiemNhom2 = Mathf.Max(1.5f, banKinhTimKiemNhom2);
        banKinhQuanSatDongDoi = Mathf.Max(0.8f, banKinhQuanSatDongDoi);
    }

    private void Update()
    {
        if (heThongMau != null && heThongMau.DaChet)
        {
            HuyNhiemVuBaoDong();
            return;
        }

        bool dangThayMucTieu = boPhatHien != null && boPhatHien.DaPhatHienMucTieu && boPhatHien.MucTieuHienTai != null;
        if (dangThayMucTieu)
        {
            if (nhiemVuHienTai != NhiemVuBaoDong.KhongCo)
            {
                HuyNhiemVuBaoDong();
            }

            if (!daPhatBaoDongChoMucTieuHienTai && Time.time >= thoiDiemChoPhepBaoDongPhatHienTiep)
            {
                daPhatBaoDongChoMucTieuHienTai = true;
                PhatBaoDongKhiPhatHienPlayer(boPhatHien.ViTriCuoiCungThayMucTieu);
            }
            return;
        }

        daPhatBaoDongChoMucTieuHienTai = false;

        if (nhiemVuHienTai != NhiemVuBaoDong.KhongCo)
        {
            if (Time.time >= thoiDiemHetHanNhiemVu)
            {
                HuyNhiemVuBaoDong();
                return;
            }

            if (nhiemVuHienTai == NhiemVuBaoDong.KiemTraDongDoi && dangQuanSatTaiCho && Time.time >= thoiDiemKetThucQuanSat)
            {
                dangQuanSatTaiCho = false;
                HuyNhiemVuBaoDong();
            }
        }
    }

    public void HuyNhiemVuBaoDong()
    {
        nhiemVuHienTai = NhiemVuBaoDong.KhongCo;
        coDiemNhiemVu = false;
        dangQuanSatTaiCho = false;
        thoiDiemHetHanNhiemVu = 0f;
        thoiDiemKetThucQuanSat = 0f;
    }

    public void DanhDauDaToiDiemQuanSatDongDoi()
    {
        if (nhiemVuHienTai != NhiemVuBaoDong.KiemTraDongDoi) return;
        if (!dangQuanSatTaiCho)
        {
            dangQuanSatTaiCho = true;
            thoiDiemKetThucQuanSat = Time.time + Mathf.Max(1.0f, thoiGianDuyTriBaoDong * 0.6f);
        }
    }

    public void CapNhatHoacChotDiemNhiemVu(NhiemVuBaoDong nhiemVu, Vector3 diemDich)
    {
        if (heThongMau != null && heThongMau.DaChet) return;

        Vector3 diemHopLe = boTimDuong != null ? boTimDuong.ChuanHoaDichTheoMatDat(diemDich, false) : diemDich;
        if (Mathf.Abs(diemHopLe.y - transform.position.y) > 3.5f) return;

        nhiemVuHienTai = nhiemVu;
        thoiDiemHetHanNhiemVu = Time.time + Mathf.Max(0.5f, thoiGianDuyTriBaoDong);

        if (!coDiemNhiemVu)
        {
            diemNhiemVuDaChot = diemHopLe;
            coDiemNhiemVu = true;
        }
    }

    public void BaoDongBiSatThuong(float luongSatThuong = 1f)
    {
        if (luongSatThuong <= 0f) return;
        PhatBaoDongKhiBiSatThuong();
    }

    public void PhatBaoDongKhiBiSatThuong()
    {
        if (heThongMau != null && heThongMau.DaChet) return;
        if (Time.time < thoiDiemChoPhepBaoDongBiThuongTiep) return;

        thoiDiemChoPhepBaoDongBiThuongTiep = Time.time + Mathf.Max(0.1f, thoiGianChongSpamBaoDong);
        quaiDaDuocPhanCongTrongDot.Clear();
        quaiDaDuocPhanCongTrongDot.Add(this);

        Vector3 tamBaoDong = transform.position;
        ungVienTam.Clear();

        for (int i = 0; i < tatCaQuaiBaoDong.Count; i++)
        {
            QuaiVatBaoDong quaiKhac = tatCaQuaiBaoDong[i];
            if (!LaQuaiHopLeDeNhanBaoDong(quaiKhac)) continue;
            if (quaiDaDuocPhanCongTrongDot.Contains(quaiKhac)) continue;
            if (Mathf.Abs(quaiKhac.transform.position.y - tamBaoDong.y) > 3.5f) continue;

            float kc = Vector3.Distance(tamBaoDong, quaiKhac.transform.position);
            if (kc <= banKinhBaoDong)
            {
                ungVienTam.Add(quaiKhac);
            }
        }

        ungVienTam.Sort((a, b) =>
        {
            float kcA = (a.transform.position - tamBaoDong).sqrMagnitude;
            float kcB = (b.transform.position - tamBaoDong).sqrMagnitude;
            return kcA.CompareTo(kcB);
        });

        int soLuongKiemTra = Mathf.Min(2, ungVienTam.Count);
        for (int i = 0; i < soLuongKiemTra; i++)
        {
            QuaiVatBaoDong quaiKiemTra = ungVienTam[i];
            quaiDaDuocPhanCongTrongDot.Add(quaiKiemTra);

            float goc = i == 0 ? 0f : 180f;
            Vector3 offset = new Vector3(Mathf.Cos(goc * Mathf.Deg2Rad), 0f, Mathf.Sin(goc * Mathf.Deg2Rad)) * Mathf.Min(1.5f, banKinhQuanSatDongDoi * 0.6f);
            quaiKiemTra.CapNhatHoacChotDiemNhiemVu(NhiemVuBaoDong.KiemTraDongDoi, tamBaoDong + offset);
        }

        int chiSoTimKiem = 0;
        for (int i = soLuongKiemTra; i < ungVienTam.Count; i++)
        {
            QuaiVatBaoDong quaiTimKiem = ungVienTam[i];
            quaiDaDuocPhanCongTrongDot.Add(quaiTimKiem);

            float gocRad = (Random.Range(0f, 360f) + chiSoTimKiem * 67f) * Mathf.Deg2Rad;
            float banKinhPhanBo = Random.Range(banKinhTimKiemNhom2 * 0.35f, Mathf.Min(banKinhTimKiemNhom2, 4.5f));
            Vector3 diemTim = tamBaoDong + new Vector3(Mathf.Cos(gocRad) * banKinhPhanBo, 0f, Mathf.Sin(gocRad) * banKinhPhanBo);
            chiSoTimKiem++;

            quaiTimKiem.CapNhatHoacChotDiemNhiemVu(NhiemVuBaoDong.TimKiemKhuVuc, diemTim);
        }
    }

    public void PhatBaoDongKhiPhatHienPlayer(Vector3 viTriNghiVan)
    {
        if (heThongMau != null && heThongMau.DaChet) return;
        if (Time.time < thoiDiemChoPhepBaoDongPhatHienTiep) return;

        thoiDiemChoPhepBaoDongPhatHienTiep = Time.time + Mathf.Max(0.1f, thoiGianChongSpamBaoDong);
        quaiDaDuocPhanCongTrongDot.Clear();
        quaiDaDuocPhanCongTrongDot.Add(this);

        Vector3 tamBaoDong = transform.position;
        int chiSo = 0;

        for (int i = 0; i < tatCaQuaiBaoDong.Count; i++)
        {
            QuaiVatBaoDong quaiKhac = tatCaQuaiBaoDong[i];
            if (!LaQuaiHopLeDeNhanBaoDong(quaiKhac)) continue;
            if (quaiDaDuocPhanCongTrongDot.Contains(quaiKhac)) continue;
            if (Mathf.Abs(quaiKhac.transform.position.y - tamBaoDong.y) > 3.5f) continue;

            float kc = Vector3.Distance(tamBaoDong, quaiKhac.transform.position);
            if (kc > banKinhBaoDong) continue;

            quaiDaDuocPhanCongTrongDot.Add(quaiKhac);
            float gocRad = (Random.Range(0f, 360f) + chiSo * 73f) * Mathf.Deg2Rad;
            float banKinhPhanBo = Random.Range(1.2f, Mathf.Clamp(banKinhTimKiemNhom2 * 0.65f, 1.5f, 4.0f));
            Vector3 diemNghiVanPhanBo = viTriNghiVan + new Vector3(Mathf.Cos(gocRad) * banKinhPhanBo, 0f, Mathf.Sin(gocRad) * banKinhPhanBo);
            chiSo++;

            quaiKhac.CapNhatHoacChotDiemNhiemVu(NhiemVuBaoDong.TimKiemKhuVuc, diemNghiVanPhanBo);
        }
    }

    private bool LaQuaiHopLeDeNhanBaoDong(QuaiVatBaoDong quai)
    {
        if (quai == null || quai == this) return false;
        if (!quai.isActiveAndEnabled) return false;
        if (quai.heThongMau != null && quai.heThongMau.DaChet) return false;
        if (quai.boDieuKhien != null && !quai.boDieuKhien.enabled) return false;
        if (quai.boPhatHien != null && quai.boPhatHien.DaPhatHienMucTieu && quai.boPhatHien.MucTieuHienTai != null) return false;
        return true;
    }

    private void XuLyKhiBiSatThuong(float luongSatThuong)
    {
        if (luongSatThuong <= 0f) return;
        PhatBaoDongKhiBiSatThuong();
    }

    private void XuLyKhiBiChet()
    {
        HuyNhiemVuBaoDong();
        enabled = false;
    }

    private void OnDrawGizmos()
    {
        if (!hienThiBaoDongTrongScene) return;

        Gizmos.color = new Color(1f, 0.4f, 0.1f, 0.45f);
        Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.5f, Mathf.Max(0.5f, banKinhBaoDong));

        if (Application.isPlaying && CoNhiemVuBaoDongHoatDong && coDiemNhiemVu)
        {
            Gizmos.color = nhiemVuHienTai == NhiemVuBaoDong.KiemTraDongDoi ? Color.yellow : new Color(0.2f, 0.8f, 1f, 0.9f);
            Gizmos.DrawWireSphere(diemNhiemVuDaChot + Vector3.up * 0.35f, 0.35f);
            Gizmos.DrawLine(transform.position + Vector3.up * 0.5f, diemNhiemVuDaChot + Vector3.up * 0.35f);
        }
    }
}