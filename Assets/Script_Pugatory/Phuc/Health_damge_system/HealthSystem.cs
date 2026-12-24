using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;
using UnityEngine.AI;
using UnityEngine.Animations;

public class HealthSystem : MonoBehaviour
{
    public enum LoaiDoiTuong
    {
        NguoiChoi,
        QuaiVat
    }

    public enum HuongNgaKhiChet
    {
        TuDong,
        RaTruoc,
        RaSau
    }

    private static readonly string[] TuKhoaTatKhiChet =
    {
        "attack", "controller", "movement", "switcher", "weapon", "shooter",
        "camera", "ai", "look", "aim", "head", "neck", "track", "sensor",
        "ik", "constraint", "turret", "face", "orient", "rigbuilder"
    };

    [Header("1. Thiết lập Phe & Máu cơ bản")]
    [Tooltip("Chọn đối tượng này là Người chơi hay Quái vật.")]
    [SerializeField] private LoaiDoiTuong loaiDoiTuong = LoaiDoiTuong.QuaiVat;

    [Tooltip("Lượng máu tối đa.")]
    [SerializeField] private float mauToiDa = 100f;

    [Tooltip("Lượng máu hiện tại (tự khởi tạo bằng Máu Tối Đa khi bắt đầu và cập nhật liên tục trong lúc chơi).")]
    [SerializeField] private float mauHienTai = 100f;

    [Tooltip("Giáp giảm sát thương cố định khi hết năng lượng giáp (ví dụ: 5 nghĩa là trừ 5 sát thương, tối thiểu vẫn mất 1 máu).")]
    [SerializeField] private float giapPhongThu = 0f;

    [Header("2. Giáp Năng Lượng (Hấp thụ & Giới hạn mất tối đa 10% Máu)")]
    [Tooltip("Bật/tắt cơ chế giáp năng lượng (khi còn năng lượng giáp sẽ chỉ trừ tối đa 10% máu tối đa trở xuống tùy damage).")]
    [SerializeField] private bool dungGiapNangLuong = true;

    [Tooltip("Lượng năng lượng giáp tối đa.")]
    [SerializeField] private float giapToiDa = 100f;

    [Tooltip("Lượng năng lượng giáp hiện tại.")]
    [SerializeField] private float giapHienTai = 100f;

    [Tooltip("Lượng năng lượng giáp khởi đầu (để < 0 sẽ tự lấy bằng Giáp Tối Đa).")]
    [SerializeField] private float giapKhoiDau = -1f;

    [Tooltip("Tỉ lệ máu tối đa bị mất khi đang có giáp năng lượng (mặc định 0.1 = 10% máu tối đa).")]
    [Range(0.01f, 1f)]
    [SerializeField] private float tiLeMauMatToiDaKhiCoGiap = 0.1f;

    [Tooltip("Mức sát thương chuẩn để chạm ngưỡng mất tối đa 10% máu (damage nhỏ hơn mức này sẽ mất ít hơn 10% máu).")]
    [SerializeField] private float nguongDamageDatTranGiap = 50f;

    [Tooltip("Hệ số tiêu hao năng lượng giáp theo sát thương nhận vào (ví dụ: 1 nghĩa là nhận 20 damage thì tốn 20 năng lượng giáp).")]
    [SerializeField] private float heSoTieuHaoGiap = 1f;

    [Header("3. Bất tử tạm thời & Hồi máu (Chủ yếu cho Người chơi)")]
    [Tooltip("Thời gian miễn nhiễm sát thương sau khi vừa trúng đòn (giây). Nên đặt 0 cho Quái để nhận đủ sát thương súng liên thanh.")]
    [SerializeField] private float thoiGianBatTuSauTrungDon = 0f;

    [Tooltip("Bật/tắt tự động hồi máu khi không giao tranh.")]
    [SerializeField] private bool tuDongHoiMau = false;

    [Tooltip("Thời gian chờ sau lần trúng đòn cuối cùng mới bắt đầu hồi máu (giây).")]
    [SerializeField] private float thoiGianChoHoiMau = 5f;

    [Tooltip("Lượng máu hồi phục mỗi giây.")]
    [SerializeField] private float tocDoHoiMau = 10f;

    [Header("3b. Ragdoll, Ngã Xuống Đất & Chìm Khi Chết")]
    [Tooltip("Bật/tắt chuyển sang Ragdoll/ngã khi chết (áp dụng cho cả Quái vật và Người chơi).")]
    [SerializeField] private bool batRagdollKhiChet = true;

    [Tooltip("Khi chết, chỉ tách các GameObject được chỉ định trong danh sách bên dưới.")]
    [SerializeField] private bool tachRigidbodyKhiChet = true;

    [Tooltip("Danh sách GameObject con được phép tách ra và gắn Rigidbody để rơi khi chết (không tự thêm Rigidbody cho các con khác).")]
    [SerializeField] private Transform[] cacGameObjectDuocChiDinhTachRoi;

    [Tooltip("Hướng ngã khi chết (Tự động chọn trước/sau, ngã ra trước hoặc ngã ra sau).")]
    [SerializeField] private HuongNgaKhiChet huongNgaKhiChet = HuongNgaKhiChet.TuDong;

    [Tooltip("Lực đẩy/mô-men lật áp lên Ragdoll/mảnh tách rời để ngã hẳn ra trước hoặc sau.")]
    [SerializeField] private float lucLatRagdoll = 4.5f;

    [Tooltip("Góc ngã nằm ngang (độ) khi không có khớp ragdoll vật lý sẵn.")]
    [Range(45f, 95f)]
    [SerializeField] private float gocNgaKhiKhongCoRagdoll = 85f;

    [Tooltip("Thời gian chạy hiệu ứng ngã đổ xuống đất (giây).")]
    [SerializeField] private float thoiGianNgaXuongDat = 0.45f;

    [Tooltip("Layer mặt đất dùng để dò độ cao sàn, chống chi tiết nhỏ rơi xuyên đất.")]
    [SerializeField] private LayerMask layerMatDat = ~0;

    [Tooltip("Nếu bật, Người chơi cũng sẽ chìm xuống đất và bị Destroy sau khi thành Ragdoll.")]
    [SerializeField] private bool playerChimXuongDatVaHuy = false;

    [Tooltip("Thời gian chờ sau khi ngã trước khi bắt đầu chìm xuống lòng đất (giây).")]
    [SerializeField] private float thoiGianChoTruocKhiChim = 15f;

    [Tooltip("Độ sâu chìm xuống dưới mặt đất (mét).")]
    [SerializeField] private float doSauChimXuongDat = 2.5f;

    [Tooltip("Thời gian chạy hiệu ứng chìm xuống lòng đất trước khi Destroy (giây).")]
    [SerializeField] private float thoiGianChimXuongDat = 2.5f;

    [Header("3c. Màn Hình Thua Game (Khi Người Chơi Chết)")]
    [Tooltip("Thời gian chờ sau khi Player chết trước khi hiện màn hình thua game (giây).")]
    [SerializeField] private float thoiGianChoHienManThua = 1.2f;

    [Tooltip("Tham chiếu GameOverController (nếu để trống sẽ tự tìm trong scene).")]
    [SerializeField] private GameOverController gameOverController;

    [Header("4. Thanh máu & Thanh giáp UI (Tùy chọn)")]
    [SerializeField] private Slider thanhMauSlider;
    [SerializeField] private Slider thanhGiapSlider;
    [SerializeField] private bool anThanhMauKhiDay = true;

    [Header("5. Âm thanh & Hiệu ứng")]
    [SerializeField] private AudioSource nguonAmThanh;
    [SerializeField] private AudioClip amThanhTrungDon;
    [SerializeField] private AudioClip amThanhGiapChan;
    [SerializeField] private AudioClip amThanhHoiGiap;
    [SerializeField] private AudioClip amThanhChet;
    [Range(0f, 1f)]
    [SerializeField] private float amLuong = 0.9f;
    [SerializeField] private GameObject hieuUngKhiChet;

    [Header("6. Sự kiện mở rộng (Events)")]
    public UnityEvent<float, float> onMauThayDoi;
    public UnityEvent<float, float> onGiapThayDoi;
    public UnityEvent onTrungDon;
    public UnityEvent onChet;

    public event Action<float, bool> onBiTrungDonChiTiet;

    private bool daChet = false;
    private float thoiDiemTrungDonCuoi = -999f;
    private Coroutine quyTrinhRagdollVaChimRoutine;
    private Coroutine quyTrinhNgaThanRoutine;
    private Coroutine quyTrinhHienManThuaRoutine;

    private readonly List<Transform> danhSachConDaTach = new List<Transform>();
    private readonly List<Vector3> viTriBatDauConDaTach = new List<Vector3>();

    private Animator[] danhSachAnimator;
    private CharacterController characterController;
    private NavMeshAgent navAgent;
    private EnemyAI enemyAI;

    public LoaiDoiTuong Phe => loaiDoiTuong;
    public float MauHienTai => mauHienTai;
    public float MauToiDa => mauToiDa;
    public float TiLeMau => mauToiDa > 0f ? mauHienTai / mauToiDa : 0f;
    public float GiapHienTai => giapHienTai;
    public float GiapToiDa => giapToiDa;
    public float TiLeGiap => giapToiDa > 0f ? giapHienTai / giapToiDa : 0f;
    public bool CoGiapNangLuong => dungGiapNangLuong && giapHienTai > 0.001f;
    public bool DaChet => daChet;

    private void OnValidate()
    {
        mauToiDa = Mathf.Max(1f, mauToiDa);
        giapToiDa = Mathf.Max(0f, giapToiDa);
        mauHienTai = Mathf.Clamp(mauHienTai, 0f, mauToiDa);
        giapHienTai = Mathf.Clamp(giapHienTai, 0f, giapToiDa);
    }

    private void Awake()
    {
        mauToiDa = Mathf.Max(1f, mauToiDa);
        giapToiDa = Mathf.Max(0f, giapToiDa);

        mauHienTai = mauToiDa;
        giapHienTai = giapKhoiDau >= 0f
            ? Mathf.Clamp(giapKhoiDau, 0f, giapToiDa)
            : giapToiDa;

        if (nguonAmThanh == null && !TryGetComponent(out nguonAmThanh))
        {
            nguonAmThanh = gameObject.AddComponent<AudioSource>();
            nguonAmThanh.playOnAwake = false;
        }

        danhSachAnimator = GetComponentsInChildren<Animator>(true);
        TryGetComponent(out characterController);
        TryGetComponent(out navAgent);
        TryGetComponent(out enemyAI);

        if (loaiDoiTuong == LoaiDoiTuong.NguoiChoi && gameOverController == null)
        {
            gameOverController = UnityEngine.Object.FindFirstObjectByType<GameOverController>();
        }

        CapNhatUI(khoiTao: true);
    }

    private void Update()
    {
        if (daChet) return;

        if (tuDongHoiMau && mauHienTai < mauToiDa && Time.time >= thoiDiemTrungDonCuoi + thoiGianChoHoiMau)
        {
            HoiMau(tocDoHoiMau * Time.deltaTime);
        }
    }

    public void TakeDamage(float amount) => NhanSatThuong(amount);

    public void NhanSatThuong(float satThuongGoc)
    {
        if (daChet || satThuongGoc <= 0f) return;

        if (thoiGianBatTuSauTrungDon > 0f && Time.time < thoiDiemTrungDonCuoi + thoiGianBatTuSauTrungDon)
        {
            return;
        }

        thoiDiemTrungDonCuoi = Time.time;
        float satThuongVaoMau = 0f;
        bool daChanBangGiap = false;

        if (dungGiapNangLuong && giapHienTai > 0.001f)
        {
            daChanBangGiap = true;

            float tranMauMat = mauToiDa * Mathf.Clamp01(tiLeMauMatToiDaKhiCoGiap);
            float nguongAnToan = Mathf.Max(0.01f, nguongDamageDatTranGiap);
            float tyLeDamage = Mathf.Clamp01(satThuongGoc / nguongAnToan);
            float heSoDamage = loaiDoiTuong == LoaiDoiTuong.QuaiVat
                ? Mathf.Sqrt(tyLeDamage)
                : tyLeDamage;

            float satThuongToiThieu = loaiDoiTuong == LoaiDoiTuong.QuaiVat
                ? Mathf.Min(satThuongGoc * 0.5f, tranMauMat)
                : 0f;

            satThuongVaoMau = Mathf.Clamp(
                Mathf.Max(satThuongToiThieu, Mathf.Min(satThuongGoc, tranMauMat * heSoDamage)),
                0f,
                tranMauMat);

            float heSoGiap = loaiDoiTuong == LoaiDoiTuong.QuaiVat
                ? Mathf.Max(1f, heSoTieuHaoGiap)
                : Mathf.Max(0f, heSoTieuHaoGiap);
            giapHienTai = Mathf.Max(0f, giapHienTai - satThuongGoc * heSoGiap);
            onGiapThayDoi?.Invoke(giapHienTai, giapToiDa);
        }
        else
        {
            satThuongVaoMau = Mathf.Max(1f, satThuongGoc - giapPhongThu);
        }

        mauHienTai = Mathf.Clamp(mauHienTai - satThuongVaoMau, 0f, mauToiDa);

        if (loaiDoiTuong == LoaiDoiTuong.QuaiVat)
        {
            onBiTrungDonChiTiet?.Invoke(satThuongVaoMau, daChanBangGiap);
        }

        CapNhatUI();
        onTrungDon?.Invoke();
        onMauThayDoi?.Invoke(mauHienTai, mauToiDa);

        if (mauHienTai <= 0f)
        {
            XuLyKhiChet();
        }
        else
        {
            PhatAmThanh(daChanBangGiap && amThanhGiapChan != null ? amThanhGiapChan : amThanhTrungDon);
        }
    }

    public void HoiGiap(float luongGiapHoi)
    {
        if (daChet || luongGiapHoi <= 0f || giapToiDa <= 0f) return;

        dungGiapNangLuong = true;
        giapHienTai = Mathf.Clamp(giapHienTai + luongGiapHoi, 0f, giapToiDa);

        CapNhatUI();
        onGiapThayDoi?.Invoke(giapHienTai, giapToiDa);
        PhatAmThanh(amThanhHoiGiap);
    }

    public void HoiMau(float luongMauHoi)
    {
        if (daChet || luongMauHoi <= 0f) return;

        mauHienTai = Mathf.Clamp(mauHienTai + luongMauHoi, 0f, mauToiDa);
        CapNhatUI();
        onMauThayDoi?.Invoke(mauHienTai, mauToiDa);
    }

    public void HoiSinh()
    {
        if (quyTrinhRagdollVaChimRoutine != null)
        {
            StopCoroutine(quyTrinhRagdollVaChimRoutine);
            quyTrinhRagdollVaChimRoutine = null;
        }

        if (quyTrinhNgaThanRoutine != null)
        {
            StopCoroutine(quyTrinhNgaThanRoutine);
            quyTrinhNgaThanRoutine = null;
        }

        if (quyTrinhHienManThuaRoutine != null)
        {
            StopCoroutine(quyTrinhHienManThuaRoutine);
            quyTrinhHienManThuaRoutine = null;
        }

        danhSachConDaTach.Clear();
        viTriBatDauConDaTach.Clear();

        daChet = false;
        mauHienTai = mauToiDa;
        giapHienTai = giapToiDa;
        CapNhatUI();
        onMauThayDoi?.Invoke(mauHienTai, mauToiDa);
        onGiapThayDoi?.Invoke(giapHienTai, giapToiDa);
    }

    private void TatCacRangBuocVaNhinDau()
    {
        Behaviour[] constraints = GetComponentsInChildren<Behaviour>(true);
        for (int i = 0; i < constraints.Length; i++)
        {
            Behaviour b = constraints[i];
            if (b == null || b == this) continue;
            if (b is AimConstraint || b is LookAtConstraint || b is RotationConstraint || b is ParentConstraint || b is PositionConstraint)
            {
                b.enabled = false;
            }
        }

        MonoBehaviour[] cacScript = GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = 0; i < cacScript.Length; i++)
        {
            MonoBehaviour mb = cacScript[i];
            if (mb == null || mb == this || mb is GameOverController) continue;

            string tenType = mb.GetType().Name.ToLowerInvariant();
            for (int k = 0; k < TuKhoaTatKhiChet.Length; k++)
            {
                if (tenType.Contains(TuKhoaTatKhiChet[k]))
                {
                    mb.enabled = false;
                    break;
                }
            }
        }
    }

    private void TachCacGameObjectDuocChiDinh()
    {
        danhSachConDaTach.Clear();
        viTriBatDauConDaTach.Clear();

        if (!tachRigidbodyKhiChet || cacGameObjectDuocChiDinhTachRoi == null) return;

        Transform uiRoot = thanhMauSlider != null ? thanhMauSlider.transform.root : null;

        for (int i = 0; i < cacGameObjectDuocChiDinhTachRoi.Length; i++)
        {
            Transform target = cacGameObjectDuocChiDinhTachRoi[i];
            if (target == null || target == transform) continue;
            if (danhSachConDaTach.Contains(target)) continue;
            if (thanhMauSlider != null && (target == thanhMauSlider.transform || target.IsChildOf(thanhMauSlider.transform))) continue;
            if (uiRoot != null && target == uiRoot && uiRoot != transform) continue;

            target.SetParent(null, true);
            danhSachConDaTach.Add(target);
        }
    }

    private void XuLyKhiChet()
    {
        if (daChet) return;
        daChet = true;

        PhatAmThanh(amThanhChet);

        if (hieuUngKhiChet != null)
        {
            Instantiate(hieuUngKhiChet, transform.position + Vector3.up * 0.8f, Quaternion.identity);
        }

        if (thanhMauSlider != null && loaiDoiTuong == LoaiDoiTuong.QuaiVat)
        {
            thanhMauSlider.gameObject.SetActive(false);
        }

        onChet?.Invoke();

        if (navAgent != null)
        {
            if (navAgent.isOnNavMesh)
            {
                navAgent.isStopped = true;
                navAgent.ResetPath();
            }
            navAgent.enabled = false;
        }

        if (characterController != null) characterController.enabled = false;

        if (danhSachAnimator != null)
        {
            for (int i = 0; i < danhSachAnimator.Length; i++)
            {
                if (danhSachAnimator[i] != null) danhSachAnimator[i].enabled = false;
            }
        }

        if (enemyAI != null) enemyAI.enabled = false;

        TatCacRangBuocVaNhinDau();
        TachCacGameObjectDuocChiDinh();

        bool choPhepChimVaHuy = (loaiDoiTuong == LoaiDoiTuong.QuaiVat) || playerChimXuongDatVaHuy;

        if (quyTrinhRagdollVaChimRoutine != null) StopCoroutine(quyTrinhRagdollVaChimRoutine);
        quyTrinhRagdollVaChimRoutine = StartCoroutine(RagdollRoiChoVaChimXuongDat(choPhepChimVaHuy));

        if (loaiDoiTuong == LoaiDoiTuong.NguoiChoi)
        {
            if (quyTrinhHienManThuaRoutine != null) StopCoroutine(quyTrinhHienManThuaRoutine);
            quyTrinhHienManThuaRoutine = StartCoroutine(HienManThuaSauCho());
        }
    }

    private IEnumerator HienManThuaSauCho()
    {
        float cho = Mathf.Max(0f, thoiGianChoHienManThua);
        if (cho > 0f) yield return new WaitForSecondsRealtime(cho);

        if (gameOverController == null)
        {
            gameOverController = UnityEngine.Object.FindFirstObjectByType<GameOverController>();
        }

        if (gameOverController != null) gameOverController.ShowGameOver();
        quyTrinhHienManThuaRoutine = null;
    }

    private float LayHeSoHuongNga()
    {
        if (huongNgaKhiChet == HuongNgaKhiChet.RaTruoc) return 1f;
        if (huongNgaKhiChet == HuongNgaKhiChet.RaSau) return -1f;
        return UnityEngine.Random.value < 0.5f ? 1f : -1f;
    }

    private static void CauHinhRigidbodyRagdoll(Rigidbody rb, float linearDamping, float angularDamping)
    {
        if (rb == null) return;
        rb.isKinematic = false;
        rb.constraints &= ~RigidbodyConstraints.FreezeRotation;
        rb.linearDamping = Mathf.Max(rb.linearDamping, linearDamping);
        rb.angularDamping = Mathf.Min(rb.angularDamping > 0f ? rb.angularDamping : angularDamping, angularDamping);
        rb.maxLinearVelocity = 12f;
        rb.useGravity = true;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
    }

    private static void VoHieuHoaRigidbody(Rigidbody rb)
    {
        if (rb == null) return;
        if (!rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
        rb.useGravity = false;
        rb.isKinematic = true;
    }

    private bool CoColliderVatLyHopLe(Transform part)
    {
        if (part == null) return false;
        Collider[] cols = part.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++)
        {
            if (cols[i] != null && cols[i].enabled && !cols[i].isTrigger) return true;
        }
        return false;
    }

    private float LayDoCaoMatDatGanNhat(Vector3 worldPos)
    {
        int mask = layerMatDat.value != 0 ? layerMatDat.value : ~0;
        RaycastHit[] hits = Physics.RaycastAll(worldPos + Vector3.up * 1.2f, Vector3.down, 6f, mask, QueryTriggerInteraction.Ignore);

        float bestY = worldPos.y - 0.5f;
        bool found = false;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider hitCol = hits[i].collider;
            if (hitCol == null) continue;
            if (hitCol.transform == transform || hitCol.transform.IsChildOf(transform)) continue;
            if (danhSachConDaTach.Contains(hitCol.transform)) continue;

            if (!found || hits[i].point.y > bestY)
            {
                bestY = hits[i].point.y;
                found = true;
            }
        }

        return found ? bestY : worldPos.y;
    }

    private void ThuThapRigidbodyVaColliderCuaXac(List<Rigidbody> outRbs, List<Collider> outCols)
    {
        outRbs.Clear();
        outCols.Clear();

        outRbs.AddRange(GetComponentsInChildren<Rigidbody>(true));
        outCols.AddRange(GetComponentsInChildren<Collider>(true));

        for (int i = 0; i < danhSachConDaTach.Count; i++)
        {
            Transform part = danhSachConDaTach[i];
            if (part == null) continue;
            outRbs.AddRange(part.GetComponentsInChildren<Rigidbody>(true));
            outCols.AddRange(part.GetComponentsInChildren<Collider>(true));
        }
    }

    private IEnumerator DoXacNamXuongDat(float gocNga, float thoiGianNga, float heSoHuong)
    {
        float duration = Mathf.Max(0.05f, thoiGianNga);
        Quaternion rotStart = transform.rotation;
        Vector3 huongNgaTheGioi = transform.forward * heSoHuong;
        Vector3 trucLat = Vector3.Cross(Vector3.up, huongNgaTheGioi);
        if (trucLat.sqrMagnitude < 0.001f) trucLat = transform.right;
        trucLat.Normalize();

        Quaternion rotTarget = Quaternion.AngleAxis(gocNga * heSoHuong, trucLat) * rotStart;

        Vector3 posStart = transform.position;
        float floorY = LayDoCaoMatDatGanNhat(posStart);
        float dropAmount = Mathf.Min(0.35f, Mathf.Max(0f, posStart.y - floorY));
        Vector3 posTarget = new Vector3(posStart.x, Mathf.Max(floorY + 0.05f, posStart.y - dropAmount), posStart.z);

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
            transform.position = Vector3.Lerp(posStart, posTarget, t);
            transform.rotation = Quaternion.Slerp(rotStart, rotTarget, t);
            yield return null;
        }

        transform.position = posTarget;
        transform.rotation = rotTarget;
        quyTrinhNgaThanRoutine = null;
    }

    private IEnumerator RagdollRoiChoVaChimXuongDat(bool choPhepChimVaHuy)
    {
        float heSoHuong = LayHeSoHuongNga();
        Vector3 lucDay = (transform.forward * heSoHuong + Vector3.up * 0.25f).normalized * lucLatRagdoll;

        List<Rigidbody> rbs = new List<Rigidbody>();
        List<Collider> cols = new List<Collider>();
        ThuThapRigidbodyVaColliderCuaXac(rbs, cols);

        bool coRagdollSan = false;

        if (batRagdollKhiChet)
        {
            for (int i = 0; i < rbs.Count; i++)
            {
                Rigidbody rb = rbs[i];
                if (rb == null) continue;

                if (rb.gameObject == gameObject || danhSachConDaTach.Contains(rb.transform) || !CoColliderVatLyHopLe(rb.transform))
                {
                    VoHieuHoaRigidbody(rb);
                    continue;
                }

                coRagdollSan = true;
                CauHinhRigidbodyRagdoll(rb, 0.35f, 0.6f);
                rb.AddForce(lucDay, ForceMode.Impulse);
                rb.AddTorque(rb.transform.right * (heSoHuong * lucLatRagdoll * 1.5f), ForceMode.Impulse);
            }

            for (int i = 0; i < cols.Count; i++)
            {
                Collider c = cols[i];
                if (c == null) continue;
                c.enabled = c.gameObject != gameObject && !c.isTrigger;
            }

            if (tachRigidbodyKhiChet && danhSachConDaTach.Count > 0)
            {
                for (int i = 0; i < danhSachConDaTach.Count; i++)
                {
                    Transform part = danhSachConDaTach[i];
                    if (part == null) continue;

                    if (!part.TryGetComponent(out Rigidbody partRb))
                    {
                        partRb = part.gameObject.AddComponent<Rigidbody>();
                    }
                    partRb.mass = Mathf.Max(0.5f, partRb.mass);
                    CauHinhRigidbodyRagdoll(partRb, 0.35f, 0.6f);
                    partRb.AddForce(lucDay, ForceMode.Impulse);
                    partRb.AddTorque(part.right * (heSoHuong * lucLatRagdoll * 1.5f), ForceMode.Impulse);
                }
            }

            if (!coRagdollSan)
            {
                if (quyTrinhNgaThanRoutine != null) StopCoroutine(quyTrinhNgaThanRoutine);
                quyTrinhNgaThanRoutine = StartCoroutine(DoXacNamXuongDat(gocNgaKhiKhongCoRagdoll, thoiGianNgaXuongDat, heSoHuong));
                if (danhSachConDaTach.Count == 0)
                {
                    yield return quyTrinhNgaThanRoutine;
                }
            }
        }

        if (!choPhepChimVaHuy)
        {
            quyTrinhRagdollVaChimRoutine = null;
            yield break;
        }

        float choThoiGian = Mathf.Max(0f, thoiGianChoTruocKhiChim);
        float elapsedWait = 0f;
        while (elapsedWait < choThoiGian)
        {
            elapsedWait += Time.deltaTime;
            for (int i = 0; i < danhSachConDaTach.Count; i++)
            {
                Transform part = danhSachConDaTach[i];
                if (part == null) continue;
                float floorY = LayDoCaoMatDatGanNhat(part.position);
                if (part.position.y < floorY - 0.15f)
                {
                    if (part.TryGetComponent(out Rigidbody rb)) VoHieuHoaRigidbody(rb);
                    part.position = new Vector3(part.position.x, floorY + 0.05f, part.position.z);
                }
            }
            yield return null;
        }

        if (quyTrinhNgaThanRoutine != null)
        {
            StopCoroutine(quyTrinhNgaThanRoutine);
            quyTrinhNgaThanRoutine = null;
        }

        ThuThapRigidbodyVaColliderCuaXac(rbs, cols);

        for (int i = 0; i < rbs.Count; i++) VoHieuHoaRigidbody(rbs[i]);
        for (int i = 0; i < cols.Count; i++)
        {
            if (cols[i] != null) cols[i].enabled = false;
        }

        float thoiGianChim = Mathf.Max(0.1f, thoiGianChimXuongDat);
        float doSau = Mathf.Max(0.1f, doSauChimXuongDat);

        Vector3 rootStart = transform.position;
        Vector3 rootTarget = rootStart + Vector3.down * doSau;

        viTriBatDauConDaTach.Clear();
        for (int i = 0; i < danhSachConDaTach.Count; i++)
        {
            Transform part = danhSachConDaTach[i];
            viTriBatDauConDaTach.Add(part != null ? part.position : Vector3.zero);
        }

        float elapsed = 0f;
        while (elapsed < thoiGianChim)
        {
            elapsed += Time.deltaTime;
            float smoothT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / thoiGianChim));

            transform.position = Vector3.Lerp(rootStart, rootTarget, smoothT);

            for (int i = 0; i < danhSachConDaTach.Count; i++)
            {
                Transform part = danhSachConDaTach[i];
                if (part == null) continue;
                Vector3 startPos = viTriBatDauConDaTach[i];
                part.position = Vector3.Lerp(startPos, startPos + Vector3.down * doSau, smoothT);
            }

            yield return null;
        }

        transform.position = rootTarget;
        for (int i = 0; i < danhSachConDaTach.Count; i++)
        {
            Transform part = danhSachConDaTach[i];
            if (part == null) continue;
            part.position = viTriBatDauConDaTach[i] + Vector3.down * doSau;
            Destroy(part.gameObject);
        }

        danhSachConDaTach.Clear();
        viTriBatDauConDaTach.Clear();
        quyTrinhRagdollVaChimRoutine = null;
        Destroy(gameObject);
    }

    private void CapNhatUI(bool khoiTao = false)
    {
        if (thanhMauSlider != null)
        {
            if (khoiTao)
            {
                thanhMauSlider.minValue = 0f;
                if (loaiDoiTuong == LoaiDoiTuong.QuaiVat && anThanhMauKhiDay)
                {
                    thanhMauSlider.gameObject.SetActive(false);
                }
            }
            else if (loaiDoiTuong == LoaiDoiTuong.QuaiVat && anThanhMauKhiDay && !daChet)
            {
                bool hienThi = mauHienTai < mauToiDa;
                if (thanhMauSlider.gameObject.activeSelf != hienThi)
                {
                    thanhMauSlider.gameObject.SetActive(hienThi);
                }
            }

            thanhMauSlider.maxValue = mauToiDa;
            thanhMauSlider.value = mauHienTai;
        }

        if (thanhGiapSlider != null)
        {
            if (khoiTao) thanhGiapSlider.minValue = 0f;
            thanhGiapSlider.maxValue = giapToiDa;
            thanhGiapSlider.value = giapHienTai;
        }
    }

    private void PhatAmThanh(AudioClip clip)
    {
        if (clip != null && nguonAmThanh != null)
        {
            nguonAmThanh.PlayOneShot(clip, amLuong);
        }
    }
}