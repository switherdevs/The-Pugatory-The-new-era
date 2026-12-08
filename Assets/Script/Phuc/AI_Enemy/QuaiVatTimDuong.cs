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
    [SerializeField] private float banKinhLayMauNavMesh = 2.0f;
    [TagDropdown]
    [SerializeField] private string tagTuongVatCan = "Wall";
    [SerializeField] private float doCaoKiemTra = 0.9f;
    [SerializeField] private float nguongToiDich = 0.7f;
    [SerializeField] private float khoangCachGiuTuong = 0.65f;

    [Header("2. Cap Nhat Dich & Map Rong")]
    [SerializeField] private float tanSuatCapNhatDich = 0.15f;
    [SerializeField] private float nguongDichChuyenTinhLai = 1.0f;
    [SerializeField] private float nguongChenhLechDoCaoLayMau = 3.5f;

    [Header("3. Tim Vi Tri Ban (Cho Quai Tam Xa)")]
    [SerializeField] private bool uuTienNupSauTuong = true;
    [SerializeField] private float banKinhTimViTriNup = 9f;
    [SerializeField] private int soHuongQuetViTriNup = 16;
    [SerializeField] private float thoiGianChoDoiViTriNup = 2.0f;

    [Header("4. Do Vuc & Xuong Cho Thap Hon")]
    [SerializeField] private bool batDoVucPhiaTruoc = true;
    [SerializeField] private bool choPhepXuongChoThapHon = true;
    [SerializeField] private LayerMask lopMatDatVuc = ~0;
    [SerializeField] private float khoangCachDoPhiaTruoc = 0.8f;
    [SerializeField] private float doSauVucToiDa = 80f;
    [SerializeField] private float nguongChenhCaoTangThap = 2.2f;

    [Header("5. Hien Thi Gizmos & Tham Chieu")]
    [SerializeField] private bool batDebugDuongDi = true;
    [SerializeField] private CheDoHienThiGizmosDuongDi cheDoHienThiGizmos = CheDoHienThiGizmosDuongDi.TatCaQuai;
    [SerializeField] private HealthSystem heThongMauCuaQuai;
    [SerializeField] private QuaiVatChieuCao boChieuCao;

    private static readonly RaycastHit[] RaycastTuongBuffer = new RaycastHit[16];
    private static readonly RaycastHit[] RaycastVucBuffer = new RaycastHit[16];
    private static readonly RaycastHit[] RaycastBanTrungBuffer = new RaycastHit[16];

    private Collider[] cacColliderCuaQuai;
    private NavMeshPath duongTamKiemTra;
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
    private Vector3 viTriDongBoTruocDo = Vector3.zero;
    private bool daKhoiTaoViTriDongBo = false;

    public NavMeshAgent Agent => agent;

    public Vector3 HuongDiHienTai
    {
        get
        {
            if (agent == null || !agent.enabled || !agent.isOnNavMesh) return Vector3.zero;
            if (agent.pathStatus == NavMeshPathStatus.PathInvalid) return Vector3.zero;

            if (agent.hasPath && agent.path.corners.Length > 1)
            {
                Vector3[] corners = agent.path.corners;
                for (int i = 1; i < corners.Length; i++)
                {
                    Vector3 huongNut = corners[i] - transform.position;
                    huongNut.y = 0f;
                    if (huongNut.sqrMagnitude > 0.09f)
                    {
                        return huongNut.normalized;
                    }
                }
            }

            Vector3 toTarget = agent.steeringTarget - transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude > 0.0025f) return toTarget.normalized;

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
            if (agent.pathStatus == NavMeshPathStatus.PathPartial)
            {
                if (!agent.hasPath || agent.path.corners.Length == 0) return true;
                Vector3 nutCuoi = agent.path.corners[agent.path.corners.Length - 1];
                if (nutCuoi.y > transform.position.y + 0.25f) return false;
                Vector3 lech = nutCuoi - transform.position;
                lech.y = 0f;
                return lech.sqrMagnitude <= Mathf.Max(0.35f, nguongToiDich) * Mathf.Max(0.35f, nguongToiDich);
            }
            return false;
        }
    }

    public TrangThaiMatDatPhiaTruoc TrangThaiMatDatHienTai => trangThaiMatDatHienTai;

    private void DamBaoAgent()
    {
        if (agent == null) agent = GetComponent<NavMeshAgent>();
        if (duongTamKiemTra == null) duongTamKiemTra = new NavMeshPath();
        if (agent != null)
        {
            agent.stoppingDistance = Mathf.Max(0.1f, nguongToiDich);
            agent.updatePosition = false;
            agent.updateRotation = false;
        }
    }

    private bool CoDuongDiCungVungNavMesh(Vector3 diemDich)
    {
        if (agent == null || !agent.enabled || !agent.isOnNavMesh) return false;
        if (duongTamKiemTra == null) duongTamKiemTra = new NavMeshPath();

        if (!NavMesh.CalculatePath(transform.position, diemDich, agent.areaMask, duongTamKiemTra))
        {
            return false;
        }

        if (duongTamKiemTra.status == NavMeshPathStatus.PathInvalid)
        {
            return false;
        }

        if (duongTamKiemTra.corners != null && duongTamKiemTra.corners.Length > 0)
        {
            Vector3 nutCuoi = duongTamKiemTra.corners[duongTamKiemTra.corners.Length - 1];
            float chenhYSoVoiQuai = Mathf.Abs(nutCuoi.y - transform.position.y);
            float chenhYSoVoiDich = Mathf.Abs(nutCuoi.y - diemDich.y);
            float nguongGioiHan = Mathf.Max(nguongChenhLechDoCaoLayMau, 4.0f);
            if (chenhYSoVoiDich > nguongGioiHan && chenhYSoVoiQuai > nguongGioiHan)
            {
                return false;
            }
        }

        return true;
    }

    public void DongBoViTriVoiTheThuc()
    {
        if (agent == null || !agent.enabled) return;

        bool biKeoHoacDichChuyenManh = daKhoiTaoViTriDongBo &&
            Vector3.Distance(viTriDongBoTruocDo, transform.position) > Mathf.Max(2.5f, banKinhLayMauNavMesh);

        if (!agent.isOnNavMesh || biKeoHoacDichChuyenManh)
        {
            float rGan = Mathf.Clamp(Mathf.Max(0.65f, banKinhLayMauNavMesh * 0.45f), 0.65f, 1.25f);
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, rGan, agent.areaMask))
            {
                if (Mathf.Abs(hit.position.y - transform.position.y) <= Mathf.Max(2.0f, nguongChenhLechDoCaoLayMau * 0.75f))
                {
                    agent.Warp(hit.position);
                    if (biKeoHoacDichChuyenManh)
                    {
                        coDichDaDat = false;
                        coViTriNupHopLe = false;
                        thoiDiemCapNhatTiepTheo = 0f;
                    }
                    viTriDongBoTruocDo = transform.position;
                    daKhoiTaoViTriDongBo = true;
                    return;
                }
            }
        }

        if (agent.isOnNavMesh)
        {
            agent.nextPosition = transform.position;
        }

        viTriDongBoTruocDo = transform.position;
        daKhoiTaoViTriDongBo = true;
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

    public bool CoTuongGanTrongKhoangCach(Vector3 huongKiemTra, float khoangCachKiemTra, out Vector3 phapTuyenTuongGanNhat)
    {
        phapTuyenTuongGanNhat = Vector3.zero;
        if (!CoCauHinhTuongVatCan()) return false;

        Vector3 dir = new Vector3(huongKiemTra.x, 0f, huongKiemTra.z);
        if (dir.sqrMagnitude <= 0.0001f)
        {
            dir = new Vector3(transform.forward.x, 0f, transform.forward.z);
            if (dir.sqrMagnitude <= 0.0001f) dir = Vector3.forward;
        }
        dir.Normalize();

        float yChan = LayDoCaoChanQuai();
        float rThan = LayBanKinhThanThucTe();
        float khoangDemTuong = Mathf.Max(0.25f, khoangCachGiuTuong);
        float doDaiTia = Mathf.Max(0.3f, khoangCachKiemTra + rThan + khoangDemTuong);
        Vector3 diemBatDau = new Vector3(transform.position.x, yChan + Mathf.Max(0.35f, doCaoKiemTra * 0.65f), transform.position.z);

        Vector3[] cacHuong =
        {
            dir,
            Quaternion.AngleAxis(32f * chieuQuetUuTien, Vector3.up) * dir,
            Quaternion.AngleAxis(-32f * chieuQuetUuTien, Vector3.up) * dir
        };

        float kcGanNhat = float.MaxValue;
        bool coTuong = false;

        for (int h = 0; h < cacHuong.Length; h++)
        {
            float heSoTia = h == 0 ? 1f : 0.85f;
            int soHit = Physics.RaycastNonAlloc(diemBatDau, cacHuong[h], RaycastTuongBuffer, doDaiTia * heSoTia, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < soHit; i++)
            {
                RaycastHit hit = RaycastTuongBuffer[i];
                if (!LaColliderTuongVatCan(hit.collider, yChan, hit.point)) continue;
                if (hit.distance < kcGanNhat)
                {
                    kcGanNhat = hit.distance;
                    Vector3 n = new Vector3(hit.normal.x, 0f, hit.normal.z);
                    if (n.sqrMagnitude <= 0.0001f) n = -cacHuong[h];
                    phapTuyenTuongGanNhat = n.normalized;
                    coTuong = true;
                }
            }
        }

        return coTuong && kcGanNhat <= rThan + khoangDemTuong;
    }

    public bool TinhHuongTranhTuongVaGiuKhoangCach(Vector3 huongMongMuon, out Vector3 huongDaBe)
    {
        huongDaBe = huongMongMuon;
        Vector3 dir = new Vector3(huongMongMuon.x, 0f, huongMongMuon.z);
        if (dir.sqrMagnitude <= 0.0001f) return false;
        dir.Normalize();

        if (!CoTuongGanTrongKhoangCach(dir, khoangCachDoPhiaTruoc, out Vector3 phapTuyenTuong))
        {
            huongDaBe = dir;
            return true;
        }

        Vector3 huongTruot = dir - phapTuyenTuong * Vector3.Dot(dir, phapTuyenTuong);
        huongTruot.y = 0f;
        if (huongTruot.sqrMagnitude > 0.01f)
        {
            huongTruot.Normalize();
            Vector3 huongKetHop = (huongTruot * 0.75f + phapTuyenTuong * 0.55f);
            huongKetHop.y = 0f;
            if (huongKetHop.sqrMagnitude > 0.001f)
            {
                huongKetHop.Normalize();
                if (!CoTuongGanTrongKhoangCach(huongKetHop, khoangCachDoPhiaTruoc * 0.75f, out _))
                {
                    huongDaBe = huongKetHop;
                    return true;
                }
            }
        }

        int[] cacGoc = { 45, -45, 75, -75, 110, -110, 145, -145 };
        for (int i = 0; i < cacGoc.Length; i++)
        {
            Vector3 ungVien = Quaternion.AngleAxis(cacGoc[i] * chieuQuetUuTien, Vector3.up) * dir;
            ungVien.y = 0f;
            ungVien.Normalize();
            if (!CoTuongGanTrongKhoangCach(ungVien, khoangCachDoPhiaTruoc * 0.75f, out _))
            {
                huongDaBe = ungVien;
                return true;
            }
        }

        if (phapTuyenTuong.sqrMagnitude > 0.001f)
        {
            huongDaBe = phapTuyenTuong;
            return true;
        }

        return false;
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

        float banKinhQuet = Mathf.Clamp(Mathf.Min(tamBanToiDa * 0.55f, banKinhTimViTriNup), 2.0f, 6.5f);
        float banKinhSampleAnToan = Mathf.Clamp(Mathf.Max(0.5f, banKinhLayMauNavMesh * 0.45f), 0.5f, 1.0f);
        float nguongChenhYAnToan = Mathf.Clamp(nguongChenhLechDoCaoLayMau * 0.65f, 1.2f, 2.5f);
        float diemTotNhat = float.MinValue;
        Vector3 ungVienTotNhat = Vector3.zero;
        bool timThay = false;
        int mask = agent != null ? agent.areaMask : NavMesh.AllAreas;
        int soVong = Mathf.Clamp(soHuongQuetViTriNup + 8, 16, 32);

        for (int i = 0; i < soVong; i++)
        {
            float gocRad = (gocLechQuetRieng + i * (360f / soVong) * chieuQuetUuTien) * Mathf.Deg2Rad;
            float r = banKinhQuet * (0.25f + 0.75f * ((i % 4) / 3f));
            Vector3 ungVien = transform.position + new Vector3(Mathf.Cos(gocRad) * r, 0f, Mathf.Sin(gocRad) * r);

            if (!NavMesh.SamplePosition(ungVien, out NavMeshHit hit, banKinhSampleAnToan, mask)) continue;
            if (Mathf.Abs(hit.position.y - transform.position.y) > nguongChenhYAnToan) continue;
            if (!CoDuongDiCungVungNavMesh(hit.position)) continue;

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
            float diemSo = 150f - kcTuQuai * 2.2f - Mathf.Abs(kcMucTieu - boTanCong.PreferredCombatDistance) * 1.5f;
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

    public bool CoHuongDiAnToanKhongVuc(Vector3 huongMongMuon, out Vector3 huongAnToan, out bool canXuongChoThapHon)
    {
        huongAnToan = Vector3.zero;
        canXuongChoThapHon = false;

        Vector3 dir = new Vector3(huongMongMuon.x, 0f, huongMongMuon.z);
        if (dir.sqrMagnitude <= 0.0001f) return false;
        dir.Normalize();

        if (!batDoVucPhiaTruoc)
        {
            huongAnToan = dir;
            return true;
        }

        TrangThaiMatDatPhiaTruoc kqChinh = KiemTraMatDatTheoHuongDi(dir);
        if (kqChinh == TrangThaiMatDatPhiaTruoc.CoMatDat)
        {
            huongAnToan = dir;
            return true;
        }

        if (kqChinh == TrangThaiMatDatPhiaTruoc.CoTheRoiTangThap && choPhepXuongChoThapHon)
        {
            if (boChieuCao == null || boChieuCao.KiemTraCoTheXuongChoThapHon(dir, out _, out _))
            {
                huongAnToan = dir;
                canXuongChoThapHon = true;
                return true;
            }
        }

        for (int i = 1; i <= 8; i++)
        {
            float goc = i * 25f * chieuQuetUuTien;
            Vector3 huongLech = Quaternion.AngleAxis(goc, Vector3.up) * dir;
            huongLech.y = 0f;
            huongLech.Normalize();

            TrangThaiMatDatPhiaTruoc kqLech = KiemTraMatDatTheoHuongDi(huongLech);
            if (kqLech == TrangThaiMatDatPhiaTruoc.CoMatDat)
            {
                huongAnToan = huongLech;
                return true;
            }
            if (kqLech == TrangThaiMatDatPhiaTruoc.CoTheRoiTangThap && choPhepXuongChoThapHon)
            {
                if (boChieuCao == null || boChieuCao.KiemTraCoTheXuongChoThapHon(huongLech, out _, out _))
                {
                    huongAnToan = huongLech;
                    canXuongChoThapHon = true;
                    return true;
                }
            }

            Vector3 huongDoi = Quaternion.AngleAxis(-goc, Vector3.up) * dir;
            huongDoi.y = 0f;
            huongDoi.Normalize();

            TrangThaiMatDatPhiaTruoc kqDoi = KiemTraMatDatTheoHuongDi(huongDoi);
            if (kqDoi == TrangThaiMatDatPhiaTruoc.CoMatDat)
            {
                huongAnToan = huongDoi;
                return true;
            }
            if (kqDoi == TrangThaiMatDatPhiaTruoc.CoTheRoiTangThap && choPhepXuongChoThapHon)
            {
                if (boChieuCao == null || boChieuCao.KiemTraCoTheXuongChoThapHon(huongDoi, out _, out _))
                {
                    huongAnToan = huongDoi;
                    canXuongChoThapHon = true;
                    return true;
                }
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
        viTriDongBoTruocDo = transform.position;
        daKhoiTaoViTriDongBo = true;
    }

    private void OnValidate()
    {
        if (string.IsNullOrEmpty(tagTuongVatCan)) tagTuongVatCan = "Wall";
        banKinhLayMauNavMesh = Mathf.Clamp(banKinhLayMauNavMesh, 0.25f, 12.0f);
        doCaoKiemTra = Mathf.Max(0.1f, doCaoKiemTra);
        nguongToiDich = Mathf.Max(0.1f, nguongToiDich);
        khoangCachGiuTuong = Mathf.Clamp(khoangCachGiuTuong, 0.15f, 3.0f);
        tanSuatCapNhatDich = Mathf.Max(0.05f, tanSuatCapNhatDich);
        nguongDichChuyenTinhLai = Mathf.Max(0.2f, nguongDichChuyenTinhLai);
        nguongChenhLechDoCaoLayMau = Mathf.Max(0.5f, nguongChenhLechDoCaoLayMau);
        banKinhTimViTriNup = Mathf.Clamp(banKinhTimViTriNup, 1.5f, 20.0f);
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

        if (agent == null || !agent.enabled) return;
        DongBoViTriVoiTheThuc();
        if (!agent.isOnNavMesh) return;

        agent.isStopped = false;
        agent.speed = Mathf.Max(0.1f, tocDo);

        bool mucTieuCaoHon = viTriDich.y > transform.position.y + 0.5f;
        float nguongTinhLai = mucTieuCaoHon ? Mathf.Min(nguongDichChuyenTinhLai, 0.45f) : Mathf.Max(0.2f, nguongDichChuyenTinhLai);
        float nhipCapNhat = mucTieuCaoHon ? Mathf.Min(tanSuatCapNhatDich, 0.08f) : Mathf.Max(0.05f, tanSuatCapNhatDich);
        bool dichThayDoi = !coDichDaDat || Vector3.Distance(dichDaDat, viTriDich) > nguongTinhLai;
        if (Time.time >= thoiDiemCapNhatTiepTheo || dichThayDoi)
        {
            thoiDiemCapNhatTiepTheo = Time.time + nhipCapNhat;
            Vector3 diemNav = ChuanHoaDichTheoMatDat(viTriDich, mucTieuCaoHon);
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
            DongBoViTriVoiTheThuc();
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
        }
    }

    public bool DaToiDiem(Vector3 viTriDich)
    {
        Vector3 lech = viTriDich - transform.position;
        float chenhY = Mathf.Abs(viTriDich.y - transform.position.y);
        lech.y = 0f;
        if (lech.sqrMagnitude <= nguongToiDich * nguongToiDich && chenhY <= 1.0f) return true;

        if (agent != null && agent.enabled && agent.isOnNavMesh && !agent.pathPending && agent.hasPath)
        {
            if (agent.pathStatus == NavMeshPathStatus.PathPartial && viTriDich.y > transform.position.y + 0.75f)
            {
                return false;
            }
            return agent.remainingDistance <= Mathf.Max(nguongToiDich, agent.stoppingDistance);
        }
        return false;
    }

    public Vector3 ChuanHoaDichTheoMatDat(Vector3 viTriMucTieu, bool mucTieuTrenKhong = false)
    {
        int mask = agent != null ? agent.areaMask : NavMesh.AllAreas;
        float banKinhMau = Mathf.Clamp(Mathf.Max(0.55f, banKinhLayMauNavMesh * 0.6f), 0.55f, 1.5f);
        float nguongY = Mathf.Clamp(nguongChenhLechDoCaoLayMau * 0.7f, 1.2f, 2.8f);

        if (NavMesh.SamplePosition(viTriMucTieu, out NavMeshHit hit, banKinhMau, mask))
        {
            float chenhY = Mathf.Abs(hit.position.y - viTriMucTieu.y);
            if (chenhY <= nguongY)
            {
                return hit.position;
            }
        }

        Vector3 diemQuetDat = viTriMucTieu + Vector3.up * 0.5f;
        int maskDat = LayMaskMatDatHopLe();
        int soHit = Physics.RaycastNonAlloc(diemQuetDat, Vector3.down, RaycastVucBuffer, 12f, maskDat, QueryTriggerInteraction.Ignore);
        float yDat = float.MinValue;
        bool coDat = false;

        for (int i = 0; i < soHit; i++)
        {
            RaycastHit h = RaycastVucBuffer[i];
            if (h.collider == null || h.collider.isTrigger || LaColliderCuaChinhQuai(h.collider)) continue;
            if (Mathf.Abs(h.point.y - viTriMucTieu.y) <= nguongY && h.point.y > yDat)
            {
                yDat = h.point.y;
                coDat = true;
            }
        }

        if (coDat)
        {
            Vector3 diemTrenDat = new Vector3(viTriMucTieu.x, yDat + 0.1f, viTriMucTieu.z);
            if (NavMesh.SamplePosition(diemTrenDat, out NavMeshHit hitDat, banKinhMau, mask) &&
                Mathf.Abs(hitDat.position.y - yDat) <= 1.2f)
            {
                return hitDat.position;
            }
        }

        if (NavMesh.SamplePosition(viTriMucTieu, out NavMeshHit hitRong, banKinhMau * 1.15f, mask) &&
            Mathf.Abs(hitRong.position.y - viTriMucTieu.y) <= nguongY)
        {
            return hitRong.position;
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

        if (Application.isPlaying && agent != null && agent.enabled)
        {
            if (!agent.isOnNavMesh)
            {
                Gizmos.color = Color.red;
                Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.45f, 0.4f);
            }
            else if (agent.hasPath)
            {
                Vector3[] corners = agent.path.corners;
                if (corners != null && corners.Length > 0)
                {
                    Gizmos.color = agent.pathStatus == NavMeshPathStatus.PathComplete
                        ? Color.green
                        : (agent.pathStatus == NavMeshPathStatus.PathPartial ? new Color(1f, 0.55f, 0f) : Color.red);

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
            else if (coDichDaDat)
            {
                Gizmos.color = new Color(1f, 0.8f, 0.1f, 0.85f);
                Gizmos.DrawLine(transform.position + Vector3.up * 0.35f, dichDaDat + Vector3.up * 0.35f);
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