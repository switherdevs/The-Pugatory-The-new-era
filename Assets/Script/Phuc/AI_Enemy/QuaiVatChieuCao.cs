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

    public enum LoaiXuongThap
    {
        KhongCanXuongThap,
        XuongThapHopLe,
        VucSauKhongAnToan,
        QuaDocHoacThieuKhoangTrong
    }

    [Header("1. Thong So Chieu Cao & Kich Thuoc Than")]
    [SerializeField] private bool tuDongLayTuCollider = true;
    [SerializeField] private float chieuCaoTongThe = 1.8f;
    [SerializeField] private float doCaoDiemDau = 1.75f;
    [SerializeField] private float doLechChanTheoY = 0f;
    [SerializeField] private float banKinhKiemTraThan = 0.45f;

    [Header("2. Thong So Kiem Tra Bac Them (Step Up)")]
    [SerializeField] private float chieuCaoBuocLenToiDa = 0.55f;
    [SerializeField] private float khoangCachKiemTraPhiaTruoc = 0.75f;
    [SerializeField] private float doSauMatBac = 0.45f;
    [SerializeField] private float doDocToiDa = 55f;
    [SerializeField] private float khoangCachKiemTraDatSauBac = 0.9f;

    [Header("3. Thong So Kiem Tra Xuong Cho Thap Hon (Step Down)")]
    [SerializeField] private float nguongXuongThapToiThieu = 0.15f;
    [SerializeField] private float chieuCaoXuongThapToiDa = 5.0f;
    [SerializeField] private float khoangCachKiemTraXuongThap = 0.7f;

    [Header("4. LayerMask & Diem Neo Tuy Chon")]
    [SerializeField] private LayerMask lopMatDat = ~0;
    [SerializeField] private LayerMask lopVatCan = 0;
    [SerializeField] private Transform neoDiemDau;
    [SerializeField] private Transform neoDiemChan;

    [Header("5. Gizmos Debug")]
    [SerializeField] private bool batDebugGizmos = true;

    private static readonly RaycastHit[] HitBuffer = new RaycastHit[12];

    private Collider[] cacColliderCuaQuai;

    private float banKinhThanCache = -1f;
    private float chieuCaoThanCache = -1f;
    private float minBoundsYCache;
    private float maxBoundsYCache;
    private bool coBoundsCache = false;
    private float thoiDiemCapNhatBounds = -1f;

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
    public float ChieuCaoXuongThapToiDa => chieuCaoXuongThapToiDa;
    public int MaskMatDat => lopMatDat.value != 0 ? lopMatDat.value : ~0;
    public int MaskVatCan => lopVatCan.value;

    public Vector3 FootPoint
    {
        get
        {
            if (neoDiemChan != null) return neoDiemChan.position;
            if (tuDongLayTuCollider && ThuLayBoundsTong())
            {
                return new Vector3(transform.position.x, minBoundsYCache, transform.position.z);
            }
            return new Vector3(transform.position.x, transform.position.y + doLechChanTheoY, transform.position.z);
        }
    }

    public Vector3 HeadPoint
    {
        get
        {
            if (neoDiemDau != null) return neoDiemDau.position;
            Vector3 foot = FootPoint;
            if (tuDongLayTuCollider && ThuLayBoundsTong())
            {
                float caoTuFoot = Mathf.Max(0.2f, maxBoundsYCache - foot.y);
                return new Vector3(transform.position.x, foot.y + caoTuFoot, transform.position.z);
            }
            return new Vector3(transform.position.x, foot.y + Mathf.Max(0.2f, doCaoDiemDau), transform.position.z);
        }
    }

    private void Awake()
    {
        cacColliderCuaQuai = GetComponentsInChildren<Collider>(true);
        ThuLayBoundsTong();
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
        nguongXuongThapToiThieu = Mathf.Clamp(nguongXuongThapToiThieu, 0.05f, 2.0f);
        chieuCaoXuongThapToiDa = Mathf.Max(nguongXuongThapToiThieu + 0.1f, chieuCaoXuongThapToiDa);
        khoangCachKiemTraXuongThap = Mathf.Max(0.2f, khoangCachKiemTraXuongThap);
        thoiDiemCapNhatBounds = -1f;
    }

    private bool ThuLayBoundsTong()
    {
        if (Application.isPlaying && coBoundsCache && Time.time - thoiDiemCapNhatBounds < 0.25f)
        {
            return true;
        }

        if (cacColliderCuaQuai == null || cacColliderCuaQuai.Length == 0)
        {
            cacColliderCuaQuai = GetComponentsInChildren<Collider>(true);
        }

        bool co = false;
        float minY = float.MaxValue;
        float maxY = float.MinValue;
        float maxExt = 0f;
        float maxH = 0f;

        for (int i = 0; i < cacColliderCuaQuai.Length; i++)
        {
            Collider c = cacColliderCuaQuai[i];
            if (c == null || !c.enabled || c.isTrigger) continue;

            Bounds b = c.bounds;
            if (!co)
            {
                minY = b.min.y;
                maxY = b.max.y;
                maxExt = Mathf.Max(b.extents.x, b.extents.z);
                maxH = b.size.y;
                co = true;
            }
            else
            {
                if (b.min.y < minY) minY = b.min.y;
                if (b.max.y > maxY) maxY = b.max.y;
                float rCol = Mathf.Max(b.extents.x, b.extents.z);
                if (rCol > maxExt) maxExt = rCol;
                if (b.size.y > maxH) maxH = b.size.y;
            }
        }

        coBoundsCache = co;
        thoiDiemCapNhatBounds = Time.time;

        if (!co)
        {
            banKinhThanCache = Mathf.Max(0.12f, banKinhKiemTraThan);
            chieuCaoThanCache = Mathf.Max(0.25f, chieuCaoTongThe);
            return false;
        }

        minBoundsYCache = minY;
        maxBoundsYCache = maxY;
        banKinhThanCache = Mathf.Max(0.12f, maxExt > 0.05f ? Mathf.Max(banKinhKiemTraThan, maxExt) : banKinhKiemTraThan);
        chieuCaoThanCache = Mathf.Max(0.25f, maxH > 0.2f ? Mathf.Max(chieuCaoTongThe, maxH) : chieuCaoTongThe);
        return true;
    }

    public float LayBanKinhThanThucTe()
    {
        if (tuDongLayTuCollider) ThuLayBoundsTong();
        return banKinhThanCache > 0f ? banKinhThanCache : Mathf.Max(0.12f, banKinhKiemTraThan);
    }

    public float LayChieuCaoThanThucTe()
    {
        if (tuDongLayTuCollider) ThuLayBoundsTong();
        return chieuCaoThanCache > 0f ? chieuCaoThanCache : Mathf.Max(0.25f, chieuCaoTongThe);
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

    private bool ThuTimMatBacTaiDiem(Vector3 diemKiemTra, float mocChanY, float caoKiemTraBac, float maxStep, int maskKiemTraBac, out float yMatBac, out Vector3 normalMatBac)
    {
        yMatBac = float.MinValue;
        normalMatBac = Vector3.up;
        bool timThay = false;

        int soHit = Physics.RaycastNonAlloc(
            new Vector3(diemKiemTra.x, mocChanY + caoKiemTraBac, diemKiemTra.z),
            Vector3.down,
            HitBuffer,
            caoKiemTraBac + 0.25f,
            maskKiemTraBac,
            QueryTriggerInteraction.Ignore
        );

        for (int i = 0; i < soHit; i++)
        {
            RaycastHit h = HitBuffer[i];
            if (h.collider == null || LaColliderCuaChinhQuai(h.collider)) continue;
            float deltaY = h.point.y - mocChanY;
            if (deltaY > 0.015f && deltaY <= maxStep + 0.03f)
            {
                if (h.point.y > yMatBac)
                {
                    yMatBac = h.point.y;
                    normalMatBac = h.normal;
                    timThay = true;
                }
            }
        }

        return timThay;
    }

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
        float distGan = Mathf.Clamp(banKinhThan + 0.22f, 0.25f, distCheck);

        diemFootGanNhat = foot;
        diemHeadGanNhat = head;
        diemStepCheckGanNhat = foot + dir * distCheck;
        diemStepTopGanNhat = diemStepCheckGanNhat;
        diemMatDatSauBacGanNhat = diemStepTopGanNhat;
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

        Vector3 trucNgang = Vector3.Cross(Vector3.up, dir).normalized;
        float offsetNgang = Mathf.Max(0.12f, banKinhThan * 0.55f);

        Vector3[] cacDiemKiemTra =
        {
            foot + dir * distGan,
            foot + dir * distGan - trucNgang * offsetNgang,
            foot + dir * distGan + trucNgang * offsetNgang,
            foot + dir * distCheck,
            foot + dir * distCheck - trucNgang * offsetNgang,
            foot + dir * distCheck + trucNgang * offsetNgang
        };

        bool timThayMatBac = false;
        float yMatBacTotNhat = float.MinValue;
        Vector3 normalMatBacTotNhat = Vector3.up;
        Vector3 diemDiemBacTotNhat = diemStepCheckGanNhat;

        for (int i = 0; i < cacDiemKiemTra.Length; i++)
        {
            if (ThuTimMatBacTaiDiem(cacDiemKiemTra[i], foot.y, caoKiemTraBac, maxStep, maskKiemTraBac, out float yBac, out Vector3 nBac))
            {
                if (!timThayMatBac || yBac > yMatBacTotNhat)
                {
                    timThayMatBac = true;
                    yMatBacTotNhat = yBac;
                    normalMatBacTotNhat = nBac;
                    diemDiemBacTotNhat = cacDiemKiemTra[i];
                }
            }
        }

        if (!timThayMatBac)
        {
            loaiKetQua = coChanNgang ? LoaiBacThem.TuongCaoKhongBuocDuoc : LoaiBacThem.KhongCoBac;
            trangThaiBacGanNhat = loaiKetQua;
            return false;
        }

        float doCaoBac = yMatBacTotNhat - foot.y;
        diemStepTopGanNhat = new Vector3(diemDiemBacTotNhat.x, yMatBacTotNhat, diemDiemBacTotNhat.z);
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

            float yDauSauBuoc = yMatBacTotNhat + chieuCaoThan;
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

        loaiKetQua = LoaiBacThem.BacThemHopLe;
        trangThaiBacGanNhat = loaiKetQua;
        return true;
    }

    public bool KiemTraCoTheXuongChoThapHon(Vector3 huongNgang, out Vector3 diemMatDatThap, out LoaiXuongThap loaiKetQua)
    {
        Vector3 dir = new Vector3(huongNgang.x, 0f, huongNgang.z);
        if (dir.sqrMagnitude <= 0.0001f)
        {
            dir = transform.forward;
            dir.y = 0f;
            if (dir.sqrMagnitude <= 0.0001f) dir = Vector3.forward;
        }
        dir.Normalize();

        Vector3 foot = FootPoint;
        float distCheck = Mathf.Max(0.25f, khoangCachKiemTraXuongThap);
        float minDrop = Mathf.Max(0.05f, nguongXuongThapToiThieu);
        float maxDrop = Mathf.Max(minDrop + 0.1f, chieuCaoXuongThapToiDa);

        Vector3 diemKiemTra = new Vector3(foot.x, foot.y + 0.25f, foot.z) + dir * distCheck;
        diemMatDatThap = foot;

        int soHit = Physics.RaycastNonAlloc(
            diemKiemTra,
            Vector3.down,
            HitBuffer,
            maxDrop + 0.5f,
            MaskMatDat,
            QueryTriggerInteraction.Ignore
        );

        bool coHit = false;
        float yDatTotNhat = float.MinValue;
        Vector3 normalTotNhat = Vector3.up;
        Vector3 pointTotNhat = diemKiemTra;

        for (int i = 0; i < soHit; i++)
        {
            RaycastHit h = HitBuffer[i];
            if (h.collider == null || h.collider.isTrigger || LaColliderCuaChinhQuai(h.collider)) continue;
            if (h.point.y <= foot.y - minDrop && h.point.y > yDatTotNhat)
            {
                yDatTotNhat = h.point.y;
                normalTotNhat = h.normal;
                pointTotNhat = h.point;
                coHit = true;
            }
        }

        if (!coHit)
        {
            loaiKetQua = LoaiXuongThap.VucSauKhongAnToan;
            return false;
        }

        float doSauXuong = foot.y - yDatTotNhat;
        if (doSauXuong > maxDrop)
        {
            loaiKetQua = LoaiXuongThap.VucSauKhongAnToan;
            return false;
        }

        if (Vector3.Angle(normalTotNhat, Vector3.up) > doDocToiDa)
        {
            loaiKetQua = LoaiXuongThap.QuaDocHoacThieuKhoangTrong;
            return false;
        }

        float banKinhThan = LayBanKinhThanThucTe();
        if (MaskVatCan != 0 && Physics.CheckCapsule(
            new Vector3(pointTotNhat.x, pointTotNhat.y + banKinhThan * 0.5f, pointTotNhat.z),
            new Vector3(pointTotNhat.x, pointTotNhat.y + Mathf.Max(banKinhThan * 0.6f, LayChieuCaoThanThucTe()), pointTotNhat.z),
            banKinhThan * 0.85f,
            MaskVatCan,
            QueryTriggerInteraction.Ignore))
        {
            loaiKetQua = LoaiXuongThap.QuaDocHoacThieuKhoangTrong;
            return false;
        }

        diemMatDatThap = pointTotNhat;
        loaiKetQua = LoaiXuongThap.XuongThapHopLe;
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

        if (trangThaiBacGanNhat == LoaiBacThem.BacThemHopLe) Gizmos.color = Color.green;
        else if (trangThaiBacGanNhat == LoaiBacThem.TuongCaoKhongBuocDuoc || trangThaiBacGanNhat == LoaiBacThem.QuaDoc) Gizmos.color = new Color(1f, 0.25f, 0.25f);
        else Gizmos.color = new Color(1f, 0.65f, 0f);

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