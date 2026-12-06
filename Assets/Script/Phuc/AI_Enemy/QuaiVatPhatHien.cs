using UnityEngine;

public class QuaiVatPhatHien : MonoBehaviour
{
    [Header("1. Loc Muc Tieu Theo Layer & Tag")]
    [Tooltip("Nhap chi so Layer (0..31) cua nguoi choi (tu tim qua Layer ngay khi vao game).")]
    [SerializeField] private int lopNguoiChoi = 0;

    [Tooltip("Bat loc them Tag neu muon chi nhan dung Tag nguoi choi.")]
    [SerializeField] private bool locTheoThe = true;

    [Tooltip("Nhap Tag cua nguoi choi (vi du: Player).")]
    [SerializeField] private string theNguoiChoi = "Player";

    [Header("2. Pham Vi Phat Hien & Mat Dau")]
    [Tooltip("Khoang cach quai bat dau phat hien nguoi choi (met).")]
    [SerializeField] private float tamPhatHien = 12f;

    [Tooltip("Khoang cach quai mat dau nguoi choi khi dang truy duoi (met).")]
    [SerializeField] private float khoangCachMatDau = 18f;

    [Tooltip("Thoi gian cho truoc khi xac nhan mat dau han (giay).")]
    [SerializeField] private float thoiGianChoMatDau = 1.5f;

    [Tooltip("Chu ky quet muc tieu lai (giay). Khong quet nang moi frame.")]
    [SerializeField] private float chuKyQuet = 0.2f;

    [Tooltip("Do cao tam quet tinh tu chan quai (met).")]
    [SerializeField] private float doCaoTamQuet = 1f;

    [Header("3. Theo Doi Nhanh, Bay/Nhay & Ghi Nho Vi Tri")]
    [Tooltip("Tuong duong Target Detection Range: pham vi theo doi muc tieu (met).")]
    [SerializeField] private float targetDetectionRange = 12f;

    [Tooltip("Tuong duong Target Lost Time: thoi gian toi da giu muc tieu khi khuat tam nhin hoac qua tam (giay).")]
    [SerializeField] private float targetLostTime = 2.0f;

    [Tooltip("Bat/tat ghi nho vi tri cuoi cung nhin thay nguoi choi (Last Known Position Memory).")]
    [SerializeField] private bool lastKnownPositionMemory = true;

    [Tooltip("Thoi gian (giay) giu vi tri cuoi cung da ghi nho sau khi mat muc tieu.")]
    [SerializeField] private float thoiGianGiuViTriGhiNho = 3.0f;

    [Tooltip("Do cao diem theo doi tren nguoi choi de bat ca truong hop bay hoac nhay (met).")]
    [SerializeField] private float doCaoTheoDoiMucTieu = 1.1f;

    [Tooltip("Ho tro theo doi khi nguoi choi bay/nhay hoac di chuyen nhanh.")]
    [SerializeField] private bool hoTroTheoDoiBayNhayVaTocDoCao = true;

    [Tooltip("Goc nhin huong len tren (do, tinh tu mat phang ngang tai tam quet).")]
    [Range(0f, 89f)]
    [SerializeField] private float gocNhinTren = 65f;

    [Tooltip("Goc nhin huong xuong duoi (do, tinh tu mat phang ngang tai tam quet).")]
    [Range(0f, 89f)]
    [SerializeField] private float gocNhinDuoi = 45f;

    [Tooltip("Bat/tat kiem tra gioi han goc nhin tren/duoi khi phat hien muc tieu.")]
    [SerializeField] private bool gioiHanGocNhinTrenDuoi = true;

    [Header("4. Hien Thi Vung Quet Trong Scene")]
    [Tooltip("Bat/tat hien thi tam phat hien va tam mat dau trong Scene view.")]
    [SerializeField] private bool hienThiVungQuetTrongScene = true;

    [Tooltip("Tham chieu HealthSystem cua quai (de trong se tu tim tren object).")]
    [SerializeField] private HealthSystem heThongMauCuaQuai;

    [SerializeField] private QuaiVatTimDuong boTimDuong;

    private Transform mucTieuHienTai;
    private HealthSystem mauMucTieu;
    private Vector3 viTriCuoiCungThayMucTieu;
    private Vector3 viTriMucTieuCapNhatLienTuc;
    private float thoiDiemQuetTiepTheo;
    private float thoiGianDaMatMucTieu;
    private float thoiGianConLaiViTriGhiNho;
    private bool daPhatHienMucTieu;
    private bool coViTriGhiNho;

    public Transform MucTieuHienTai => mucTieuHienTai;
    public Vector3 ViTriCuoiCungThayMucTieu => coViTriGhiNho ? viTriCuoiCungThayMucTieu : viTriMucTieuCapNhatLienTuc;
    public bool DaPhatHienMucTieu => daPhatHienMucTieu && mucTieuHienTai != null;
    public bool CoViTriGhiNho => lastKnownPositionMemory && coViTriGhiNho && thoiGianConLaiViTriGhiNho > 0f;

    private void Awake()
    {
        if (heThongMauCuaQuai == null)
        {
            heThongMauCuaQuai = GetComponent<HealthSystem>();
        }
        if (boTimDuong == null)
        {
            boTimDuong = GetComponent<QuaiVatTimDuong>();
        }

        thoiDiemQuetTiepTheo = Time.time + UnityEngine.Random.Range(0f, Mathf.Max(0.05f, chuKyQuet));
    }

    private void OnValidate()
    {
        tamPhatHien = Mathf.Max(0.5f, tamPhatHien);
        khoangCachMatDau = Mathf.Max(tamPhatHien, khoangCachMatDau);
        thoiGianChoMatDau = Mathf.Max(0.1f, thoiGianChoMatDau);
        chuKyQuet = Mathf.Max(0.05f, chuKyQuet);
        targetDetectionRange = Mathf.Max(tamPhatHien, targetDetectionRange);
        targetLostTime = Mathf.Max(0.1f, targetLostTime);
        thoiGianGiuViTriGhiNho = Mathf.Max(0f, thoiGianGiuViTriGhiNho);
        doCaoTheoDoiMucTieu = Mathf.Max(0f, doCaoTheoDoiMucTieu);
        gocNhinTren = Mathf.Clamp(gocNhinTren, 0f, 89f);
        gocNhinDuoi = Mathf.Clamp(gocNhinDuoi, 0f, 89f);
    }

    private void Start()
    {
        if (heThongMauCuaQuai != null && heThongMauCuaQuai.DaChet) return;
        QuetMucTieuTheoLop();
    }

    private void Update()
    {
        if (heThongMauCuaQuai != null && heThongMauCuaQuai.DaChet)
        {
            daPhatHienMucTieu = false;
            mucTieuHienTai = null;
            coViTriGhiNho = false;
            thoiGianConLaiViTriGhiNho = 0f;
            return;
        }

        if (lastKnownPositionMemory && coViTriGhiNho && thoiGianConLaiViTriGhiNho > 0f)
        {
            thoiGianConLaiViTriGhiNho -= Time.deltaTime;
            if (thoiGianConLaiViTriGhiNho <= 0f)
            {
                thoiGianConLaiViTriGhiNho = 0f;
                coViTriGhiNho = false;
            }
        }

        if (daPhatHienMucTieu && mucTieuHienTai != null)
        {
            CapNhatViTriMucTieuLienTuc();
        }

        if (Time.time >= thoiDiemQuetTiepTheo)
        {
            float nhip = Mathf.Max(0.05f, chuKyQuet);
            thoiDiemQuetTiepTheo = Time.time + nhip * UnityEngine.Random.Range(0.85f, 1.15f);
            CapNhatTrangThaiPhatHien();
        }
    }

    public void QuetMucTieuTheoLop()
    {
        if (heThongMauCuaQuai != null && heThongMauCuaQuai.DaChet) return;

        int chiSoLopHopLe = Mathf.Clamp(lopNguoiChoi, 0, 31);
        int maskLop = 1 << chiSoLopHopLe;
        Vector3 tamQuet = transform.position + Vector3.up * doCaoTamQuet;
        float banKinhQuet = Mathf.Max(tamPhatHien, khoangCachMatDau, targetDetectionRange);

        Collider[] ketQua = Physics.OverlapSphere(tamQuet, banKinhQuet, maskLop, QueryTriggerInteraction.Ignore);
        Transform ungVienTotNhat = null;
        float khoangCachGanNhat = float.MaxValue;

        for (int i = 0; i < ketQua.Length; i++)
        {
            Collider col = ketQua[i];
            if (col == null) continue;

            Transform gocMucTieu = col.transform.root;
            if (gocMucTieu == transform.root) continue;

            if (locTheoThe && !string.IsNullOrEmpty(theNguoiChoi))
            {
                if (!col.CompareTag(theNguoiChoi) && !gocMucTieu.CompareTag(theNguoiChoi))
                {
                    continue;
                }
            }

            HealthSystem hp = gocMucTieu.GetComponentInChildren<HealthSystem>();
            if (hp != null && hp.DaChet) continue;

            float kc = TinhKhoangCachTheoDoi(gocMucTieu.position);
            if (kc < khoangCachGanNhat)
            {
                khoangCachGanNhat = kc;
                ungVienTotNhat = gocMucTieu;
            }
        }

        if (ungVienTotNhat != null)
        {
            mucTieuHienTai = ungVienTotNhat;
            mauMucTieu = mucTieuHienTai.GetComponentInChildren<HealthSystem>();
            viTriMucTieuCapNhatLienTuc = mucTieuHienTai.position;
        }
    }

    private float TinhKhoangCachTheoDoi(Vector3 viTriMucTieu)
    {
        if (!hoTroTheoDoiBayNhayVaTocDoCao)
        {
            Vector3 a = transform.position;
            Vector3 b = viTriMucTieu;
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        Vector3 diemQuai = transform.position + Vector3.up * doCaoTamQuet;
        Vector3 diemNguoiChoi = viTriMucTieu + Vector3.up * doCaoTheoDoiMucTieu;
        return Vector3.Distance(diemQuai, diemNguoiChoi);
    }

    private bool NamTrongGocNhinTrenDuoi(Vector3 viTriMucTieu)
    {
        if (!gioiHanGocNhinTrenDuoi) return true;

        Vector3 diemQuai = transform.position + Vector3.up * doCaoTamQuet;
        Vector3 diemNguoiChoi = viTriMucTieu + Vector3.up * doCaoTheoDoiMucTieu;
        Vector3 doLech = diemNguoiChoi - diemQuai;
        float khoangCachNgang = new Vector2(doLech.x, doLech.z).magnitude;

        if (khoangCachNgang <= 0.001f)
        {
            if (doLech.y >= 0f) return gocNhinTren > 0f;
            return gocNhinDuoi > 0f;
        }

        float gocDoc = Mathf.Atan2(doLech.y, khoangCachNgang) * Mathf.Rad2Deg;
        if (gocDoc >= 0f)
        {
            return gocDoc <= gocNhinTren;
        }

        return Mathf.Abs(gocDoc) <= gocNhinDuoi;
    }

    private bool CoTamNhinToiMucTieu(Transform mucTieu)
    {
        if (mucTieu == null) return false;
        if (!NamTrongGocNhinTrenDuoi(mucTieu.position)) return false;
        if (boTimDuong == null) return true;

        Vector3 diemXuatPhat = transform.position + Vector3.up * doCaoTamQuet;
        Vector3 diemDich = mucTieu.position + Vector3.up * doCaoTheoDoiMucTieu;
        return boTimDuong.CoDuongThangKhongBiChan(diemXuatPhat, diemDich);
    }

    private void CapNhatViTriMucTieuLienTuc()
    {
        if (mucTieuHienTai == null) return;

        viTriMucTieuCapNhatLienTuc = mucTieuHienTai.position;

        if (CoTamNhinToiMucTieu(mucTieuHienTai))
        {
            viTriCuoiCungThayMucTieu = mucTieuHienTai.position;
            if (lastKnownPositionMemory)
            {
                coViTriGhiNho = true;
                thoiGianConLaiViTriGhiNho = thoiGianGiuViTriGhiNho;
            }
        }
    }

    private void CapNhatTrangThaiPhatHien()
    {
        if (mucTieuHienTai == null)
        {
            QuetMucTieuTheoLop();
        }

        if (mucTieuHienTai == null)
        {
            daPhatHienMucTieu = false;
            return;
        }

        if (mauMucTieu == null)
        {
            mauMucTieu = mucTieuHienTai.GetComponentInChildren<HealthSystem>();
        }

        if (mauMucTieu != null && mauMucTieu.DaChet)
        {
            mucTieuHienTai = null;
            mauMucTieu = null;
            daPhatHienMucTieu = false;
            return;
        }

        float khoangCachHienTai = TinhKhoangCachTheoDoi(mucTieuHienTai.position);
        float phamViPhatHienHieuLuc = Mathf.Max(tamPhatHien, targetDetectionRange);
        float phamViMatDauHieuLuc = Mathf.Max(khoangCachMatDau, phamViPhatHienHieuLuc);
        float thoiGianMatDauHieuLuc = Mathf.Max(thoiGianChoMatDau, targetLostTime);
        float buocThoiGian = Mathf.Max(0.05f, chuKyQuet);
        bool coTamNhin = CoTamNhinToiMucTieu(mucTieuHienTai);

        viTriMucTieuCapNhatLienTuc = mucTieuHienTai.position;

        if (!daPhatHienMucTieu)
        {
            if (khoangCachHienTai <= phamViPhatHienHieuLuc && coTamNhin)
            {
                daPhatHienMucTieu = true;
                thoiGianDaMatMucTieu = 0f;
                viTriCuoiCungThayMucTieu = mucTieuHienTai.position;
                if (lastKnownPositionMemory)
                {
                    coViTriGhiNho = true;
                    thoiGianConLaiViTriGhiNho = thoiGianGiuViTriGhiNho;
                }
            }
            return;
        }

        if (coTamNhin)
        {
            viTriCuoiCungThayMucTieu = mucTieuHienTai.position;
            if (lastKnownPositionMemory)
            {
                coViTriGhiNho = true;
                thoiGianConLaiViTriGhiNho = thoiGianGiuViTriGhiNho;
            }
        }

        if (khoangCachHienTai <= phamViMatDauHieuLuc && coTamNhin)
        {
            thoiGianDaMatMucTieu = 0f;
        }
        else
        {
            thoiGianDaMatMucTieu += buocThoiGian;
            if (thoiGianDaMatMucTieu >= thoiGianMatDauHieuLuc)
            {
                daPhatHienMucTieu = false;
                thoiGianDaMatMucTieu = 0f;
                if (lastKnownPositionMemory)
                {
                    coViTriGhiNho = true;
                    if (thoiGianConLaiViTriGhiNho <= 0f)
                    {
                        thoiGianConLaiViTriGhiNho = thoiGianGiuViTriGhiNho;
                    }
                }
            }
        }
    }

    private void OnDrawGizmos()
    {
        if (!hienThiVungQuetTrongScene) return;

        Vector3 tam = transform.position + Vector3.up * doCaoTamQuet;
        float banKinhVe = Mathf.Max(0.1f, Mathf.Max(tamPhatHien, targetDetectionRange));

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(tam, banKinhVe);

        Gizmos.color = new Color(1f, 0.55f, 0f, 0.85f);
        Gizmos.DrawWireSphere(tam, Mathf.Max(0.1f, khoangCachMatDau));

        if (gioiHanGocNhinTrenDuoi)
        {
            Vector3 huongNgang = transform.forward;
            huongNgang.y = 0f;
            if (huongNgang.sqrMagnitude <= 0.001f) huongNgang = Vector3.forward;
            huongNgang.Normalize();

            Vector3 trucNgang = Vector3.Cross(Vector3.up, huongNgang).normalized;
            Vector3 tiaTren = Quaternion.AngleAxis(-gocNhinTren, trucNgang) * huongNgang;
            Vector3 tiaDuoi = Quaternion.AngleAxis(gocNhinDuoi, trucNgang) * huongNgang;

            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(tam, tam + tiaTren * banKinhVe);

            Gizmos.color = new Color(0.2f, 0.6f, 1f, 0.9f);
            Gizmos.DrawLine(tam, tam + tiaDuoi * banKinhVe);
        }

        if (lastKnownPositionMemory && coViTriGhiNho)
        {
            Gizmos.color = Color.magenta;
            Gizmos.DrawWireSphere(viTriCuoiCungThayMucTieu + Vector3.up * 0.35f, 0.45f);
        }
    }
}