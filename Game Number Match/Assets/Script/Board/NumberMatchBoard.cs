using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways]
public class NumberMatchBoard : MonoBehaviour
{
    [Header("Cấu hình kích thước & Độ cao Board")]
    public int columns = 9;                // Số cột theo chiều ngang Camera
    public int rows = 46;                  // Số hàng kéo dài theo chiều dọc
    public float spacing = 0.02f;          // Khoảng cách giữa các ô (đơn vị World)
    public float horizontalMargin = 0.1f;  // Lề trái/phải so với mép Camera
    public float startYOffset = 3.5f;      // Điều chỉnh độ cao / vị trí Y bắt đầu của board
    [Range(0.5f, 2f)]
    public float cellHeightRatio = 1f;     // Tỷ lệ chiều cao ô

    [Header("Lấp số ngẫu nhiên 1-9 khi chạy Game")]
    public bool fillOnPlayStart = true;    // Tự động lấp số 1-9 khi bấm Play
    public int targetRow1Based = 5;        // Hàng thứ 5 (1-based)
    public int targetCol1Based = 6;        // Ô thứ 6 trong hàng (1-based)
    public bool reduceEasyMatches = true;  // Giảm cặp cùng số/tổng 10 nằm sát nhau
    [Range(1, 30)]
    public int randomPickAttempts = 12;    // Số lần thử chọn số ít xung đột
    public bool ensureMinimumMatches = true; // Đảm bảo đầu game có cặp ăn được
    [Range(1, 10)]
    public int minStartMatches = 4;         // Số cặp ăn được tối thiểu khi bắt đầu
    public TMP_FontAsset customFontAsset;  // Kéo TMP Font Asset vào đây
    public Color numberColor = new Color(0.1f, 0.1f, 0.1f, 1f);
    public float numberFontSize = 3.5f;
    public int numberSortingOrder = 10;

    [Header("Viền màu #A6AFC4 (Từng ô & Toàn Board)")]
    public bool showCellBorders = true;
    public bool showBoardBorder = true;
    public Color borderColor = new Color(0.65098f, 0.68627f, 0.76863f, 1f); // #A6AFC4
    public float cellBorderThickness = 0.02f;
    public float boardBorderThickness = 0.04f;
    public float boardBorderPadding = 0.02f;

    [Header("Prefab & Camera")]
    public GameObject cellPrefab;          // Tùy chọn (nếu để trống tự tạo ô trắng)
    public Camera targetCamera;            // Tự lấy Camera.main nếu để trống

    [Header("Cuộn dọc (Play Mode)")]
    public float scrollSpeed = 8f;
    public float minScrollY = 0f;
    public float maxScrollY = 20f;

    [Header("Load dần theo màn hình (giảm tải)")]
    public bool lazyLoadRows = true;          // Chỉ active các hàng đang thấy / sắp thấy
    public int extraVisibleRows = 2;          // Số hàng đệm phía trên/dưới viewport

    [Header("Thu gọn hàng trống")]
    public float collapseMoveDuration = 0.18f; // Thời gian dịch hàng bên dưới lên

    private const string BoardBorderName = "__BoardBorder";
    private const string CellBorderGroupName = "__CellBorder";
    private const string CellNumberName = "__CellNumber";

    private bool isDragging = false;
    private Vector3 lastPointerWorldPos;
    private static Sprite cachedSquareSprite;

    private float cachedCellWidth = 0.05f;
    private float cachedCellHeight = 0.05f;
    private float cachedStartY = 0f;
    private float cachedCameraHeight = 10f;

    private Camera ActiveCamera => targetCamera != null ? targetCamera : Camera.main;

    private void OnEnable()
    {
        RecalculateLayout();
    }

    private void Start()
    {
        if (!Application.isPlaying) return;

        int expectedCells = Mathf.Max(1, columns) * Mathf.Max(1, rows);
        if (GetCellCount() != expectedCells)
        {
            GenerateBoard();
        }
        else
        {
            RecalculateLayout();
        }

        if (fillOnPlayStart)
        {
            FillRandomNumbersInRange();
        }
    }

    private void Update()
    {
        if (!Application.isPlaying) return;
        HandleVerticalScroll();
        UpdateVisibleCells();
    }

    private int GetCellCount()
    {
        int count = 0;
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child != null && child.name != BoardBorderName)
                count++;
        }
        return count;
    }

    /// <summary>
    /// Căn chiều rộng theo Camera, áp dụng độ cao/vị trí Y và cập nhật viền #A6AFC4.
    /// </summary>
    public void RecalculateLayout()
    {
        Camera cam = ActiveCamera;
        if (cam == null) return;

        float cameraHeight = cam.orthographic
            ? cam.orthographicSize * 2f
            : 2f * Mathf.Abs(transform.position.z - cam.transform.position.z) * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        cachedCameraHeight = cameraHeight;

        float cameraWidth = cameraHeight * cam.aspect;
        if (cameraWidth <= 0f) return;

        int safeCols = Mathf.Max(1, columns);
        int safeRows = Mathf.Max(1, rows);
        float safeRatio = Mathf.Max(0.2f, cellHeightRatio);

        float usableWidth = Mathf.Max(0.1f, cameraWidth - horizontalMargin * 2f);
        float cellWidth = (usableWidth - spacing * (safeCols - 1)) / safeCols;
        cellWidth = Mathf.Max(0.05f, cellWidth);
        float cellHeight = cellWidth * safeRatio;

        float boardTotalWidth = cellWidth * safeCols + spacing * (safeCols - 1);
        float boardTotalHeight = cellHeight * safeRows + spacing * (safeRows - 1);

        float startX = -boardTotalWidth * 0.5f + cellWidth * 0.5f;
        float startY = startYOffset - cellHeight * 0.5f;

        cachedCellWidth = cellWidth;
        cachedCellHeight = cellHeight;
        cachedStartY = startY;

        minScrollY = 0f;
        maxScrollY = Mathf.Max(0f, boardTotalHeight - cameraHeight * 0.5f + Mathf.Max(0f, startYOffset));

        int totalCells = safeCols * safeRows;
        int cellIndex = 0;

        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child == null || child.name == BoardBorderName) continue;

            if (cellIndex < totalCells)
            {
                int r = cellIndex / safeCols;
                int c = cellIndex % safeCols;

                if (!Application.isPlaying || !lazyLoadRows)
                    child.gameObject.SetActive(true);

                child.name = $"Cell_{r}_{c}";

                float x = startX + c * (cellWidth + spacing);
                float y = startY - r * (cellHeight + spacing);

                child.localPosition = new Vector3(x, y, 0f);
                child.localScale = new Vector3(cellWidth, cellHeight, 1f);

                if (!Application.isPlaying || !lazyLoadRows)
                {
                    RefreshExistingNumberStyle(child, cellWidth, cellHeight);
                    UpdateCellBorder(child, cellWidth, cellHeight);
                }

                cellIndex++;
            }
            else
            {
                child.gameObject.SetActive(false);
            }
        }

        UpdateBoardBorder(boardTotalWidth, boardTotalHeight, startYOffset);
        UpdateVisibleCells();
    }

    private void UpdateVisibleCells()
    {
        if (!Application.isPlaying || !lazyLoadRows || IsCollapsing) return;

        Camera cam = ActiveCamera;
        if (cam == null) return;

        float boardY = transform.position.y;
        float cameraY = cam.transform.position.y;

        float topLocalY = cameraY - boardY + cachedCameraHeight * 0.5f;
        float bottomLocalY = cameraY - boardY - cachedCameraHeight * 0.5f;

        float padding = Mathf.Max(0, extraVisibleRows) * (cachedCellHeight + spacing);
        topLocalY += padding;
        bottomLocalY -= padding;

        int safeCols = Mathf.Max(1, columns);
        int cellIndex = 0;

        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child == null || child.name == BoardBorderName) continue;

            int row = cellIndex / safeCols;
            float cellCenterY = cachedStartY - row * (cachedCellHeight + spacing);

            bool shouldBeVisible = cellCenterY <= topLocalY && cellCenterY >= bottomLocalY;
            if (shouldBeVisible != child.gameObject.activeSelf)
                child.gameObject.SetActive(shouldBeVisible);

            if (shouldBeVisible)
            {
                RefreshExistingNumberStyle(child, cachedCellWidth, cachedCellHeight);
                UpdateCellBorder(child, cachedCellWidth, cachedCellHeight);
            }

            cellIndex++;
        }
    }

    /// <summary>
    /// Lấp đầy số ngẫu nhiên (1-9) từ ô đầu tiên đến ô (targetRow1Based, targetCol1Based) một lần duy nhất.
    /// </summary>
    public void FillRandomNumbersInRange()
    {
        Camera cam = ActiveCamera;
        float cameraHeight = cam != null
            ? (cam.orthographic ? cam.orthographicSize * 2f : 2f * Mathf.Abs(transform.position.z - cam.transform.position.z) * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad))
            : 10f;
        float cameraWidth = cam != null ? cameraHeight * cam.aspect : 6f;

        int safeCols = Mathf.Max(1, columns);
        int safeRows = Mathf.Max(1, rows);
        float safeRatio = Mathf.Max(0.2f, cellHeightRatio);

        float usableWidth = Mathf.Max(0.1f, cameraWidth - horizontalMargin * 2f);
        float cellWidth = Mathf.Max(0.05f, (usableWidth - spacing * (safeCols - 1)) / safeCols);
        float cellHeight = cellWidth * safeRatio;

        int maxTargetRow = Mathf.Clamp(targetRow1Based - 1, 0, safeRows - 1);
        int maxTargetCol = Mathf.Clamp(targetCol1Based - 1, 0, safeCols - 1);
        int maxTargetLinearIndex = maxTargetRow * safeCols + maxTargetCol;

        int totalCells = safeCols * safeRows;
        int[] plannedValues = new int[totalCells];

        int cellIndex = 0;
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child == null || child.name == BoardBorderName) continue;

            bool shouldShowNumber = cellIndex <= maxTargetLinearIndex;
            int digit = 0;
            if (shouldShowNumber)
            {
                digit = PickSmartNumber(cellIndex, safeCols, plannedValues);
                if (cellIndex < plannedValues.Length)
                    plannedValues[cellIndex] = digit;
            }

            SetCellNumber(child, shouldShowNumber, cellWidth, cellHeight, digit);
            cellIndex++;
        }

        if (ensureMinimumMatches)
        {
            EnsureMinimumStartMatches(plannedValues, safeCols, safeRows);

            // Áp lại các giá trị đã được điều chỉnh để đảm bảo có nước đi.
            cellIndex = 0;
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform child = transform.GetChild(i);
                if (child == null || child.name == BoardBorderName) continue;

                bool shouldShowNumber = cellIndex <= maxTargetLinearIndex;
                int digit = (cellIndex < plannedValues.Length) ? plannedValues[cellIndex] : 0;
                SetCellNumber(child, shouldShowNumber && digit > 0, cellWidth, cellHeight, digit);
                cellIndex++;
            }
        }

#if UNITY_EDITOR
        if (!Application.isPlaying)
            EditorUtility.SetDirty(gameObject);
#endif
    }

    /// <summary>
    /// Đếm số ô đang có số hợp lệ trên board.
    /// </summary>
    public int CountActiveNumbers()
    {
        int count = 0;
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform cell = transform.GetChild(i);
            if (cell == null || cell.name == BoardBorderName) continue;

            if (GetCellValue(cell) > 0)
                count++;
        }
        return count;
    }

    /// <summary>
    /// Chụp trạng thái toàn bộ board theo thứ tự row-major.
    /// Giá trị 0 = ô trống/đã ăn; >0 = số đang có trên ô.
    /// </summary>
    public int[] CaptureCellValues()
    {
        int total = Mathf.Max(1, columns) * Mathf.Max(1, rows);
        int[] values = new int[total];
        int cellIndex = 0;

        for (int i = 0; i < transform.childCount && cellIndex < total; i++)
        {
            Transform cell = transform.GetChild(i);
            if (cell == null || cell.name == BoardBorderName) continue;

            values[cellIndex] = GetCellValue(cell);
            cellIndex++;
        }

        return values;
    }

    /// <summary>
    /// Khôi phục trạng thái board từ save. Gọi sau khi board đã có đủ ô.
    /// </summary>
    public void RestoreCellValues(int[] values)
    {
        if (values == null || values.Length == 0) return;

        float cellWidth, cellHeight;
        GetCurrentCellSize(out cellWidth, out cellHeight);

        int total = Mathf.Max(1, columns) * Mathf.Max(1, rows);
        int cellIndex = 0;

        for (int i = 0; i < transform.childCount && cellIndex < total; i++)
        {
            Transform cell = transform.GetChild(i);
            if (cell == null || cell.name == BoardBorderName) continue;

            int value = cellIndex < values.Length ? values[cellIndex] : 0;
            if (value > 0)
                SetCellNumber(cell, true, cellWidth, cellHeight, value);
            else
                SetCellNumber(cell, false, cellWidth, cellHeight);

            cellIndex++;
        }

#if UNITY_EDITOR
        if (!Application.isPlaying)
            EditorUtility.SetDirty(gameObject);
#endif
    }

    private int GetCellValue(Transform cell)
    {
        if (cell == null) return 0;

        Transform numberTr = cell.Find(CellNumberName);
        if (numberTr == null || !numberTr.gameObject.activeSelf) return 0;

        TextMeshPro tmp = numberTr.GetComponent<TextMeshPro>();
        if (tmp == null || string.IsNullOrWhiteSpace(tmp.text)) return 0;

        return int.TryParse(tmp.text.Trim(), out int value) && value > 0 ? value : 0;
    }

    [System.Serializable]
    public struct PlannedAppendCell
    {
        public int cellIndex;
        public int value;
    }

    /// <summary>
    /// Lên kế hoạch thêm số sau số cuối cùng (không ghi vào board ngay).
    /// </summary>
    public List<PlannedAppendCell> PlanAppendNumbers(int amount)
    {
        List<PlannedAppendCell> result = new List<PlannedAppendCell>();
        if (amount <= 0) return result;

        int safeCols = Mathf.Max(1, columns);
        int safeRows = Mathf.Max(1, rows);
        int totalCells = safeCols * safeRows;
        int lastActiveIndex = FindLastActiveCellIndex(totalCells);

        int nextIndex = Mathf.Max(0, lastActiveIndex + 1);
        int[] plannedValues = CaptureCellValues();
        HashSet<int> appendedIndices = new HashSet<int>();

        int cellIndex = 0;
        for (int i = 0; i < transform.childCount && cellIndex < totalCells && result.Count < amount; i++)
        {
            Transform cell = transform.GetChild(i);
            if (cell == null || cell.name == BoardBorderName) continue;

            if (cellIndex >= nextIndex && !HasActiveNumber(cell))
            {
                int digit = PickSmartNumber(cellIndex, safeCols, plannedValues);
                if (cellIndex < plannedValues.Length)
                    plannedValues[cellIndex] = digit;

                appendedIndices.Add(cellIndex);
                result.Add(new PlannedAppendCell { cellIndex = cellIndex, value = digit });
            }

            cellIndex++;
        }

        // Đảm bảo sau khi plus vẫn còn nước đi: tăng tỉ lệ match, kể cả với số có sẵn.
        int appendedCount = appendedIndices.Count;
        int currentTotal = CountMatchablePairs(plannedValues, safeCols, safeRows);
        int desiredNewPairs = Mathf.Clamp(2 + appendedCount / 3, 3, 7);
        int targetTotalMatches = currentTotal + desiredNewPairs;
        int targetWithExisting = Mathf.Clamp(2 + appendedCount / 5, 2, 4);

        EnsureMinimumStartMatches(plannedValues, safeCols, safeRows, appendedIndices, true, targetTotalMatches);
        EnsureMatchesWithExistingNumbers(plannedValues, safeCols, safeRows, appendedIndices, targetWithExisting);
        // Thêm một pass nữa để tăng cơ hội match giữa các số mới rải với nhau/số cũ.
        EnsureMinimumStartMatches(plannedValues, safeCols, safeRows, appendedIndices, true, currentTotal + desiredNewPairs);

        // Ghi lại giá trị đã điều chỉnh vào kế hoạch.
        for (int i = 0; i < result.Count; i++)
        {
            PlannedAppendCell p = result[i];
            if (p.cellIndex >= 0 && p.cellIndex < plannedValues.Length)
            {
                p.value = plannedValues[p.cellIndex];
                result[i] = p;
            }
        }

        return result;
    }

    /// <summary>
    /// Áp một ô số đã được lên kế hoạch (dùng cho hiệu ứng rải dần).
    /// </summary>
    public void ApplyAppendNumber(PlannedAppendCell planned, bool instant = true)
    {
        Transform cell = GetCellTransformByIndex(planned.cellIndex);
        if (cell == null) return;

        float cellWidth, cellHeight;
        GetCurrentCellSize(out cellWidth, out cellHeight);
        SetCellNumber(cell, planned.value > 0, cellWidth, cellHeight, planned.value);

        if (!instant)
        {
            Transform num = cell.Find(CellNumberName);
            if (num != null) num.localScale = Vector3.zero;
        }
    }

    /// <summary>
    /// Thêm amount số mới ngay sau số cũ cuối cùng theo thứ tự board (row-major), không lấp lỗ trống.
    /// </summary>
    public int AppendNumbersAfterLast(int amount)
    {
        List<PlannedAppendCell> planned = PlanAppendNumbers(amount);
        for (int i = 0; i < planned.Count; i++)
            ApplyAppendNumber(planned[i], true);

#if UNITY_EDITOR
        if (!Application.isPlaying)
            EditorUtility.SetDirty(gameObject);
#endif
        return planned.Count;
    }

    private int FindLastActiveCellIndex(int totalCells)
    {
        int lastActiveIndex = -1;
        int cellIndex = 0;
        for (int i = 0; i < transform.childCount && cellIndex < totalCells; i++)
        {
            Transform cell = transform.GetChild(i);
            if (cell == null || cell.name == BoardBorderName) continue;
            if (HasActiveNumber(cell)) lastActiveIndex = cellIndex;
            cellIndex++;
        }
        return lastActiveIndex;
    }

    private Transform GetCellTransformByIndex(int cellIndex)
    {
        int idx = 0;
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform cell = transform.GetChild(i);
            if (cell == null || cell.name == BoardBorderName) continue;
            if (idx == cellIndex) return cell;
            idx++;
        }
        return null;
    }

    private void EnsureMatchesWithExistingNumbers(int[] values, int cols, int rows, HashSet<int> mutableIndices, int minMatches)
    {
        if (values == null || mutableIndices == null || mutableIndices.Count == 0) return;
        int target = Mathf.Max(1, minMatches);

        for (int guard = 0; guard < 120 && CountMatchesBetweenSets(values, cols, mutableIndices) < target; guard++)
        {
            if (!TryInjectMatchWithExisting(values, cols, rows, mutableIndices))
                break;
        }
    }

    private int CountMatchesBetweenSets(int[] values, int cols, HashSet<int> mutableIndices)
    {
        int count = 0;
        int total = values.Length;
        for (int i = 0; i < total; i++)
        {
            if (values[i] <= 0) continue;
            bool iMutable = mutableIndices.Contains(i);
            for (int j = i + 1; j < total; j++)
            {
                if (values[j] <= 0) continue;
                bool jMutable = mutableIndices.Contains(j);
                if (iMutable == jMutable) continue; // muốn ít nhất 1 bên là số cũ
                if (CanMatchValues(i, j, values, cols)) count++;
            }
        }
        return count;
    }

    private bool TryInjectMatchWithExisting(int[] values, int cols, int rows, HashSet<int> mutableIndices)
    {
        List<int> mutable = new List<int>();
        List<int> existing = new List<int>();
        int total = Mathf.Min(values.Length, cols * rows);

        for (int i = 0; i < total; i++)
        {
            if (values[i] <= 0) continue;
            if (mutableIndices.Contains(i)) mutable.Add(i);
            else existing.Add(i);
        }

        if (mutable.Count == 0 || existing.Count == 0) return false;

        // Ưu tiên ghép số mới với số cũ gần cuối (dễ thấy).
        for (int attempt = 0; attempt < 120; attempt++)
        {
            int m = mutable[Random.Range(0, mutable.Count)];
            int e = existing[Random.Range(Mathf.Max(0, existing.Count - 20), existing.Count)];
            if (CanMatchValues(m, e, values, cols)) continue;
            if (TrySetMatchValue(values, cols, e, m)) return true;
        }

        for (int attempt = 0; attempt < 120; attempt++)
        {
            int m = mutable[Random.Range(0, mutable.Count)];
            int e = existing[Random.Range(0, existing.Count)];
            if (CanMatchValues(m, e, values, cols)) continue;
            if (TrySetMatchValue(values, cols, e, m)) return true;
        }

        return false;
    }

    private bool HasActiveNumber(Transform cell)
    {
        Transform numberTr = cell.Find(CellNumberName);
        if (numberTr == null || !numberTr.gameObject.activeSelf) return false;

        TextMeshPro tmp = numberTr.GetComponent<TextMeshPro>();
        if (tmp == null || string.IsNullOrWhiteSpace(tmp.text)) return false;

        return int.TryParse(tmp.text.Trim(), out int value) && value > 0;
    }

    private void GetCurrentCellSize(out float cellWidth, out float cellHeight)
    {
        if (cachedCellWidth > 0f && cachedCellHeight > 0f)
        {
            cellWidth = cachedCellWidth;
            cellHeight = cachedCellHeight;
            return;
        }

        Camera cam = ActiveCamera;
        float cameraHeight = cam != null
            ? (cam.orthographic ? cam.orthographicSize * 2f : 2f * Mathf.Abs(transform.position.z - cam.transform.position.z) * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad))
            : 10f;
        float cameraWidth = cam != null ? cameraHeight * cam.aspect : 6f;

        int safeCols = Mathf.Max(1, columns);
        float usableWidth = Mathf.Max(0.1f, cameraWidth - horizontalMargin * 2f);
        cellWidth = Mathf.Max(0.05f, (usableWidth - spacing * (safeCols - 1)) / safeCols);
        cellHeight = cellWidth * Mathf.Max(0.2f, cellHeightRatio);
    }

    /// <summary>
    /// Xóa toàn bộ số đang hiển thị trên board.
    /// </summary>
    public void ClearNumbers()
    {
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child == null || child.name == BoardBorderName) continue;

            Transform numberTr = child.Find(CellNumberName);
            if (numberTr != null)
                numberTr.gameObject.SetActive(false);
        }

#if UNITY_EDITOR
        if (!Application.isPlaying)
            EditorUtility.SetDirty(gameObject);
#endif
    }

    /// <summary>
    /// Tạo lại toàn bộ khung board trống kèm viền #A6AFC4.
    /// </summary>
    public void GenerateBoard()
    {
        ClearBoardImmediate();

        int safeCols = Mathf.Max(1, columns);
        int safeRows = Mathf.Max(1, rows);
        int totalCells = safeCols * safeRows;

        for (int i = 0; i < totalCells; i++)
        {
            GameObject cell = CreateEmptyCell();
            cell.transform.SetParent(transform, false);
            cell.name = $"Cell_{i / safeCols}_{i % safeCols}";
        }

        RecalculateLayout();

#if UNITY_EDITOR
        if (!Application.isPlaying)
            EditorUtility.SetDirty(gameObject);
#endif
    }

    /// <summary>
    /// Xóa toàn bộ ô và viền của board.
    /// </summary>
    public void ClearBoard()
    {
        ClearBoardImmediate();

#if UNITY_EDITOR
        if (!Application.isPlaying)
            EditorUtility.SetDirty(gameObject);
#endif
    }

    private void ClearBoardImmediate()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            GameObject child = transform.GetChild(i).gameObject;
            if (child == null) continue;

            if (Application.isPlaying)
                Destroy(child);
            else
                DestroyImmediate(child);
        }
    }

    private void RefreshExistingNumberStyle(Transform cell, float cellWidth, float cellHeight)
    {
        Transform numberTr = cell.Find(CellNumberName);
        if (numberTr == null || !numberTr.gameObject.activeSelf) return;

        numberTr.localScale = new Vector3(1f / Mathf.Max(0.001f, cellWidth), 1f / Mathf.Max(0.001f, cellHeight), 1f);
        numberTr.localPosition = new Vector3(0f, 0f, -0.015f);

        RectTransform rect = numberTr.GetComponent<RectTransform>();
        if (rect != null)
            rect.sizeDelta = new Vector2(cellWidth * 0.9f, cellHeight * 0.9f);

        TextMeshPro textComp = numberTr.GetComponent<TextMeshPro>();
        if (textComp != null)
        {
            textComp.color = numberColor;
            textComp.fontSize = numberFontSize;
            if (customFontAsset != null)
                textComp.font = customFontAsset;

            MeshRenderer mr = textComp.GetComponent<MeshRenderer>();
            if (mr != null)
                mr.sortingOrder = numberSortingOrder;
        }
    }

    private void EnsureMinimumStartMatches(int[] values, int cols, int rows, HashSet<int> mutableIndices = null, bool force = false, int targetMatches = -1)
    {
        if ((!ensureMinimumMatches && !force) || values == null) return;

        int target = targetMatches > 0 ? Mathf.Clamp(targetMatches, 1, 10) : Mathf.Clamp(minStartMatches, 1, 10);
        int guard = 0;

        while (guard++ < 80 && CountMatchablePairs(values, cols, rows) < target)
        {
            if (!TryInjectMatchPair(values, cols, rows, mutableIndices)) break;
        }

        // Tạo chuỗi: sau khi ăn 1 cặp, cố gắng mở thêm cặp khác.
        guard = 0;
        while (guard++ < 40 && !HasChainPotential(values, cols, rows))
        {
            if (!TryInjectChain(values, cols, rows, mutableIndices)) break;
        }
    }

    private int CountMatchablePairs(int[] values, int cols, int rows)
    {
        int count = 0;
        int total = Mathf.Min(values.Length, cols * rows);
        for (int i = 0; i < total; i++)
        {
            if (values[i] <= 0) continue;
            for (int j = i + 1; j < total; j++)
            {
                if (values[j] <= 0) continue;
                if (CanMatchValues(i, j, values, cols)) count++;
            }
        }
        return count;
    }

    private bool TryInjectMatchPair(int[] values, int cols, int rows, HashSet<int> mutableIndices = null)
    {
        int total = Mathf.Min(values.Length, cols * rows);
        List<int> filled = new List<int>();
        for (int i = 0; i < total; i++) if (values[i] > 0) filled.Add(i);
        if (filled.Count < 2) return false;

        bool CanMutate(int idx) => mutableIndices == null || mutableIndices.Contains(idx);

        // Ưu tiên tạo cặp liền kề chuỗi active để người chơi thấy ngay.
        for (int attempt = 0; attempt < 80; attempt++)
        {
            int a = filled[Random.Range(0, filled.Count)];
            int b = FindNearestActive(values, a, Random.value < 0.5f ? 1 : -1);
            if (b < 0 || b == a) continue;
            if (CanMatchValues(a, b, values, cols)) continue;

            if (CanMutate(b) && TrySetMatchValue(values, cols, a, b)) return true;
            if (CanMutate(a) && TrySetMatchValue(values, cols, b, a)) return true;
        }

        // Fallback: bất kỳ cặp nào.
        for (int attempt = 0; attempt < 120; attempt++)
        {
            int a = filled[Random.Range(0, filled.Count)];
            int b = filled[Random.Range(0, filled.Count)];
            if (a == b) continue;
            if (CanMatchValues(a, b, values, cols)) continue;

            if (CanMutate(b) && TrySetMatchValue(values, cols, a, b)) return true;
            if (CanMutate(a) && TrySetMatchValue(values, cols, b, a)) return true;
        }

        return false;
    }

    private bool TrySetMatchValue(int[] values, int cols, int anchorIdx, int mutableIdx)
    {
        int anchor = values[anchorIdx];
        if (anchor < 1 || anchor > 9) return false;

        int same = anchor;
        int sum10 = 10 - anchor;
        bool canSame = same >= 1 && same <= 9;
        bool canSum = sum10 >= 1 && sum10 <= 9;

        // Thử cả 2 ứng viên, ưu tiên ngẫu nhiên.
        bool trySameFirst = Random.value < 0.5f;
        for (int i = 0; i < 2; i++)
        {
            bool trySame = (i == 0) ? trySameFirst : !trySameFirst;
            int candidate = trySame ? same : sum10;
            bool ok = trySame ? canSame : canSum;
            if (!ok) continue;

            int old = values[mutableIdx];
            values[mutableIdx] = candidate;
            if (CanMatchValues(anchorIdx, mutableIdx, values, cols))
                return true;
            values[mutableIdx] = old;
        }

        return false;
    }

    private bool TryInjectChain(int[] values, int cols, int rows, HashSet<int> mutableIndices = null)
    {
        int total = Mathf.Min(values.Length, cols * rows);
        List<int> actives = new List<int>();
        for (int i = 0; i < total; i++) if (values[i] > 0) actives.Add(i);
        if (actives.Count < 3) return false;

        bool CanMutate(int idx) => mutableIndices == null || mutableIndices.Contains(idx);

        for (int attempt = 0; attempt < 100; attempt++)
        {
            int centerPos = Random.Range(1, actives.Count - 1);
            int left = actives[centerPos - 1];
            int center = actives[centerPos];
            int right = actives[centerPos + 1];

            if (!CanMutate(left) || !CanMutate(center) || !CanMutate(right))
                continue;

            int oldL = values[left];
            int oldC = values[center];
            int oldR = values[right];

            int a = Random.Range(1, 10);
            int b = 10 - a;
            if (b < 1 || b > 9) { a = 5; b = 5; }
            int c = a;

            values[left] = a;
            values[center] = b;
            values[right] = c;

            if (CanMatchValues(left, center, values, cols))
            {
                int[] sim = (int[])values.Clone();
                sim[left] = 0;
                sim[center] = 0;
                if (CountMatchablePairs(sim, cols, rows) > 0) return true;
            }

            values[left] = oldL;
            values[center] = oldC;
            values[right] = oldR;
        }

        return false;
    }

    private bool HasChainPotential(int[] values, int cols, int rows)
    {
        int total = Mathf.Min(values.Length, cols * rows);
        for (int i = 0; i < total; i++)
        {
            if (values[i] <= 0) continue;
            for (int j = i + 1; j < total; j++)
            {
                if (values[j] <= 0) continue;
                if (!CanMatchValues(i, j, values, cols)) continue;

                int[] sim = (int[])values.Clone();
                sim[i] = 0;
                sim[j] = 0;
                if (CountMatchablePairs(sim, cols, rows) > 0)
                    return true;
            }
        }
        return false;
    }

    private int FindNearestActive(int[] values, int fromIndex, int direction)
    {
        int i = fromIndex + direction;
        while (i >= 0 && i < values.Length)
        {
            if (values[i] > 0) return i;
            i += direction;
        }
        return -1;
    }

    private bool CanMatchValues(int idxA, int idxB, int[] values, int cols)
    {
        if (idxA == idxB || idxA < 0 || idxB < 0 || idxA >= values.Length || idxB >= values.Length)
            return false;

        int a = values[idxA];
        int b = values[idxB];
        if (a <= 0 || b <= 0) return false;
        if (!(a == b || a + b == 10)) return false;

        int rA = idxA / cols, cA = idxA % cols;
        int rB = idxB / cols, cB = idxB % cols;
        int dRow = rB - rA, dCol = cB - cA;

        if (dRow == 0 && dCol != 0 && IsLineClearValues(rA, cA, rB, cB, values, cols)) return true;
        if (dCol == 0 && dRow != 0 && IsLineClearValues(rA, cA, rB, cB, values, cols)) return true;
        if (dRow != 0 && Mathf.Abs(dRow) == Mathf.Abs(dCol) && IsLineClearValues(rA, cA, rB, cB, values, cols)) return true;
        if (AreAdjacentInActiveSequenceValues(idxA, idxB, values)) return true;

        return false;
    }

    private bool IsLineClearValues(int r1, int c1, int r2, int c2, int[] values, int cols)
    {
        int stepR = r2 == r1 ? 0 : (r2 > r1 ? 1 : -1);
        int stepC = c2 == c1 ? 0 : (c2 > c1 ? 1 : -1);

        int currR = r1 + stepR;
        int currC = c1 + stepC;

        while (currR != r2 || currC != c2)
        {
            if (currC < 0 || currC >= cols) return false;
            int idx = currR * cols + currC;
            if (idx >= 0 && idx < values.Length && values[idx] > 0) return false;
            currR += stepR;
            currC += stepC;
        }

        return true;
    }

    private bool AreAdjacentInActiveSequenceValues(int idxA, int idxB, int[] values)
    {
        int low = Mathf.Min(idxA, idxB);
        int high = Mathf.Max(idxA, idxB);
        for (int i = low + 1; i < high; i++)
        {
            if (i >= 0 && i < values.Length && values[i] > 0) return false;
        }
        return true;
    }

    private int PickSmartNumber(int cellIndex, int cols, int[] plannedValues)
    {
        if (!reduceEasyMatches) return Random.Range(1, 10);

        int row = cellIndex / cols;
        int col = cellIndex % cols;

        int bestDigit = Random.Range(1, 10);
        int bestConflicts = int.MaxValue;
        int attempts = Mathf.Max(1, randomPickAttempts);

        for (int attempt = 0; attempt < attempts; attempt++)
        {
            int digit = Random.Range(1, 10);
            int conflicts = CountPlacementConflicts(digit, row, col, cols, plannedValues);
            if (conflicts < bestConflicts)
            {
                bestConflicts = conflicts;
                bestDigit = digit;
                if (conflicts == 0) break;
            }
        }

        return bestDigit;
    }

    private int CountPlacementConflicts(int digit, int row, int col, int cols, int[] plannedValues)
    {
        int conflicts = 0;
        int cellIndex = row * cols + col;
        int leftIndex = (col > 0) ? (row * cols + col - 1) : -1;

        // Láng giềng lưới trực tiếp dễ ăn ngay.
        conflicts += ConflictAt(digit, row, col - 1, cols, plannedValues);     // trái
        conflicts += ConflictAt(digit, row - 1, col, cols, plannedValues);     // trên
        conflicts += ConflictAt(digit, row - 1, col - 1, cols, plannedValues); // chéo trên-trái
        conflicts += ConflictAt(digit, row - 1, col + 1, cols, plannedValues); // chéo trên-phải

        // Liền kề theo chuỗi active: cuối hàng trên -> đầu hàng dưới.
        if (col == 0 && row > 0)
        {
            int prevRowLast = (row - 1) * cols + (cols - 1);
            conflicts += ConflictAtIndex(digit, prevRowLast, plannedValues);
        }

        // Liền kề theo chuỗi active: cuối hàng hiện tại -> đầu hàng dưới (khi đang đặt ô cuối hàng).
        if (cols > 0 && col == cols - 1)
        {
            int nextRowFirst = (row + 1) * cols;
            conflicts += ConflictAtIndex(digit, nextRowFirst, plannedValues);
        }

        // Liền kề thật trong chuỗi active (bỏ qua ô trống/lỗ).
        int prevActive = FindPreviousActiveIndex(cellIndex, plannedValues);
        if (prevActive >= 0 && prevActive != leftIndex)
            conflicts += ConflictAtIndex(digit, prevActive, plannedValues);

        return conflicts;
    }

    private int FindPreviousActiveIndex(int cellIndex, int[] plannedValues)
    {
        if (plannedValues == null) return -1;
        for (int i = cellIndex - 1; i >= 0; i--)
        {
            if (plannedValues[i] > 0) return i;
        }
        return -1;
    }

    private int ConflictAt(int digit, int row, int col, int cols, int[] plannedValues)
    {
        if (row < 0 || col < 0 || col >= cols) return 0;
        int idx = row * cols + col;
        return ConflictAtIndex(digit, idx, plannedValues);
    }

    private int ConflictAtIndex(int digit, int idx, int[] plannedValues)
    {
        if (plannedValues == null || idx < 0 || idx >= plannedValues.Length) return 0;
        int other = plannedValues[idx];
        if (other <= 0) return 0;
        return (digit == other || digit + other == 10) ? 1 : 0;
    }

    private void SetCellNumber(Transform cell, bool shouldShow, float cellWidth, float cellHeight, int specificValue = -1)
    {
        if (cell == null) return;

        Transform numberTr = cell.Find(CellNumberName);

        if (!shouldShow)
        {
            if (numberTr != null)
                numberTr.gameObject.SetActive(false);
            return;
        }

        if (numberTr == null)
        {
            GameObject go = new GameObject(CellNumberName);
            go.transform.SetParent(cell, false);

            TextMeshPro tmp = go.AddComponent<TextMeshPro>();
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            // AddComponent<TextMeshPro>() converts Transform to RectTransform, invalidating old reference.
            numberTr = go.transform;
        }

        if (numberTr == null)
        {
            for (int ci = 0; ci < cell.childCount; ci++)
            {
                Transform c = cell.GetChild(ci);
                if (c != null && c.name == CellNumberName)
                {
                    numberTr = c;
                    break;
                }
            }
        }

        if (numberTr == null) return;
        numberTr.gameObject.SetActive(true);
        numberTr.localScale = new Vector3(1f / Mathf.Max(0.001f, cellWidth), 1f / Mathf.Max(0.001f, cellHeight), 1f);
        numberTr.localPosition = new Vector3(0f, 0f, -0.015f);

        RectTransform rect = numberTr.GetComponent<RectTransform>();
        if (rect != null)
            rect.sizeDelta = new Vector2(cellWidth * 0.9f, cellHeight * 0.9f);

        TextMeshPro textComp = numberTr.GetComponent<TextMeshPro>();
        if (textComp != null)
        {
            int digit = specificValue > 0 ? Mathf.Clamp(specificValue, 1, 9) : Random.Range(1, 10);
            textComp.text = digit.ToString();
            textComp.color = numberColor;
            textComp.fontSize = numberFontSize;

            if (customFontAsset != null)
                textComp.font = customFontAsset;

            MeshRenderer mr = textComp.GetComponent<MeshRenderer>();
            if (mr != null)
                mr.sortingOrder = numberSortingOrder;
        }
    }

    private void UpdateCellBorder(Transform cell, float cellWidth, float cellHeight)
    {
        Transform borderGroup = cell.Find(CellBorderGroupName);

        if (!showCellBorders)
        {
            if (borderGroup != null) borderGroup.gameObject.SetActive(false);
            return;
        }

        if (borderGroup == null)
        {
            GameObject go = new GameObject(CellBorderGroupName);
            go.transform.SetParent(cell, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            borderGroup = go.transform;

            CreateBorderBar("Top", borderGroup);
            CreateBorderBar("Bottom", borderGroup);
            CreateBorderBar("Left", borderGroup);
            CreateBorderBar("Right", borderGroup);
        }

        borderGroup.gameObject.SetActive(true);
        borderGroup.localScale = new Vector3(1f / Mathf.Max(0.001f, cellWidth), 1f / Mathf.Max(0.001f, cellHeight), 1f);

        float t = Mathf.Max(0.002f, cellBorderThickness);
        float halfW = cellWidth * 0.5f;
        float halfH = cellHeight * 0.5f;

        SetBarTransform(borderGroup.Find("Top"), new Vector3(0f, halfH - t * 0.5f, -0.01f), new Vector3(cellWidth, t, 1f));
        SetBarTransform(borderGroup.Find("Bottom"), new Vector3(0f, -halfH + t * 0.5f, -0.01f), new Vector3(cellWidth, t, 1f));
        SetBarTransform(borderGroup.Find("Left"), new Vector3(-halfW + t * 0.5f, 0f, -0.01f), new Vector3(t, cellHeight, 1f));
        SetBarTransform(borderGroup.Find("Right"), new Vector3(halfW - t * 0.5f, 0f, -0.01f), new Vector3(t, cellHeight, 1f));
    }

    private void UpdateBoardBorder(float boardWidth, float boardHeight, float topY)
    {
        Transform boardBorder = transform.Find(BoardBorderName);

        if (!showBoardBorder)
        {
            if (boardBorder != null) boardBorder.gameObject.SetActive(false);
            return;
        }

        if (boardBorder == null)
        {
            GameObject go = new GameObject(BoardBorderName);
            go.transform.SetParent(transform, false);
            boardBorder = go.transform;

            CreateBorderBar("Top", boardBorder);
            CreateBorderBar("Bottom", boardBorder);
            CreateBorderBar("Left", boardBorder);
            CreateBorderBar("Right", boardBorder);
        }

        boardBorder.gameObject.SetActive(true);
        boardBorder.localPosition = Vector3.zero;
        boardBorder.localRotation = Quaternion.identity;
        boardBorder.localScale = Vector3.one;

        float pad = Mathf.Max(0f, boardBorderPadding);
        float t = Mathf.Max(0.005f, boardBorderThickness);

        float outerW = boardWidth + pad * 2f + t * 2f;
        float outerH = boardHeight + pad * 2f + t * 2f;
        float centerY = topY - boardHeight * 0.5f;

        float topEdge = topY + pad + t * 0.5f;
        float bottomEdge = topY - boardHeight - pad - t * 0.5f;
        float leftEdge = -boardWidth * 0.5f - pad - t * 0.5f;
        float rightEdge = boardWidth * 0.5f + pad + t * 0.5f;

        SetBarTransform(boardBorder.Find("Top"), new Vector3(0f, topEdge, -0.02f), new Vector3(outerW, t, 1f));
        SetBarTransform(boardBorder.Find("Bottom"), new Vector3(0f, bottomEdge, -0.02f), new Vector3(outerW, t, 1f));
        SetBarTransform(boardBorder.Find("Left"), new Vector3(leftEdge, centerY, -0.02f), new Vector3(t, outerH, 1f));
        SetBarTransform(boardBorder.Find("Right"), new Vector3(rightEdge, centerY, -0.02f), new Vector3(t, outerH, 1f));
    }

    private void CreateBorderBar(string barName, Transform parent)
    {
        GameObject bar = new GameObject(barName);
        bar.transform.SetParent(parent, false);
        SpriteRenderer sr = bar.AddComponent<SpriteRenderer>();
        sr.sprite = GetWhiteSquareSprite();
        sr.color = borderColor;
        sr.sortingOrder = 5;
    }

    private void SetBarTransform(Transform bar, Vector3 localPos, Vector3 localScale)
    {
        if (bar == null) return;
        bar.localPosition = localPos;
        bar.localScale = localScale;
        SpriteRenderer sr = bar.GetComponent<SpriteRenderer>();
        if (sr != null)
        {
            sr.color = borderColor;
            sr.sortingOrder = 5;
        }
    }

    private GameObject CreateEmptyCell()
    {
        if (cellPrefab != null)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying && PrefabUtility.IsPartOfAnyPrefab(cellPrefab))
                return (GameObject)PrefabUtility.InstantiatePrefab(cellPrefab);
#endif
            return Instantiate(cellPrefab);
        }

        GameObject cell = new GameObject("Cell");
        SpriteRenderer sr = cell.AddComponent<SpriteRenderer>();
        sr.sprite = GetWhiteSquareSprite();
        sr.color = Color.white;
        return cell;
    }

    private static Sprite GetWhiteSquareSprite()
    {
        if (cachedSquareSprite != null) return cachedSquareSprite;

        Texture2D tex = new Texture2D(1, 1);
        tex.SetPixel(0, 0, Color.white);
        tex.Apply();

        cachedSquareSprite = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
        return cachedSquareSprite;
    }

    private void HandleVerticalScroll()
    {
        Camera cam = ActiveCamera;
        if (cam == null) return;

#if ENABLE_INPUT_SYSTEM
        var mouse = UnityEngine.InputSystem.Mouse.current;
        var touch = UnityEngine.InputSystem.Touchscreen.current;

        if (mouse != null)
        {
            float scrollY = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scrollY) > 0.01f)
            {
                Vector3 pos = transform.position;
                pos.y = Mathf.Clamp(pos.y + scrollY * scrollSpeed * 0.002f, minScrollY, maxScrollY);
                transform.position = pos;
            }

            if (mouse.leftButton.wasPressedThisFrame)
            {
                isDragging = true;
                Vector2 screenPos = mouse.position.ReadValue();
                lastPointerWorldPos = cam.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, Mathf.Abs(transform.position.z - cam.transform.position.z)));
            }
            else if (mouse.leftButton.isPressed && isDragging)
            {
                Vector2 screenPos = mouse.position.ReadValue();
                Vector3 currentWorldPos = cam.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, Mathf.Abs(transform.position.z - cam.transform.position.z)));
                float deltaY = currentWorldPos.y - lastPointerWorldPos.y;
                lastPointerWorldPos = currentWorldPos;

                Vector3 pos = transform.position;
                pos.y = Mathf.Clamp(pos.y + deltaY, minScrollY, maxScrollY);
                transform.position = pos;
            }
            else if (mouse.leftButton.wasReleasedThisFrame)
            {
                isDragging = false;
            }
        }

        if (touch != null && touch.primaryTouch.press.isPressed)
        {
            var primary = touch.primaryTouch;
            Vector2 screenPos = primary.position.ReadValue();
            Vector3 worldPos = cam.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, Mathf.Abs(transform.position.z - cam.transform.position.z)));

            if (primary.press.wasPressedThisFrame)
            {
                isDragging = true;
                lastPointerWorldPos = worldPos;
            }
            else if (isDragging)
            {
                float deltaY = worldPos.y - lastPointerWorldPos.y;
                lastPointerWorldPos = worldPos;

                Vector3 pos = transform.position;
                pos.y = Mathf.Clamp(pos.y + deltaY, minScrollY, maxScrollY);
                transform.position = pos;
            }
        }
        else if (touch != null && touch.primaryTouch.press.wasReleasedThisFrame)
        {
            isDragging = false;
        }
#else
        float wheel = Input.mouseScrollDelta.y;
        if (Mathf.Abs(wheel) > 0.01f)
        {
            Vector3 pos = transform.position;
            pos.y = Mathf.Clamp(pos.y + wheel * scrollSpeed * 0.25f, minScrollY, maxScrollY);
            transform.position = pos;
        }

        if (Input.GetMouseButtonDown(0))
        {
            isDragging = true;
            lastPointerWorldPos = cam.ScreenToWorldPoint(Input.mousePosition);
        }
        else if (Input.GetMouseButton(0) && isDragging)
        {
            Vector3 currentWorldPos = cam.ScreenToWorldPoint(Input.mousePosition);
            float deltaY = currentWorldPos.y - lastPointerWorldPos.y;
            lastPointerWorldPos = currentWorldPos;

            Vector3 pos = transform.position;
            pos.y = Mathf.Clamp(pos.y + deltaY, minScrollY, maxScrollY);
            transform.position = pos;
        }
        else if (Input.GetMouseButtonUp(0))
        {
            isDragging = false;
        }
#endif
    }

    public bool IsCollapsing { get; private set; }

    public Coroutine CollapseEmptyRows(MonoBehaviour runner, System.Action<int, Vector3> onRowCleared = null, System.Action onComplete = null)
    {
        if (runner == null) return null;
        if (IsCollapsing) return null;
        return runner.StartCoroutine(CollapseEmptyRowsRoutine(onRowCleared, onComplete));
    }

    private IEnumerator CollapseEmptyRowsRoutine(System.Action<int, Vector3> onRowCleared, System.Action onComplete)
    {
        IsCollapsing = true;

        int safeCols = Mathf.Max(1, columns);
        int safeRows = Mathf.Max(1, rows);
        float rowStep = GetRowStep();

        // Lặp cho đến khi không còn hàng trống nào có hàng có số bên dưới.
        int guard = 0;
        while (guard++ < safeRows)
        {
            List<Transform> cells = GetOrderedCells();
            if (cells.Count < safeCols * safeRows) break;

            int emptyRow = FindTopCollapsibleEmptyRow(cells, safeCols, safeRows);
            if (emptyRow < 0) break;

            // Lưu base localPosition cho các ô bị ảnh hưởng (từ emptyRow đến cuối)
            int firstAffected = emptyRow * safeCols;
            int lastAffected = safeRows * safeCols;
            Vector3[] basePositions = new Vector3[cells.Count];
            for (int i = 0; i < cells.Count; i++)
                basePositions[i] = cells[i] != null ? cells[i].localPosition : Vector3.zero;

            // Thưởng điểm khi clear 1 hàng.
            int midIdx = emptyRow * safeCols + (safeCols / 2);
            Vector3 popupLocal = (midIdx >= 0 && midIdx < basePositions.Length) ? basePositions[midIdx] : Vector3.zero;
            Vector3 popupWorld = transform.TransformPoint(popupLocal);
            popupWorld.z = -0.15f;
            onRowCleared?.Invoke(10, popupWorld);

            // Bật hiển thị các hàng bị ảnh hưởng để animation nhìn thấy.
            for (int i = firstAffected; i < lastAffected && i < cells.Count; i++)
            {
                if (cells[i] != null) cells[i].gameObject.SetActive(true);
            }

            // Dịch dữ liệu lên 1 hàng: row r <- row r+1, hàng cuối trống.
            ShiftRowsUpByOne(cells, safeCols, safeRows, emptyRow);

            // Đặt offset xuống 1 hàng cho các ô từ emptyRow đến rows-2 (các ô nhận dữ liệu từ bên dưới)
            int animEnd = (safeRows - 1) * safeCols;
            for (int i = firstAffected; i < animEnd && i < cells.Count; i++)
            {
                Transform cell = cells[i];
                if (cell == null) continue;
                cell.localPosition = basePositions[i] + new Vector3(0f, -rowStep, 0f);
            }

            float duration = Mathf.Max(0.01f, collapseMoveDuration);
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / duration);
                float eased = Mathf.SmoothStep(0f, 1f, p);
                for (int i = firstAffected; i < animEnd && i < cells.Count; i++)
                {
                    Transform cell = cells[i];
                    if (cell == null) continue;
                    Vector3 from = basePositions[i] + new Vector3(0f, -rowStep, 0f);
                    cell.localPosition = Vector3.LerpUnclamped(from, basePositions[i], eased);
                }
                yield return null;
            }

            for (int i = firstAffected; i < animEnd && i < cells.Count; i++)
            {
                Transform cell = cells[i];
                if (cell == null) continue;
                cell.localPosition = basePositions[i];
            }

            // Hàng cuối đã clear data, đặt lại đúng vị trí.
            for (int i = animEnd; i < lastAffected && i < cells.Count; i++)
            {
                Transform cell = cells[i];
                if (cell == null) continue;
                cell.localPosition = basePositions[i];
            }

            // Đợi 1 frame để layout/lazy ổn định trước vòng lặp tiếp.
            yield return null;
        }

        IsCollapsing = false;
        UpdateVisibleCells();
        onComplete?.Invoke();
    }

    private float GetRowStep()
    {
        float cellWidth, cellHeight;
        GetCurrentCellSize(out cellWidth, out cellHeight);
        return cellHeight + spacing;
    }

    private List<Transform> GetOrderedCells()
    {
        List<Transform> cells = new List<Transform>(transform.childCount);
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child == null || child.name == BoardBorderName) continue;
            cells.Add(child);
        }
        return cells;
    }

    private int FindTopCollapsibleEmptyRow(List<Transform> cells, int cols, int rows)
    {
        for (int r = 0; r < rows; r++)
        {
            if (!IsRowEmpty(cells, cols, rows, r)) continue;
            if (HasAnyActiveNumberBelow(cells, cols, rows, r)) return r;
        }
        return -1;
    }

    private bool IsRowEmpty(List<Transform> cells, int cols, int rows, int row)
    {
        if (row < 0 || row >= rows) return false;
        int start = row * cols;
        for (int c = 0; c < cols; c++)
        {
            int idx = start + c;
            if (idx < 0 || idx >= cells.Count) return true;
            if (HasActiveNumber(cells[idx])) return false;
        }
        return true;
    }

    private bool HasAnyActiveNumberBelow(List<Transform> cells, int cols, int rows, int row)
    {
        for (int r = row + 1; r < rows; r++)
        {
            int start = r * cols;
            for (int c = 0; c < cols; c++)
            {
                int idx = start + c;
                if (idx >= 0 && idx < cells.Count && HasActiveNumber(cells[idx]))
                    return true;
            }
        }
        return false;
    }

    private void ShiftRowsUpByOne(List<Transform> cells, int cols, int rows, int emptyRow)
    {
        float cellWidth, cellHeight;
        GetCurrentCellSize(out cellWidth, out cellHeight);

        for (int r = emptyRow; r < rows - 1; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                int dst = r * cols + c;
                int src = (r + 1) * cols + c;
                CopyCellNumberState(cells[src], cells[dst], cellWidth, cellHeight);
            }
        }

        // Clear last row.
        int lastRowStart = (rows - 1) * cols;
        for (int c = 0; c < cols; c++)
        {
            int idx = lastRowStart + c;
            if (idx >= 0 && idx < cells.Count)
                SetCellNumber(cells[idx], false, cellWidth, cellHeight);
        }
    }

    private void CopyCellNumberState(Transform src, Transform dst, float cellWidth, float cellHeight)
    {
        if (dst == null) return;

        if (src == null || !HasActiveNumber(src))
        {
            SetCellNumber(dst, false, cellWidth, cellHeight);
            return;
        }

        int value = GetCellNumberValue(src);
        SetCellNumber(dst, value > 0, cellWidth, cellHeight, value);
    }

    private int GetCellNumberValue(Transform cell)
    {
        if (cell == null) return 0;
        Transform num = cell.Find(CellNumberName);
        if (num == null || !num.gameObject.activeSelf) return 0;
        TMP_Text text = num.GetComponent<TMP_Text>();
        if (text == null) return 0;
        if (int.TryParse(text.text, out int value)) return value;
        return 0;
    }

#if UNITY_EDITOR
    [CustomEditor(typeof(NumberMatchBoard))]
    public class NumberMatchBoardEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawDefaultInspector();
            serializedObject.ApplyModifiedProperties();

            NumberMatchBoard board = (NumberMatchBoard)target;
            EditorGUILayout.Space(10);

            GUI.backgroundColor = Color.green;
            if (GUILayout.Button("Generate Empty Board", GUILayout.Height(34)))
            {
                board.GenerateBoard();
                GUIUtility.ExitGUI();
            }

            GUI.backgroundColor = Color.white;
            EditorGUILayout.Space(4);

            if (GUILayout.Button("Clear Numbers", GUILayout.Height(26)))
            {
                board.ClearNumbers();
                GUIUtility.ExitGUI();
            }

            if (GUILayout.Button("Recalculate Layout", GUILayout.Height(26)))
            {
                board.RecalculateLayout();
                GUIUtility.ExitGUI();
            }

            if (GUILayout.Button("Clear Board", GUILayout.Height(24)))
            {
                board.ClearBoard();
                GUIUtility.ExitGUI();
            }
        }
    }
#endif
}