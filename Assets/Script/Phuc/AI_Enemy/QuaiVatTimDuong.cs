using UnityEngine;

public class QuaiVatTimDuong : MonoBehaviour
{
    public enum TrangThaiMatDatPhiaTruoc
    {
        CoMatDat,
        CoTheRoiTangThap,
        NguyHiemVuc
    }

    [Header("1. Lop Tuong & Vat Can")]
    [Tooltip("Nhap chi so Layer (0..31) cua tuong va vat can chan duong di.")]
    [SerializeField] private int lopTuongVatCan = 0;

    [Header("2. Thong So Ne Tuong & Cap Nhat Duong Di")]
    [Tooltip("Khoang cach kiem tra vat can phia truoc (met).")]
    [SerializeField] private float khoangCachKiemTraVatCan = 1.8f;

    [Tooltip("Ban kinh kiem tra vat can de tranh quet lot khe nho (met).")]
    [SerializeField] private float banKinhKiemTra = 0.4f;

    [Tooltip("Do cao tia kiem tra tinh tu chan quai (met).")]
    [SerializeField] private float doCaoKiemTra = 0.8f;

    [Tooltip("Tan suat cap nhat huong di chuyen / tim duong (giay).")]
    [SerializeField] private float tanSuatCapNhatDuongDi = 0.15f;

    [Tooltip("Goc quet re trai/phai khi gap vat can chan duong (do).")]
    [SerializeField] private float gocQuetNeVatCan = 45f;

    [Tooltip("Khoang cach coi nhu da toi diem dich (met).")]
    [SerializeField] private float nguongToiDich = 0.6f;

    [Header("3. Phat Hien Vuc & Kiem Tra Mat Dat Phia Truoc")]
    [Tooltip("Bat/tat kiem tra mat dat phia truoc theo huong di chuyen de tranh vuc va ho tro roi tang thap.")]
    [SerializeField] private bool kiemTraMatDatPhiaTruoc = true;

    [Tooltip("LayerMask xac dinh cac mat dat hop le ma quai co the dung hoac roi xuong.")]
    [SerializeField] private LayerMask lopMatDatHopLe = ~0;

    [Tooltip("Khoang cach diem kiem tra nam phia truoc quai theo huong di chuyen (met).")]
    [SerializeField] private float khoangCachDiemKiemTraMatDat = 1.2f;

    [Tooltip("Chieu cao diem xuat phat tia Raycast huong xuong (met).")]
    [SerializeField] private float chieuCaoDiemKiemTraMatDat = 1.2f;

    [Tooltip("Khoang cach Raycast huong xuong de tim mat dat (met).")]
    [SerializeField] private float khoangCachRaycastMatDat = 6.0f;

    [Tooltip("Do chenh lech do cao (met) duoc coi la tang thap hon tang hien tai.")]
    [SerializeField] private float nguongChenhLechTangThap = 1.2f;

    [Tooltip("Do doc toi da (do) cua be mat de duoc coi la mat dat thay vi tuong dung.")]
    [SerializeField] private float doDocToiDaMatDat = 55f;

    [Header("4. Tim & Nup Sau Tuong (Cho Quai Tam Xa)")]
    [Tooltip("Bat/tat hanh vi uu tien tim vi tri nup sau tuong cho quai tam xa.")]
    [SerializeField] private bool uuTienNupSauTuong = true;

    [Tooltip("Ban kinh tim kiem vi tri nup xung quanh quai (met).")]
    [SerializeField] private float banKinhTimViTriNup = 7.5f;

    [Tooltip("So huong ung vien quet quanh quai khi tim vi tri nup.")]
    [SerializeField] private int soHuongQuetViTriNup = 12;

    [Tooltip("Thoi gian cho toi thieu (giay) truoc khi cho phep doi sang vi tri nup khac.")]
    [SerializeField] private float thoiGianChoDoiViTriNup = 2.5f;

    [Tooltip("Do cao diem che chan/kiem tra goc ban khi nup sau tuong (met).")]
    [SerializeField] private float doCaoKiemTraNup = 1.0f;

    [Header("5. Hien Thi Vung Quet Vat Can Trong Scene")]
    [Tooltip("Bat/tat hien thi tia kiem tra vat can, goc quet ne va mat dat phia truoc trong Scene view.")]
    [SerializeField] private bool hienThiVungNeTuongTrongScene = true;

    [Tooltip("Tham chieu HealthSystem cua quai (de trong se tu tim tren object).")]
    [SerializeField] private HealthSystem heThongMauCuaQuai;

    private Vector3 huongDiHienTai = Vector3.zero;
    private Vector3 viTriNupHienTai = Vector3.zero;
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

    public Vector3 HuongDiHienTai => huongDiHienTai;
    public bool DangBiChanDuong => dangBiChanDuong;
    public bool UuTienNupSauTuong => uuTienNupSauTuong;
    public bool CoViTriNupHopLe => coViTriNupHopLe;
    public Vector3 ViTriNupHienTai => viTriNupHienTai;
    public TrangThaiMatDatPhiaTruoc TrangThaiMatDatHienTai => trangThaiMatDatHienTai;

    private void Awake()
    {
        if (heThongMauCuaQuai == null)
        {
            heThongMauCuaQuai = GetComponent<HealthSystem>();
        }

        cacColliderCuaQuai = GetComponentsInChildren<Collider>(true);
        gocLechQuetRieng = UnityEngine.Random.Range(0f, 360f);
        chieuQuetUuTien = UnityEngine.Random.value < 0.5f ? -1 : 1;
        thoiDiemCapNhatTiepTheo = Time.time + UnityEngine.Random.Range(0f, Mathf.Max(0.05f, tanSuatCapNhatDuongDi));
        thoiDiemTimKiemNupTiepTheo = Time.time + UnityEngine.Random.Range(0.05f, 0.75f);
    }

    private void OnValidate()
    {
        khoangCachKiemTraVatCan = Mathf.Max(0.2f, khoangCachKiemTraVatCan);
        banKinhKiemTra = Mathf.Max(0.05f, banKinhKiemTra);
        doCaoKiemTra = Mathf.Max(0f, doCaoKiemTra);
        tanSuatCapNhatDuongDi = Mathf.Max(0.05f, tanSuatCapNhatDuongDi);
        gocQuetNeVatCan = Mathf.Clamp(gocQuetNeVatCan, 10f, 90f);
        nguongToiDich = Mathf.Max(0.1f, nguongToiDich);
        khoangCachDiemKiemTraMatDat = Mathf.Max(0.1f, khoangCachDiemKiemTraMatDat);
        chieuCaoDiemKiemTraMatDat = Mathf.Max(0.1f, chieuCaoDiemKiemTraMatDat);
        khoangCachRaycastMatDat = Mathf.Max(0.2f, khoangCachRaycastMatDat);
        nguongChenhLechTangThap = Mathf.Max(0.1f, nguongChenhLechTangThap);
        doDocToiDaMatDat = Mathf.Clamp(doDocToiDaMatDat, 5f, 89f);
        banKinhTimViTriNup = Mathf.Max(1.5f, banKinhTimViTriNup);
        soHuongQuetViTriNup = Mathf.Clamp(soHuongQuetViTriNup, 4, 24);
        thoiGianChoDoiViTriNup = Mathf.Max(0.2f, thoiGianChoDoiViTriNup);
        doCaoKiemTraNup = Mathf.Max(0.2f, doCaoKiemTraNup);
    }

    public bool DaToiDiem(Vector3 viTriDich)
    {
        Vector3 lech = viTriDich - transform.position;
        lech.y = 0f;
        return lech.sqrMagnitude <= nguongToiDich * nguongToiDich;
    }

    public Vector3 LayHuongDiDen(Vector3 viTriDich)
    {
        if (heThongMauCuaQuai != null && heThongMauCuaQuai.DaChet)
        {
            huongDiHienTai = Vector3.zero;
            return Vector3.zero;
        }

        if (Time.time >= thoiDiemCapNhatTiepTheo)
        {
            float nhip = Mathf.Max(0.05f, tanSuatCapNhatDuongDi);
            thoiDiemCapNhatTiepTheo = Time.time + nhip * UnityEngine.Random.Range(0.8f, 1.25f);
            huongDiHienTai = TinhHuongAnToan(viTriDich);
        }

        return huongDiHienTai;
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

        int maskDat = lopMatDatHopLe.value != 0 ? lopMatDatHopLe.value : ~0;
        float doDaiTia = Mathf.Max(0.2f, khoangCachRaycastMatDat);

        RaycastHit[] hits = Physics.RaycastAll(diemXuatPhat, Vector3.down, doDaiTia, maskDat, QueryTriggerInteraction.Ignore);
        bool timThayMatDatHopLe = false;
        RaycastHit hitHopLe = default;
        float khoangCachGanNhat = float.MaxValue;

        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit hit = hits[i];
            if (hit.collider == null || LaColliderCuaChinhQuai(hit.collider)) continue;

            float gocDoc = Vector3.Angle(hit.normal, Vector3.up);
            if (gocDoc > doDocToiDaMatDat) continue;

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

        int maskTuong = 1 << Mathf.Clamp(lopTuongVatCan, 0, 31);
        return !Physics.Raycast(diemBatDau, huong / khoangCach, khoangCach, maskTuong, QueryTriggerInteraction.Ignore);
    }

    public void HuyViTriNupHienTai(float thoiGianChoTruocKhiTimLai = 0.6f)
    {
        coViTriNupHopLe = false;
        thoiDiemTimKiemNupTiepTheo = Time.time + Mathf.Max(0.1f, thoiGianChoTruocKhiTimLai) * UnityEngine.Random.Range(0.8f, 1.3f);
    }

    public bool ThuTimHoacGiuViTriNup(Transform mucTieu, float tamBanToiDa, out Vector3 viTriNupKetQua)
    {
        viTriNupKetQua = viTriNupHienTai;
        if (!uuTienNupSauTuong || mucTieu == null)
        {
            coViTriNupHopLe = false;
            return false;
        }

        if (coViTriNupHopLe)
        {
            if (KiemTraViTriNupConHopLe(viTriNupHienTai, mucTieu, tamBanToiDa))
            {
                viTriNupKetQua = viTriNupHienTai;
                return true;
            }

            if (Time.time < thoiDiemCoTheDoiViTriNup && DiemNupKhongNamTrongVatCan(viTriNupHienTai))
            {
                viTriNupKetQua = viTriNupHienTai;
                return true;
            }

            coViTriNupHopLe = false;
        }

        if (Time.time < thoiDiemTimKiemNupTiepTheo)
        {
            return false;
        }

        int maskTuong = 1 << Mathf.Clamp(lopTuongVatCan, 0, 31);
        if (maskTuong == 1)
        {
            coViTriNupHopLe = false;
            return false;
        }

        thoiDiemTimKiemNupTiepTheo = Time.time + UnityEngine.Random.Range(0.45f, 0.9f);

        float diemTotNhat = float.MinValue;
        Vector3 ungVienTotNhat = Vector3.zero;
        bool timThay = false;

        int soHuong = Mathf.Max(4, soHuongQuetViTriNup);
        float banKinhMax = Mathf.Max(1.5f, banKinhTimViTriNup);
        float[] cacBanKinh = { banKinhMax * 0.55f, banKinhMax * 0.85f, banKinhMax };

        for (int b = 0; b < cacBanKinh.Length; b++)
        {
            float r = cacBanKinh[b];
            for (int i = 0; i < soHuong; i++)
            {
                float gocRad = (gocLechQuetRieng + (360f / soHuong) * i * chieuQuetUuTien) * Mathf.Deg2Rad;
                Vector3 huong = new Vector3(Mathf.Cos(gocRad), 0f, Mathf.Sin(gocRad));
                Vector3 diemUngVien = transform.position + huong * r;

                if (!ThuChuanHoaDiemNupTrenMatDat(diemUngVien, out Vector3 diemNupChuan))
                {
                    continue;
                }

                if (!DiemNupKhongNamTrongVatCan(diemNupChuan))
                {
                    continue;
                }

                Vector3 lechTuQuai = diemNupChuan - transform.position;
                lechTuQuai.y = 0f;
                float kcTuQuai = lechTuQuai.magnitude;
                if (kcTuQuai <= 0.25f) continue;

                if (BiChanTheoHuong(transform.position + Vector3.up * doCaoKiemTra, lechTuQuai / kcTuQuai, kcTuQuai, maskTuong))
                {
                    continue;
                }

                Vector3 diemNupCao = diemNupChuan + Vector3.up * doCaoKiemTraNup;
                Vector3 diemNguoiChoiCao = mucTieu.position + Vector3.up * doCaoKiemTraNup;
                Vector3 tuNguoiChoiDenNup = diemNupCao - diemNguoiChoiCao;
                float kcTuNguoiChoi = tuNguoiChoiDenNup.magnitude;
                if (kcTuNguoiChoi <= 0.5f) continue;

                bool duocTuongChe = Physics.Raycast(
                    diemNguoiChoiCao,
                    tuNguoiChoiDenNup / kcTuNguoiChoi,
                    kcTuNguoiChoi,
                    maskTuong,
                    QueryTriggerInteraction.Ignore
                );
                if (!duocTuongChe) continue;

                bool trongTamBan = kcTuNguoiChoi <= tamBanToiDa;
                float chenhLechTamBan = Mathf.Abs(kcTuNguoiChoi - tamBanToiDa * 0.75f);
                float diemDanhGia = (trongTamBan ? 100f : 15f) - kcTuQuai * 2.5f - chenhLechTamBan * 1.5f + UnityEngine.Random.Range(-4f, 4f);

                if (diemDanhGia > diemTotNhat)
                {
                    diemTotNhat = diemDanhGia;
                    ungVienTotNhat = diemNupChuan;
                    timThay = true;
                }
            }
        }

        if (timThay)
        {
            viTriNupHienTai = ungVienTotNhat;
            coViTriNupHopLe = true;
            thoiDiemCoTheDoiViTriNup = Time.time + Mathf.Max(0.2f, thoiGianChoDoiViTriNup) * UnityEngine.Random.Range(0.85f, 1.25f);
            viTriNupKetQua = viTriNupHienTai;
            return true;
        }

        coViTriNupHopLe = false;
        return false;
    }

    private bool LaColliderCuaChinhQuai(Collider col)
    {
        if (col == null) return false;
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
        int maskKhongTuong = ~(1 << Mathf.Clamp(lopTuongVatCan, 0, 31));

        if (Physics.Raycast(diemCao, Vector3.down, out RaycastHit hit, 6.0f, maskKhongTuong, QueryTriggerInteraction.Ignore))
        {
            if (Mathf.Abs(hit.point.y - transform.position.y) <= 2.5f)
            {
                diemTrenMatDat = new Vector3(diemGoc.x, hit.point.y, diemGoc.z);
                return true;
            }
            return false;
        }

        return false;
    }

    private bool DiemNupKhongNamTrongVatCan(Vector3 diemNup)
    {
        int maskTuong = 1 << Mathf.Clamp(lopTuongVatCan, 0, 31);
        if (maskTuong == 1) return true;

        float banKinh = Mathf.Max(0.25f, banKinhKiemTra * 1.15f);
        Vector3 tam = diemNup + Vector3.up * Mathf.Max(0.4f, doCaoKiemTra);
        return !Physics.CheckSphere(tam, banKinh, maskTuong, QueryTriggerInteraction.Ignore);
    }

    private bool KiemTraViTriNupConHopLe(Vector3 diemNup, Transform mucTieu, float tamBanToiDa)
    {
        if (mucTieu == null) return false;
        if (!DiemNupKhongNamTrongVatCan(diemNup)) return false;

        float kcNguoiChoi = Vector3.Distance(diemNup, mucTieu.position);
        if (kcNguoiChoi > tamBanToiDa * 1.1f) return false;

        int maskTuong = 1 << Mathf.Clamp(lopTuongVatCan, 0, 31);
        if (maskTuong == 1) return false;

        Vector3 lechTuQuai = diemNup - transform.position;
        lechTuQuai.y = 0f;
        float kcTuQuai = lechTuQuai.magnitude;
        if (kcTuQuai > 0.25f && BiChanTheoHuong(transform.position + Vector3.up * doCaoKiemTra, lechTuQuai / kcTuQuai, kcTuQuai, maskTuong))
        {
            return false;
        }

        Vector3 diemNupCao = diemNup + Vector3.up * doCaoKiemTraNup;
        Vector3 diemNguoiChoiCao = mucTieu.position + Vector3.up * doCaoKiemTraNup;
        Vector3 tuNguoiChoiDenNup = diemNupCao - diemNguoiChoiCao;
        float kc = tuNguoiChoiDenNup.magnitude;
        if (kc <= 0.1f) return false;

        return Physics.Raycast(
            diemNguoiChoiCao,
            tuNguoiChoiDenNup / kc,
            kc,
            maskTuong,
            QueryTriggerInteraction.Ignore
        );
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
        int maskTuong = 1 << Mathf.Clamp(lopTuongVatCan, 0, 31);
        Vector3 diemXuatPhat = transform.position + Vector3.up * doCaoKiemTra;

        if (!BiChanTheoHuong(diemXuatPhat, huongGoc, khoangCachKiemTraVatCan, maskTuong))
        {
            dangBiChanDuong = false;
            return huongGoc;
        }

        float g1 = gocQuetNeVatCan * chieuQuetUuTien;
        float g2 = -gocQuetNeVatCan * chieuQuetUuTien;
        float[] cacGocThu =
        {
            g1,
            g2,
            g1 * 2f,
            g2 * 2f,
            120f * chieuQuetUuTien,
            -120f * chieuQuetUuTien
        };

        for (int i = 0; i < cacGocThu.Length; i++)
        {
            Vector3 huongThu = Quaternion.AngleAxis(cacGocThu[i], Vector3.up) * huongGoc;
            huongThu.y = 0f;
            huongThu.Normalize();

            if (!BiChanTheoHuong(diemXuatPhat, huongThu, khoangCachKiemTraVatCan * 0.9f, maskTuong))
            {
                dangBiChanDuong = false;
                return huongThu;
            }
        }

        dangBiChanDuong = true;
        return Vector3.zero;
    }

    private bool BiChanTheoHuong(Vector3 diemXuatPhat, Vector3 huong, float khoangCach, int maskTuong)
    {
        return Physics.SphereCast(
            diemXuatPhat,
            Mathf.Max(0.05f, banKinhKiemTra),
            huong,
            out _,
            khoangCach,
            maskTuong,
            QueryTriggerInteraction.Ignore
        );
    }

    private void OnDrawGizmos()
    {
        if (!hienThiVungNeTuongTrongScene) return;

        Vector3 goc = transform.position + Vector3.up * doCaoKiemTra;
        Vector3 huong = huongDiHienTai.sqrMagnitude > 0.001f ? huongDiHienTai.normalized : transform.forward;
        float kc = Mathf.Max(0.2f, khoangCachKiemTraVatCan);

        Gizmos.color = dangBiChanDuong ? Color.red : new Color(0.2f, 0.9f, 1f, 0.9f);
        Gizmos.DrawLine(goc, goc + huong * kc);
        Gizmos.DrawWireSphere(goc + huong * kc, Mathf.Max(0.05f, banKinhKiemTra));

        Vector3 huongTrai = Quaternion.AngleAxis(-gocQuetNeVatCan, Vector3.up) * huong;
        Vector3 huongPhai = Quaternion.AngleAxis(gocQuetNeVatCan, Vector3.up) * huong;
        Gizmos.color = new Color(0.5f, 0.8f, 1f, 0.5f);
        Gizmos.DrawLine(goc, goc + huongTrai * (kc * 0.85f));
        Gizmos.DrawLine(goc, goc + huongPhai * (kc * 0.85f));

        if (kiemTraMatDatPhiaTruoc)
        {
            Vector3 huongNgang = huongDiHienTai.sqrMagnitude > 0.001f ? huongDiHienTai.normalized : transform.forward;
            huongNgang.y = 0f;
            if (huongNgang.sqrMagnitude <= 0.001f) huongNgang = Vector3.forward;
            huongNgang.Normalize();

            Vector3 diemTruoc = transform.position + huongNgang * Mathf.Max(0.1f, khoangCachDiemKiemTraMatDat);
            Vector3 tiaStart = Application.isPlaying && diemKiemTraMatDatCuoi != Vector3.zero
                ? diemKiemTraMatDatCuoi
                : new Vector3(diemTruoc.x, transform.position.y + Mathf.Max(0.1f, chieuCaoDiemKiemTraMatDat), diemTruoc.z);

            float doDaiTia = Mathf.Max(0.2f, khoangCachRaycastMatDat);
            Gizmos.color = trangThaiMatDatHienTai == TrangThaiMatDatPhiaTruoc.NguyHiemVuc
                ? Color.red
                : (trangThaiMatDatHienTai == TrangThaiMatDatPhiaTruoc.CoTheRoiTangThap ? Color.yellow : Color.green);
            Gizmos.DrawLine(tiaStart, tiaStart + Vector3.down * doDaiTia);
            Gizmos.DrawSphere(tiaStart, 0.12f);

            if (coDiemChamMatDat)
            {
                Gizmos.DrawSphere(diemChamMatDatCuoi, 0.14f);
            }
        }

        if (uuTienNupSauTuong && coViTriNupHopLe)
        {
            Gizmos.color = Color.blue;
            Gizmos.DrawWireSphere(viTriNupHienTai + Vector3.up * 0.35f, 0.4f);
        }
    }
}