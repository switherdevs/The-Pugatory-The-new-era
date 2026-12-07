using UnityEngine;
using UnityEngine.AI;

public sealed class TagDropdownAttribute : PropertyAttribute
{
}

[RequireComponent(typeof(NavMeshAgent))]
public class QuaiVatTimDuong : MonoBehaviour
{
    public enum TrangThaiMatDatPhiaTruoc
    {
        CoMatDat,
        CoTheRoiTangThap,
        NguyHiemVuc
    }

    public enum CheDoHienThiGizmosDuongDi
    {
        TatCaQuai,
        ChiQuaiDuocChon,
        TatHet
    }

    [Header("1. NavMeshAgent & Vat Can")]
    [SerializeField] private NavMeshAgent agent;
    [SerializeField] private float banKinhLayMauNavMesh = 1.5f;
    [TagDropdown]
    [SerializeField] private string tagTuongVatCan = "Wall";
    [SerializeField] private LayerMask lopVatCanTruocMat = 0;
    [SerializeField] private float khoangCachKiemTraVatCanTruocMat = 0.9f;
    [SerializeField] private float khoangCachGiuKhoangCachTuong = 1.15f;
    [SerializeField] private float doCaoKiemTra = 0.8f;
    [SerializeField] private float nguongToiDich = 0.6f;

    [Header("2. Ne Quai Khac & Chong Ket Tuong")]
    [SerializeField] private float banKinhNeQuaiKhac = 1.65f;
    [SerializeField] private float lucNeQuaiKhac = 1.35f;
    [SerializeField] private float tanSuatCapNhatDich = 0.12f;
    [SerializeField] private float nguongDichChuyenTinhLai = 1.2f;
    [SerializeField] private float thoiGianKetDeDoiHuong = 0.75f;
    [SerializeField] private float nguongQuangDuongToiThieuKhongKet = 0.14f;

    [Header("3. Tim Vi Tri Ban (Cho Quai Tam Xa)")]
    [SerializeField] private bool uuTienNupSauTuong = true;
    [SerializeField] private float banKinhTimViTriNup = 7.5f;
    [SerializeField] private int soHuongQuetViTriNup = 16;
    [SerializeField] private float thoiGianChoDoiViTriNup = 2.0f;

    [Header("4. Do Vuc & Xuong Cho Thap Hon")]
    [SerializeField] private bool batDoVucPhiaTruoc = true;
    [SerializeField] private bool choPhepXuongChoThapHon = true;
    [SerializeField] private LayerMask lopMatDatVuc = ~0;
    [SerializeField] private float khoangCachDoPhiaTruoc = 0.75f;
    [SerializeField] private float doSauVucToiDa = 50f;
    [SerializeField] private float nguongChenhCaoTangThap = 1.6f;

    [Header("5. Hien Thi Duong Di & Tham Chieu")]
    [SerializeField] private bool batDebugDuongDi = true;
    [SerializeField] private bool hienThiDuongDiBangLineRenderer = true;
    [SerializeField] private float doRongDuongLine = 0.08f;
    [SerializeField] private float doCaoVeDuong = 0.35f;
    [SerializeField] private CheDoHienThiGizmosDuongDi cheDoHienThiGizmos = CheDoHienThiGizmosDuongDi.TatCaQuai;
    [SerializeField] private HealthSystem heThongMauCuaQuai;
    [SerializeField] private QuaiVatChieuCao boChieuCao;

    private static readonly RaycastHit[] RaycastTuongBuffer = new RaycastHit[16];
    private static readonly RaycastHit[] RaycastVucBuffer = new RaycastHit[16];
    private static readonly RaycastHit[] RaycastBanTrungBuffer = new RaycastHit[16];
    private static readonly RaycastHit[] SphereCastVatCanBuffer = new RaycastHit[12];
    private static readonly Collider[] OverlapQuaiBuffer = new Collider[20];
    private static readonly Vector3[] CornerLineBuffer = new Vector3[32];

    private Collider[] cacColliderCuaQuai;
    private LineRenderer lineDuongDi;
    private Vector3 dichDaDat = Vector3.zero;
    private bool coDichDaDat = false;
    private float thoiDiemCapNhatTiepTheo = 0f;

    private Vector3 viTriNupHienTai = Vector3.zero;
    private bool coViTriNupHopLe = false;
    private float thoiDiemCoTheDoiViTriNup = 0f;
    private float thoiDiemTimKiemNupTiepTheo = 0f;
    private float gocLechQuetRieng = 0f;
    private int chieuQuetUuTien = 1;

    private TrangThaiMatDatPhiaTruoc trangThaiMatDatHienTai = TrangThaiMatDatPhiaTruoc.CoMatDat;
    private Vector3 diemDoVucGanNhat = Vector3.zero;
    private Vector3 diemHitDatVucGanNhat = Vector3.zero;
    private bool coHitDatVucGanNhat = false;

    private Vector3 mocViTriTheoDoiKet;
    private float thoiDiemBatDauTheoDoiKet;
    private bool dangTheoDoiKet;
    private bool dangBiKetHienTai;
    private int chieuVongTuongHienTai = 1;
    private Vector3 huongTranhOnDinh = Vector3.zero;
    private float thoiDiemHetHanHuongTranh = 0f;

    public NavMeshAgent Agent => agent;
    public bool DangBiKetHienTai => dangBiKetHienTai;

    public bool CoDuongDiNavMeshHopLe =>
        agent != null &&
        agent.enabled &&
        agent.isOnNavMesh &&
        !agent.pathPending &&
        agent.hasPath &&
        agent.pathStatus != NavMeshPathStatus.PathInvalid;

    public Vector3 HuongDiHienTai
    {
        get
        {
            if (agent == null || !agent.enabled || !agent.isOnNavMesh) return Vector3.zero;
            if (agent.pathStatus == NavMeshPathStatus.PathInvalid) return Vector3.zero;

            if (agent.hasPath && !agent.pathPending)
            {
                Vector3[] corners = agent.path.corners;
                if (corners != null && corners.Length > 1)
                {
                    int nutMucTieu = 1;
                    for (int i = 1; i < corners.Length; i++)
                    {
                        Vector3 lechNut = corners[i] - transform.position;
                        lechNut.y = 0f;
                        if (lechNut.sqrMagnitude > 0.16f)
                        {
                            nutMucTieu = i;
                            break;
                        }
                    }

                    Vector3 huongNut = corners[nutMucTieu] - transform.position;
                    huongNut.y = 0f;
                    if (huongNut.sqrMagnitude > 0.001f) return huongNut.normalized;
                }
            }

            Vector3 toSteering = agent.steeringTarget - transform.position;
            toSteering.y = 0f;
            if (toSteering.sqrMagnitude > 0.001f) return toSteering.normalized;

            Vector3 v = agent.desiredVelocity;
            v.y = 0f;
            return v.sqrMagnitude > 0.001f ? v.normalized : Vector3.zero;
        }
    }

    public bool DuongDiBiChanHoacKhongHopLe
    {
        get
        {
            if (agent == null || !agent.enabled || !agent.isOnNavMesh) return true;
            if (agent.pathStatus == NavMeshPathStatus.PathInvalid) return true;
            if (agent.pathPending) return false;
            if (dangBiKetHienTai) return true;
            return agent.pathStatus == NavMeshPathStatus.PathPartial && agent.remainingDistance <= Mathf.Max(0.65f, nguongToiDich * 1.25f);
        }
    }

    public TrangThaiMatDatPhiaTruoc TrangThaiMatDatHienTai => trangThaiMatDatHienTai;

    private void DamBaoAgent()
    {
        if (agent == null) agent = GetComponent<NavMeshAgent>();
        if (agent != null)
        {
            agent.stoppingDistance = Mathf.Max(0.1f, nguongToiDich);
            agent.updatePosition = false;
            agent.updateRotation = false;
        }
    }

    private void DamBaoLineRenderer()
    {
        if (!hienThiDuongDiBangLineRenderer || !batDebugDuongDi)
        {
            if (lineDuongDi != null) lineDuongDi.enabled = false;
            return;
        }

        if (lineDuongDi == null)
        {
            lineDuongDi = GetComponent<LineRenderer>();
            if (lineDuongDi == null)
            {
                lineDuongDi = gameObject.AddComponent<LineRenderer>();
            }
            lineDuongDi.useWorldSpace = true;
            lineDuongDi.numCapVertices = 4;
            lineDuongDi.numCornerVertices = 4;
            lineDuongDi.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lineDuongDi.receiveShadows = false;
            Shader shaderMacDinh = Shader.Find("Sprites/Default");
            if (shaderMacDinh != null && lineDuongDi.sharedMaterial == null)
            {
                lineDuongDi.material = new Material(shaderMacDinh);
            }
        }

        lineDuongDi.enabled = true;
        float w = Mathf.Max(0.02f, doRongDuongLine);
        lineDuongDi.startWidth = w;
        lineDuongDi.endWidth = w;

        Color mauDuong = CoDuongDiNavMeshHopLe
            ? (agent.pathStatus == NavMeshPathStatus.PathComplete ? Color.green : new Color(1f, 0.55f, 0f))
            : Color.yellow;
        lineDuongDi.startColor = mauDuong;
        lineDuongDi.endColor = mauDuong;
    }

    private void CapNhatLineRendererDuongDi()
    {
        if (!Application.isPlaying || !batDebugDuongDi || !hienThiDuongDiBangLineRenderer)
        {
            if (lineDuongDi != null) lineDuongDi.enabled = false;
            return;
        }

        DamBaoLineRenderer();
        if (lineDuongDi == null) return;

        float yOffset = Mathf.Max(0.05f, doCaoVeDuong);
        Vector3 diemQuai = transform.position + Vector3.up * yOffset;

        if (CoDuongDiNavMeshHopLe)
        {
            Vector3[] corners = agent.path.corners;
            if (corners != null && corners.Length > 0)
            {
                int soDiem = Mathf.Min(corners.Length + 1, CornerLineBuffer.Length);
                CornerLineBuffer[0] = diemQuai;
                int count = 1;
                for (int i = 0; i < corners.Length && count < soDiem; i++)
                {
                    CornerLineBuffer[count++] = corners[i] + Vector3.up * yOffset;
                }
                lineDuongDi.positionCount = count;
                lineDuongDi.SetPositions(CornerLineBuffer);
                return;
            }
        }

        if (coDichDaDat)
        {
            lineDuongDi.positionCount = 2;
            lineDuongDi.SetPosition(0, diemQuai);
            lineDuongDi.SetPosition(1, dichDaDat + Vector3.up * yOffset);
        }
        else
        {
            lineDuongDi.positionCount = 0;
        }
    }

    public void DongBoViTriVoiTheThuc()
    {
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.nextPosition = transform.position;
        }
    }

    public int LayMaskTuongVatCan()
    {
        int mask = lopVatCanTruocMat.value;
        if (CoCauHinhTuongVatCan())
        {
            mask |= ~0;
        }
        return mask;
    }

    public int LayMaskMatDatHopLe() => lopMatDatVuc.value != 0 ? lopMatDatVuc.value : ~0;

    private bool CoCauHinhTuongVatCan() => !string.IsNullOrEmpty(tagTuongVatCan) && tagTuongVatCan != "Untagged";

    private float LayDoCaoChanQuai() => boChieuCao != null ? boChieuCao.FootPoint.y : transform.position.y;

    private float LayBanKinhThanThucTe()
    {
        if (boChieuCao != null)
        {
            return Mathf.Max(0.22f, boChieuCao.LayBanKinhThanThucTe());
        }

        float banKinhLonNhat = 0.45f;
        if (cacColliderCuaQuai != null)
        {
            for (int i = 0; i < cacColliderCuaQuai.Length; i++)
            {
                Collider col = cacColliderCuaQuai[i];
                if (col == null || !col.enabled || col.isTrigger) continue;
                float rCol = Mathf.Max(col.bounds.extents.x, col.bounds.extents.z);
                if (rCol > 0.05f)
                {
                    banKinhLonNhat = Mathf.Max(banKinhLonNhat, rCol);
                }
            }
        }
        return banKinhLonNhat;
    }

    private bool LaColliderCuaChinhQuai(Collider col)
    {
        if (col == null) return false;
        if (boChieuCao != null && boChieuCao.LaColliderCuaChinhQuai(col)) return true;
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

    private bool LaColliderCuaMucTieu(Collider col, Transform mucTieu)
    {
        if (col == null || mucTieu == null) return false;
        return col.transform == mucTieu || col.transform.IsChildOf(mucTieu) || col.transform.root == mucTieu.root;
    }

    private bool LaColliderVatCanTinh(Collider col, float yChan, Vector3 diemCham)
    {
        if (col == null || col.isTrigger || LaColliderCuaChinhQuai(col)) return false;
        if (col.TryGetComponent<QuaiVatDieuKhien>(out _) || col.GetComponentInParent<QuaiVatDieuKhien>() != null) return false;

        float nguongBac = yChan + (boChieuCao != null ? boChieuCao.ChieuCaoBuocLenToiDa : 0.45f) + 0.04f;
        if (diemCham.y <= nguongBac && col.bounds.max.y <= nguongBac)
        {
            return false;
        }

        if (lopVatCanTruocMat.value != 0)
        {
            return true;
        }

        if (CoCauHinhTuongVatCan())
        {
            return LaColliderTuongVatCan(col, yChan, diemCham);
        }

        return true;
    }

    public bool CoVatCanPhiaTruoc(Vector3 huongNgang)
    {
        Vector3 dir = new Vector3(huongNgang.x, 0f, huongNgang.z);
        if (dir.sqrMagnitude <= 0.0001f) return false;
        dir.Normalize();

        if (boChieuCao != null && boChieuCao.KiemTraCoTheBuocLenBacThem(dir, out _, out _))
        {
            return false;
        }

        float yChan = LayDoCaoChanQuai();
        float rThan = Mathf.Max(0.2f, LayBanKinhThanThucTe() * 0.8f);
        float khoangCach = Mathf.Max(0.4f, khoangCachKiemTraVatCanTruocMat);
        float caoTam = Mathf.Max(0.45f, doCaoKiemTra);
        Vector3 diemBatDau = new Vector3(transform.position.x, yChan + caoTam, transform.position.z);

        int mask = lopVatCanTruocMat.value != 0 ? lopVatCanTruocMat.value : ~0;
        int soHit = Physics.SphereCastNonAlloc(diemBatDau, rThan, dir, SphereCastVatCanBuffer, khoangCach, mask, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < soHit; i++)
        {
            RaycastHit hit = SphereCastVatCanBuffer[i];
            if (LaColliderVatCanTinh(hit.collider, yChan, hit.point))
            {
                return true;
            }
        }

        return false;
    }

    private float TinhPhatGanTuong(Vector3 huongNgang)
    {
        Vector3 dir = new Vector3(huongNgang.x, 0f, huongNgang.z);
        if (dir.sqrMagnitude <= 0.0001f) return 0f;
        dir.Normalize();

        float khoangGiua = Mathf.Max(0.45f, khoangCachGiuKhoangCachTuong);
        float yChan = LayDoCaoChanQuai();
        float caoTam = Mathf.Max(0.45f, doCaoKiemTra);
        Vector3 goc = new Vector3(transform.position.x, yChan + caoTam, transform.position.z);
        int mask = lopVatCanTruocMat.value != 0 ? lopVatCanTruocMat.value : ~0;

        float diemPhat = 0f;
        if (Physics.Raycast(goc, dir, out RaycastHit hitGiua, khoangGiua, mask, QueryTriggerInteraction.Ignore))
        {
            if (LaColliderVatCanTinh(hitGiua.collider, yChan, hitGiua.point))
            {
                float doGan = 1f - Mathf.Clamp01(hitGiua.distance / khoangGiua);
                diemPhat += doGan * 2.2f;
            }
        }

        Vector3 trai = Quaternion.AngleAxis(-35f, Vector3.up) * dir;
        if (Physics.Raycast(goc, trai, out RaycastHit hitTrai, khoangGiua * 0.85f, mask, QueryTriggerInteraction.Ignore))
        {
            if (LaColliderVatCanTinh(hitTrai.collider, yChan, hitTrai.point))
            {
                diemPhat += (1f - Mathf.Clamp01(hitTrai.distance / (khoangGiua * 0.85f))) * 1.1f;
            }
        }

        Vector3 phai = Quaternion.AngleAxis(35f, Vector3.up) * dir;
        if (Physics.Raycast(goc, phai, out RaycastHit hitPhai, khoangGiua * 0.85f, mask, QueryTriggerInteraction.Ignore))
        {
            if (LaColliderVatCanTinh(hitPhai.collider, yChan, hitPhai.point))
            {
                diemPhat += (1f - Mathf.Clamp01(hitPhai.distance / (khoangGiua * 0.85f))) * 1.1f;
            }
        }

        return diemPhat;
    }

    public Vector3 TinhHuongNeQuaiKhac()
    {
        float banKinh = Mathf.Max(0.6f, banKinhNeQuaiKhac);
        float yTam = LayDoCaoChanQuai() + Mathf.Max(0.45f, doCaoKiemTra);
        Vector3 tamQuet = new Vector3(transform.position.x, yTam, transform.position.z);

        int soHit = Physics.OverlapSphereNonAlloc(tamQuet, banKinh, OverlapQuaiBuffer, ~0, QueryTriggerInteraction.Ignore);
        Vector3 lucDayTong = Vector3.zero;

        for (int i = 0; i < soHit; i++)
        {
            Collider col = OverlapQuaiBuffer[i];
            if (col == null || LaColliderCuaChinhQuai(col)) continue;

            QuaiVatDieuKhien quaiKhac = col.GetComponent<QuaiVatDieuKhien>();
            if (quaiKhac == null) quaiKhac = col.GetComponentInParent<QuaiVatDieuKhien>();
            if (quaiKhac == null || quaiKhac.gameObject == gameObject || !quaiKhac.isActiveAndEnabled) continue;

            Vector3 lech = transform.position - quaiKhac.transform.position;
            lech.y = 0f;
            float kc = lech.magnitude;
            if (kc <= 0.001f)
            {
                lech = new Vector3(Mathf.Cos(gocLechQuetRieng), 0f, Mathf.Sin(gocLechQuetRieng));
                kc = 0.05f;
            }

            if (kc < banKinh)
            {
                float doManh = (banKinh - kc) / banKinh;
                lucDayTong += (lech / kc) * (doManh * doManh * lucNeQuaiKhac);
            }
        }

        if (lucDayTong.sqrMagnitude > 1f)
        {
            lucDayTong.Normalize();
        }
        return lucDayTong;
    }

    public void CapNhatTrangThaiKet(bool dangCoLenhDiChuyen)
    {
        if (!dangCoLenhDiChuyen)
        {
            ResetTrangThaiKet();
            return;
        }

        Vector3 viTriPhang = new Vector3(transform.position.x, 0f, transform.position.z);
        float now = Time.time;

        if (!dangTheoDoiKet)
        {
            dangTheoDoiKet = true;
            mocViTriTheoDoiKet = viTriPhang;
            thoiDiemBatDauTheoDoiKet = now;
            return;
        }

        float quangDuongDiDuoc = Vector3.Distance(mocViTriTheoDoiKet, viTriPhang);
        if (quangDuongDiDuoc >= nguongQuangDuongToiThieuKhongKet)
        {
            mocViTriTheoDoiKet = viTriPhang;
            thoiDiemBatDauTheoDoiKet = now;
            dangBiKetHienTai = false;
            return;
        }

        if (now - thoiDiemBatDauTheoDoiKet >= Mathf.Max(0.25f, thoiGianKetDeDoiHuong))
        {
            if (!dangBiKetHienTai)
            {
                chieuVongTuongHienTai = -chieuVongTuongHienTai;
                huongTranhOnDinh = Vector3.zero;
                thoiDiemHetHanHuongTranh = 0f;
            }
            dangBiKetHienTai = true;
        }
    }

    public void ResetTrangThaiKet()
    {
        dangTheoDoiKet = false;
        dangBiKetHienTai = false;
        huongTranhOnDinh = Vector3.zero;
        thoiDiemHetHanHuongTranh = 0f;
        mocViTriTheoDoiKet = new Vector3(transform.position.x, 0f, transform.position.z);
        thoiDiemBatDauTheoDoiKet = Time.time;
    }

    public bool CoTheBanTrungMucTieu(Transform mucTieu, QuaiVatTanCong boTanCong, Vector3 viTriQuaiGiaDinh)
    {
        if (mucTieu == null || boTanCong == null) return false;

        Vector3 diemNgam = mucTieu.position + Vector3.up * 1.0f;
        Vector3 diemXuatPhat = viTriQuaiGiaDinh + Vector3.up * Mathf.Max(0.8f, doCaoKiemTra);

        Vector3 huong = diemNgam - diemXuatPhat;
        float khoangCach = huong.magnitude;
        if (khoangCach <= 0.05f) return true;
        huong /= khoangCach;

        int soHit = Physics.RaycastNonAlloc(diemXuatPhat, huong, RaycastBanTrungBuffer, khoangCach, ~0, QueryTriggerInteraction.Ignore);

        float kcVatCanGanNhat = float.MaxValue;
        float kcMucTieuGanNhat = float.MaxValue;

        for (int i = 0; i < soHit; i++)
        {
            RaycastHit hit = RaycastBanTrungBuffer[i];
            if (hit.collider == null || hit.collider.isTrigger) continue;
            if (LaColliderCuaChinhQuai(hit.collider)) continue;

            if (LaColliderCuaMucTieu(hit.collider, mucTieu))
            {
                if (hit.distance < kcMucTieuGanNhat) kcMucTieuGanNhat = hit.distance;
            }
            else
            {
                if (hit.distance < kcVatCanGanNhat) kcVatCanGanNhat = hit.distance;
            }
        }

        if (kcVatCanGanNhat < kcMucTieuGanNhat - 0.1f)
        {
            return false;
        }

        return boTanCong.CoItNhatMotFirePointBanDuoc(viTriQuaiGiaDinh, mucTieu, this);
    }

    public bool ThuTimViTriBanTrungMucTieu(Transform mucTieu, QuaiVatTanCong boTanCong, float tamBanToiDa, out Vector3 viTriBanHopLe)
    {
        viTriBanHopLe = Vector3.zero;
        if (mucTieu == null || boTanCong == null) return false;

        if (CoTheBanTrungMucTieu(mucTieu, boTanCong, transform.position))
        {
            viTriBanHopLe = transform.position;
            return true;
        }

        float banKinhQuet = Mathf.Clamp(tamBanToiDa * 0.75f, 3.0f, 12.0f);
        float diemTotNhat = float.MinValue;
        Vector3 ungVienTotNhat = Vector3.zero;
        bool timThay = false;
        int mask = agent != null ? agent.areaMask : NavMesh.AllAreas;

        for (int i = 0; i < 20; i++)
        {
            float gocRad = (gocLechQuetRieng + i * 18f * chieuQuetUuTien) * Mathf.Deg2Rad;
            float r = banKinhQuet * (0.35f + 0.65f * ((i % 4) / 3f));
            Vector3 ungVien = transform.position + new Vector3(Mathf.Cos(gocRad) * r, 0f, Mathf.Sin(gocRad) * r);

            if (!NavMesh.SamplePosition(ungVien, out NavMeshHit hit, Mathf.Max(0.5f, banKinhLayMauNavMesh), mask)) continue;

            float kcMucTieu = Vector3.Distance(
                new Vector3(hit.position.x, 0f, hit.position.z),
                new Vector3(mucTieu.position.x, 0f, mucTieu.position.z)
            );
            if (kcMucTieu > tamBanToiDa) continue;
            if (!CoTheBanTrungMucTieu(mucTieu, boTanCong, hit.position)) continue;

            float kcTuQuai = Vector3.Distance(
                new Vector3(hit.position.x, 0f, hit.position.z),
                new Vector3(transform.position.x, 0f, transform.position.z)
            );
            float diemSo = 150f - kcTuQuai * 2.5f - Mathf.Abs(kcMucTieu - boTanCong.PreferredCombatDistance) * 1.5f;
            if (diemSo > diemTotNhat)
            {
                diemTotNhat = diemSo;
                ungVienTotNhat = hit.position;
                timThay = true;
            }
        }

        if (timThay)
        {
            viTriBanHopLe = ungVienTotNhat;
            return true;
        }

        return false;
    }

    private TrangThaiMatDatPhiaTruoc DanhGiaMatDatTaiDiem(Vector3 diemKiemTra, float mocChanY, float doSauToiDa)
    {
        int maskDat = LayMaskMatDatHopLe();
        float yXuatPhat = mocChanY + 0.5f;
        float doDaiTia = Mathf.Max(1f, doSauToiDa + 0.5f);

        int soHit = Physics.RaycastNonAlloc(
            new Vector3(diemKiemTra.x, yXuatPhat, diemKiemTra.z),
            Vector3.down,
            RaycastVucBuffer,
            doDaiTia,
            maskDat,
            QueryTriggerInteraction.Ignore
        );

        bool coHit = false;
        float yDatCaoNhat = float.MinValue;
        Vector3 diemHitCaoNhat = diemKiemTra;

        for (int i = 0; i < soHit; i++)
        {
            RaycastHit hit = RaycastVucBuffer[i];
            if (hit.collider == null || hit.collider.isTrigger || LaColliderCuaChinhQuai(hit.collider)) continue;

            if (hit.point.y > yDatCaoNhat)
            {
                yDatCaoNhat = hit.point.y;
                diemHitCaoNhat = hit.point;
                coHit = true;
            }
        }

        if (!coHit)
        {
            coHitDatVucGanNhat = false;
            return TrangThaiMatDatPhiaTruoc.NguyHiemVuc;
        }

        float doSauThucTe = mocChanY - yDatCaoNhat;
        if (doSauThucTe > doSauToiDa)
        {
            coHitDatVucGanNhat = false;
            return TrangThaiMatDatPhiaTruoc.NguyHiemVuc;
        }

        coHitDatVucGanNhat = true;
        diemHitDatVucGanNhat = diemHitCaoNhat;

        if (doSauThucTe > Mathf.Max(0.4f, nguongChenhCaoTangThap))
        {
            return TrangThaiMatDatPhiaTruoc.CoTheRoiTangThap;
        }

        return TrangThaiMatDatPhiaTruoc.CoMatDat;
    }

    public TrangThaiMatDatPhiaTruoc KiemTraMatDatTheoHuongDi(Vector3 huongDiChuyen)
    {
        if (!batDoVucPhiaTruoc)
        {
            trangThaiMatDatHienTai = TrangThaiMatDatPhiaTruoc.CoMatDat;
            coHitDatVucGanNhat = false;
            return trangThaiMatDatHienTai;
        }

        Vector3 dir = new Vector3(huongDiChuyen.x, 0f, huongDiChuyen.z);
        if (dir.sqrMagnitude <= 0.0001f)
        {
            dir = new Vector3(transform.forward.x, 0f, transform.forward.z);
            if (dir.sqrMagnitude <= 0.0001f) dir = Vector3.forward;
        }
        dir.Normalize();

        float yChan = LayDoCaoChanQuai();
        float khoangCach = Mathf.Max(0.25f, khoangCachDoPhiaTruoc);
        float rThan = Mathf.Max(0.15f, LayBanKinhThanThucTe() * 0.5f);
        float doSauToiDa = Mathf.Max(2f, doSauVucToiDa);

        Vector3 diemGiua = new Vector3(transform.position.x, yChan, transform.position.z) + dir * khoangCach;
        diemDoVucGanNhat = diemGiua;

        TrangThaiMatDatPhiaTruoc kqGiua = DanhGiaMatDatTaiDiem(diemGiua, yChan, doSauToiDa);
        if (kqGiua == TrangThaiMatDatPhiaTruoc.NguyHiemVuc)
        {
            trangThaiMatDatHienTai = TrangThaiMatDatPhiaTruoc.NguyHiemVuc;
            return trangThaiMatDatHienTai;
        }

        Vector3 trucNgang = Vector3.Cross(Vector3.up, dir).normalized;
        Vector3 diemTrai = diemGiua - trucNgang * rThan;
        Vector3 diemPhai = diemGiua + trucNgang * rThan;

        TrangThaiMatDatPhiaTruoc kqTrai = DanhGiaMatDatTaiDiem(diemTrai, yChan, doSauToiDa);
        if (kqTrai == TrangThaiMatDatPhiaTruoc.NguyHiemVuc)
        {
            trangThaiMatDatHienTai = TrangThaiMatDatPhiaTruoc.NguyHiemVuc;
            return trangThaiMatDatHienTai;
        }

        TrangThaiMatDatPhiaTruoc kqPhai = DanhGiaMatDatTaiDiem(diemPhai, yChan, doSauToiDa);
        if (kqPhai == TrangThaiMatDatPhiaTruoc.NguyHiemVuc)
        {
            trangThaiMatDatHienTai = TrangThaiMatDatPhiaTruoc.NguyHiemVuc;
            return trangThaiMatDatHienTai;
        }

        if (kqGiua == TrangThaiMatDatPhiaTruoc.CoTheRoiTangThap ||
            kqTrai == TrangThaiMatDatPhiaTruoc.CoTheRoiTangThap ||
            kqPhai == TrangThaiMatDatPhiaTruoc.CoTheRoiTangThap)
        {
            trangThaiMatDatHienTai = TrangThaiMatDatPhiaTruoc.CoTheRoiTangThap;
            return trangThaiMatDatHienTai;
        }

        trangThaiMatDatHienTai = TrangThaiMatDatPhiaTruoc.CoMatDat;
        return trangThaiMatDatHienTai;
    }

    private bool KiemTraHuongHopLeChoDiChuyen(Vector3 huong, bool tinTuongDuongNavMesh, out bool canXuongChoThapHon)
    {
        canXuongChoThapHon = false;

        if (!tinTuongDuongNavMesh && CoVatCanPhiaTruoc(huong))
        {
            return false;
        }

        if (!batDoVucPhiaTruoc)
        {
            return true;
        }

        TrangThaiMatDatPhiaTruoc kq = KiemTraMatDatTheoHuongDi(huong);
        if (kq == TrangThaiMatDatPhiaTruoc.CoMatDat)
        {
            return true;
        }

        if (kq == TrangThaiMatDatPhiaTruoc.CoTheRoiTangThap && choPhepXuongChoThapHon)
        {
            if (boChieuCao == null || boChieuCao.KiemTraCoTheXuongChoThapHon(huong, out _, out _))
            {
                canXuongChoThapHon = true;
                return true;
            }
        }

        return tinTuongDuongNavMesh && kq != TrangThaiMatDatPhiaTruoc.NguyHiemVuc;
    }

    public bool CoHuongDiAnToanKhongVuc(Vector3 huongMongMuon, out Vector3 huongAnToan, out bool canXuongChoThapHon, bool tinTuongDuongNavMesh = false)
    {
        huongAnToan = Vector3.zero;
        canXuongChoThapHon = false;

        Vector3 dir = new Vector3(huongMongMuon.x, 0f, huongMongMuon.z);
        if (dir.sqrMagnitude <= 0.0001f) return false;
        dir.Normalize();

        Vector3 lucNeQuai = TinhHuongNeQuaiKhac();
        Vector3 huongCoNeQuai = dir + lucNeQuai;
        if (huongCoNeQuai.sqrMagnitude > 0.001f)
        {
            huongCoNeQuai.Normalize();
        }
        else
        {
            huongCoNeQuai = dir;
        }

        if (huongTranhOnDinh.sqrMagnitude > 0.001f && Time.time < thoiDiemHetHanHuongTranh)
        {
            Vector3 huongDuyTri = (huongTranhOnDinh + lucNeQuai * 0.45f).normalized;
            if (KiemTraHuongHopLeChoDiChuyen(huongDuyTri, false, out canXuongChoThapHon))
            {
                huongAnToan = huongDuyTri;
                return true;
            }
            huongTranhOnDinh = Vector3.zero;
            thoiDiemHetHanHuongTranh = 0f;
        }

        if (!CoVatCanPhiaTruoc(huongCoNeQuai) && KiemTraHuongHopLeChoDiChuyen(huongCoNeQuai, tinTuongDuongNavMesh, out canXuongChoThapHon))
        {
            huongAnToan = huongCoNeQuai;
            return true;
        }

        if (!CoVatCanPhiaTruoc(dir) && KiemTraHuongHopLeChoDiChuyen(dir, tinTuongDuongNavMesh, out canXuongChoThapHon))
        {
            huongAnToan = dir;
            return true;
        }

        int chieuUuTien = dangBiKetHienTai ? chieuVongTuongHienTai : chieuQuetUuTien;
        float diemTotNhat = float.MinValue;
        Vector3 huongTotNhat = Vector3.zero;
        bool xuongThapTotNhat = false;
        bool timThay = false;

        for (int i = 1; i <= 7; i++)
        {
            float goc = i * 28f * chieuUuTien;

            Vector3 huongLech = Quaternion.AngleAxis(goc, Vector3.up) * dir;
            huongLech.y = 0f;
            huongLech.Normalize();
            if (KiemTraHuongHopLeChoDiChuyen(huongLech, false, out bool xuongLech))
            {
                float diem = Vector3.Dot(huongLech, dir) * 2.5f - TinhPhatGanTuong(huongLech) + Vector3.Dot(huongLech, lucNeQuai) * 0.8f - (i == 1 && chieuUuTien == chieuVongTuongHienTai ? 0f : 0.15f);
                if (diem > diemTotNhat)
                {
                    diemTotNhat = diem;
                    huongTotNhat = huongLech;
                    xuongThapTotNhat = xuongLech;
                    timThay = true;
                }
            }

            Vector3 huongDoi = Quaternion.AngleAxis(-goc, Vector3.up) * dir;
            huongDoi.y = 0f;
            huongDoi.Normalize();
            if (KiemTraHuongHopLeChoDiChuyen(huongDoi, false, out bool xuongDoi))
            {
                float diem = Vector3.Dot(huongDoi, dir) * 2.5f - TinhPhatGanTuong(huongDoi) + Vector3.Dot(huongDoi, lucNeQuai) * 0.8f - (i == 1 && chieuUuTien == -chieuVongTuongHienTai ? 0f : 0.15f);
                if (diem > diemTotNhat)
                {
                    diemTotNhat = diem;
                    huongTotNhat = huongDoi;
                    xuongThapTotNhat = xuongDoi;
                    timThay = true;
                }
            }
        }

        if (timThay)
        {
            huongAnToan = huongTotNhat;
            canXuongChoThapHon = xuongThapTotNhat;
            huongTranhOnDinh = huongTotNhat;
            thoiDiemHetHanHuongTranh = Time.time + 0.35f;
            return true;
        }

        if (lucNeQuai.sqrMagnitude > 0.04f && KiemTraHuongHopLeChoDiChuyen(lucNeQuai.normalized, false, out canXuongChoThapHon))
        {
            huongAnToan = lucNeQuai.normalized;
            return true;
        }

        return false;
    }

    private bool LaColliderTuongVatCan(Collider col, float mocChanY, Vector3 diemCham)
    {
        if (!CoCauHinhTuongVatCan() || col == null || col.isTrigger || LaColliderCuaChinhQuai(col))
        {
            return false;
        }

        bool coTagTuong = col.CompareTag(tagTuongVatCan);
        if (!coTagTuong && col.transform.root != null)
        {
            coTagTuong = col.transform.root.CompareTag(tagTuongVatCan);
        }
        if (!coTagTuong)
        {
            return false;
        }

        float nguongDuoiChan = mocChanY + 0.08f;
        return diemCham.y > nguongDuoiChan && col.bounds.max.y > nguongDuoiChan;
    }

    private bool CoTuongVatCanTheoTia(Vector3 diemBatDau, Vector3 huong, float khoangCach)
    {
        if (!CoCauHinhTuongVatCan() || khoangCach <= 0.001f) return false;

        float yChan = LayDoCaoChanQuai();
        int soHit = Physics.RaycastNonAlloc(diemBatDau, huong, RaycastTuongBuffer, khoangCach, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < soHit; i++)
        {
            RaycastHit hit = RaycastTuongBuffer[i];
            if (LaColliderTuongVatCan(hit.collider, yChan, hit.point))
            {
                return true;
            }
        }
        return false;
    }

    private void Awake()
    {
        if (heThongMauCuaQuai == null) heThongMauCuaQuai = GetComponent<HealthSystem>();
        if (boChieuCao == null) boChieuCao = GetComponent<QuaiVatChieuCao>();
        DamBaoAgent();

        cacColliderCuaQuai = GetComponentsInChildren<Collider>(true);
        gocLechQuetRieng = Random.Range(0f, 360f);
        chieuQuetUuTien = Random.value < 0.5f ? -1 : 1;
        chieuVongTuongHienTai = chieuQuetUuTien;
        thoiDiemCapNhatTiepTheo = Time.time + Random.Range(0f, Mathf.Max(0.05f, tanSuatCapNhatDich));
        thoiDiemTimKiemNupTiepTheo = Time.time + Random.Range(0.05f, 0.5f);
        ResetTrangThaiKet();
        DamBaoLineRenderer();
    }

    private void Update()
    {
        CapNhatLineRendererDuongDi();
    }

    private void OnDisable()
    {
        if (lineDuongDi != null)
        {
            lineDuongDi.enabled = false;
        }
    }

    private void OnValidate()
    {
        if (string.IsNullOrEmpty(tagTuongVatCan)) tagTuongVatCan = "Wall";
        banKinhLayMauNavMesh = Mathf.Clamp(banKinhLayMauNavMesh, 0.25f, 5.0f);
        khoangCachKiemTraVatCanTruocMat = Mathf.Clamp(khoangCachKiemTraVatCanTruocMat, 0.25f, 4.0f);
        khoangCachGiuKhoangCachTuong = Mathf.Clamp(khoangCachGiuKhoangCachTuong, 0.3f, 4.0f);
        doCaoKiemTra = Mathf.Max(0.1f, doCaoKiemTra);
        nguongToiDich = Mathf.Max(0.1f, nguongToiDich);
        banKinhNeQuaiKhac = Mathf.Clamp(banKinhNeQuaiKhac, 0.4f, 6.0f);
        lucNeQuaiKhac = Mathf.Clamp(lucNeQuaiKhac, 0.1f, 5.0f);
        tanSuatCapNhatDich = Mathf.Max(0.05f, tanSuatCapNhatDich);
        nguongDichChuyenTinhLai = Mathf.Max(0.2f, nguongDichChuyenTinhLai);
        thoiGianKetDeDoiHuong = Mathf.Clamp(thoiGianKetDeDoiHuong, 0.2f, 5.0f);
        nguongQuangDuongToiThieuKhongKet = Mathf.Clamp(nguongQuangDuongToiThieuKhongKet, 0.03f, 1.0f);
        banKinhTimViTriNup = Mathf.Clamp(banKinhTimViTriNup, 1.5f, 12.0f);
        soHuongQuetViTriNup = Mathf.Clamp(soHuongQuetViTriNup, 4, 24);
        thoiGianChoDoiViTriNup = Mathf.Max(0.2f, thoiGianChoDoiViTriNup);
        khoangCachDoPhiaTruoc = Mathf.Max(0.2f, khoangCachDoPhiaTruoc);
        doSauVucToiDa = Mathf.Max(2f, doSauVucToiDa);
        nguongChenhCaoTangThap = Mathf.Clamp(nguongChenhCaoTangThap, 0.4f, doSauVucToiDa);
        doRongDuongLine = Mathf.Max(0.02f, doRongDuongLine);
        doCaoVeDuong = Mathf.Max(0.05f, doCaoVeDuong);
        DamBaoLineRenderer();
    }

    public void DatDichAgent(Vector3 viTriDich, float tocDo)
    {
        DamBaoAgent();
        if (heThongMauCuaQuai != null && heThongMauCuaQuai.DaChet)
        {
            DungAgent();
            return;
        }

        if (agent == null || !agent.enabled || !agent.isOnNavMesh) return;

        DongBoViTriVoiTheThuc();
        agent.isStopped = false;
        agent.speed = Mathf.Max(0.1f, tocDo);

        bool dichThayDoi = !coDichDaDat || Vector3.Distance(dichDaDat, viTriDich) > Mathf.Max(0.2f, nguongDichChuyenTinhLai);
        if (Time.time >= thoiDiemCapNhatTiepTheo || dichThayDoi)
        {
            thoiDiemCapNhatTiepTheo = Time.time + Mathf.Max(0.05f, tanSuatCapNhatDich);
            Vector3 diemNav = viTriDich;
            if (NavMesh.SamplePosition(viTriDich, out NavMeshHit hit, Mathf.Max(0.5f, banKinhLayMauNavMesh), agent.areaMask))
            {
                diemNav = hit.position;
            }
            dichDaDat = diemNav;
            coDichDaDat = true;
            agent.SetDestination(diemNav);
        }
    }

    public void DungAgent()
    {
        DamBaoAgent();
        coDichDaDat = false;
        ResetTrangThaiKet();
        if (lineDuongDi != null)
        {
            lineDuongDi.positionCount = 0;
        }
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            DongBoViTriVoiTheThuc();
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
        }
    }

    public bool DaToiDiem(Vector3 viTriDich)
    {
        Vector3 lech = viTriDich - transform.position;
        lech.y = 0f;
        if (lech.sqrMagnitude <= nguongToiDich * nguongToiDich) return true;

        if (agent != null && agent.enabled && agent.isOnNavMesh && !agent.pathPending && agent.hasPath)
        {
            return agent.remainingDistance <= Mathf.Max(nguongToiDich, agent.stoppingDistance);
        }
        return false;
    }

    public Vector3 ChuanHoaDichTheoMatDat(Vector3 viTriMucTieu, bool mucTieuTrenKhong = false)
    {
        int mask = agent != null ? agent.areaMask : NavMesh.AllAreas;
        if (NavMesh.SamplePosition(viTriMucTieu, out NavMeshHit hit, Mathf.Max(0.5f, banKinhLayMauNavMesh), mask))
        {
            return hit.position;
        }
        return viTriMucTieu;
    }

    public bool CoDuongThangKhongBiChan(Vector3 diemBatDau, Vector3 diemKetThuc)
    {
        Vector3 huong = diemKetThuc - diemBatDau;
        float khoangCach = huong.magnitude;
        if (khoangCach <= 0.01f) return true;

        return !CoTuongVatCanTheoTia(diemBatDau, huong / khoangCach, khoangCach);
    }

    public bool ThuTimHoacGiuViTriNup(Transform mucTieu, QuaiVatTanCong boTanCong, float tamBanToiDa, float khoangCachAnToan, out Vector3 viTriChienDauKetQua)
    {
        viTriChienDauKetQua = viTriNupHienTai;
        if (!uuTienNupSauTuong || mucTieu == null || boTanCong == null)
        {
            coViTriNupHopLe = false;
            return false;
        }

        if (coViTriNupHopLe && CoTheBanTrungMucTieu(mucTieu, boTanCong, viTriNupHienTai) && Time.time < thoiDiemCoTheDoiViTriNup)
        {
            viTriChienDauKetQua = viTriNupHienTai;
            return true;
        }

        if (Time.time < thoiDiemTimKiemNupTiepTheo) return false;
        thoiDiemTimKiemNupTiepTheo = Time.time + 0.45f;

        if (ThuTimViTriBanTrungMucTieu(mucTieu, boTanCong, tamBanToiDa, out Vector3 diemBan))
        {
            viTriNupHienTai = diemBan;
            coViTriNupHopLe = true;
            thoiDiemCoTheDoiViTriNup = Time.time + Mathf.Max(0.3f, thoiGianChoDoiViTriNup);
            viTriChienDauKetQua = viTriNupHienTai;
            return true;
        }

        coViTriNupHopLe = false;
        return false;
    }

    private bool CoQuyenVeGizmos(bool dangChon)
    {
        if (!batDebugDuongDi) return false;
        if (cheDoHienThiGizmos == CheDoHienThiGizmosDuongDi.TatHet) return false;
        if (cheDoHienThiGizmos == CheDoHienThiGizmosDuongDi.TatCaQuai) return true;
        return dangChon;
    }

    private void OnDrawGizmos() => VeGizmosDuongDi(dangChon: false);
    private void OnDrawGizmosSelected() => VeGizmosDuongDi(dangChon: true);

    private void VeGizmosDuongDi(bool dangChon)
    {
        if (!CoQuyenVeGizmos(dangChon)) return;

        float yVe = Mathf.Max(0.05f, doCaoVeDuong);

        if (Application.isPlaying && agent != null && agent.enabled && agent.isOnNavMesh && agent.hasPath)
        {
            Vector3[] corners = agent.path.corners;
            if (corners != null && corners.Length > 0)
            {
                Gizmos.color = agent.pathStatus == NavMeshPathStatus.PathComplete ? Color.green : new Color(1f, 0.55f, 0f);
                Vector3 diemTruoc = transform.position + Vector3.up * yVe;
                for (int i = 0; i < corners.Length; i++)
                {
                    Vector3 diemNut = corners[i] + Vector3.up * yVe;
                    Gizmos.DrawLine(diemTruoc, diemNut);
                    Gizmos.DrawSphere(diemNut, i == corners.Length - 1 ? 0.24f : 0.14f);
                    diemTruoc = diemNut;
                }
            }
        }

        if (Application.isPlaying && coDichDaDat)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(dichDaDat + Vector3.up * yVe, 0.28f);
        }

        if (uuTienNupSauTuong && coViTriNupHopLe)
        {
            Gizmos.color = Color.blue;
            Gizmos.DrawWireSphere(viTriNupHienTai + Vector3.up * yVe, 0.35f);
        }

        if (Application.isPlaying && batDoVucPhiaTruoc && diemDoVucGanNhat != Vector3.zero)
        {
            Gizmos.color = trangThaiMatDatHienTai == TrangThaiMatDatPhiaTruoc.NguyHiemVuc ? Color.red : Color.green;
            Vector3 dinhTia = new Vector3(diemDoVucGanNhat.x, LayDoCaoChanQuai() + 0.5f, diemDoVucGanNhat.z);
            Vector3 cuoiTia = coHitDatVucGanNhat ? diemHitDatVucGanNhat : dinhTia + Vector3.down * Mathf.Max(2f, doSauVucToiDa);
            Gizmos.DrawLine(dinhTia, cuoiTia);
        }
    }
}