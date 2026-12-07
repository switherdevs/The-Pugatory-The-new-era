using UnityEngine;

public class QuaiVatPhatHien : MonoBehaviour
{
    [Header("1. Loc Muc Tieu Theo Layer & Tag")]
    [SerializeField] private LayerMask lopNguoiChoi = 0;
    [SerializeField] private bool locTheoThe = true;
    [SerializeField] private string theNguoiChoi = "Player";

    [Header("2. Pham Vi Phat Hien & Mat Dau")]
    [SerializeField] private float tamPhatHien = 12f;
    [SerializeField] private float khoangCachMatDau = 18f;
    [SerializeField] private float thoiGianChoMatDau = 1.5f;
    [SerializeField] private float chuKyQuet = 0.2f;
    [SerializeField] private float doCaoTamQuet = 1f;

    [Header("3. Theo Doi Nhanh, Bay/Nhay & Ghi Nho Vi Tri")]
    [SerializeField] private float targetDetectionRange = 12f;
    [SerializeField] private float targetLostTime = 2.0f;
    [SerializeField] private bool lastKnownPositionMemory = true;
    [SerializeField] private float thoiGianGiuViTriGhiNho = 3.0f;
    [SerializeField] private float doCaoTheoDoiMucTieu = 1.1f;
    [SerializeField] private bool hoTroTheoDoiBayNhayVaTocDoCao = true;
    [Range(0f, 89f)]
    [SerializeField] private float gocNhinTren = 75f;
    [Range(0f, 89f)]
    [SerializeField] private float gocNhinDuoi = 75f;
    [SerializeField] private bool gioiHanGocNhinTrenDuoi = false;

    [Header("4. Hien Thi Vung Quet Trong Scene")]
    [SerializeField] private bool hienThiVungQuetTrongScene = true;
    [SerializeField] private HealthSystem heThongMauCuaQuai;
    [SerializeField] private QuaiVatTimDuong boTimDuong;

    private static readonly Collider[] OverlapMucTieuBuffer = new Collider[24];
    private static readonly RaycastHit[] RaycastDatBuffer = new RaycastHit[8];

    private Transform mucTieuHienTai;
    private HealthSystem mauMucTieu;
    private Vector3 viTriCuoiCungThayMucTieu;
    private Vector3 viTriMucTieuCapNhatLienTuc;
    private Vector3 viTriMucTieuTruocDo;
    private Vector3 vanTocMucTieu;
    private Vector3 huongDiChuyenMucTieu;
    private bool coDuLieuVanTocMucTieu;
    private bool mucTieuDangTrenKhong;
    private float thoiDiemQuetTiepTheo;
    private float thoiGianDaMatMucTieu;
    private float thoiGianConLaiViTriGhiNho;
    private bool daPhatHienMucTieu;
    private bool coViTriGhiNho;

    public Transform MucTieuHienTai => mucTieuHienTai;
    public Vector3 ViTriCuoiCungThayMucTieu => coViTriGhiNho ? viTriCuoiCungThayMucTieu : viTriMucTieuCapNhatLienTuc;
    public bool DaPhatHienMucTieu => daPhatHienMucTieu && mucTieuHienTai != null;
    public bool CoViTriGhiNho => lastKnownPositionMemory && coViTriGhiNho && thoiGianConLaiViTriGhiNho > 0f;
    public Vector3 VanTocMucTieu => coDuLieuVanTocMucTieu ? vanTocMucTieu : Vector3.zero;
    public Vector3 HuongDiChuyenMucTieu => coDuLieuVanTocMucTieu ? huongDiChuyenMucTieu : Vector3.zero;
    public float TocDoMucTieu => coDuLieuVanTocMucTieu ? vanTocMucTieu.magnitude : 0f;
    public bool MucTieuDangTrenKhong => mucTieuDangTrenKhong;

    private void DamBaoThamChieu()
    {
        if (heThongMauCuaQuai == null) heThongMauCuaQuai = GetComponent<HealthSystem>();
        if (boTimDuong == null) boTimDuong = GetComponent<QuaiVatTimDuong>();
    }

    private void Awake()
    {
        DamBaoThamChieu();
        thoiDiemQuetTiepTheo = Time.time + Random.Range(0f, Mathf.Max(0.05f, chuKyQuet));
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
        DamBaoThamChieu();
        if (heThongMauCuaQuai != null && heThongMauCuaQuai.DaChet) return;
        QuetMucTieuTheoLop();
    }

    private void Update()
    {
        DamBaoThamChieu();

        if (heThongMauCuaQuai != null && heThongMauCuaQuai.DaChet)
        {
            daPhatHienMucTieu = false;
            mucTieuHienTai = null;
            mauMucTieu = null;
            coViTriGhiNho = false;
            thoiGianConLaiViTriGhiNho = 0f;
            coDuLieuVanTocMucTieu = false;
            mucTieuDangTrenKhong = false;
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
        else
        {
            coDuLieuVanTocMucTieu = false;
            mucTieuDangTrenKhong = false;
        }

        if (Time.time >= thoiDiemQuetTiepTheo)
        {
            float nhip = Mathf.Max(0.05f, chuKyQuet);
            thoiDiemQuetTiepTheo = Time.time + nhip * Random.Range(0.85f, 1.15f);
            CapNhatTrangThaiPhatHien();
        }
    }

    public Vector3 LayViTriMucTieuDuDoanNgan(float thoiGianDuDoan = 0.25f)
    {
        if (mucTieuHienTai == null) return ViTriCuoiCungThayMucTieu;

        Vector3 pos = mucTieuHienTai.position;
        if (!hoTroTheoDoiBayNhayVaTocDoCao || !coDuLieuVanTocMucTieu) return pos;

        float dt = Mathf.Clamp(thoiGianDuDoan, 0f, 0.5f);
        if (dt <= 0.001f) return pos;

        Vector3 ngangVanToc = new Vector3(vanTocMucTieu.x, 0f, vanTocMucTieu.z);
        if (ngangVanToc.sqrMagnitude <= 0.04f) return pos;

        Vector3 duDoan = pos + ngangVanToc * dt;
        duDoan.y = pos.y;
        if (boTimDuong != null)
        {
            Vector3 diemXuatPhat = pos + Vector3.up * Mathf.Max(0.4f, doCaoTheoDoiMucTieu * 0.6f);
            Vector3 diemDich = duDoan + Vector3.up * Mathf.Max(0.4f, doCaoTheoDoiMucTieu * 0.6f);
            if (!boTimDuong.CoDuongThangKhongBiChan(diemXuatPhat, diemDich))
            {
                return pos;
            }
        }

        return duDoan;
    }

    private Transform LayDoiTuongMucTieuChuan(Collider col)
    {
        if (col == null) return null;

        if (locTheoThe && !string.IsNullOrEmpty(theNguoiChoi))
        {
            if (col.CompareTag(theNguoiChoi)) return col.transform;
            if (col.transform.root != null && col.transform.root.CompareTag(theNguoiChoi)) return col.transform.root;
            return null;
        }

        return col.transform.root != null ? col.transform.root : col.transform;
    }

    public void QuetMucTieuTheoLop()
    {
        if (heThongMauCuaQuai != null && heThongMauCuaQuai.DaChet) return;

        int maskLop = lopNguoiChoi.value != 0 ? lopNguoiChoi.value : ~0;
        Vector3 tamQuet = transform.position + Vector3.up * doCaoTamQuet;
        float banKinhQuet = Mathf.Max(tamPhatHien, khoangCachMatDau, targetDetectionRange);

        int soHit = Physics.OverlapSphereNonAlloc(tamQuet, banKinhQuet, OverlapMucTieuBuffer, maskLop, QueryTriggerInteraction.Collide);
        Transform ungVienTotNhat = null;
        HealthSystem mauUngVienTotNhat = null;
        float khoangCachGanNhat = float.MaxValue;

        for (int i = 0; i < soHit; i++)
        {
            Collider col = OverlapMucTieuBuffer[i];
            if (col == null) continue;

            Transform doiTuongMucTieu = LayDoiTuongMucTieuChuan(col);
            if (doiTuongMucTieu == null) continue;
            if (doiTuongMucTieu == transform || doiTuongMucTieu == transform.root || doiTuongMucTieu.IsChildOf(transform)) continue;

            HealthSystem hp = doiTuongMucTieu.GetComponentInChildren<HealthSystem>();
            if (hp == null && doiTuongMucTieu.root != null)
            {
                hp = doiTuongMucTieu.root.GetComponentInChildren<HealthSystem>();
            }
            if (hp != null && hp.DaChet) continue;

            float kc = TinhKhoangCachTheoDoi(doiTuongMucTieu.position);
            if (kc < khoangCachGanNhat)
            {
                khoangCachGanNhat = kc;
                ungVienTotNhat = doiTuongMucTieu;
                mauUngVienTotNhat = hp;
            }
        }

        if (ungVienTotNhat != null)
        {
            bool doiMucTieu = mucTieuHienTai != ungVienTotNhat;
            mucTieuHienTai = ungVienTotNhat;
            mauMucTieu = mauUngVienTotNhat;
            viTriMucTieuCapNhatLienTuc = mucTieuHienTai.position;
            if (doiMucTieu)
            {
                viTriMucTieuTruocDo = viTriMucTieuCapNhatLienTuc;
                vanTocMucTieu = Vector3.zero;
                huongDiChuyenMucTieu = Vector3.zero;
                coDuLieuVanTocMucTieu = false;
            }
            CapNhatTrangThaiTrenKhong(viTriMucTieuCapNhatLienTuc);
        }
        else if (!daPhatHienMucTieu)
        {
            mucTieuHienTai = null;
            mauMucTieu = null;
        }
    }

    private void CapNhatDongHocMucTieu(Vector3 viTriHienTai)
    {
        float dt = Time.deltaTime;
        if (dt > 0.0001f)
        {
            Vector3 delta = viTriHienTai - viTriMucTieuTruocDo;
            Vector3 vanTocTucThoi = delta / dt;
            if (vanTocTucThoi.sqrMagnitude <= 400f)
            {
                vanTocMucTieu = coDuLieuVanTocMucTieu
                    ? Vector3.Lerp(vanTocMucTieu, vanTocTucThoi, Mathf.Clamp01(dt * 14f))
                    : vanTocTucThoi;
                Vector3 ngang = new Vector3(vanTocMucTieu.x, 0f, vanTocMucTieu.z);
                if (ngang.sqrMagnitude > 0.04f)
                {
                    huongDiChuyenMucTieu = ngang.normalized;
                }
                coDuLieuVanTocMucTieu = true;
            }
        }

        viTriMucTieuTruocDo = viTriHienTai;
        CapNhatTrangThaiTrenKhong(viTriHienTai);
    }

    private void CapNhatTrangThaiTrenKhong(Vector3 viTriMucTieu)
    {
        if (!hoTroTheoDoiBayNhayVaTocDoCao)
        {
            mucTieuDangTrenKhong = false;
            return;
        }

        Vector3 diemQuet = viTriMucTieu + Vector3.up * 0.25f;
        int maskDat = boTimDuong != null ? boTimDuong.LayMaskMatDatHopLe() : ~0;
        int soHit = Physics.RaycastNonAlloc(diemQuet, Vector3.down, RaycastDatBuffer, 8f, maskDat, QueryTriggerInteraction.Ignore);

        bool coDat = false;
        float yDatGanNhat = float.MinValue;
        for (int i = 0; i < soHit; i++)
        {
            RaycastHit hit = RaycastDatBuffer[i];
            if (hit.collider == null || hit.collider.transform.root == transform.root) continue;
            if (hit.point.y > yDatGanNhat)
            {
                yDatGanNhat = hit.point.y;
                coDat = true;
            }
        }

        if (coDat)
        {
            mucTieuDangTrenKhong = (viTriMucTieu.y - yDatGanNhat) > 0.85f;
        }
        else
        {
            mucTieuDangTrenKhong = (viTriMucTieu.y - transform.position.y) > 1.25f;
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
            return doLech.y >= 0f ? gocNhinTren > 0f : gocNhinDuoi > 0f;
        }

        float gocDoc = Mathf.Atan2(doLech.y, khoangCachNgang) * Mathf.Rad2Deg;
        if (gocDoc >= 0f) return gocDoc <= gocNhinTren;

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
        CapNhatDongHocMucTieu(viTriMucTieuCapNhatLienTuc);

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
        if (mucTieuHienTai == null || !daPhatHienMucTieu)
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
            coDuLieuVanTocMucTieu = false;
            mucTieuDangTrenKhong = false;
            return;
        }

        float khoangCachHienTai = TinhKhoangCachTheoDoi(mucTieuHienTai.position);
        float phamViPhatHienHieuLuc = Mathf.Max(tamPhatHien, targetDetectionRange);
        float phamViMatDauHieuLuc = Mathf.Max(khoangCachMatDau, phamViPhatHienHieuLuc);
        float thoiGianMatDauHieuLuc = Mathf.Max(thoiGianChoMatDau, targetLostTime);
        float buocThoiGian = Mathf.Max(0.05f, chuKyQuet);
        bool coTamNhin = CoTamNhinToiMucTieu(mucTieuHienTai);

        viTriMucTieuCapNhatLienTuc = mucTieuHienTai.position;
        CapNhatTrangThaiTrenKhong(viTriMucTieuCapNhatLienTuc);

        if (!daPhatHienMucTieu)
        {
            if (khoangCachHienTai <= phamViPhatHienHieuLuc)
            {
                daPhatHienMucTieu = true;
                thoiGianDaMatMucTieu = 0f;
                viTriMucTieuTruocDo = mucTieuHienTai.position;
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

        if (khoangCachHienTai <= phamViMatDauHieuLuc)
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
                mucTieuHienTai = null;
                mauMucTieu = null;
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