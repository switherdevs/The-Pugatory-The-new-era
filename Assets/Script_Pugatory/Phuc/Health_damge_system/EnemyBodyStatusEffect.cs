using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Single authority for every body-state effect on an enemy: temporary slow (leg hits), stun
/// (body burst / head hit) and the permanent cripple (accumulated leg hits).
///
/// Ownership rules (nothing else may bypass these):
///  * This component is the ONLY writer of NavMeshAgent.speed and of the stun stop flag. Other
///    systems declare the speed they want (EnemyAI.SetDesiredAgentSpeed -> DatTocDoMongMuon) and
///    this component multiplies it by the active state factor, so slow/cripple/stun can never be
///    clobbered by EnemyAI, the squad coordinator or the cover controller.
///  * EnemyNavMover checks DangKhoaDiChuyen before clearing isStopped, so an AI movement request
///    can never un-freeze a stunned unit.
///  * Posture is composed in one place (CapNhatGocNghieng) from the stun tilt plus the permanent
///    cripple lean, so both can be active at once without fighting over localRotation.
/// </summary>
public class EnemyBodyStatusEffect : MonoBehaviour
{
    [Header("Tham Chiếu Model & Thành Phần Quái")]
    [Tooltip("(Transform phần mesh/visual của quái để nghiêng người khi choáng/gãy chân; nếu để trống sẽ tự tìm object con có Renderer và KHÔNG mang Collider)")]
    [SerializeField] private Transform gocModelHienThi;

    [Tooltip("(Tốc độ nội suy nghiêng người khi vào choáng và đứng thẳng lại khi hết choáng)")]
    [SerializeField] private float tocDoXoayMuot = 12f;

    [Tooltip("(Góc nghiêng người khi bị choáng, tính bằng độ)")]
    [SerializeField] private float gocNghiengKhiChoang = 24f;

    [Header("Gãy Chân Vĩnh Viễn Khi Trúng Chân Tích Luỹ")]
    [Tooltip("(Số phát bắn vào Chân tích luỹ để chuyển sang gãy chân vĩnh viễn. Cân theo HP/damage thực tế: HP 100, ranged 8 / melee 10 sát thương mỗi phát, hệ số chân 0.65 -> 3 phát = ~15.6 máu)")]
    [SerializeField] private int soPhatChanDeGayChan = 3;

    [Tooltip("(Khoảng thời gian tối thiểu giữa 2 phát được tính vào tiến trình gãy chân, tính bằng giây - chống một loạt đạn cùng frame cộng dồn tức thời)")]
    [SerializeField] private float thoiGianHoiGiuaHaiPhatChan = 0.1f;

    [Tooltip("(Hệ số tốc độ còn lại khi đã gãy chân vĩnh viễn; 0.45 = còn 45% tốc độ)")]
    [Range(0.05f, 1f)]
    [SerializeField] private float heSoTocDoKhiGayChan = 0.45f;

    [Tooltip("(Góc nghiêng thân trước khi gãy chân vĩnh viễn, tính bằng độ)")]
    [SerializeField] private float gocNghiengKhiGayChan = 12f;

    [Tooltip("(Góc nghiêng ngang khi gãy chân vĩnh viễn, tính bằng độ)")]
    [SerializeField] private float gocNghiengNgangKhiGayChan = 8f;

    [Header("Debug")]
    [Tooltip("(Bật để log ra Console khi gãy chân / hồi choáng)")]
    [SerializeField] private bool logSuKien = false;

    private NavMeshAgent dieuHuongNavMesh;
    private HealthSystem heThongMau;

    private float tocDoNavMeshGoc;
    private bool daLuuTocDoGoc;

    // -1 = chưa ai khai báo -> dùng tốc độ gốc của NavMeshAgent (hành vi cũ).
    private float tocDoMongMuon = -1f;

    private float thoiGianConLaiLamCham;
    private float heSoLamCham = 1f;

    private float thoiGianConLaiChoang;
    private bool dangBiChoang;

    private bool dangBiGayChan;
    private int demPhatChan;
    private float mocPhatChanCuoi = -999f;

    private Quaternion gocXoayGocModel = Quaternion.identity;
    private bool daLuuGocXoayModel;

    public bool DangBiChoang => dangBiChoang;
    public bool DangBiLamCham => thoiGianConLaiLamCham > 0f;
    public bool DangBiGayChan => dangBiGayChan;

    /// <summary>Số phát trúng Chân đã tích luỹ (chỉ đọc, dùng cho debug / test).</summary>
    public int DemPhatChan => demPhatChan;

    /// <summary>Số phát trúng Chân cần thiết để gãy chân vĩnh viễn.</summary>
    public int SoPhatChanCanThiet => Mathf.Max(1, soPhatChanDeGayChan);

    /// <summary>True khi trạng thái đang khoá di chuyển (choáng). NavMeshAgent không được mở khoá.</summary>
    public bool DangKhoaDiChuyen => dangBiChoang;

    /// <summary>Hệ số tốc độ cuối cùng đang áp lên NavMeshAgent (0 khi choáng).</summary>
    public float HeSoTocDoHienTai
    {
        get
        {
            if (dangBiChoang)
            {
                return 0f;
            }

            float heSo = Mathf.Clamp(heSoLamCham, 0.05f, 1f);
            if (dangBiGayChan)
            {
                heSo = Mathf.Min(heSo, Mathf.Clamp(heSoTocDoKhiGayChan, 0.05f, 1f));
            }
            return heSo;
        }
    }

    private bool CoTheDieuKhienNavMesh()
    {
        return dieuHuongNavMesh != null && dieuHuongNavMesh.isActiveAndEnabled && dieuHuongNavMesh.isOnNavMesh;
    }

    private void Awake()
    {
        dieuHuongNavMesh = GetComponent<NavMeshAgent>();
        heThongMau = GetComponent<HealthSystem>();

        TuTimModelHienThi();
        LuuTocDoGocNeuChuaCo();
        LuuGocXoayGocModel();
    }

    /// <summary>
    /// Fallback auto-find. Prefers a child that has a Renderer but NO Collider, so the posture
    /// tilt never rotates a hitbox collider (the previous "first child with a Renderer" rule
    /// could bind a collider holder and move the enemy's hitboxes).
    /// </summary>
    private void TuTimModelHienThi()
    {
        if (gocModelHienThi != null)
        {
            return;
        }

        Transform duPhong = null;
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform con = transform.GetChild(i);
            if (con == null || con.GetComponentInChildren<Renderer>() == null)
            {
                continue;
            }

            if (con.GetComponentInChildren<Collider>() == null)
            {
                gocModelHienThi = con;
                return;
            }

            if (duPhong == null)
            {
                duPhong = con;
            }
        }

        gocModelHienThi = duPhong;
    }

    private void LuuTocDoGocNeuChuaCo()
    {
        if (dieuHuongNavMesh != null && !daLuuTocDoGoc)
        {
            tocDoNavMeshGoc = Mathf.Max(0f, dieuHuongNavMesh.speed);
            daLuuTocDoGoc = true;
        }
    }

    private void LuuGocXoayGocModel()
    {
        if (gocModelHienThi != null && !daLuuGocXoayModel)
        {
            gocXoayGocModel = gocModelHienThi.localRotation;
            daLuuGocXoayModel = true;
        }
    }

    /// <summary>
    /// Khai báo tốc độ cơ sở mà AI/controller muốn chạy (CHƯA nhân hệ số trạng thái).
    /// Đây là cửa duy nhất để hệ thống khác điều khiển tốc độ: component này sẽ tự nhân
    /// với HeSoTocDoHienTai (chậm / gãy chân / choáng).
    /// </summary>
    public void DatTocDoMongMuon(float tocDo)
    {
        float anToan = Mathf.Max(0f, tocDo);
        if (Mathf.Abs(tocDoMongMuon - anToan) < 0.001f)
        {
            return;
        }

        tocDoMongMuon = anToan;
        CapNhatTocDoDiChuyen();
    }

    public void ApDungLamCham(float heSoTocDo, float thoiGian)
    {
        if (heThongMau != null && heThongMau.DaChet) return;

        LuuTocDoGocNeuChuaCo();

        float heSoAnToan = Mathf.Clamp(heSoTocDo, 0.1f, 1f);
        float thoiGianAnToan = Mathf.Max(0.1f, thoiGian);

        heSoLamCham = Mathf.Min(heSoLamCham, heSoAnToan);
        thoiGianConLaiLamCham = Mathf.Max(thoiGianConLaiLamCham, thoiGianAnToan);

        CapNhatTocDoDiChuyen();
    }

    public void ApDungChoang(float thoiGian)
    {
        if (heThongMau != null && heThongMau.DaChet) return;

        LuuTocDoGocNeuChuaCo();

        float thoiGianAnToan = Mathf.Max(0.1f, thoiGian);
        thoiGianConLaiChoang = Mathf.Max(thoiGianConLaiChoang, thoiGianAnToan);
        dangBiChoang = true;

        if (CoTheDieuKhienNavMesh())
        {
            dieuHuongNavMesh.velocity = Vector3.zero;
            dieuHuongNavMesh.isStopped = true;
        }

        CapNhatTocDoDiChuyen();
    }

    /// <summary>
    /// Ghi nhận một phát bắn trúng Chân. Trả về true khi con quái đã / vừa bị gãy chân vĩnh viễn
    /// (caller khi đó không cần áp dụng thêm làm chậm tạm thời nữa).
    /// </summary>
    public bool GhiNhanTrungChan()
    {
        if (heThongMau != null && heThongMau.DaChet) return false;
        if (dangBiGayChan) return true;

        float thoiGianHienTai = Time.time;
        if (demPhatChan > 0 && thoiGianHienTai - mocPhatChanCuoi < Mathf.Max(0f, thoiGianHoiGiuaHaiPhatChan))
        {
            return false; // cùng một loạt đạn: không cộng dồn tức thời
        }

        mocPhatChanCuoi = thoiGianHienTai;
        demPhatChan++;

        if (demPhatChan >= SoPhatChanCanThiet)
        {
            ApDungGayChan();
            return true;
        }

        return false;
    }

    /// <summary>
    /// Gãy chân vĩnh viễn: idempotent (gọi lại nhiều lần không nhân hệ số), không tự hồi.
    /// </summary>
    public bool ApDungGayChan()
    {
        if (heThongMau != null && heThongMau.DaChet) return false;
        if (dangBiGayChan) return false;

        dangBiGayChan = true;
        LuuTocDoGocNeuChuaCo();
        CapNhatTocDoDiChuyen();

        // Báo cho EnemyAI tính lại khoảng dừng chiến đấu (melee được cộng thêm tầm với).
        EnemyAI ai = GetComponent<EnemyAI>();
        if (ai != null)
        {
            ai.RefreshCombatStoppingDistance();
        }

        if (logSuKien)
        {
            Debug.Log("[BodyStatus] " + name + " bi gay chan vinh vien sau " + demPhatChan + " phat vao chan.");
        }

        return true;
    }

    public void KhoiPhucGayChan()
    {
        if (!dangBiGayChan && demPhatChan == 0)
        {
            return;
        }

        dangBiGayChan = false;
        demPhatChan = 0;
        mocPhatChanCuoi = -999f;
        CapNhatTocDoDiChuyen();

        EnemyAI ai = GetComponent<EnemyAI>();
        if (ai != null)
        {
            ai.RefreshCombatStoppingDistance();
        }

        if (logSuKien)
        {
            Debug.Log("[BodyStatus] " + name + " duoc hoi phuc gay chan.");
        }
    }

    public void ThongBaoAIKhiBiDanh(Transform keTanCong = null)
    {
        EnemyAI ai = GetComponent<EnemyAI>();
        if (ai != null)
        {
            EnemyMedicController.ThongBaoBiDanh(ai, keTanCong);
        }
    }

    private void CapNhatTocDoDiChuyen()
    {
        if (!CoTheDieuKhienNavMesh()) return;

        LuuTocDoGocNeuChuaCo();

        float tocDoCoSo = tocDoMongMuon >= 0f ? tocDoMongMuon : tocDoNavMeshGoc;
        if (tocDoCoSo <= 0.01f) return;

        float tocDoMucTieu = tocDoCoSo * HeSoTocDoHienTai;
        if (Mathf.Abs(dieuHuongNavMesh.speed - tocDoMucTieu) > 0.01f)
        {
            dieuHuongNavMesh.speed = tocDoMucTieu;
        }
    }

    private void Update()
    {
        float deltaThoiGian = Mathf.Min(Time.deltaTime, 0.05f);
        if (deltaThoiGian <= 0f) return;

        if (heThongMau != null && heThongMau.DaChet)
        {
            dangBiChoang = false;
            thoiGianConLaiChoang = 0f;
            thoiGianConLaiLamCham = 0f;
            heSoLamCham = 1f;
            CapNhatGocNghieng(deltaThoiGian);
            return;
        }

        if (thoiGianConLaiLamCham > 0f)
        {
            thoiGianConLaiLamCham = Mathf.Max(0f, thoiGianConLaiLamCham - deltaThoiGian);
            if (thoiGianConLaiLamCham <= 0f)
            {
                heSoLamCham = 1f;
            }
        }

        if (dangBiChoang)
        {
            thoiGianConLaiChoang = Mathf.Max(0f, thoiGianConLaiChoang - deltaThoiGian);
            if (thoiGianConLaiChoang <= 0f)
            {
                dangBiChoang = false;
                if (CoTheDieuKhienNavMesh())
                {
                    dieuHuongNavMesh.isStopped = false;
                }
            }
        }

        CapNhatTocDoDiChuyen();
        CapNhatGocNghieng(deltaThoiGian);
    }

    /// <summary>
    /// Trạng thái tư thế: nghiêng do choáng + nghiêng do gãy chân được CỘNG dồn và áp trong
    /// đúng một chỗ, nên hai hiệu ứng không giành nhau localRotation của model.
    /// </summary>
    private void CapNhatGocNghieng(float deltaThoiGian)
    {
        if (gocModelHienThi == null) return;
        if (!daLuuGocXoayModel) LuuGocXoayGocModel();

        float nghiengDoc = (dangBiChoang ? gocNghiengKhiChoang : 0f)
            + (dangBiGayChan ? gocNghiengKhiGayChan : 0f);
        float nghiengNgang = dangBiGayChan ? gocNghiengNgangKhiGayChan : 0f;

        Quaternion gocMucTieu = gocXoayGocModel * Quaternion.Euler(nghiengDoc, 0f, nghiengNgang);

        float heSoNoiSuy = 1f - Mathf.Exp(-tocDoXoayMuot * deltaThoiGian);
        gocModelHienThi.localRotation = Quaternion.Slerp(
            gocModelHienThi.localRotation,
            gocMucTieu,
            heSoNoiSuy
        );
    }
}
