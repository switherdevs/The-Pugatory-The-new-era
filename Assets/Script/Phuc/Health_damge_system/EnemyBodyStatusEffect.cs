using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
public class EnemyBodyStatusEffect : MonoBehaviour
{
    [Header("Tham Chiếu Model & Thành Phần Quái")]
    [Tooltip("(Transform phần mesh/visual của quái để nghiêng người khi choáng; nếu để trống sẽ tự tìm object con có Renderer)")]
    [SerializeField] private Transform gocModelHienThi;

    [Tooltip("(Tốc độ nội suy nghiêng người khi vào choáng và đứng thẳng lại khi hết choáng)")]
    [SerializeField] private float tocDoXoayMuot = 12f;

    [Tooltip("(Góc nghiêng người khi bị choáng, tính bằng độ)")]
    [SerializeField] private float gocNghiengKhiChoang = 24f;

    private NavMeshAgent dieuHuongNavMesh;
    private RangedEnemyAI aiDanhXa;
    private MeleeEnemyAI aiCanChien;
    private HealthSystem heThongMau;

    private float tocDoNavMeshGoc;
    private bool daLuuTocDoGoc;

    private float thoiGianConLaiLamCham;
    private float heSoTocDoHienTai = 1f;

    private float thoiGianConLaiChoang;
    private bool dangBiChoang;

    public bool DangBiChoang => dangBiChoang;
    public bool DangBiLamCham => thoiGianConLaiLamCham > 0f;
    public float HeSoTocDoHienTai => dangBiChoang ? 0f : heSoTocDoHienTai;

    private void Awake()
    {
        dieuHuongNavMesh = GetComponent<NavMeshAgent>();
        aiDanhXa = GetComponent<RangedEnemyAI>();
        aiCanChien = GetComponent<MeleeEnemyAI>();
        heThongMau = GetComponent<HealthSystem>();

        if (gocModelHienThi == null)
        {
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform con = transform.GetChild(i);
                if (con != null && con.GetComponentInChildren<Renderer>() != null)
                {
                    gocModelHienThi = con;
                    break;
                }
            }
        }

        LuuTocDoGocNeuChuaCo();
    }

    private void LuuTocDoGocNeuChuaCo()
    {
        if (dieuHuongNavMesh != null && !daLuuTocDoGoc)
        {
            tocDoNavMeshGoc = Mathf.Max(0f, dieuHuongNavMesh.speed);
            daLuuTocDoGoc = true;
        }
    }

    public void ApDungLamCham(float heSoTocDo, float thoiGian)
    {
        if (heThongMau != null && heThongMau.DaChet) return;

        LuuTocDoGocNeuChuaCo();

        float heSoAnToan = Mathf.Clamp(heSoTocDo, 0.1f, 1f);
        float thoiGianAnToan = Mathf.Max(0.1f, thoiGian);

        heSoTocDoHienTai = Mathf.Min(heSoTocDoHienTai, heSoAnToan);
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

        // Liên kết trực tiếp vào cơ chế choáng sẵn có của MeleeEnemyAI và RangedEnemyAI
        if (aiCanChien != null && aiCanChien.isActiveAndEnabled)
        {
            aiCanChien.ApplyStun(thoiGianAnToan);
        }

        if (aiDanhXa != null && aiDanhXa.isActiveAndEnabled)
        {
            aiDanhXa.ApplyStun(thoiGianAnToan);
        }

        if (dieuHuongNavMesh != null && dieuHuongNavMesh.enabled && dieuHuongNavMesh.isOnNavMesh)
        {
            dieuHuongNavMesh.velocity = Vector3.zero;
            dieuHuongNavMesh.isStopped = true;
        }

        CapNhatTocDoDiChuyen();
    }

    public void ThongBaoAIKhiBiDanh(float satThuongThucTe, Transform keTanCong = null)
    {
        if (satThuongThucTe <= 0f) return;

        if (aiCanChien != null && aiCanChien.isActiveAndEnabled)
        {
            aiCanChien.OnHitByDamage(satThuongThucTe, keTanCong);
        }

        if (aiDanhXa != null && aiDanhXa.isActiveAndEnabled)
        {
            aiDanhXa.OnHitByDamage(satThuongThucTe, keTanCong);
        }
    }

    private void CapNhatTocDoDiChuyen()
    {
        if (dieuHuongNavMesh == null || !dieuHuongNavMesh.enabled) return;

        LuuTocDoGocNeuChuaCo();

        if (dangBiChoang)
        {
            dieuHuongNavMesh.speed = 0f;
            return;
        }

        if (thoiGianConLaiLamCham > 0f)
        {
            float tocDoCoSo = tocDoNavMeshGoc > 0.01f ? tocDoNavMeshGoc : dieuHuongNavMesh.speed;
            dieuHuongNavMesh.speed = tocDoCoSo * heSoTocDoHienTai;
        }
        else if (tocDoNavMeshGoc > 0.01f && !dieuHuongNavMesh.isStopped)
        {
            // Trả về tốc độ chuẩn khi hết làm chậm nếu AI không tự ép tốc độ khác
            if (Mathf.Abs(dieuHuongNavMesh.speed - (tocDoNavMeshGoc * heSoTocDoHienTai)) < 0.05f)
            {
                dieuHuongNavMesh.speed = tocDoNavMeshGoc;
            }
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
            heSoTocDoHienTai = 1f;
            CapNhatGocNghiengKhiChoang(deltaThoiGian);
            return;
        }

        if (thoiGianConLaiLamCham > 0f)
        {
            thoiGianConLaiLamCham = Mathf.Max(0f, thoiGianConLaiLamCham - deltaThoiGian);
            if (thoiGianConLaiLamCham <= 0f)
            {
                heSoTocDoHienTai = 1f;
            }
        }

        if (dangBiChoang)
        {
            thoiGianConLaiChoang = Mathf.Max(0f, thoiGianConLaiChoang - deltaThoiGian);
            if (thoiGianConLaiChoang <= 0f)
            {
                dangBiChoang = false;
            }
        }

        CapNhatTocDoDiChuyen();
        CapNhatGocNghiengKhiChoang(deltaThoiGian);
    }

    private void CapNhatGocNghiengKhiChoang(float deltaThoiGian)
    {
        if (gocModelHienThi == null) return;

        Quaternion gocMucTieu = dangBiChoang
            ? Quaternion.Euler(gocNghiengKhiChoang, 0f, 0f)
            : Quaternion.identity;

        float heSoNoiSuy = 1f - Mathf.Exp(-tocDoXoayMuot * deltaThoiGian);
        gocModelHienThi.localRotation = Quaternion.Slerp(
            gocModelHienThi.localRotation,
            gocMucTieu,
            heSoNoiSuy
        );
    }
}