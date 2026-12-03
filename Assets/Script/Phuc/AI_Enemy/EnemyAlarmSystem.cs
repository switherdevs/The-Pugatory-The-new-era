using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;

public class EnemyAlarmSystem : MonoBehaviour
{
    public enum LoaiAmThanhBaoDong
    {
        TiengChay,
        TiengSung,
        TiengLuuDan,
        Khac
    }

    [Serializable]
    public struct BaoDongSuKienPayload
    {
        public int truongHop; // 1 = Am thanh, 2 = Enemy bi thuong, 3 = Su kien thu cong
        public LoaiAmThanhBaoDong loaiAmThanh;
        public Vector3 viTri;
        public float banKinh;
        public Transform nguonLienQuan;
        public Transform keTanCong;
    }

    private struct UngVienKhoangCach
    {
        public Transform enemy;
        public float khoangCachBinhPhuong;
    }

    private struct TrangThaiCanhGiac
    {
        public Transform enemy;
        public Vector3 tamTimKiem;
        public float banKinhToa;
        public float thoiGianConLai;
        public float thoiGianDoiDiem;
    }

    [Header("1. Cau Hinh Am Thanh (Truong Hop 1)")]
    [SerializeField] private float banKinhNgheTiengChay = 9f;
    [SerializeField] private float banKinhNgheTiengSung = 24f;
    [SerializeField] private float banKinhNgheTiengLuuDan = 28f;
    [SerializeField] private float banKinhNgheMacDinh = 14f;

    [Header("2. Cau Hinh Enemy Bi Thuong (Truong Hop 2)")]
    [SerializeField] private int soLuongDenXem = 2;
    [SerializeField] private float thoiGianTimKiemCanhGiac = 10f;
    [SerializeField] private float banKinhToaTimKiem = 10f;
    [SerializeField] private float chuKyDoiDiemToa = 2.2f;
    [SerializeField] private float tocDoDieuTra = 4.2f;

    [Header("3. Loc Danh Sach Enemy & NavMesh")]
    [SerializeField] private LayerMask enemyLayer = ~0;
    [SerializeField] private float navSampleRadius = 4f;
    [SerializeField] private float chuKyQuetEnemy = 0.5f;

    // =========================================================================
    // [KHONG XOA - TRUONG HOP 3: SU KIEN MO RONG]
    // Khu vuc nay dung de cac script/su kien khac (quest, boss, trap, AI...)
    // moc noi vao he thong bao dong ve sau. Cac AI sua code khong duoc xoa
    // cac event va ham o day du chua thay gan listener.
    // =========================================================================
    [Header("4. Su Kien Mo Rong (Truong Hop 3 - Khong Xoa)")]
    [SerializeField] private UnityEvent<BaoDongSuKienPayload> onBaoDongUnityEvent;
    [SerializeField] private UnityEvent<Transform> onKetThucCanhGiacUnityEvent;

    public event Action<BaoDongSuKienPayload> OnBaoDongXayRa;
    public event Action<LoaiAmThanhBaoDong, Vector3, float, Transform> OnBaoDongAmThanh;
    public event Action<Transform, Vector3, Transform> OnBaoDongEnemyBiThuong;
    public event Action<Transform> OnKetThucTimKiemCanhGiac;

    [Header("5. Test Nhanh tren Inspector")]
    [SerializeField] private bool testGame = false;
    [SerializeField] private LoaiAmThanhBaoDong testLoaiAmThanh = LoaiAmThanhBaoDong.TiengSung;
    [SerializeField] private Vector3 testViTri = Vector3.zero;
    [SerializeField] private float testBanKinh = 18f;
    [SerializeField] private Transform testEnemyBiThuong;
    [SerializeField] private bool kichHoatTestAmThanh = false;
    [SerializeField] private bool kichHoatTestEnemyBiThuong = false;

    private readonly List<Transform> danhSachEnemy = new List<Transform>();
    private readonly List<TrangThaiCanhGiac> danhSachCanhGiac = new List<TrangThaiCanhGiac>();
    private readonly List<UngVienKhoangCach> boDemUngVien = new List<UngVienKhoangCach>();

    private float timerQuetEnemy;

    private void Awake()
    {
        QuetDanhSachEnemy();
    }

    private void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (dt <= 0f) return;

        timerQuetEnemy -= dt;
        if (timerQuetEnemy <= 0f)
        {
            timerQuetEnemy = Mathf.Max(0.1f, chuKyQuetEnemy);
            QuetDanhSachEnemy();
        }

        if (testGame)
        {
            XuLyTestGame();
        }

        CapNhatCanhGiac10Giay(dt);
    }

    private void XuLyTestGame()
    {
        if (kichHoatTestAmThanh)
        {
            kichHoatTestAmThanh = false;
            Vector3 pos = testViTri.sqrMagnitude > 0.001f ? testViTri : transform.position;
            PhatBaoDongAmThanh(pos, testBanKinh, testLoaiAmThanh, transform);
        }

        if (kichHoatTestEnemyBiThuong)
        {
            kichHoatTestEnemyBiThuong = false;
            Transform victim = testEnemyBiThuong != null ? testEnemyBiThuong : (danhSachEnemy.Count > 0 ? danhSachEnemy[0] : null);
            if (victim != null)
            {
                BaoDongEnemyBiThuong(victim, victim.position, null);
            }
        }
    }

    public void QuetDanhSachEnemy()
    {
        danhSachEnemy.Clear();

        MeleeEnemyAI[] melees = FindObjectsByType<MeleeEnemyAI>(FindObjectsSortMode.None);
        for (int i = 0; i < melees.Length; i++)
        {
            if (melees[i] != null && melees[i].isActiveAndEnabled && LaEnemyHopLe(melees[i].gameObject))
            {
                ThemEnemyVaoDanhSach(melees[i].transform);
            }
        }

        RangedEnemyAI[] rangeds = FindObjectsByType<RangedEnemyAI>(FindObjectsSortMode.None);
        for (int i = 0; i < rangeds.Length; i++)
        {
            if (rangeds[i] != null && rangeds[i].isActiveAndEnabled && LaEnemyHopLe(rangeds[i].gameObject))
            {
                ThemEnemyVaoDanhSach(rangeds[i].transform);
            }
        }
    }

    private void ThemEnemyVaoDanhSach(Transform t)
    {
        if (t != null && !danhSachEnemy.Contains(t))
        {
            danhSachEnemy.Add(t);
        }
    }

    private bool LaEnemyHopLe(GameObject go)
    {
        if (go == null) return false;
        if (enemyLayer.value == 0) return true;
        return (enemyLayer.value & (1 << go.layer)) != 0;
    }

    // =========================================================================
    // TRUONG HOP 1: BAO DONG TU AM THANH (TIENG CHAY, TIENG SUNG, TIENG LUU DAN)
    // =========================================================================
    public void PhatBaoDongAmThanh(Vector3 viTriAmThanh, float banKinhNghe = -1f, LoaiAmThanhBaoDong loaiAmThanh = LoaiAmThanhBaoDong.Khac, Transform nguonPhat = null)
    {
        float banKinhApDung = banKinhNghe > 0f ? banKinhNghe : LayBanKinhMacDinhTheoLoai(loaiAmThanh);
        float banKinhBinhPhuong = banKinhApDung * banKinhApDung;

        QuetDanhSachEnemy();

        for (int i = 0; i < danhSachEnemy.Count; i++)
        {
            Transform enemy = danhSachEnemy[i];
            if (enemy == null || !enemy.gameObject.activeInHierarchy) continue;
            if (nguonPhat != null && (enemy == nguonPhat || enemy.IsChildOf(nguonPhat) || nguonPhat.IsChildOf(enemy))) continue;

            float distSqr = (enemy.position - viTriAmThanh).sqrMagnitude;
            if (distSqr <= banKinhBinhPhuong)
            {
                DieuHuongEnemyDenDiem(enemy, viTriAmThanh, tocDoDieuTra);
                if (loaiAmThanh == LoaiAmThanhBaoDong.TiengSung || loaiAmThanh == LoaiAmThanhBaoDong.TiengLuuDan)
                {
                    XoaCanhGiacCuaEnemy(enemy);
                }
            }
        }

        // [KHONG XOA - TRUONG HOP 3] Phat su kien cho cac he thong khac lang nghe
        BaoDongSuKienPayload payload = new BaoDongSuKienPayload
        {
            truongHop = 1,
            loaiAmThanh = loaiAmThanh,
            viTri = viTriAmThanh,
            banKinh = banKinhApDung,
            nguonLienQuan = nguonPhat,
            keTanCong = null
        };
        PhatSuKienMoRong(payload);
        OnBaoDongAmThanh?.Invoke(loaiAmThanh, viTriAmThanh, banKinhApDung, nguonPhat);
    }

    private float LayBanKinhMacDinhTheoLoai(LoaiAmThanhBaoDong loai)
    {
        switch (loai)
        {
            case LoaiAmThanhBaoDong.TiengChay: return Mathf.Max(0.5f, banKinhNgheTiengChay);
            case LoaiAmThanhBaoDong.TiengSung: return Mathf.Max(0.5f, banKinhNgheTiengSung);
            case LoaiAmThanhBaoDong.TiengLuuDan: return Mathf.Max(0.5f, banKinhNgheTiengLuuDan);
            default: return Mathf.Max(0.5f, banKinhNgheMacDinh);
        }
    }

    // =========================================================================
    // TRUONG HOP 2: BAO DONG TU ENEMY BI THUONG
    // - 2 con gan nhat den xem tai vi tri su kien
    // - Cac con khac canh giac, toa ra tim kiem trong 10 giay roi ve tuan tra
    // =========================================================================
    public void BaoDongEnemyBiThuong(Transform enemyBiThuong, Vector3 viTriSuKien, Transform keTanCong = null)
    {
        QuetDanhSachEnemy();
        boDemUngVien.Clear();

        for (int i = 0; i < danhSachEnemy.Count; i++)
        {
            Transform enemy = danhSachEnemy[i];
            if (enemy == null || !enemy.gameObject.activeInHierarchy) continue;
            if (enemyBiThuong != null && (enemy == enemyBiThuong || enemy.IsChildOf(enemyBiThuong))) continue;

            boDemUngVien.Add(new UngVienKhoangCach
            {
                enemy = enemy,
                khoangCachBinhPhuong = (enemy.position - viTriSuKien).sqrMagnitude
            });
        }

        boDemUngVien.Sort((a, b) => a.khoangCachBinhPhuong.CompareTo(b.khoangCachBinhPhuong));

        int soDenXem = Mathf.Max(0, soLuongDenXem);
        for (int i = 0; i < boDemUngVien.Count; i++)
        {
            Transform ungVien = boDemUngVien[i].enemy;
            if (ungVien == null) continue;

            if (i < soDenXem)
            {
                // 2 con gan nhat den xem
                XoaCanhGiacCuaEnemy(ungVien);
                DieuHuongEnemyDenDiem(ungVien, viTriSuKien, tocDoDieuTra);
            }
            else
            {
                // Cac con khac vao trang thai canh giac, toa ra tim kiem trong 10s
                ThemHoacLamMoiCanhGiac(ungVien, viTriSuKien);
            }
        }

        // [KHONG XOA - TRUONG HOP 3] Phat su kien cho cac he thong khac lang nghe
        BaoDongSuKienPayload payload = new BaoDongSuKienPayload
        {
            truongHop = 2,
            loaiAmThanh = LoaiAmThanhBaoDong.Khac,
            viTri = viTriSuKien,
            banKinh = banKinhToaTimKiem,
            nguonLienQuan = enemyBiThuong,
            keTanCong = keTanCong
        };
        PhatSuKienMoRong(payload);
        OnBaoDongEnemyBiThuong?.Invoke(enemyBiThuong, viTriSuKien, keTanCong);
    }

    // =========================================================================
    // [KHONG XOA - TRUONG HOP 3] HAM KICH HOAT SU KIEN THU CONG / MO RONG
    // Cho phep cac script khac goi truc tiep de phat su kien bao dong chung.
    // =========================================================================
    public void KichHoatSuKienBaoDong(BaoDongSuKienPayload payload)
    {
        if (payload.truongHop == 1)
        {
            PhatBaoDongAmThanh(payload.viTri, payload.banKinh, payload.loaiAmThanh, payload.nguonLienQuan);
            return;
        }

        if (payload.truongHop == 2)
        {
            BaoDongEnemyBiThuong(payload.nguonLienQuan, payload.viTri, payload.keTanCong);
            return;
        }

        PhatSuKienMoRong(payload);
    }

    private void PhatSuKienMoRong(BaoDongSuKienPayload payload)
    {
        OnBaoDongXayRa?.Invoke(payload);
        onBaoDongUnityEvent?.Invoke(payload);
    }

    private void ThemHoacLamMoiCanhGiac(Transform enemy, Vector3 tamTimKiem)
    {
        float thoiGian = Mathf.Max(1f, thoiGianTimKiemCanhGiac);
        float banKinh = Mathf.Max(1f, banKinhToaTimKiem);

        for (int i = 0; i < danhSachCanhGiac.Count; i++)
        {
            if (danhSachCanhGiac[i].enemy == enemy)
            {
                TrangThaiCanhGiac capNhat = danhSachCanhGiac[i];
                capNhat.tamTimKiem = tamTimKiem;
                capNhat.banKinhToa = banKinh;
                capNhat.thoiGianConLai = thoiGian;
                capNhat.thoiGianDoiDiem = 0f;
                danhSachCanhGiac[i] = capNhat;
                DiChuyenToiDiemToa(enemy, tamTimKiem, banKinh);
                return;
            }
        }

        TrangThaiCanhGiac moi = new TrangThaiCanhGiac
        {
            enemy = enemy,
            tamTimKiem = tamTimKiem,
            banKinhToa = banKinh,
            thoiGianConLai = thoiGian,
            thoiGianDoiDiem = 0f
        };
        danhSachCanhGiac.Add(moi);
        DiChuyenToiDiemToa(enemy, tamTimKiem, banKinh);
    }

    private void XoaCanhGiacCuaEnemy(Transform enemy)
    {
        for (int i = danhSachCanhGiac.Count - 1; i >= 0; i--)
        {
            if (danhSachCanhGiac[i].enemy == enemy)
            {
                danhSachCanhGiac.RemoveAt(i);
            }
        }
    }

    private void CapNhatCanhGiac10Giay(float dt)
    {
        for (int i = danhSachCanhGiac.Count - 1; i >= 0; i--)
        {
            TrangThaiCanhGiac item = danhSachCanhGiac[i];
            if (item.enemy == null || !item.enemy.gameObject.activeInHierarchy)
            {
                danhSachCanhGiac.RemoveAt(i);
                continue;
            }

            item.thoiGianConLai -= dt;
            if (item.thoiGianConLai <= 0f)
            {
                Transform hetHan = item.enemy;
                danhSachCanhGiac.RemoveAt(i);
                TraVeTuanTraBinhThuong(hetHan);

                // [KHONG XOA - TRUONG HOP 3] Thong bao ket thuc canh giac cho cac he thong khac
                OnKetThucTimKiemCanhGiac?.Invoke(hetHan);
                onKetThucCanhGiacUnityEvent?.Invoke(hetHan);
                continue;
            }

            item.thoiGianDoiDiem -= dt;
            NavMeshAgent agent = item.enemy.GetComponent<NavMeshAgent>();
            bool daToiDiem = agent == null || !agent.isOnNavMesh || (!agent.pathPending && agent.remainingDistance <= Mathf.Max(0.8f, agent.stoppingDistance + 0.5f));

            if (item.thoiGianDoiDiem <= 0f || daToiDiem)
            {
                item.thoiGianDoiDiem = Mathf.Max(0.6f, chuKyDoiDiemToa);
                DiChuyenToiDiemToa(item.enemy, item.tamTimKiem, item.banKinhToa);
            }

            danhSachCanhGiac[i] = item;
        }
    }

    private void DiChuyenToiDiemToa(Transform enemy, Vector3 tam, float banKinh)
    {
        Vector2 rnd = UnityEngine.Random.insideUnitCircle * banKinh;
        Vector3 diemUngVien = tam + new Vector3(rnd.x, 0f, rnd.y);
        Vector3 diemHopLe = NavMesh.SamplePosition(diemUngVien, out NavMeshHit hit, navSampleRadius, NavMesh.AllAreas) ? hit.position : diemUngVien;
        DieuHuongEnemyDenDiem(enemy, diemHopLe, tocDoDieuTra);
    }

    private void DieuHuongEnemyDenDiem(Transform enemy, Vector3 diemDen, float tocDo)
    {
        if (enemy == null) return;

        NavMeshAgent agent = enemy.GetComponent<NavMeshAgent>();
        if (agent != null && agent.enabled)
        {
            if (!agent.isOnNavMesh && NavMesh.SamplePosition(enemy.position, out NavMeshHit startHit, navSampleRadius, NavMesh.AllAreas))
            {
                agent.Warp(startHit.position);
            }

            if (agent.isOnNavMesh)
            {
                Vector3 dest = NavMesh.SamplePosition(diemDen, out NavMeshHit hit, navSampleRadius, NavMesh.AllAreas) ? hit.position : diemDen;
                agent.isStopped = false;
                agent.speed = Mathf.Max(1f, tocDo);
                agent.SetDestination(dest);
            }
        }
    }

    private void TraVeTuanTraBinhThuong(Transform enemy)
    {
        if (enemy == null) return;

        if (enemy.TryGetComponent(out MeleeEnemyAI melee))
        {
            melee.SendMessage("EnterPatrol", true, SendMessageOptions.DontRequireReceiver);
            return;
        }

        if (enemy.TryGetComponent(out RangedEnemyAI ranged))
        {
            ranged.SendMessage("EnterPatrol", true, SendMessageOptions.DontRequireReceiver);
            return;
        }

        NavMeshAgent agent = enemy.GetComponent<NavMeshAgent>();
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = false;
        }
    }
}