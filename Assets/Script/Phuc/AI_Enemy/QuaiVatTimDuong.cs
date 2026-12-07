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
    [SerializeField] private float doCaoKiemTra = 0.8f;
    [SerializeField] private float nguongToiDich = 0.6f;

    [Header("2. Cap Nhat Dich")]
    [SerializeField] private float tanSuatCapNhatDich = 0.12f;
    [SerializeField] private float nguongDichChuyenTinhLai = 1.2f;

    [Header("3. Tim Vi Tri Ban (Cho Quai Tam Xa)")]
    [SerializeField] private bool uuTienNupSauTuong = true;
    [SerializeField] private float banKinhTimViTriNup = 7.5f;
    [SerializeField] private int soHuongQuetViTriNup = 16;
    [SerializeField] private float thoiGianChoDoiViTriNup = 2.0f;

    [Header("4. Do Vuc Sau Phia Truoc")]
    [SerializeField] private bool batDoVucPhiaTruoc = true;
    [SerializeField] private LayerMask lopMatDatVuc = ~0;
    [SerializeField] private float khoangCachDoPhiaTruoc = 0.75f;
    [SerializeField] private float doSauVucToiDa = 50f;
    [SerializeField] private float nguongChenhCaoTangThap = 1.6f;

    [Header("5. Hien Thi Gizmos & Tham Chieu")]
    [SerializeField] private bool batDebugDuongDi = true;
    [SerializeField] private CheDoHienThiGizmosDuongDi cheDoHienThiGizmos = CheDoHienThiGizmosDuongDi.TatCaQuai;
    [SerializeField] private HealthSystem heThongMauCuaQuai;
    [SerializeField] private QuaiVatChieuCao boChieuCao;

    private static readonly RaycastHit[] RaycastTuongBuffer = new RaycastHit[16];
    private static readonly RaycastHit[] RaycastVucBuffer = new RaycastHit[16];
    private static readonly RaycastHit[] RaycastBanTrungBuffer = new RaycastHit[16];

    private Collider[] cacColliderCuaQuai;
    private Vector3 dichDaDat = Vector3.zero;
    private bool coDichDaDat = false;
    private float thoiDiemCapNhatTiepTheo = 0f;

    private Vector3 viTriNupHienTai = Vector3.zero;
    private Vector3 viTriPlayerKhiChonNup = Vector3.zero;
    private bool coViTriNupHopLe = false;
    private float thoiDiemCoTheDoiViTriNup = 0f;
    private float thoiDiemTimKiemNupTiepTheo = 0f;
    private float gocLechQuetRieng = 0f;
    private int chieuQuetUuTien = 1;

    private TrangThaiMatDatPhiaTruoc trangThaiMatDatHienTai = TrangThaiMatDatPhiaTruoc.CoMatDat;
    private Vector3 diemDoVucGanNhat = Vector3.zero;
    private Vector3 diemHitDatVucGanNhat = Vector3.zero;
    private bool coHitDatVucGanNhat = false;

    public NavMeshAgent Agent => agent;

    public Vector3 HuongDiHienTai
    {
        get
        {
            if (agent == null || !agent.enabled || !agent.isOnNavMesh) return Vector3.zero;
            Vector3 v = agent.desiredVelocity;
            v.y = 0f;
            if (v.sqrMagnitude > 0.001f) return v.normalized;

            Vector3 toTarget = agent.steeringTarget - transform.position;
            toTarget.y = 0f;
            return toTarget.sqrMagnitude > 0.001f ? toTarget.normalized : Vector3.zero;
        }
    }

    public float HeSoTocDoDieuChinhHienTai => 1f;
    public bool DangBiDongDoiChanDuong => false;
    public bool DangNhuongDuongChoDongDoi => false;
    public bool DangBiChanDuong => agent != null && agent.enabled && agent.isOnNavMesh && agent.pathStatus == NavMeshPathStatus.PathInvalid;
    public bool UuTienNupSauTuong => uuTienNupSauTuong;
    public bool CoViTriNupHopLe => coViTriNupHopLe;
    public Vector3 ViTriNupHienTai => viTriNupHienTai;
    public TrangThaiMatDatPhiaTruoc TrangThaiMatDatHienTai => trangThaiMatDatHienTai;
    public bool KhongCoDuongToiDich => agent == null || !agent.enabled || !agent.isOnNavMesh || agent.pathStatus != NavMeshPathStatus.PathComplete;
    public bool CoDiemTiepCanGanNhat => agent != null && agent.enabled && agent.isOnNavMesh && agent.hasPath && agent.path.corners.Length > 0;
    public Vector3 DiemTiepCanGanNhat => CoDiemTiepCanGanNhat ? agent.path.corners[agent.path.corners.Length - 1] : transform.position;
    public bool DangTamNgungDoHetDiem => false;
    public float BanKinhKiemTraThanQuai => LayBanKinhThanThucTe();
    public string TagTuongVatCan => tagTuongVatCan;

    private void DamBaoAgent()
    {
        if (agent == null) agent = GetComponent<NavMeshAgent>();
        if (agent != null)
        {
            agent.stoppingDistance = Mathf.Max(0.1f, nguongToiDich);
        }
    }

    public int LayMaskTuongVatCan() => CoCauHinhTuongVatCan() ? ~0 : 0;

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

    public bool CoHuongDiAnToanKhongVuc(Vector3 huongMongMuon, out Vector3 huongAnToan)
    {
        huongAnToan = Vector3.zero;
        Vector3 dir = new Vector3(huongMongMuon.x, 0f, huongMongMuon.z);
        if (dir.sqrMagnitude <= 0.0001f) return false;
        dir.Normalize();

        if (!batDoVucPhiaTruoc)
        {
            huongAnToan = dir;
            return true;
        }

        if (KiemTraMatDatTheoHuongDi(dir) != TrangThaiMatDatPhiaTruoc.NguyHiemVuc)
        {
            huongAnToan = dir;
            return true;
        }

        for (int i = 1; i <= 8; i++)
        {
            float goc = i * 25f * chieuQuetUuTien;
            Vector3 huongLech = Quaternion.AngleAxis(goc, Vector3.up) * dir;
            huongLech.y = 0f;
            huongLech.Normalize();
            if (KiemTraMatDatTheoHuongDi(huongLech) != TrangThaiMatDatPhiaTruoc.NguyHiemVuc)
            {
                huongAnToan = huongLech;
                return true;
            }

            Vector3 huongDoi = Quaternion.AngleAxis(-goc, Vector3.up) * dir;
            huongDoi.y = 0f;
            huongDoi.Normalize();
            if (KiemTraMatDatTheoHuongDi(huongDoi) != TrangThaiMatDatPhiaTruoc.NguyHiemVuc)
            {
                huongAnToan = huongDoi;
                return true;
            }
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
        thoiDiemCapNhatTiepTheo = Time.time + Random.Range(0f, Mathf.Max(0.05f, tanSuatCapNhatDich));
        thoiDiemTimKiemNupTiepTheo = Time.time + Random.Range(0.05f, 0.5f);
    }

    private void OnValidate()
    {
        if (string.IsNullOrEmpty(tagTuongVatCan)) tagTuongVatCan = "Wall";
        banKinhLayMauNavMesh = Mathf.Clamp(banKinhLayMauNavMesh, 0.25f, 5.0f);
        doCaoKiemTra = Mathf.Max(0.1f, doCaoKiemTra);
        nguongToiDich = Mathf.Max(0.1f, nguongToiDich);
        tanSuatCapNhatDich = Mathf.Max(0.05f, tanSuatCapNhatDich);
        nguongDichChuyenTinhLai = Mathf.Max(0.2f, nguongDichChuyenTinhLai);
        banKinhTimViTriNup = Mathf.Clamp(banKinhTimViTriNup, 1.5f, 12.0f);
        soHuongQuetViTriNup = Mathf.Clamp(soHuongQuetViTriNup, 4, 24);
        thoiGianChoDoiViTriNup = Mathf.Max(0.2f, thoiGianChoDoiViTriNup);
        khoangCachDoPhiaTruoc = Mathf.Max(0.2f, khoangCachDoPhiaTruoc);
        doSauVucToiDa = Mathf.Max(2f, doSauVucToiDa);
        nguongChenhCaoTangThap = Mathf.Clamp(nguongChenhCaoTangThap, 0.4f, doSauVucToiDa);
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
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
        }
    }

    public void GhiNhanHuongThatBaiTam(Vector3 huong, float thoiGianGhiNhan = 1.5f)
    {
    }

    public void VoHieuHoaTuyenDuongHienTai(bool ghiNhanDiemLoi = true, float thoiGianChoTinhLai = 0.12f)
    {
        coDichDaDat = false;
        thoiDiemCapNhatTiepTheo = Time.time + Mathf.Max(0.05f, thoiGianChoTinhLai);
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

    public bool LayDiemTimKiemQuanhKhuVuc(Vector3 viTriTam, out Vector3 diemTimKiem)
    {
        diemTimKiem = viTriTam;
        int mask = agent != null ? agent.areaMask : NavMesh.AllAreas;
        float rQuet = Mathf.Clamp(banKinhTimViTriNup * 0.7f, 2.5f, 7.5f);

        for (int i = 0; i < 12; i++)
        {
            float gocRad = (gocLechQuetRieng + i * 30f * chieuQuetUuTien) * Mathf.Deg2Rad;
            Vector3 ungVien = viTriTam + new Vector3(Mathf.Cos(gocRad) * rQuet, 0f, Mathf.Sin(gocRad) * rQuet);
            if (NavMesh.SamplePosition(ungVien, out NavMeshHit hit, Mathf.Max(0.5f, banKinhLayMauNavMesh), mask))
            {
                diemTimKiem = hit.position;
                return true;
            }
        }
        return false;
    }

    public Vector3 TinhDiemTruyDuoiCoGianCach(Transform mucTieu, Vector3 diemGoc)
    {
        return ChuanHoaDichTheoMatDat(diemGoc, false);
    }

    public Vector3 ApDungNeTranhDongDoiVaNhuongDuong(
        Vector3 huongDuong,
        float tocDoCoSo,
        bool dangTruyDuoi,
        out float heSoTocDo)
    {
        heSoTocDo = 1f;
        Vector3 dir = new Vector3(huongDuong.x, 0f, huongDuong.z);
        return dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.zero;
    }

    public Vector3 LayHuongDiDen(Vector3 viTriDich)
    {
        DatDichAgent(viTriDich, agent != null ? agent.speed : 4f);
        return HuongDiHienTai;
    }

    public bool LaDiemTuanTraTamBoQua(int chiSoDiem) => false;

    public void DanhDauDiemTuanTraTamBoQua(int chiSoDiem)
    {
    }

    public void KichHoatTamNgungKhiHetDiemTuanTra()
    {
    }

    public void ResetTheoDoiKet()
    {
        coDichDaDat = false;
    }

    public bool CapNhatVaKiemTraBiKet(bool dangCoLenhDiChuyen, Vector3 diemDichHienTai, out bool canChuyenDiemTuanTra)
    {
        canChuyenDiemTuanTra = false;
        return false;
    }

    public bool CoDuongThangKhongBiChan(Vector3 diemBatDau, Vector3 diemKetThuc)
    {
        Vector3 huong = diemKetThuc - diemBatDau;
        float khoangCach = huong.magnitude;
        if (khoangCach <= 0.01f) return true;

        return !CoTuongVatCanTheoTia(diemBatDau, huong / khoangCach, khoangCach);
    }

    public void HuyViTriNupHienTai(float thoiGianChoTruocKhiTimLai = 0.4f)
    {
        coViTriNupHopLe = false;
        thoiDiemTimKiemNupTiepTheo = Time.time + Mathf.Max(0.1f, thoiGianChoTruocKhiTimLai);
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
            viTriPlayerKhiChonNup = mucTieu.position;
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

        if (Application.isPlaying && agent != null && agent.enabled && agent.isOnNavMesh && agent.hasPath)
        {
            Vector3[] corners = agent.path.corners;
            if (corners != null && corners.Length > 0)
            {
                Gizmos.color = agent.pathStatus == NavMeshPathStatus.PathComplete ? Color.green : new Color(1f, 0.55f, 0f);
                Vector3 diemTruoc = transform.position + Vector3.up * 0.35f;
                for (int i = 0; i < corners.Length; i++)
                {
                    Vector3 diemNut = corners[i] + Vector3.up * 0.35f;
                    Gizmos.DrawLine(diemTruoc, diemNut);
                    Gizmos.DrawSphere(diemNut, i == corners.Length - 1 ? 0.24f : 0.14f);
                    diemTruoc = diemNut;
                }
            }
        }

        if (Application.isPlaying && coDichDaDat)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(dichDaDat + Vector3.up * 0.35f, 0.28f);
        }

        if (uuTienNupSauTuong && coViTriNupHopLe)
        {
            Gizmos.color = Color.blue;
            Gizmos.DrawWireSphere(viTriNupHienTai + Vector3.up * 0.35f, 0.35f);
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