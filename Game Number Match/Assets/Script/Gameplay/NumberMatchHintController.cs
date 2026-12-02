using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class NumberMatchHintController : MonoBehaviour
{
    public static NumberMatchHintController Instance { get; private set; }

    [Header("Tham chiếu")]
    public NumberMatchGameplay gameplay;
    public Button hintButton;
    public TMP_Text hintCountText;
    public GameObject hintCountPanel;

    [Header("Số lần Hint")]
    public int maxHintUses = 3;
    public string hintCountFormat = ""; // Để trống = chỉ hiện số, ví dụ "3"
    public Color hintCountColor = Color.white; // #FFFFFF
    public bool forceHintCountColorEveryFrame = true;

    [Header("Màu & Đường nối Hint")]
    public Color hintCellColor = new Color(199f / 255f, 209f / 255f, 219f / 255f, 1f); // #C7D1DB
    public Color hintLineColor = new Color(52f / 255f, 125f / 255f, 217f / 255f, 150f / 255f); // #347DD9, alpha 150
    public float hintLineWidth = 0.05f;
    public int hintLineSortingOrder = 21;
    public float hintLineZ = -0.12f;

    [Header("Gợi ý khi hết cặp")]
    public NumberMatchPlusController plusController;
    public float plusPulseScale = 1.12f;
    public float plusPulseDuration = 0.8f;

    private int usedHintCount = 0;
    private int hintIndexA = -1;
    private int hintIndexB = -1;
    private readonly System.Collections.Generic.List<GameObject> hintLineObjs = new System.Collections.Generic.List<GameObject>();
    private static Sprite cachedLineSprite;
    private bool isSubscribedToNumberClick;
    private bool isUiOwner;
    private bool isButtonListenerAdded;
    private Material hintCountMaterialInstance;
    private Material lastHintCountSourceMaterial;
    private Coroutine plusPulseRoutine;
    private Vector3 plusPulseBaseScale = Vector3.one;
    private Transform plusPulseTarget;

    public int RemainingHintUses => Mathf.Max(0, maxHintUses - usedHintCount);
    public int UsedHintCount => usedHintCount;

    public void RestoreUsedCount(int used)
    {
        usedHintCount = Mathf.Clamp(used, 0, maxHintUses);
        UpdateHintCountText();
    }

    private void Awake()
    {
        if (maxHintUses < 1) maxHintUses = 3;

        // Migration từ format cũ: giờ mặc định chỉ hiện số.
        if (hintCountFormat == "Hint: {0}/{1}") hintCountFormat = "";

        if (!string.IsNullOrEmpty(hintCountFormat) && !hintCountFormat.Contains("{0}"))
        {
            Debug.LogWarning("[NumberMatchHintController] Hint Count Format không chứa {0} nên số hint không đổi. Đã tự xóa format, chỉ hiện số.", this);
            hintCountFormat = "";
        }

        ClaimOwnership();

        if (!isUiOwner) return;

        EnsureReferences();
        EnsureCountReferences();

        if (hintButton != null && !isButtonListenerAdded)
        {
            hintButton.onClick.AddListener(UseHint);
            isButtonListenerAdded = true;
        }
    }

    private void Start()
    {
        if (!isUiOwner) return;

        // Không reset ở Start: SaveManager/Continue sẽ restore, NewGame sẽ quyết định reset hay giữ.
        UpdateHintCountText();
    }

    private void LateUpdate()
    {
        // Only the owner writes the UI, otherwise a duplicate controller can reset it to 3.
        if (isUiOwner && forceHintCountColorEveryFrame)
            UpdateHintCountText();
    }

    private void OnDestroy()
    {
        if (isButtonListenerAdded && hintButton != null)
            hintButton.onClick.RemoveListener(UseHint);
        isButtonListenerAdded = false;

        if (gameplay != null && isSubscribedToNumberClick)
            gameplay.NumberClicked -= StopHint;
        isSubscribedToNumberClick = false;

        if (Instance == this)
            Instance = null;

        if (plusPulseRoutine != null)
        {
            StopCoroutine(plusPulseRoutine);
            plusPulseRoutine = null;
        }
        if (plusPulseTarget != null)
        {
            plusPulseTarget.localScale = plusPulseBaseScale;
            plusPulseTarget = null;
        }

        ClearHintLines();

        if (hintCountMaterialInstance != null)
            Destroy(hintCountMaterialInstance);
    }

    private void ClaimOwnership()
    {
        bool hasButton = hintButton != null;

        if (Instance == null || (hasButton && Instance.hintButton == null))
        {
            if (Instance != null)
            {
                if (hintCountText == null) hintCountText = Instance.hintCountText;
                if (hintCountPanel == null) hintCountPanel = Instance.hintCountPanel;
                if (hintButton == null) hintButton = Instance.hintButton;
                usedHintCount = Instance.usedHintCount;

                Instance.isUiOwner = false;
                if (Instance.isButtonListenerAdded && Instance.hintButton != null)
                {
                    Instance.hintButton.onClick.RemoveListener(Instance.UseHint);
                    Instance.isButtonListenerAdded = false;
                }
            }

            Instance = this;
            isUiOwner = true;
        }
        else
        {
            isUiOwner = false;
            Debug.LogWarning("[NumberMatchHintController] Có nhiều hơn 1 controller trong scene. Component có Hint Button sẽ cập nhật Hint Count Text. Hãy xóa component thừa.", this);
        }
    }

    private void EnsureReferences()
    {
        if (gameplay == null)
            gameplay = FindFirstObjectByType<NumberMatchGameplay>();

        if (plusController == null)
            plusController = FindFirstObjectByType<NumberMatchPlusController>();

        if (gameplay != null && !isSubscribedToNumberClick)
        {
            gameplay.NumberClicked += StopHint;
            isSubscribedToNumberClick = true;
        }
    }

    private void EnsureCountReferences()
    {
        if (hintCountText == null && hintCountPanel != null)
            hintCountText = hintCountPanel.GetComponentInChildren<TMP_Text>(true);
    }

    public void UseHint()
    {
        if (!Application.isPlaying) return;

        if (!isUiOwner)
        {
            if (Instance != null) Instance.UseHint();
            return;
        }

        EnsureReferences();
        EnsureCountReferences();
        if (gameplay == null) return;

        // Test flow: when hints run out, pressing the Hint Button refills them,
        // similar to watching an ad. The count text/panel reappears with 3 hints.
        if (RemainingHintUses <= 0)
        {
            RefillHints();
            return;
        }

        // Nếu hint trước vẫn còn hiển thị và người chơi chưa click số nào,
        // bấm Hint lại chỉ đổi cặp được gợi ý, không tiêu thêm lượt.
        bool keepCurrentUse = HasActiveHint();

        gameplay.ClearSelectedCell();
        gameplay.RebuildSlotCache();

        if (!TryFindHintPair(out int pairA, out int pairB))
        {
            Debug.Log("[NumberMatchHintController] Hint: không tìm thấy cặp số nào có thể ăn.");
            PulsePlusButton();
            return;
        }

        StopHint();

        if (keepCurrentUse)
        {
            Debug.Log("[NumberMatchHintController] Giữ lượt hint: hint trước chưa được chơi.");
        }
        else
        {
            usedHintCount++;
            Debug.Log($"[NumberMatchHintController] Đã dùng hint: {usedHintCount}/{maxHintUses}, còn {RemainingHintUses}. Text = '{GetHintCountValue()}'.");
        }

        UpdateHintCountText();

        ApplyHint(pairA, pairB);
    }

    private bool TryFindHintPair(out int pairA, out int pairB)
    {
        pairA = -1;
        pairB = -1;

        int slotCount = gameplay.SlotCount;
        for (int i = 0; i < slotCount; i++)
        {
            if (!gameplay.IsSlotNumberActive(i)) continue;

            for (int j = i + 1; j < slotCount; j++)
            {
                if (!gameplay.IsSlotNumberActive(j)) continue;

                if (gameplay.CanMatch(i, j))
                {
                    pairA = i;
                    pairB = j;
                    return true;
                }
            }
        }

        return false;
    }

    private void ApplyHint(int pairA, int pairB)
    {
        hintIndexA = pairA;
        hintIndexB = pairB;

        SpriteRenderer spriteA = gameplay.GetCellSprite(pairA);
        SpriteRenderer spriteB = gameplay.GetCellSprite(pairB);
        if (spriteA != null) spriteA.color = hintCellColor;
        if (spriteB != null) spriteB.color = hintCellColor;

        Transform cellA = gameplay.GetCellTransform(pairA);
        Transform cellB = gameplay.GetCellTransform(pairB);
        if (cellA == null || cellB == null) return;

        ClearHintLines();

        // Cặp cuối hàng trên - đầu hàng dưới: vẽ 2 đoạn ra ngoài màn hình, không chéo.
        if (gameplay.IsRowWrapPair(pairA, pairB, out int upperIdx, out int lowerIdx))
        {
            Transform upperCell = gameplay.GetCellTransform(upperIdx);
            Transform lowerCell = gameplay.GetCellTransform(lowerIdx);
            if (upperCell != null && lowerCell != null)
            {
                Vector3 upperStart = upperCell.position;
                Vector3 lowerEnd = lowerCell.position;
                upperStart.z = hintLineZ;
                lowerEnd.z = hintLineZ;

                float rightEdgeX = gameplay.GetCameraWorldEdgeX(true, hintLineZ);
                float leftEdgeX = gameplay.GetCameraWorldEdgeX(false, hintLineZ);

                Vector3 upperOut = new Vector3(rightEdgeX, upperStart.y, hintLineZ);
                Vector3 lowerIn = new Vector3(leftEdgeX, lowerEnd.y, hintLineZ);

                GameObject topLine = CreateHintLine(upperStart, upperOut);
                if (topLine != null) hintLineObjs.Add(topLine);

                GameObject bottomLine = CreateHintLine(lowerIn, lowerEnd);
                if (bottomLine != null) hintLineObjs.Add(bottomLine);
                return;
            }
        }

        Vector3 start = cellA.position;
        Vector3 end = cellB.position;
        start.z = hintLineZ;
        end.z = hintLineZ;

        GameObject line = CreateHintLine(start, end);
        if (line != null) hintLineObjs.Add(line);
    }

    private void RefillHints()
    {
        usedHintCount = 0;
        UpdateHintCountText();
        Debug.Log($"[NumberMatchHintController] Hint refilled: {maxHintUses}. Text = '{GetHintCountValue()}'.");
    }

    private string GetHintCountValue()
    {
        return string.IsNullOrEmpty(hintCountFormat)
            ? RemainingHintUses.ToString()
            : string.Format(hintCountFormat, RemainingHintUses, maxHintUses);
    }

    private void UpdateHintCountText()
    {
        EnsureCountReferences();

        bool shouldShow = RemainingHintUses > 0;
        SetHintCountVisible(shouldShow);

        if (hintCountText == null) return;

        ApplyHintCountColor();

        if (!shouldShow) return;

        string value = GetHintCountValue();
        if (hintCountText.text != value)
            hintCountText.text = value;

        ApplyHintCountColor();
    }

    private void SetHintCountVisible(bool visible)
    {
        if (hintCountPanel != null && hintCountPanel.activeSelf != visible)
            hintCountPanel.SetActive(visible);

        if (hintCountText != null && hintCountText.gameObject.activeSelf != visible)
            hintCountText.gameObject.SetActive(visible);
    }

    private void ApplyHintCountColor()
    {
        if (hintCountText == null) return;

        // Vertex color.
        hintCountText.color = hintCountColor;

        // TMP font material can still tint the text. Clone it so other TMP texts are unaffected.
        Material sourceMat = hintCountText.fontSharedMaterial;
        if (sourceMat == null && hintCountText.font != null)
            sourceMat = hintCountText.font.material;
        if (sourceMat == null) return;

        if (hintCountMaterialInstance != null && sourceMat == hintCountMaterialInstance)
        {
            SetHintCountMaterialFaceColor(hintCountMaterialInstance);
            return;
        }

        if (hintCountMaterialInstance == null || lastHintCountSourceMaterial != sourceMat)
        {
            if (hintCountMaterialInstance != null)
                Destroy(hintCountMaterialInstance);

            lastHintCountSourceMaterial = sourceMat;
            hintCountMaterialInstance = new Material(sourceMat);
            hintCountMaterialInstance.name = sourceMat.name + " (HintCount)";
            hintCountText.fontSharedMaterial = hintCountMaterialInstance;
        }

        SetHintCountMaterialFaceColor(hintCountMaterialInstance);
    }

    private void SetHintCountMaterialFaceColor(Material mat)
    {
        if (mat == null) return;

        if (mat.HasProperty("_FaceColor"))
            mat.SetColor("_FaceColor", hintCountColor);

        if (mat.HasProperty("_Color"))
            mat.SetColor("_Color", hintCountColor);
    }

    private bool HasActiveHint()
    {
        return hintIndexA >= 0 || hintIndexB >= 0 || hintLineObjs.Count > 0;
    }

    public void StopHint()
    {
        RestoreCellColor(hintIndexA);
        RestoreCellColor(hintIndexB);

        ClearHintLines();

        hintIndexA = -1;
        hintIndexB = -1;
    }

    private void ClearHintLines()
    {
        for (int i = 0; i < hintLineObjs.Count; i++)
        {
            if (hintLineObjs[i] != null)
                Destroy(hintLineObjs[i]);
        }
        hintLineObjs.Clear();
    }

    private void RestoreCellColor(int slotIdx)
    {
        if (slotIdx < 0) return;
        if (gameplay == null) return;

        SpriteRenderer sr = gameplay.GetCellSprite(slotIdx);
        if (sr != null)
            sr.color = gameplay.normalCellColor;
    }

    private GameObject CreateHintLine(Vector3 start, Vector3 end)
    {
        GameObject line = new GameObject("__HintLine");
        SpriteRenderer sr = line.AddComponent<SpriteRenderer>();
        sr.sprite = GetLineSprite();
        sr.color = hintLineColor;
        sr.sortingOrder = hintLineSortingOrder;

        // Sprite pivot is left-center, so the line spans exactly from start to end.
        line.transform.position = start;

        Vector3 dir = end - start;
        float distance = dir.magnitude;
        if (distance > 0.0001f)
        {
            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            line.transform.rotation = Quaternion.Euler(0f, 0f, angle);
        }

        line.transform.localScale = new Vector3(distance, Mathf.Max(0.005f, hintLineWidth), 1f);
        return line;
    }

    private void PulsePlusButton()
    {
        if (plusController == null)
            plusController = FindFirstObjectByType<NumberMatchPlusController>();
        if (plusController == null || plusController.plusButton == null) return;

        Transform target = plusController.plusButton.transform;
        if (target == null) return;

        if (plusPulseRoutine != null)
        {
            StopCoroutine(plusPulseRoutine);
            plusPulseRoutine = null;
            if (plusPulseTarget != null)
                plusPulseTarget.localScale = plusPulseBaseScale;
        }

        plusPulseTarget = target;
        plusPulseBaseScale = target.localScale;
        plusPulseRoutine = StartCoroutine(PulsePlusRoutine(target, plusPulseBaseScale));
    }

    private IEnumerator PulsePlusRoutine(Transform target, Vector3 baseScale)
    {
        float half = Mathf.Max(0.05f, plusPulseDuration * 0.5f);
        Vector3 peak = baseScale * Mathf.Max(1f, plusPulseScale);

        float t = 0f;
        while (t < half)
        {
            t += Time.unscaledDeltaTime;
            float p = Mathf.Clamp01(t / half);
            float eased = Mathf.SmoothStep(0f, 1f, p);
            if (target != null) target.localScale = Vector3.LerpUnclamped(baseScale, peak, eased);
            yield return null;
        }

        t = 0f;
        while (t < half)
        {
            t += Time.unscaledDeltaTime;
            float p = Mathf.Clamp01(t / half);
            float eased = Mathf.SmoothStep(0f, 1f, p);
            if (target != null) target.localScale = Vector3.LerpUnclamped(peak, baseScale, eased);
            yield return null;
        }

        if (target != null) target.localScale = baseScale;
        plusPulseRoutine = null;
        plusPulseTarget = null;
    }

    private static Sprite GetLineSprite()
    {
        if (cachedLineSprite != null) return cachedLineSprite;

        Texture2D tex = new Texture2D(1, 1);
        tex.SetPixel(0, 0, Color.white);
        tex.Apply();

        cachedLineSprite = Sprite.Create(tex, new Rect(0f, 0f, 1f, 1f), new Vector2(0f, 0.5f), 1f);
        cachedLineSprite.name = "__HintLineSprite";
        return cachedLineSprite;
    }
}
