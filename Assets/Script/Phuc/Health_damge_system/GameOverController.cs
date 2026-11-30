using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public class GameOverController : MonoBehaviour
{
    [Header("UI Màn Hình Thua Game")]
    [Tooltip("Panel UI chứa màn hình thua game (mặc định sẽ ẩn khi bắt đầu).")]
    [SerializeField] private GameObject gameOverPanel;

    [Tooltip("Tùy chọn CanvasGroup để làm hiệu ứng fade-in khi hiện màn thua.")]
    [SerializeField] private CanvasGroup canvasGroup;

    [SerializeField] private float fadeInDuration = 0.35f;

    [Header("Thời Gian & Con Trỏ Chuột")]
    [Tooltip("Tạm dừng game (Time.timeScale = 0) khi hiện màn hình thua.")]
    [SerializeField] private bool pauseGameOnGameOver = false;

    [Tooltip("Mở khóa và hiện con trỏ chuột khi thua game.")]
    [SerializeField] private bool unlockCursorOnGameOver = true;

    [Header("Tự Động Liên Kết Player")]
    [SerializeField] private HealthSystem playerHealth;

    [Tooltip("Tên Scene Menu chính nếu bấm nút Về Menu (để trống nếu chưa có).")]
    [SerializeField] private string mainMenuSceneName = "";

    private bool isGameOverShown = false;
    private Coroutine fadeRoutine;

    public bool IsGameOverShown => isGameOverShown;

    private void Awake()
    {
        if (gameOverPanel != null)
        {
            gameOverPanel.SetActive(false);
        }

        if (canvasGroup != null)
        {
            canvasGroup.alpha = 0f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
        }

        if (playerHealth == null)
        {
            HealthSystem[] allHealth = UnityEngine.Object.FindObjectsByType<HealthSystem>(FindObjectsSortMode.None);
            for (int i = 0; i < allHealth.Length; i++)
            {
                if (allHealth[i] != null && allHealth[i].Phe == HealthSystem.LoaiDoiTuong.NguoiChoi)
                {
                    playerHealth = allHealth[i];
                    break;
                }
            }
        }
    }

    private void OnEnable()
    {
        if (playerHealth != null)
        {
            playerHealth.onChet.AddListener(HandlePlayerDied);
        }
    }

    private void OnDisable()
    {
        if (playerHealth != null)
        {
            playerHealth.onChet.RemoveListener(HandlePlayerDied);
        }
    }

    private void HandlePlayerDied()
    {
        ShowGameOver();
    }

    public void ShowGameOver()
    {
        if (isGameOverShown) return;
        isGameOverShown = true;

        if (gameOverPanel != null)
        {
            gameOverPanel.SetActive(true);
        }

        if (unlockCursorOnGameOver)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        if (pauseGameOnGameOver)
        {
            Time.timeScale = 0f;
        }

        if (canvasGroup != null)
        {
            if (fadeRoutine != null) StopCoroutine(fadeRoutine);
            fadeRoutine = StartCoroutine(FadeInRoutine());
        }
    }

    private IEnumerator FadeInRoutine()
    {
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = true;

        float duration = Mathf.Max(0.01f, fadeInDuration);
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            canvasGroup.alpha = Mathf.Clamp01(elapsed / duration);
            yield return null;
        }

        canvasGroup.alpha = 1f;
        canvasGroup.interactable = true;
        fadeRoutine = null;
    }

    public void RestartGame()
    {
        Time.timeScale = 1f;
        isGameOverShown = false;
        Scene activeScene = SceneManager.GetActiveScene();
        SceneManager.LoadScene(activeScene.buildIndex);
    }

    public void LoadMainMenu()
    {
        Time.timeScale = 1f;
        isGameOverShown = false;
        if (!string.IsNullOrWhiteSpace(mainMenuSceneName))
        {
            SceneManager.LoadScene(mainMenuSceneName);
        }
    }
}