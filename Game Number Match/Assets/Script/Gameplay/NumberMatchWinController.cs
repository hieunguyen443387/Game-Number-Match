using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class NumberMatchWinController : MonoBehaviour
{
    [Header("Tham chiếu")]
    public NumberMatchBoard board;
    public NumberMatchGameplay gameplay;
    public NumberMatchPlusController plusController;
    public NumberMatchSaveManager saveManager;
    public NumberMatchMainMenuController menuController;

    [Header("Win UI")]
    public GameObject winGamePanel;             // Panel thắng (bật/tắt)
    public CanvasGroup winGamePanelCanvasGroup;  // Tùy chọn: kéo CanvasGroup để fade. Để trống script sẽ tự lấy/add trên winGamePanel.
    public TMP_Text winScoreText;                // Text hiển thị điểm đạt được trong WinPanel
    public string winScoreFormat = "{0}";        // Ví dụ: "Score: {0}"
    public Button winNewGameButton;
    public Button winMainMenuButton;
    public TMP_Text congratulationText;         // Chữ "Congratulation"
    public bool applyAccentColor = true;
    public Color winAccentColor = new Color32(0x4B, 0x90, 0xDE, 0xFF); // #4B90DE

    [Header("Win Popup (Congratulation)")]
    public GameObject winCongratulationPopup;           // Popup "Congratulation", mặc định tắt như Win Panel
    public CanvasGroup winCongratulationCanvasGroup;    // Tùy chọn: để trống script tự lấy/add
    public NumberMatchFireworksController congratulationFireworks; // Tùy chọn: gắn script pháo hoa lên object trong popup
    public float congratsFadeInDuration = 0.45f;
    public float congratsHoldDuration = 0.9f;
    public float congratsFadeOutDuration = 0.25f;
    public float congratsStartScale = 0.6f;

    [Header("Hiệu ứng")]
    public float fadeDuration = 0.8f;
    public float winCheckInterval = 0.35f;

    private bool hasWon;
    private float nextWinCheckTime;
    private Coroutine winRoutine;
    private int lastWinScore;

    private void Awake()
    {
        ResolveReferences();
        SetupWinPanel();
        BindButtons();
    }

    private void OnEnable()
    {
        // Khi InGameRoot bật lại (New Game / Continue), đảm bảo trạng thái win sạch.
        if (!hasWon)
            ResetWinStateImmediate();
    }

    private void Start()
    {
        ResetWinStateImmediate();
    }

    private void OnDestroy()
    {
        UnbindButtons();
    }

    private void Update()
    {
        if (!Application.isPlaying) return;
        if (hasWon) return;
        if (Time.unscaledTime < nextWinCheckTime) return;
        nextWinCheckTime = Time.unscaledTime + Mathf.Max(0.1f, winCheckInterval);

        if (IsWinConditionMet())
            TriggerWin();
    }

    private void ResolveReferences()
    {
        if (board == null) board = FindFirstObjectByType<NumberMatchBoard>();
        if (gameplay == null) gameplay = FindFirstObjectByType<NumberMatchGameplay>();
        if (plusController == null) plusController = FindFirstObjectByType<NumberMatchPlusController>();
        if (saveManager == null) saveManager = FindFirstObjectByType<NumberMatchSaveManager>();
        if (menuController == null) menuController = FindFirstObjectByType<NumberMatchMainMenuController>();
    }

    private void SetupWinPanel()
    {
        if (winGamePanel != null && winGamePanelCanvasGroup == null)
            winGamePanelCanvasGroup = winGamePanel.GetComponent<CanvasGroup>();

        if (winGamePanelCanvasGroup == null && winGamePanel != null)
            winGamePanelCanvasGroup = winGamePanel.AddComponent<CanvasGroup>();

        SetupCongratulationPopup();
        ApplyAccentColors();
    }

    private void ApplyAccentColors()
    {
        if (!applyAccentColor) return;

        if (congratulationText != null)
            congratulationText.color = winAccentColor;

        ApplyButtonTextColor(winNewGameButton, winAccentColor);
        ApplyButtonTextColor(winMainMenuButton, winAccentColor);
    }

    private static void ApplyButtonTextColor(Button button, Color color)
    {
        if (button == null) return;
        TMP_Text text = button.GetComponentInChildren<TMP_Text>(true);
        if (text != null)
            text.color = color;
    }

    private void SetupCongratulationPopup()
    {
        if (winCongratulationPopup != null && winCongratulationCanvasGroup == null)
            winCongratulationCanvasGroup = winCongratulationPopup.GetComponent<CanvasGroup>();

        if (winCongratulationCanvasGroup == null && winCongratulationPopup != null)
            winCongratulationCanvasGroup = winCongratulationPopup.AddComponent<CanvasGroup>();
    }

    private void BindButtons()
    {
        if (winNewGameButton != null) winNewGameButton.onClick.AddListener(OnWinNewGameClicked);
        if (winMainMenuButton != null) winMainMenuButton.onClick.AddListener(OnWinMainMenuClicked);
    }

    private void UnbindButtons()
    {
        if (winNewGameButton != null) winNewGameButton.onClick.RemoveListener(OnWinNewGameClicked);
        if (winMainMenuButton != null) winMainMenuButton.onClick.RemoveListener(OnWinMainMenuClicked);
    }

    private bool IsWinConditionMet()
    {
        ResolveReferences();

        if (board == null || gameplay == null || plusController == null) return false;
        if (gameplay.IsAnimatingMatch) return false;
        if (gameplay.IsInputLocked) return false;
        if (plusController.RemainingPlusUses > 0) return false;
        if (gameplay.HasAnyMatch()) return false;

        return true;
    }

    private void TriggerWin()
    {
        if (hasWon) return;
        hasWon = true;

        ResolveReferences();

        if (gameplay != null)
            gameplay.SetInputLocked(true);

        // Dừng hint đang hiển thị nếu có.
        NumberMatchHintController hint = FindFirstObjectByType<NumberMatchHintController>();
        if (hint != null) hint.StopHint();

        lastWinScore = (gameplay != null) ? gameplay.CurrentScore : 0;
        UpdateWinScoreText();

        // Thắng rồi thì không cho Continue lại trạng thái đã hết nước.
        if (saveManager != null)
        {
            saveManager.ClearSave();
            saveManager.SetSaveSuppressed(true);
        }

        if (winRoutine != null) StopCoroutine(winRoutine);
        winRoutine = StartCoroutine(WinSequenceRoutine());

        Debug.Log("[NumberMatchWinController] Win condition met: hết Plus và không còn nước đi.");
    }

    private void UpdateWinScoreText()
    {
        if (winScoreText == null) return;

        int score = hasWon ? lastWinScore : ((gameplay != null) ? gameplay.CurrentScore : lastWinScore);
        string format = string.IsNullOrEmpty(winScoreFormat) ? "{0}" : winScoreFormat;
        winScoreText.text = string.Format(format, score);
    }

    private IEnumerator WinSequenceRoutine()
    {
        // 1) Hiển thị popup "Congratulation" trước.
        yield return PlayCongratulationPopupRoutine();

        // 2) Ẩn board và hiện Win Panel.
        PrepareWinPanelForShow();

        float duration = Mathf.Max(0.05f, fadeDuration);
        float t = 0f;

        // Capture board visuals at start of fade.
        List<SpriteRenderer> spriteRenderers = CollectBoardSpriteRenderers();
        List<TMP_Text> tmpTexts = CollectBoardTmpTexts();
        Dictionary<SpriteRenderer, Color> spriteBaseColors = CaptureSpriteColors(spriteRenderers);
        Dictionary<TMP_Text, Color> tmpBaseColors = CaptureTmpColors(tmpTexts);

        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float p = Mathf.Clamp01(t / duration);
            float eased = Mathf.SmoothStep(0f, 1f, p);

            ApplyBoardFade(spriteBaseColors, tmpBaseColors, 1f - eased);
            ApplyWinPanelAlpha(eased);

            yield return null;
        }

        ApplyBoardFade(spriteBaseColors, tmpBaseColors, 0f);
        ApplyWinPanelAlpha(1f);
        SetWinPanelInteractable(true);

        winRoutine = null;
    }

    private IEnumerator PlayCongratulationPopupRoutine()
    {
        if (winCongratulationPopup == null)
            yield break;

        if (winCongratulationCanvasGroup == null)
            SetupCongratulationPopup();

        winCongratulationPopup.SetActive(true);
        if (winCongratulationCanvasGroup != null)
        {
            winCongratulationCanvasGroup.alpha = 0f;
            winCongratulationCanvasGroup.interactable = false;
            winCongratulationCanvasGroup.blocksRaycasts = false;
        }

        if (congratulationFireworks != null)
            congratulationFireworks.Play();

        Vector3 baseScale = Vector3.one;
        Transform popupTr = winCongratulationPopup.transform;
        float startScale = Mathf.Max(0.01f, congratsStartScale);
        popupTr.localScale = baseScale * startScale;

        // Fade/scale in: nhỏ + mờ -> rõ + phóng to.
        float inDuration = Mathf.Max(0.01f, congratsFadeInDuration);
        float t = 0f;
        while (t < inDuration)
        {
            t += Time.unscaledDeltaTime;
            float p = Mathf.Clamp01(t / inDuration);
            float eased = Mathf.SmoothStep(0f, 1f, p);
            popupTr.localScale = Vector3.LerpUnclamped(baseScale * startScale, baseScale, eased);
            if (winCongratulationCanvasGroup != null)
                winCongratulationCanvasGroup.alpha = eased;
            yield return null;
        }

        popupTr.localScale = baseScale;
        if (winCongratulationCanvasGroup != null)
            winCongratulationCanvasGroup.alpha = 1f;

        float hold = Mathf.Max(0f, congratsHoldDuration);
        if (hold > 0f)
            yield return new WaitForSecondsRealtime(hold);

        // Fade out trước khi sang Win Panel.
        float outDuration = Mathf.Max(0.01f, congratsFadeOutDuration);
        t = 0f;
        while (t < outDuration)
        {
            t += Time.unscaledDeltaTime;
            float p = Mathf.Clamp01(t / outDuration);
            float eased = Mathf.SmoothStep(0f, 1f, p);
            popupTr.localScale = Vector3.LerpUnclamped(baseScale, baseScale * 1.02f, eased);
            if (winCongratulationCanvasGroup != null)
                winCongratulationCanvasGroup.alpha = 1f - eased;
            yield return null;
        }

        HideCongratulationPopupImmediate();
    }

    private void HideCongratulationPopupImmediate()
    {
        if (congratulationFireworks != null)
            congratulationFireworks.Stop(true);

        if (winCongratulationCanvasGroup != null)
        {
            winCongratulationCanvasGroup.alpha = 0f;
            winCongratulationCanvasGroup.interactable = false;
            winCongratulationCanvasGroup.blocksRaycasts = false;
        }

        if (winCongratulationPopup != null)
        {
            winCongratulationPopup.transform.localScale = Vector3.one;
            winCongratulationPopup.SetActive(false);
        }
    }

    private void PrepareWinPanelForShow()
    {
        if (winGamePanel != null && !winGamePanel.activeSelf)
            winGamePanel.SetActive(true);

        if (winGamePanelCanvasGroup != null)
        {
            winGamePanelCanvasGroup.alpha = 0f;
            winGamePanelCanvasGroup.interactable = false;
            winGamePanelCanvasGroup.blocksRaycasts = false;
        }
    }

    private void ApplyWinPanelAlpha(float alpha)
    {
        if (winGamePanelCanvasGroup != null)
            winGamePanelCanvasGroup.alpha = Mathf.Clamp01(alpha);

        if (winGamePanel != null && !winGamePanel.activeSelf)
            winGamePanel.SetActive(true);
    }

    private void SetWinPanelInteractable(bool interactable)
    {
        if (winGamePanelCanvasGroup != null)
        {
            winGamePanelCanvasGroup.interactable = interactable;
            winGamePanelCanvasGroup.blocksRaycasts = interactable;
        }
    }

    private List<SpriteRenderer> CollectBoardSpriteRenderers()
    {
        List<SpriteRenderer> result = new List<SpriteRenderer>();
        if (board == null) return result;
        board.GetComponentsInChildren(true, result);
        return result;
    }

    private List<TMP_Text> CollectBoardTmpTexts()
    {
        List<TMP_Text> result = new List<TMP_Text>();
        if (board == null) return result;
        board.GetComponentsInChildren(true, result);
        return result;
    }

    private Dictionary<SpriteRenderer, Color> CaptureSpriteColors(List<SpriteRenderer> renderers)
    {
        Dictionary<SpriteRenderer, Color> dict = new Dictionary<SpriteRenderer, Color>();
        if (renderers == null) return dict;
        for (int i = 0; i < renderers.Count; i++)
        {
            SpriteRenderer sr = renderers[i];
            if (sr != null && !dict.ContainsKey(sr))
                dict[sr] = sr.color;
        }
        return dict;
    }

    private Dictionary<TMP_Text, Color> CaptureTmpColors(List<TMP_Text> texts)
    {
        Dictionary<TMP_Text, Color> dict = new Dictionary<TMP_Text, Color>();
        if (texts == null) return dict;
        for (int i = 0; i < texts.Count; i++)
        {
            TMP_Text t = texts[i];
            if (t != null && !dict.ContainsKey(t))
                dict[t] = t.color;
        }
        return dict;
    }

    private void ApplyBoardFade(Dictionary<SpriteRenderer, Color> spriteBase, Dictionary<TMP_Text, Color> tmpBase, float alphaMultiplier)
    {
        float a = Mathf.Clamp01(alphaMultiplier);

        if (spriteBase != null)
        {
            foreach (KeyValuePair<SpriteRenderer, Color> kv in spriteBase)
            {
                SpriteRenderer sr = kv.Key;
                if (sr == null) continue;
                Color c = kv.Value;
                c.a *= a;
                sr.color = c;
            }
        }

        if (tmpBase != null)
        {
            foreach (KeyValuePair<TMP_Text, Color> kv in tmpBase)
            {
                TMP_Text t = kv.Key;
                if (t == null) continue;
                Color c = kv.Value;
                c.a *= a;
                t.color = c;
            }
        }
    }

    public void OnWinNewGameClicked()
    {
        ResolveReferences();
        ResetWinStateImmediate();

        if (menuController != null)
            menuController.StartNewGameDirect();
        else if (saveManager != null)
            saveManager.NewGame();
    }

    public void OnWinMainMenuClicked()
    {
        ResolveReferences();
        ResetWinStateImmediate();

        if (menuController != null)
            menuController.ShowMainMenuWithoutContinue();
        else
        {
            if (saveManager != null) saveManager.ClearSave();
        }
    }

    public void ResetWinStateImmediate()
    {
        hasWon = false;
        nextWinCheckTime = Time.unscaledTime + 0.5f;

        if (winRoutine != null)
        {
            StopCoroutine(winRoutine);
            winRoutine = null;
        }

        ResolveReferences();

        if (saveManager != null)
            saveManager.SetSaveSuppressed(false);

        if (gameplay != null)
            gameplay.SetInputLocked(false);

        RestoreBoardAlpha();
        HideWinPanelImmediate();
    }

    private void RestoreBoardAlpha()
    {
        if (board == null) return;

        SpriteRenderer[] srs = board.GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < srs.Length; i++)
        {
            SpriteRenderer sr = srs[i];
            if (sr == null) continue;
            Color c = sr.color;
            c.a = 1f;
            sr.color = c;
        }

        TMP_Text[] tmps = board.GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < tmps.Length; i++)
        {
            TMP_Text t = tmps[i];
            if (t == null) continue;
            Color c = t.color;
            c.a = 1f;
            t.color = c;
        }
    }

    private void HideWinPanelImmediate()
    {
        if (winGamePanelCanvasGroup != null)
        {
            winGamePanelCanvasGroup.alpha = 0f;
            winGamePanelCanvasGroup.interactable = false;
            winGamePanelCanvasGroup.blocksRaycasts = false;
        }

        if (winGamePanel != null)
            winGamePanel.SetActive(false);

        HideCongratulationPopupImmediate();
    }
}
