using UnityEngine;

public class QuaiVatChieuCao : MonoBehaviour
{
    public enum LoaiBacThem
    {
        KhongCoBac,
        BacThemHopLe,
        TuongCaoKhongBuocDuoc,
        QuaDoc,
        VucHoacThieuKhoangTrong
    }

    [Header("1. Thong So Chieu Cao & Kich Thuoc Than")]
    [Tooltip("Tu dong tinh chieu cao va diem chan/dau tu Collider (neu tat se dung gia tri thu cong).")]
    [SerializeField] private bool tuDongLayTuCollider = true;

    [Tooltip("Chieu cao tong the cua quai vat (met).")]
    [SerializeField] private float chieuCaoTongThe = 1.8f;

    [Tooltip("Do cao diem dau (Head Point) tinh tu mat dat/chan quai (met).")]
    [SerializeField] private float doCaoDiemDau = 1.75f;

    [Tooltip("Do lech diem chan (Foot Point) theo truc Y so voi transform.position (met).")]
    [SerializeField] private float doLechChanTheoY = 0f;

    [Tooltip("Ban kinh kiem tra than quai (met).")]
    [SerializeField] private float banKinhKiemTraThan = 0.45f;

    [Header("2. Thong So Kiem Tra Bac Them (Step Up)")]
    [Tooltip("Chieu cao bac them toi da ma quai co the buoc len muot ma (met).")]
    [SerializeField] private float chieuCaoBuocLenToiDa = 0.45f;

    [Tooltip("Khoang cach kiem tra phia truoc chan quai (met).")]
    [SerializeField] private float khoangCachKiemTraPhiaTruoc = 0.65f;

    [Tooltip("Do sau mat tren bac them (Step Top) can kiem tra de dat chan (met).")]
    [SerializeField] private float doSauMatBac = 0.55f;

    [Tooltip("Do doc toi da cho phep cua mat dat / mat bac (do).")]
    [SerializeField] private float doDocToiDa = 50f;

    [Tooltip("Khoang cach kiem tra mat dat phia sau bac (met).")]
    [SerializeField] private float khoangCachKiemTraDatSauBac = 0.8f;

    [Header("3. LayerMask & Diem Neo Tuy Chon")]
    [Tooltip("LayerMask mat dat / mat bac hop le.")]
    [SerializeField] private LayerMask lopMatDat = ~0;

    [Tooltip("LayerMask tuong / vat can cao khong the buoc qua.")]
    [SerializeField] private LayerMask lopVatCan = 0;

    [Tooltip("Transform tuy chon cho Head Point (de trong se tinh tu Collider hoac doCaoDiemDau).")]
    [SerializeField] private Transform neoDiemDau;

    [Tooltip("Transform tuy chon cho Foot Point (de trong se tinh tu Collider hoac doLechChanTheoY).")]
    [SerializeField] private Transform neoDiemChan;

    [Header("4. Gizmos Debug")]
    [SerializeField] private bool batDebugGizmos = true;

    private static readonly RaycastHit[] HitBuffer = new RaycastHit[12];
    private static readonly Collider[] OverlapBuffer = new Collider[12];

    private Collider[] cacColliderCuaQuai;
    private Rigidbody khoiVatLy;

    // Cache trang thai kiem tra gan nhat (dung cho Gizmos, khong goi Physics trong OnDrawGizmos)
    private LoaiBacThem trangThaiBacGanNhat = LoaiBacThem.KhongCoBac;
    private Vector3 diemFootGanNhat;
    private Vector3 diemHeadGanNhat;
    private Vector3 diemStepCheckGanNhat;
    private Vector3 diemStepTopGanNhat;
    private Vector3 diemMatDatSauBacGanNhat;
    private Vector3 huongKiemTraGanNhat = Vector3.forward;
    private bool coMatDatSauBacGanNhat;

    public float BanKinhThan => LayBanKinhThanThucTe();
    public float ChieuCaoThan => LayChieuCaoThanThucTe();
    public float ChieuCaoBuocLenToiDa => chieuCaoBuocLenToiDa;
    public int MaskMatDat => lopMatDat.value != 0 ? lopMatDat.value : ~0;
    public int MaskVatCan => lopVatCan.value;
    public Rigidbody KhoiVatLy => khoiVatLy;

    public Vector3 FootPoint
    {
        get
        {
            if (neoDiemChan != null)
            {
                return neoDiemChan.position;
            }

            if (tuDongLayTuCollider && ThuLayBoundsTong(out Bounds b))
            {
                return new Vector3(transform.position.x, b.min.y, transform.position.z);
            }

            return new Vector3(transform.position.x, transform.position.y + doLechChanTheoY, transform.position.z);
        }
    }

    public Vector3 HeadPoint
    {
        get
        {
            if (neoDiemDau != null)
            {
                return neoDiemDau.position;
            }

            Vector3 foot = FootPoint;
            if (tuDongLayTuCollider && ThuLayBoundsTong(out Bounds b))
            {
                float caoTuFoot = Mathf.Max(0.2f, b.max.y - foot.y);
                return new Vector3(transform.position.x, foot.y + caoTuFoot, transform.position.z);
            }

            return new Vector3(transform.position.x, foot.y + Mathf.Max(0.2f, doCaoDiemDau), transform.position.z);
        }
    }

    private void Awake()
    {
        khoiVatLy = GetComponent<Rigidbody>();
        cacColliderCuaQuai = GetComponentsInChildren<Collider>(true);
        diemFootGanNhat = FootPoint;
        diemHeadGanNhat = HeadPoint;
        diemStepCheckGanNhat = diemFootGanNhat + transform.forward * khoangCachKiemTraPhiaTruoc;
        diemStepTopGanNhat = diemStepCheckGanNhat;
        diemMatDatSauBacGanNhat = diemStepTopGanNhat;
    }

    private void OnValidate()
    {
        chieuCaoTongThe = Mathf.Max(0.2f, chieuCaoTongThe);
        doCaoDiemDau = Mathf.Max(0.2f, doCaoDiemDau);
        banKinhKiemTraThan = Mathf.Max(0.1f, banKinhKiemTraThan);
        chieuCaoBuocLenToiDa = Mathf.Clamp(chieuCaoBuocLenToiDa, 0.05f, 2.5f);
        khoangCachKiemTraPhiaTruoc = Mathf.Max(0.15f, khoangCachKiemTraPhiaTruoc);
        doSauMatBac = Mathf.Max(0.15f, doSauMatBac);
        doDocToiDa = Mathf.Clamp(doDocToiDa, 5f, 85f);
        khoangCachKiemTraDatSauBac = Mathf.Max(0.2f, khoangCachKiemTraDatSauBac);
    }

    private bool ThuLayBoundsTong(out Bounds boundsTong)
    {
        boundsTong = default;
        if (cacColliderCuaQuai == null || cacColliderCuaQuai.Length == 0)
        {
            cacColliderCuaQuai = GetComponentsInChildren<Collider>(true);
        }

        bool co = false;
        for (int i = 0; i < cacColliderCuaQuai.Length; i++)
        {
            Collider c = cacColliderCuaQuai[i];
            if (c == null || !c.enabled || c.isTrigger) continue;

            if (!co)
            {
                boundsTong = c.bounds;
                co = true;
            }
            else
            {
                boundsTong.Encapsulate(c.bounds);
            }
        }
        return co;
    }

    public float LayBanKinhThanThucTe()
    {
        float r = banKinhKiemTraThan;
        if (tuDongLayTuCollider && ThuLayBoundsTong(out Bounds b))
        {
            float rBounds = Mathf.Max(b.extents.x, b.extents.z);
            if (rBounds > 0.05f)
            {
                r = Mathf.Max(r, rBounds);
            }
        }
        return Mathf.Max(0.12f, r);
    }

    public float LayChieuCaoThanThucTe()
    {
        float h = chieuCaoTongThe;
        if (tuDongLayTuCollider && ThuLayBoundsTong(out Bounds b))
        {
            float bHeight = b.size.y;
            if (bHeight > 0.2f)
            {
                h = Mathf.Max(h, bHeight);
            }
        }
        return Mathf.Max(0.25f, h);
    }

    public bool LaColliderCuaChinhQuai(Collider col)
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

    /// <summary>
    /// Kiem tra xem quai co the buoc len bac them theo huong ngang cho truoc hay khong.
    /// Tra ve true chi khi moi dieu kien (do cao <= maxStep, mat bac duong, khoang trong than/dau, dat sau bac) hop le.
    /// </summary>
    public bool KiemTraCoTheBuocLenBacThem(Vector3 huongNgang, out Vector3 diemMatBacHopLe, out LoaiBacThem loaiKetQua)
    {
        Vector3 dir = new Vector3(huongNgang.x, 0f, huongNgang.z);
        if (dir.sqrMagnitude <= 0.0001f)
        {
            dir = transform.forward;
            dir.y = 0f;
            if (dir.sqrMagnitude <= 0.0001f) dir = Vector3.forward;
        }
        dir.Normalize();

        huongKiemTraGanNhat = dir;
        Vector3 foot = FootPoint;
        Vector3 head = HeadPoint;
        float chieuCaoThan = Mathf.Max(0.3f, head.y - foot.y);
        float banKinhThan = LayBanKinhThanThucTe();
        float maxStep = Mathf.Max(0.05f, chieuCaoBuocLenToiDa);
        float distCheck = Mathf.Max(0.2f, khoangCachKiemTraPhiaTruoc);

        diemFootGanNhat = foot;
        diemHeadGanNhat = head;
        diemStepCheckGanNhat = foot + dir * distCheck;
        diemStepTopGanNhat = diemStepCheckGanNhat;
        diemMatDatSauBacGanNhat = diemStepCheckGanNhat;
        coMatDatSauBacGanNhat = false;
        diemMatBacHopLe = foot;

        int maskKiemTraBac = MaskMatDat | MaskVatCan;
        float caoKiemTraBac = maxStep + 0.15f;

        bool coChanNgang = false;
        if (MaskVatCan != 0)
        {
            coChanNgang = Physics.CapsuleCast(
                new Vector3(foot.x, foot.y + 0.05f, foot.z),
                new Vector3(foot.x, foot.y + maxStep, foot.z),
                banKinhThan * 0.85f,
                dir,
                out _,
                distCheck,
                MaskVatCan,
                QueryTriggerInteraction.Ignore
            );
        }

        int soHitBac = Physics.RaycastNonAlloc(
            new Vector3(diemStepCheckGanNhat.x, foot.y + caoKiemTraBac, diemStepCheckGanNhat.z),
            Vector3.down,
            HitBuffer,
            caoKiemTraBac + 0.25f,
            maskKiemTraBac,
            QueryTriggerInteraction.Ignore
        );

        bool timThayMatBac = false;
        float yMatBacTotNhat = float.MinValue;
        Vector3 normalMatBacTotNhat = Vector3.up;

        for (int i = 0; i < soHitBac; i++)
        {
            RaycastHit h = HitBuffer[i];
            if (h.collider == null || LaColliderCuaChinhQuai(h.collider)) continue;
            float deltaY = h.point.y - foot.y;
            if (deltaY > 0.03f && deltaY <= maxStep + 0.02f)
            {
                if (h.point.y > yMatBacTotNhat)
                {
                    yMatBacTotNhat = h.point.y;
                    normalMatBacTotNhat = h.normal;
                    timThayMatBac = true;
                }
            }
        }

        if (!timThayMatBac)
        {
            if (coChanNgang)
            {
                loaiKetQua = LoaiBacThem.TuongCaoKhongBuocDuoc;
                trangThaiBacGanNhat = loaiKetQua;
                return false;
            }

            loaiKetQua = LoaiBacThem.KhongCoBac;
            trangThaiBacGanNhat = loaiKetQua;
            return false;
        }

        float doCaoBac = yMatBacTotNhat - foot.y;
        diemStepTopGanNhat = new Vector3(diemStepCheckGanNhat.x, yMatBacTotNhat, diemStepCheckGanNhat.z);
        diemMatBacHopLe = diemStepTopGanNhat;

        if (doCaoBac > maxStep)
        {
            loaiKetQua = LoaiBacThem.TuongCaoKhongBuocDuoc;
            trangThaiBacGanNhat = loaiKetQua;
            return false;
        }

        if (Vector3.Angle(normalMatBacTotNhat, Vector3.up) > doDocToiDa)
        {
            loaiKetQua = LoaiBacThem.QuaDoc;
            trangThaiBacGanNhat = loaiKetQua;
            return false;
        }

        Vector3 diemTrenBac = diemStepTopGanNhat + dir * Mathf.Max(0.2f, doSauMatBac * 0.5f);
        if (MaskVatCan != 0)
        {
            if (Physics.CheckSphere(diemStepTopGanNhat + Vector3.up * (banKinhThan * 0.9f), banKinhThan * 0.85f, MaskVatCan, QueryTriggerInteraction.Ignore) ||
                Physics.CheckSphere(diemTrenBac + Vector3.up * (banKinhThan * 0.9f), banKinhThan * 0.85f, MaskVatCan, QueryTriggerInteraction.Ignore))
            {
                loaiKetQua = LoaiBacThem.VucHoacThieuKhoangTrong;
                trangThaiBacGanNhat = loaiKetQua;
                return false;
            }
        }

        float yDauSauBuoc = yMatBacTotNhat + chieuCaoThan;
        if (MaskVatCan != 0)
        {
            if (Physics.CheckCapsule(
                new Vector3(diemStepTopGanNhat.x, yMatBacTotNhat + banKinhThan * 0.5f, diemStepTopGanNhat.z),
                new Vector3(diemStepTopGanNhat.x, Mathf.Max(yMatBacTotNhat + banKinhThan * 0.6f, yDauSauBuoc), diemStepTopGanNhat.z),
                banKinhThan * 0.85f,
                MaskVatCan,
                QueryTriggerInteraction.Ignore))
            {
                loaiKetQua = LoaiBacThem.VucHoacThieuKhoangTrong;
                trangThaiBacGanNhat = loaiKetQua;
                return false;
            }
        }

        Vector3 diemSauBac = diemStepTopGanNhat + dir * Mathf.Max(0.25f, doSauMatBac);
        int soHitSau = Physics.RaycastNonAlloc(
            new Vector3(diemSauBac.x, yMatBacTotNhat + 0.6f, diemSauBac.z),
            Vector3.down,
            HitBuffer,
            0.6f + Mathf.Max(0.3f, khoangCachKiemTraDatSauBac),
            MaskMatDat,
            QueryTriggerInteraction.Ignore
        );

        bool coDatSau = false;
        for (int i = 0; i < soHitSau; i++)
        {
            RaycastHit h = HitBuffer[i];
            if (h.collider == null || LaColliderCuaChinhQuai(h.collider)) continue;
            if (Vector3.Angle(h.normal, Vector3.up) <= doDocToiDa)
            {
                coDatSau = true;
                diemMatDatSauBacGanNhat = h.point;
                coMatDatSauBacGanNhat = true;
                break;
            }
        }

        if (!coDatSau)
        {
            loaiKetQua = LoaiBacThem.VucHoacThieuKhoangTrong;
            trangThaiBacGanNhat = loaiKetQua;
            return false;
        }

        if (MaskVatCan != 0)
        {
            Physics.OverlapSphereNonAlloc(diemStepTopGanNhat + Vector3.up * 0.25f, banKinhThan * 0.5f, OverlapBuffer, MaskVatCan, QueryTriggerInteraction.Ignore);
        }

        loaiKetQua = LoaiBacThem.BacThemHopLe;
        trangThaiBacGanNhat = loaiKetQua;
        return true;
    }

    private void OnDrawGizmos()
    {
        if (!batDebugGizmos) return;

        Vector3 foot = Application.isPlaying ? diemFootGanNhat : FootPoint;
        Vector3 head = Application.isPlaying ? diemHeadGanNhat : HeadPoint;
        Vector3 dir = Application.isPlaying && huongKiemTraGanNhat.sqrMagnitude > 0.001f
            ? huongKiemTraGanNhat
            : new Vector3(transform.forward.x, 0f, transform.forward.z).normalized;
        if (dir.sqrMagnitude <= 0.001f) dir = Vector3.forward;

        float rThan = LayBanKinhThanThucTe();
        float maxStep = Mathf.Max(0.05f, chieuCaoBuocLenToiDa);
        float distCheck = Mathf.Max(0.2f, khoangCachKiemTraPhiaTruoc);

        Vector3 stepCheck = Application.isPlaying ? diemStepCheckGanNhat : (foot + dir * distCheck);
        Vector3 stepTop = Application.isPlaying ? diemStepTopGanNhat : new Vector3(stepCheck.x, foot.y + maxStep, stepCheck.z);

        Gizmos.color = Color.cyan;
        Gizmos.DrawSphere(foot, 0.09f);

        Gizmos.color = Color.red;
        Gizmos.DrawSphere(head, 0.1f);
        Gizmos.DrawLine(foot, head);

        Gizmos.color = new Color(1f, 1f, 1f, 0.35f);
        Gizmos.DrawWireSphere(foot + Vector3.up * rThan, rThan);
        Gizmos.DrawWireSphere(head - Vector3.up * rThan, rThan);

        Gizmos.color = Color.white;
        Gizmos.DrawLine(foot, stepCheck);
        Gizmos.DrawLine(foot + Vector3.up * maxStep, new Vector3(stepCheck.x, foot.y + maxStep, stepCheck.z));

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(stepCheck, 0.09f);

        if (trangThaiBacGanNhat == LoaiBacThem.BacThemHopLe)
        {
            Gizmos.color = Color.green;
        }
        else if (trangThaiBacGanNhat == LoaiBacThem.TuongCaoKhongBuocDuoc || trangThaiBacGanNhat == LoaiBacThem.QuaDoc)
        {
            Gizmos.color = new Color(1f, 0.25f, 0.25f);
        }
        else
        {
            Gizmos.color = new Color(1f, 0.65f, 0f);
        }

        Gizmos.DrawSphere(stepTop, 0.1f);
        Gizmos.DrawLine(stepCheck, stepTop);

        if (coMatDatSauBacGanNhat)
        {
            Gizmos.color = new Color(0.2f, 0.9f, 0.4f);
            Gizmos.DrawWireSphere(diemMatDatSauBacGanNhat, 0.09f);
            Gizmos.DrawLine(stepTop, diemMatDatSauBacGanNhat);
        }
    }
}