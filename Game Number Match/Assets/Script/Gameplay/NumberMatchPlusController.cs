using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class NumberMatchPlusController : MonoBehaviour
{
    [Header("Tham chiếu")]
    public NumberMatchBoard board;
    public NumberMatchGameplay gameplay;
    public Button plusButton;
    public TMP_Text plusCountText;
    public GameObject plusCountPanel;

    [Header("Cấu hình Plus")]
    public int maxPlusUses = 5;
    public string plusCountFormat = ""; // Để trống = chỉ hiện số, ví dụ "5"
    public Color plusCountColor = Color.white; // #FFFFFF
    public bool forcePlusCountColorEveryFrame = true;

    [Header("Hiệu ứng rải số")]
    public float plusRevealDelayPerRow = 0.08f;
    public float plusRevealPopDuration = 0.12f;

    private int usedPlusCount = 0;
    private bool isPlusAnimating = false;
    private int lastPlusFrame = -1;
    private Material plusCountMaterialInstance;
    private Material lastSourceMaterial;

    public int RemainingPlusUses => Mathf.Max(0, maxPlusUses - usedPlusCount);
    public int UsedPlusCount => usedPlusCount;

    public void RestoreUsedCount(int used)
    {
        usedPlusCount = Mathf.Clamp(used, 0, maxPlusUses);
        isPlusAnimating = false;
        UpdatePlusCountText();
    }

    private void Awake()
    {
        if (maxPlusUses < 1) maxPlusUses = 5;

        if (board == null)
            board = FindFirstObjectByType<NumberMatchBoard>();

        if (gameplay == null)
            gameplay = FindFirstObjectByType<NumberMatchGameplay>();

        EnsureCountReferences();

        // Migration: format cũ hiển thị dạng "Plus: 5/5", giờ chỉ hiện số.
        if (plusCountFormat == "Plus: {0}/{1}") plusCountFormat = "";

        if (!string.IsNullOrEmpty(plusCountFormat) && !plusCountFormat.Contains("{0}"))
        {
            Debug.LogWarning("[NumberMatchPlusController] Plus Count Format không chứa {0} nên số plus không đổi. Đã tự xóa format, chỉ hiện số.", this);
            plusCountFormat = "";
        }

        if (plusButton != null)
            plusButton.onClick.AddListener(UsePlus);
    }

    private void Start()
    {
        isPlusAnimating = false;
        // Không reset ở Start: SaveManager/Continue sẽ restore, NewGame sẽ reset.
        UpdatePlusCountText();
    }

    private void LateUpdate()
    {
        // Luôn cưỡng bức cập nhật để text/panel/màu không bị UI khác ghi đè.
        if (forcePlusCountColorEveryFrame)
            UpdatePlusCountText();
    }

    private void OnDestroy()
    {
        if (plusButton != null)
            plusButton.onClick.RemoveListener(UsePlus);

        if (plusCountMaterialInstance != null)
            Destroy(plusCountMaterialInstance);
    }

    private void EnsureCountReferences()
    {
        if (plusCountText == null && plusCountPanel != null)
            plusCountText = plusCountPanel.GetComponentInChildren<TMP_Text>(true);
    }

    public void UsePlus()
    {
        if (isPlusAnimating) return;
        if (Time.frameCount == lastPlusFrame) return;
        if (!Application.isPlaying) return;
        if (board == null) return;
        if (RemainingPlusUses <= 0) return;

        int amountToAdd = board.CountActiveNumbers();
        if (amountToAdd <= 0) return;

        List<NumberMatchBoard.PlannedAppendCell> planned = board.PlanAppendNumbers(amountToAdd);
        if (planned == null || planned.Count == 0)
        {
            Debug.LogWarning($"[NumberMatchPlusController] Plus considered {amountToAdd} numbers but could not append any cell.");
            return;
        }

        isPlusAnimating = true;
        lastPlusFrame = Time.frameCount;
        usedPlusCount++;
        UpdatePlusCountText();

        StartCoroutine(RevealPlusRoutine(planned));
    }

    private IEnumerator RevealPlusRoutine(List<NumberMatchBoard.PlannedAppendCell> planned)
    {
        int safeCols = board != null ? Mathf.Max(1, board.columns) : 1;

        // Group theo hàng để rải lần lượt theo hàng.
        Dictionary<int, List<NumberMatchBoard.PlannedAppendCell>> byRow = new Dictionary<int, List<NumberMatchBoard.PlannedAppendCell>>();
        List<int> rowOrder = new List<int>();

        for (int i = 0; i < planned.Count; i++)
        {
            NumberMatchBoard.PlannedAppendCell p = planned[i];
            int row = p.cellIndex / safeCols;
            if (!byRow.TryGetValue(row, out List<NumberMatchBoard.PlannedAppendCell> list))
            {
                list = new List<NumberMatchBoard.PlannedAppendCell>();
                byRow[row] = list;
                rowOrder.Add(row);
            }
            list.Add(p);
        }

        rowOrder.Sort();

        for (int r = 0; r < rowOrder.Count; r++)
        {
            int row = rowOrder[r];
            List<NumberMatchBoard.PlannedAppendCell> rowCells = byRow[row];

            for (int i = 0; i < rowCells.Count; i++)
            {
                NumberMatchBoard.PlannedAppendCell p = rowCells[i];

                // Lấy scale mục tiêu từ SetCellNumber, rồi ẩn để pop-in.
                Transform cellTr = GetBoardCellTransform(p.cellIndex);
                Vector3 targetScale = Vector3.one;
                board.ApplyAppendNumber(p, true);
                if (cellTr != null)
                {
                    Transform num = cellTr.Find("__CellNumber");
                    if (num != null)
                    {
                        targetScale = num.localScale;
                        num.localScale = Vector3.zero;
                    }
                    StartCoroutine(PopCellNumberRoutine(cellTr, targetScale));
                }
            }

            if (gameplay != null)
                gameplay.RebuildSlotCache();

            if (r < rowOrder.Count - 1 && plusRevealDelayPerRow > 0f)
                yield return new WaitForSeconds(plusRevealDelayPerRow);
        }

        if (gameplay != null)
            gameplay.RebuildSlotCache();

        isPlusAnimating = false;
        UpdatePlusCountText();

        Debug.Log($"[NumberMatchPlusController] Đã dùng plus: {usedPlusCount}/{maxPlusUses}, còn {RemainingPlusUses}. Text = '{GetPlusCountValue()}'.");
    }

    private Transform GetBoardCellTransform(int cellIndex)
    {
        if (board == null) return null;
        int idx = 0;
        for (int i = 0; i < board.transform.childCount; i++)
        {
            Transform cell = board.transform.GetChild(i);
            if (cell == null || cell.name == "__BoardBorder") continue;
            if (idx == cellIndex) return cell;
            idx++;
        }
        return null;
    }

    private IEnumerator PopCellNumberRoutine(Transform cell, Vector3 targetScale)
    {
        if (cell == null) yield break;
        Transform num = cell.Find("__CellNumber");
        if (num == null) yield break;

        Vector3 target = targetScale;
        if (target.sqrMagnitude < 0.0001f) target = Vector3.one;

        float duration = Mathf.Max(0.01f, plusRevealPopDuration);
        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            float p = Mathf.Clamp01(t / duration);
            float eased = 1f - Mathf.Pow(1f - p, 3f);
            num.localScale = Vector3.LerpUnclamped(Vector3.zero, target, eased);
            yield return null;
        }

        num.localScale = target;
    }

    private string GetPlusCountValue()
    {
        return string.IsNullOrEmpty(plusCountFormat)
            ? RemainingPlusUses.ToString()
            : string.Format(plusCountFormat, RemainingPlusUses, maxPlusUses);
    }

    private void UpdatePlusCountText()
    {
        EnsureCountReferences();

        bool shouldShow = RemainingPlusUses > 0;

        // Nút plus vẫn chỉ hoạt động khi còn lượt.
        if (plusButton != null)
            plusButton.interactable = shouldShow;

        SetPlusCountVisible(shouldShow);

        if (plusCountText == null) return;

        ApplyPlusCountColor();

        if (!shouldShow) return;

        string value = GetPlusCountValue();
        if (plusCountText.text != value)
            plusCountText.text = value;

        ApplyPlusCountColor();
    }

    private void SetPlusCountVisible(bool visible)
    {
        if (plusCountPanel != null && plusCountPanel.activeSelf != visible)
            plusCountPanel.SetActive(visible);

        if (plusCountText != null && plusCountText.gameObject.activeSelf != visible)
            plusCountText.gameObject.SetActive(visible);
    }

    private void ApplyPlusCountColor()
    {
        if (plusCountText == null) return;

        // Text color (vertex color)
        plusCountText.color = plusCountColor;

        // TMP font material face color can still tint the text. Use a private cloned material
        // so other TMP texts using the same font are not affected.
        Material sourceMat = plusCountText.fontSharedMaterial;
        if (sourceMat == null && plusCountText.font != null)
            sourceMat = plusCountText.font.material;
        if (sourceMat == null) return;

        if (plusCountMaterialInstance != null && sourceMat == plusCountMaterialInstance)
        {
            SetMaterialFaceColor(plusCountMaterialInstance);
            return;
        }

        if (plusCountMaterialInstance == null || lastSourceMaterial != sourceMat)
        {
            if (plusCountMaterialInstance != null)
                Destroy(plusCountMaterialInstance);

            lastSourceMaterial = sourceMat;
            plusCountMaterialInstance = new Material(sourceMat);
            plusCountMaterialInstance.name = sourceMat.name + " (PlusCount)";
            plusCountText.fontSharedMaterial = plusCountMaterialInstance;
        }

        SetMaterialFaceColor(plusCountMaterialInstance);
    }

    private void SetMaterialFaceColor(Material mat)
    {
        if (mat == null) return;

        if (mat.HasProperty("_FaceColor"))
            mat.SetColor("_FaceColor", plusCountColor);

        if (mat.HasProperty("_Color"))
            mat.SetColor("_Color", plusCountColor);
    }
}
