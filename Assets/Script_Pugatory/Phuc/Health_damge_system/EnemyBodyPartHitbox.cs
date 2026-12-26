using UnityEngine;

[RequireComponent(typeof(Collider))]
public class EnemyBodyPartHitbox : MonoBehaviour
{
    public enum LoaiVungCoThe
    {
        Chan,
        Than,
        Dau
    }

    [Header("Phân Loại Vùng Cơ Thể")]
    [Tooltip("(Chọn vùng cơ thể của Collider này: Chan, Than hoặc Dau)")]
    [SerializeField] private LoaiVungCoThe vungCoThe = LoaiVungCoThe.Than;

    [Header("Hệ Số Sát Thương (Thân = Chuẩn, Đầu = Cao, Chân = Thấp Hơn Thân)")]
    [Tooltip("(Hệ số sát thương khi trúng Thân - máu bình thường chuẩn, mặc định 1.0)")]
    [SerializeField] private float heSoSatThuongThan = 1.0f;

    [Tooltip("(Hệ số sát thương khi trúng Đầu - sát thương cao, mặc định 2.0)")]
    [SerializeField] private float heSoSatThuongDau = 2.0f;

    [Tooltip("(Hệ số sát thương khi trúng Chân - sát thương thấp hơn Thân, mặc định 0.65)")]
    [SerializeField] private float heSoSatThuongChan = 0.65f;

    [Header("Choáng Khi Trúng Nhiều Viên Đạn Cùng Lúc Ở Thân")]
    [Tooltip("(Cửa sổ thời gian tính các viên đạn trúng Thân gần nhau / cùng loạt, tính bằng giây)")]
    [SerializeField] private float cuaSoThoiGianTrungDanThan = 0.35f;

    [Tooltip("(Số viên đạn tối thiểu trúng Thân trong cửa sổ thời gian để bắt đầu kích hoạt cơ hội gây choáng)")]
    [SerializeField] private int soVienToiThieuGayChoangThan = 3;

    [Tooltip("(Tỉ lệ gây choáng từ 0 đến 100% khi trúng đủ số viên đạn liên tiếp vào Thân)")]
    [Range(0f, 100f)]
    [SerializeField] private float tiLeChoangKhiTrungNhieuDanThan = 35f;

    [Tooltip("(Cộng thêm tỉ lệ choáng mỗi viên đạn vượt ngưỡng ở Thân, tính theo %)")]
    [Range(0f, 100f)]
    [SerializeField] private float congThemTiLeMoiVienThan = 15f;

    [Header("Tỉ Lệ Choáng Cao Khi Trúng Đầu")]
    [Tooltip("(Tỉ lệ gây choáng khi trúng Đầu, từ 0 đến 100%)")]
    [Range(0f, 100f)]
    [SerializeField] private float tiLeChoangKhiTrungDau = 75f;

    [Header("Làm Chậm / Gãy Chân Khi Trúng Chân")]
    [Tooltip("(Tỉ lệ gây làm chậm / gãy chân khi trúng Chân, từ 0 đến 100%)")]
    [Range(0f, 100f)]
    [SerializeField] private float tiLeLamChamKhiTrungChan = 60f;

    [Tooltip("(Hệ số tốc độ còn lại khi bị làm chậm / gãy chân; ví dụ 0.45 = còn 45% tốc độ)")]
    [Range(0.05f, 1f)]
    [SerializeField] private float heSoTocDoKhiTrungChan = 0.45f;

    [Tooltip("(Thời gian hiệu ứng làm chậm / gãy chân kéo dài, tính bằng giây)")]
    [SerializeField] private float thoiGianLamCham = 2.5f;

    [Header("Tích Luỹ Gãy Chân Vĩnh Viễn")]
    [Tooltip("(Mỗi phát trúng Chân đều được cộng vào tiến trình gãy chân vĩnh viễn của EnemyBodyStatusEffect; tắt để quay lại hành vi cũ chỉ làm chậm tạm thời)")]
    [SerializeField] private bool tichLuyGayChanVinhVien = true;

    [Header("Thời Gian Choáng & Hiệu Ứng Va Chạm")]
    [Tooltip("(Thời gian quái bị choáng khi kích hoạt choáng, tính bằng giây)")]
    [SerializeField] private float thoiGianChoang = 1.5f;

    [Tooltip("(Prefab hiệu ứng sinh ra tại điểm va chạm khi trúng đạn)")]
    [SerializeField] private GameObject prefabHieuUngTrungVung;

    private HealthSystem heThongMau;
    private EnemyBodyStatusEffect boHieuUngTrangThai;

    private int demVienTrungThanGanDay;
    private float mocThoiGianVienThanCuoi;

    public LoaiVungCoThe VungCoThe => vungCoThe;

    private void Awake()
    {
        heThongMau = GetComponentInParent<HealthSystem>();
        boHieuUngTrangThai = GetComponentInParent<EnemyBodyStatusEffect>();

        if (boHieuUngTrangThai == null)
        {
            Transform goc = heThongMau != null ? heThongMau.transform : transform.root;
            boHieuUngTrangThai = goc.GetComponent<EnemyBodyStatusEffect>();
            if (boHieuUngTrangThai == null)
            {
                boHieuUngTrangThai = goc.gameObject.AddComponent<EnemyBodyStatusEffect>();
            }
        }
    }

    public void NhanDan(float satThuongGoc, bool laDanGayChoang = false, Vector3 diemVaCham = default, Transform keTanCong = null)
    {
        if (heThongMau != null && heThongMau.DaChet) return;

        float satThuongAnToan = Mathf.Max(0f, satThuongGoc);
        float heSoVung = 1f;
        bool nenGayChoang = false;

        switch (vungCoThe)
        {
            case LoaiVungCoThe.Than:
                heSoVung = Mathf.Max(0f, heSoSatThuongThan);

                float thoiGianHienTai = Time.time;
                if (thoiGianHienTai - mocThoiGianVienThanCuoi <= Mathf.Max(0.05f, cuaSoThoiGianTrungDanThan))
                {
                    demVienTrungThanGanDay++;
                }
                else
                {
                    demVienTrungThanGanDay = 1;
                }
                mocThoiGianVienThanCuoi = thoiGianHienTai;

                int nguongVien = Mathf.Max(1, soVienToiThieuGayChoangThan);
                if (demVienTrungThanGanDay >= nguongVien)
                {
                    int vienVuotNguong = demVienTrungThanGanDay - nguongVien;
                    float tiLeThucTe = Mathf.Clamp(
                        tiLeChoangKhiTrungNhieuDanThan + vienVuotNguong * congThemTiLeMoiVienThan,
                        0f,
                        100f
                    );

                    if (Random.Range(0f, 100f) <= tiLeThucTe)
                    {
                        nenGayChoang = true;
                        demVienTrungThanGanDay = 0;
                    }
                }

                if (laDanGayChoang) nenGayChoang = true;
                break;

            case LoaiVungCoThe.Dau:
                heSoVung = Mathf.Max(0f, heSoSatThuongDau);
                float tiLeChoangDau = Mathf.Clamp(tiLeChoangKhiTrungDau, 0f, 100f);
                if (laDanGayChoang || Random.Range(0f, 100f) <= tiLeChoangDau)
                {
                    nenGayChoang = true;
                }
                break;

            case LoaiVungCoThe.Chan:
                heSoVung = Mathf.Max(0f, heSoSatThuongChan);
                float tiLeChamChan = Mathf.Clamp(tiLeLamChamKhiTrungChan, 0f, 100f);
                if (boHieuUngTrangThai != null)
                {
                    // Mỗi phát vào Chân đều đẩy tiến trình gãy chân vĩnh viễn. Khi đã gãy chân
                    // thì hệ số tốc độ vĩnh viễn thay cho làm chậm tạm thời (không cộng dồn).
                    bool daGayChan = tichLuyGayChanVinhVien && boHieuUngTrangThai.GhiNhanTrungChan();
                    if (!daGayChan && Random.Range(0f, 100f) <= tiLeChamChan)
                    {
                        boHieuUngTrangThai.ApDungLamCham(heSoTocDoKhiTrungChan, thoiGianLamCham);
                    }
                }
                if (laDanGayChoang) nenGayChoang = true;
                break;
        }

        if (nenGayChoang && boHieuUngTrangThai != null)
        {
            boHieuUngTrangThai.ApDungChoang(thoiGianChoang);
        }

        float satThuongThucTe = Mathf.Max(0f, satThuongAnToan * heSoVung);

        if (heThongMau != null && satThuongThucTe > 0f)
        {
            heThongMau.NhanSatThuong(satThuongThucTe);
        }

        if (satThuongThucTe > 0f && boHieuUngTrangThai != null)
        {
            boHieuUngTrangThai.ThongBaoAIKhiBiDanh(keTanCong);
        }

        if (prefabHieuUngTrungVung != null)
        {
            Vector3 viTriSinhHieuUng = diemVaCham.sqrMagnitude > 0.0001f ? diemVaCham : transform.position;
            Instantiate(prefabHieuUngTrungVung, viTriSinhHieuUng, Quaternion.identity);
        }
    }

    public void NhanSatThuong(float satThuong)
    {
        NhanDan(satThuong, laDanGayChoang: false, transform.position, null);
    }

    public void TakeDamage(float luongSatThuong)
    {
        NhanDan(luongSatThuong, laDanGayChoang: false, transform.position, null);
    }
}