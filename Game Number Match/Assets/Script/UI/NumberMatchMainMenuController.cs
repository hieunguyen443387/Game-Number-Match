using UnityEngine;
using UnityEngine.UI;

public class NumberMatchMainMenuController : MonoBehaviour
{
    [Header("Root")]
    public GameObject inGameRoot;
    public GameObject uiMainMenu;
    public GameObject confirmPopup;

    [Header("Main Menu Buttons")]
    public Button continueButton;
    public Button newGameButton;

    [Header("Confirm Popup Buttons")]
    public Button confirmStartNewGameButton;
    public Button confirmCancelButton;

    [Header("In-Game Buttons")]
    public Button backButton;

    [Header("Tham chiếu")]
    public NumberMatchSaveManager saveManager;

    private bool startNewGameDirectlyFromMenu;

    private void Awake()
    {
        ResolveReferences();
        BindButtons();
    }

    private void Start()
    {
        ShowInitialState();
    }

    private void OnDestroy()
    {
        UnbindButtons();
    }

    private void ResolveReferences()
    {
        if (saveManager == null)
            saveManager = FindFirstObjectByType<NumberMatchSaveManager>();
    }

    private void BindButtons()
    {
        if (continueButton != null) continueButton.onClick.AddListener(OnContinueClicked);
        if (newGameButton != null) newGameButton.onClick.AddListener(OnNewGameClicked);
        if (confirmStartNewGameButton != null) confirmStartNewGameButton.onClick.AddListener(OnConfirmStartNewGameClicked);
        if (confirmCancelButton != null) confirmCancelButton.onClick.AddListener(OnConfirmCancelClicked);
        if (backButton != null) backButton.onClick.AddListener(OnBackClicked);
    }

    private void UnbindButtons()
    {
        if (continueButton != null) continueButton.onClick.RemoveListener(OnContinueClicked);
        if (newGameButton != null) newGameButton.onClick.RemoveListener(OnNewGameClicked);
        if (confirmStartNewGameButton != null) confirmStartNewGameButton.onClick.RemoveListener(OnConfirmStartNewGameClicked);
        if (confirmCancelButton != null) confirmCancelButton.onClick.RemoveListener(OnConfirmCancelClicked);
        if (backButton != null) backButton.onClick.RemoveListener(OnBackClicked);
    }

    private void ShowInitialState()
    {
        if (inGameRoot != null) inGameRoot.SetActive(false);
        if (uiMainMenu != null) uiMainMenu.SetActive(true);
        if (confirmPopup != null) confirmPopup.SetActive(false);

        RefreshContinueButton();
    }

    private void RefreshContinueButton()
    {
        if (continueButton == null) return;

        bool hasSave = saveManager != null && saveManager.HasSaveData();
        continueButton.gameObject.SetActive(hasSave);
        continueButton.interactable = hasSave;
    }

    public void OnContinueClicked()
    {
        ResolveReferences();

        if (saveManager == null || !saveManager.HasSaveData())
        {
            Debug.LogWarning("[NumberMatchMainMenuController] Không có dữ liệu save để Continue.");
            RefreshContinueButton();
            return;
        }

        startNewGameDirectlyFromMenu = false;

        // Ngăn board fill random khi InGameRoot được bật.
        saveManager.PrepareBoardForContinue();

        if (confirmPopup != null) confirmPopup.SetActive(false);
        if (uiMainMenu != null) uiMainMenu.SetActive(false);
        if (inGameRoot != null) inGameRoot.SetActive(true);

        bool restored = saveManager.ContinueGame();
        if (!restored)
        {
            Debug.LogWarning("[NumberMatchMainMenuController] Continue thất bại, quay lại Main Menu.");
            ShowInitialState();
        }
    }

    public void OnNewGameClicked()
    {
        ResolveReferences();

        bool hasSave = saveManager != null && saveManager.HasSaveData();

        // Không có game đang chơi dở / đã win clear save -> vào game mới luôn, không cần confirm.
        if (startNewGameDirectlyFromMenu || !hasSave)
        {
            StartNewGameDirect();
            return;
        }

        if (confirmPopup != null) confirmPopup.SetActive(true);
    }

    public void OnConfirmCancelClicked()
    {
        if (confirmPopup != null) confirmPopup.SetActive(false);
    }

    public void OnConfirmStartNewGameClicked()
    {
        ResolveReferences();

        if (confirmPopup != null) confirmPopup.SetActive(false);
        if (uiMainMenu != null) uiMainMenu.SetActive(false);
        if (inGameRoot != null) inGameRoot.SetActive(true);

        if (saveManager != null)
        {
            saveManager.NewGame();
        }
        else
        {
            Debug.LogWarning("[NumberMatchMainMenuController] Không tìm thấy SaveManager, New Game chỉ bật InGameRoot.");
        }

        // Khi quay lại menu sau này, Continue sẽ khả dụng nếu đã có save.
        RefreshContinueButton();
    }

    public void OnBackClicked()
    {
        ResolveReferences();

        // Dọn hint visual để không bị sót khi ẩn InGameRoot.
        NumberMatchHintController hint = FindFirstObjectByType<NumberMatchHintController>();
        if (hint != null) hint.StopHint();

        if (saveManager != null)
            saveManager.Save();

        ShowMainMenu();
    }

    public void StartNewGameDirect()
    {
        startNewGameDirectlyFromMenu = false;
        ResolveReferences();

        if (confirmPopup != null) confirmPopup.SetActive(false);
        if (uiMainMenu != null) uiMainMenu.SetActive(false);
        if (inGameRoot != null) inGameRoot.SetActive(true);

        if (saveManager != null)
            saveManager.NewGame();
        else
            Debug.LogWarning("[NumberMatchMainMenuController] Không tìm thấy SaveManager, New Game chỉ bật InGameRoot.");

        RefreshContinueButton();
    }

    public void ShowMainMenuWithoutContinue()
    {
        ResolveReferences();

        NumberMatchHintController hint = FindFirstObjectByType<NumberMatchHintController>();
        if (hint != null) hint.StopHint();

        if (saveManager != null)
            saveManager.ClearSave();

        startNewGameDirectlyFromMenu = true;
        ShowMainMenu();
    }

    // Tiện ích nếu sau này bạn muốn thêm nút quay về menu.
    public void ShowMainMenu()
    {
        ResolveReferences();
        ShowInitialState();
    }
}
