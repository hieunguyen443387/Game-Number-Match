using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[RequireComponent(typeof(NumberMatchBoard))]
public class NumberMatchGameplay : MonoBehaviour
{
    [Header("Tham chiếu Board")]
    public NumberMatchBoard board;
    public Camera targetCamera;

    [Header("Màu chọn ô & Hiệu ứng ăn số")]
    public Color selectedCellColor = new Color(0.69804f, 0.87059f, 1f, 1f); // #B2DEFF
    public Color normalCellColor = Color.white;
    public Color matchHighlightColor = new Color(0.16863f, 0.53725f, 0.92941f, 1f); // #2B89ED
    public float beamWidth = 0.06f;
    public float beamDuration = 0.25f;
    public float shrinkDuration = 0.28f;
    public int beamSortingOrder = 20;

    [Header("Điểm số")]
    public TMP_Text scoreText;             // Kéo TextMeshPro UI vào đây để hiển thị điểm realtime
    public TMP_Text bestScoreText;         // Kéo TextMeshPro UI vào đây để hiển thị best score trong InGame UI
    public string bestScoreFormat = "{0}"; // Ví dụ: "Best: {0}"
    public TMP_FontAsset popupFontAsset;   // Font cho popup +1 / +4 (để trống sẽ dùng font của số hoặc TMP default)
    public Color popupColor = new Color(1f, 0.85f, 0.2f, 1f);
    public float popupFontSize = 2.5f;
    public float popupRise = 1.2f;
    public float popupDuration = 0.65f;
    public int scoreAdjacent = 1;          // Hai số kề nhau: +1
    public int scoreGapOneCell = 4;        // Hai số cách nhau 1 ô: +4

    [Header("Hiệu ứng lắc khi bị số khác chặn")]
    public float shakeDuration = 0.26f;
    public float shakeAmplitude = 0.06f;
    public float shakeFrequency = 28f;

    [Header("Luật ghép (Cùng số hoặc Tổng 10)")]
    public bool allowDiagonal = true;
    public bool allowHorizontalClearPath = true;
    public bool allowVerticalClearPath = true;
    public bool allowLineScanAdjacent = true;

    private struct CellSlot
    {
        public int row;
        public int col;
        public int linearIndex;
        public Transform cellTransform;
        public SpriteRenderer cellSprite;
        public TextMeshPro numberText;
        public int value;
        public bool hasNumber;
    }

    private readonly List<CellSlot> slots = new List<CellSlot>();
    private readonly Dictionary<Transform, Coroutine> activeShakeRoutines = new Dictionary<Transform, Coroutine>();
    private int selectedSlotIndex = -1;
    private bool isAnimatingMatch = false;
    private bool inputLocked = false;
    private int currentScore = 0;
    private static Sprite cachedBeamSprite;
    private bool bestScoreDebugLogged;

    public event Action NumberClicked;
    public bool IsAnimatingMatch => isAnimatingMatch;
    public bool IsInputLocked => inputLocked;

    public void SetInputLocked(bool locked)
    {
        inputLocked = locked;
        if (locked) ClearSelection();
    }

    private Camera ActiveCamera
    {
        get
        {
            if (targetCamera != null) return targetCamera;
            if (board != null && board.targetCamera != null) return board.targetCamera;
            return Camera.main;
        }
    }

    private void Awake()
    {
        if (board == null)
            board = GetComponent<NumberMatchBoard>();

        EnsureBestScoreTextReference();
        UpdateScoreText();
    }

    private void OnEnable()
    {
        EnsureBestScoreTextReference();
        UpdateScoreText();
    }

    private void LateUpdate()
    {
        // Đảm bảo best score hiển thị realtime kể cả khi object/text vừa được bật.
        EnsureBestScoreTextReference();
        if (bestScoreText != null)
        {
            string format = string.IsNullOrEmpty(bestScoreFormat) ? "{0}" : bestScoreFormat;
            int best = Mathf.Max(GetBestScore(), currentScore);
            string target = string.Format(format, best);
            if (bestScoreText.text != target)
                bestScoreText.text = target;
        }
    }

    private void EnsureBestScoreTextReference()
    {
        if (bestScoreText != null)
        {
            if (!bestScoreDebugLogged)
            {
                Debug.Log($"[NumberMatchGameplay] BestScoreText OK: '{bestScoreText.name}', active={bestScoreText.gameObject.activeInHierarchy}, best={GetBestScore()}, current={currentScore}, text='{bestScoreText.text}'");
                bestScoreDebugLogged = true;
            }
            return;
        }

        // Tự tìm TMP_Text trong scene có tên chứa "bestscore" (không phân biệt hoa thường).
        TMP_Text[] texts = FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < texts.Length; i++)
        {
            TMP_Text t = texts[i];
            if (t == null) continue;
            string n = t.gameObject.name.ToLowerInvariant();
            if (n.Contains("bestscore") || n.Contains("best_score") || (n.Contains("best") && n.Contains("score")))
            {
                bestScoreText = t;
                Debug.Log($"[NumberMatchGameplay] Auto-found BestScoreText: '{t.name}', best={GetBestScore()}, current={currentScore}");
                bestScoreDebugLogged = true;
                return;
            }
        }

        if (!bestScoreDebugLogged)
        {
            Debug.LogWarning("[NumberMatchGameplay] BestScoreText NULL - chưa gán và không auto-find thấy. Hãy gán Best Score Text trong Inspector.");
            bestScoreDebugLogged = true;
        }
    }

    private IEnumerator Start()
    {
        yield return null;
        RebuildSlotCache();
    }

    private void Update()
    {
        if (!Application.isPlaying || isAnimatingMatch || inputLocked) return;

        if (WasPointerPressedThisFrame(out Vector2 screenPos))
        {
            HandlePointerClick(screenPos);
        }
    }

    public void RebuildSlotCache()
    {
        slots.Clear();
        if (board == null)
            board = GetComponent<NumberMatchBoard>();
        if (board == null) return;

        int cols = Mathf.Max(1, board.columns);
        int rows = Mathf.Max(1, board.rows);
        int total = cols * rows;

        int index = 0;
        for (int i = 0; i < transform.childCount && index < total; i++)
        {
            Transform child = transform.GetChild(i);
            if (child == null) continue;
            if (child.name == "__BoardBorder") continue;

            // Keep inactive cells in the slot list so row/col mapping stays correct with lazy-loaded rows.
            bool cellActive = child.gameObject.activeInHierarchy;

            int r = index / cols;
            int c = index % cols;

            SpriteRenderer sr = child.GetComponent<SpriteRenderer>();
            if (sr == null)
                sr = child.GetComponentInChildren<SpriteRenderer>();

            Transform numTr = child.Find("__CellNumber");
            TextMeshPro tmp = numTr != null ? numTr.GetComponent<TextMeshPro>() : null;
            if (tmp == null)
                tmp = child.GetComponentInChildren<TextMeshPro>(true);

            int parsedValue = 0;
            bool activeNum = cellActive &&
                             tmp != null &&
                             tmp.gameObject.activeInHierarchy &&
                             !string.IsNullOrWhiteSpace(tmp.text) &&
                             int.TryParse(tmp.text.Trim(), out parsedValue) &&
                             parsedValue > 0;

            slots.Add(new CellSlot
            {
                row = r,
                col = c,
                linearIndex = index,
                cellTransform = child,
                cellSprite = sr,
                numberText = tmp,
                value = activeNum ? parsedValue : 0,
                hasNumber = activeNum
            });

            index++;
        }
    }

    private void HandlePointerClick(Vector2 screenPos)
    {
        RebuildSlotCache();
        if (slots.Count == 0) return;

        Camera cam = ActiveCamera;
        if (cam == null) return;

        float zDist = Mathf.Abs(transform.position.z - cam.transform.position.z);
        Vector3 worldPos = cam.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, zDist));

        int clickedIndex = FindCellAtWorldPos(worldPos);
        if (clickedIndex < 0)
        {
            ClearSelection();
            return;
        }

        CellSlot clicked = slots[clickedIndex];
        if (!clicked.hasNumber)
        {
            ClearSelection();
            return;
        }

        // Notify hint controller: hint disappears once a real number is clicked.
        NumberClicked?.Invoke();

        if (selectedSlotIndex == clickedIndex)
        {
            ClearSelection();
            return;
        }

        if (selectedSlotIndex < 0)
        {
            selectedSlotIndex = clickedIndex;
            HighlightCellSelection(selectedSlotIndex, true);
            return;
        }

        int firstIndex = selectedSlotIndex;
        int secondIndex = clickedIndex;

        if (CanMatch(firstIndex, secondIndex))
        {
            HighlightCellSelection(firstIndex, false);
            selectedSlotIndex = -1;
            int earnedScore = GetMatchScore(firstIndex, secondIndex);
            StartCoroutine(PlayMatchEffectRoutine(firstIndex, secondIndex, earnedScore));
            return;
        }

        List<int> blockers = GetBlockingSlots(firstIndex, secondIndex);
        if (blockers.Count > 0)
        {
            ShakeBlockingNumbers(blockers);
        }

        HighlightCellSelection(firstIndex, false);
        selectedSlotIndex = secondIndex;
        HighlightCellSelection(selectedSlotIndex, true);
    }

    private int FindCellAtWorldPos(Vector2 worldPos)
    {
        for (int i = 0; i < slots.Count; i++)
        {
            Transform tr = slots[i].cellTransform;
            if (tr == null || !tr.gameObject.activeInHierarchy) continue;

            if (slots[i].cellSprite != null && slots[i].cellSprite.sprite != null)
            {
                Bounds b = slots[i].cellSprite.bounds;
                if (worldPos.x >= b.min.x && worldPos.x <= b.max.x &&
                    worldPos.y >= b.min.y && worldPos.y <= b.max.y)
                {
                    return i;
                }
            }

            Vector3 pos = tr.position;
            Vector3 scale = tr.lossyScale;
            float halfW = Mathf.Abs(scale.x) * 0.5f;
            float halfH = Mathf.Abs(scale.y) * 0.5f;

            if (worldPos.x >= pos.x - halfW && worldPos.x <= pos.x + halfW &&
                worldPos.y >= pos.y - halfH && worldPos.y <= pos.y + halfH)
            {
                return i;
            }
        }
        return -1;
    }

    private void HighlightCellSelection(int slotIdx, bool isSelected)
    {
        if (slotIdx < 0 || slotIdx >= slots.Count) return;
        CellSlot s = slots[slotIdx];
        if (s.cellSprite != null)
        {
            s.cellSprite.color = isSelected ? selectedCellColor : normalCellColor;
        }
    }

    private void ClearSelection()
    {
        if (selectedSlotIndex >= 0)
        {
            HighlightCellSelection(selectedSlotIndex, false);
            selectedSlotIndex = -1;
        }
    }

    public void ClearSelectedCell()
    {
        ClearSelection();
    }

    public int SlotCount => slots.Count;

    public bool IsSlotNumberActive(int slotIdx)
    {
        return slotIdx >= 0 && slotIdx < slots.Count && slots[slotIdx].hasNumber;
    }

    public Transform GetCellTransform(int slotIdx)
    {
        if (slotIdx < 0 || slotIdx >= slots.Count) return null;
        return slots[slotIdx].cellTransform;
    }

    public SpriteRenderer GetCellSprite(int slotIdx)
    {
        if (slotIdx < 0 || slotIdx >= slots.Count) return null;
        return slots[slotIdx].cellSprite;
    }

    public bool HasAnyMatch()
    {
        RebuildSlotCache();
        for (int i = 0; i < slots.Count; i++)
        {
            if (!slots[i].hasNumber) continue;
            for (int j = i + 1; j < slots.Count; j++)
            {
                if (!slots[j].hasNumber) continue;
                if (CanMatch(i, j)) return true;
            }
        }
        return false;
    }

    public bool CanMatch(int idxA, int idxB)
    {
        if (idxA == idxB || idxA < 0 || idxB < 0 || idxA >= slots.Count || idxB >= slots.Count)
            return false;

        CellSlot a = slots[idxA];
        CellSlot b = slots[idxB];

        if (!a.hasNumber || !b.hasNumber)
            return false;

        bool validValue = (a.value == b.value) || (a.value + b.value == 10);
        if (!validValue)
            return false;

        int dRow = b.row - a.row;
        int dCol = b.col - a.col;

        if (allowHorizontalClearPath && dRow == 0 && dCol != 0)
        {
            if (GetLineBlockers(a.row, a.col, b.row, b.col).Count == 0)
                return true;
        }

        if (allowVerticalClearPath && dCol == 0 && dRow != 0)
        {
            if (GetLineBlockers(a.row, a.col, b.row, b.col).Count == 0)
                return true;
        }

        if (allowDiagonal && dRow != 0 && Mathf.Abs(dRow) == Mathf.Abs(dCol))
        {
            if (GetLineBlockers(a.row, a.col, b.row, b.col).Count == 0)
                return true;
        }

        if (allowLineScanAdjacent && AreAdjacentInActiveNumberSequence(idxA, idxB))
        {
            return true;
        }

        return false;
    }

    private List<int> GetBlockingSlots(int idxA, int idxB)
    {
        List<int> blockers = new List<int>();
        if (idxA == idxB || idxA < 0 || idxB < 0 || idxA >= slots.Count || idxB >= slots.Count)
            return blockers;

        CellSlot a = slots[idxA];
        CellSlot b = slots[idxB];

        if (!a.hasNumber || !b.hasNumber)
            return blockers;

        bool validValue = (a.value == b.value) || (a.value + b.value == 10);
        if (!validValue)
            return blockers;

        int dRow = b.row - a.row;
        int dCol = b.col - a.col;

        bool isHorizontal = allowHorizontalClearPath && dRow == 0 && dCol != 0;
        bool isVertical = allowVerticalClearPath && dCol == 0 && dRow != 0;
        bool isDiagonal = allowDiagonal && dRow != 0 && Mathf.Abs(dRow) == Mathf.Abs(dCol);

        if (isHorizontal || isVertical || isDiagonal)
        {
            return GetLineBlockers(a.row, a.col, b.row, b.col);
        }

        return blockers;
    }

    private List<int> GetLineBlockers(int r1, int c1, int r2, int c2)
    {
        List<int> blockers = new List<int>();
        int stepR = r2 == r1 ? 0 : (r2 > r1 ? 1 : -1);
        int stepC = c2 == c1 ? 0 : (c2 > c1 ? 1 : -1);

        int currR = r1 + stepR;
        int currC = c1 + stepC;

        while (currR != r2 || currC != c2)
        {
            int slotIdx = GetSlotIndex(currR, currC);
            if (slotIdx >= 0 && slots[slotIdx].hasNumber)
            {
                blockers.Add(slotIdx);
            }
            currR += stepR;
            currC += stepC;
        }

        return blockers;
    }

    private void ShakeBlockingNumbers(List<int> blockerIndices)
    {
        for (int i = 0; i < blockerIndices.Count; i++)
        {
            int idx = blockerIndices[i];
            if (idx < 0 || idx >= slots.Count) continue;

            Transform targetTr = slots[idx].numberText != null
                ? slots[idx].numberText.transform
                : slots[idx].cellTransform;

            if (targetTr == null) continue;

            if (activeShakeRoutines.TryGetValue(targetTr, out Coroutine running) && running != null)
            {
                StopCoroutine(running);
            }

            Coroutine co = StartCoroutine(ShakeHorizontalRoutine(targetTr));
            activeShakeRoutines[targetTr] = co;
        }
    }

    private IEnumerator ShakeHorizontalRoutine(Transform targetTr)
    {
        Vector3 baseLocalPos = targetTr.localPosition;
        float elapsed = 0f;

        while (elapsed < shakeDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.001f, shakeDuration));
            float damping = 1f - t;
            float offsetX = Mathf.Sin(elapsed * shakeFrequency * Mathf.PI * 2f) * shakeAmplitude * damping;

            targetTr.localPosition = new Vector3(baseLocalPos.x + offsetX, baseLocalPos.y, baseLocalPos.z);
            yield return null;
        }

        targetTr.localPosition = baseLocalPos;
        activeShakeRoutines.Remove(targetTr);
    }

    private bool AreAdjacentInActiveNumberSequence(int idxA, int idxB)
    {
        int prevActive = -1;
        for (int i = 0; i < slots.Count; i++)
        {
            if (!slots[i].hasNumber) continue;

            if (prevActive != -1)
            {
                if ((prevActive == idxA && i == idxB) || (prevActive == idxB && i == idxA))
                    return true;
            }
            prevActive = i;
        }
        return false;
    }

    private int GetSlotIndex(int r, int c)
    {
        if (board == null) return -1;
        int cols = Mathf.Max(1, board.columns);
        int rows = Mathf.Max(1, board.rows);
        if (r < 0 || r >= rows || c < 0 || c >= cols) return -1;
        return r * cols + c;
    }

    private IEnumerator PlayMatchEffectRoutine(int idxA, int idxB, int earnedScore)
    {
        isAnimatingMatch = true;

        AddScore(earnedScore);

        CellSlot slotA = slots[idxA];
        CellSlot slotB = slots[idxB];

        Transform numTrA = slotA.numberText != null ? slotA.numberText.transform : null;
        Transform numTrB = slotB.numberText != null ? slotB.numberText.transform : null;

        if (slotA.numberText != null) slotA.numberText.color = matchHighlightColor;
        if (slotB.numberText != null) slotB.numberText.color = matchHighlightColor;

        Vector3 startPos = slotA.cellTransform != null ? slotA.cellTransform.position : (numTrA != null ? numTrA.position : Vector3.zero);
        Vector3 endPos = slotB.cellTransform != null ? slotB.cellTransform.position : (numTrB != null ? numTrB.position : Vector3.zero);
        startPos.z = -0.1f;
        endPos.z = -0.1f;

        // Row-wrap pair: upper number shoots rightward off-screen, lower number enters from left off-screen.
        List<List<Vector3>> beamPaths = BuildMatchBeamPaths(idxA, idxB);
        List<List<GameObject>> beamSegmentGroups = new List<List<GameObject>>();
        List<float> beamPathLengths = new List<float>();
        for (int i = 0; i < beamPaths.Count; i++)
        {
            List<Vector3> path = beamPaths[i];
            beamSegmentGroups.Add(CreateBeamSegments(path));
            beamPathLengths.Add(GetPathLength(path));
        }

        float elapsed = 0f;
        while (elapsed < beamDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.001f, beamDuration));
            for (int i = 0; i < beamSegmentGroups.Count; i++)
                UpdateBeamSegments(beamSegmentGroups[i], beamPaths[i], t, beamPathLengths[i]);
            yield return null;
        }
        for (int i = 0; i < beamSegmentGroups.Count; i++)
            UpdateBeamSegments(beamSegmentGroups[i], beamPaths[i], 1f, beamPathLengths[i]);

        Vector3 initScaleA = numTrA != null ? numTrA.localScale : Vector3.one;
        Vector3 initScaleB = numTrB != null ? numTrB.localScale : Vector3.one;

        float shrinkElapsed = 0f;
        while (shrinkElapsed < shrinkDuration)
        {
            shrinkElapsed += Time.deltaTime;
            float t = Mathf.Clamp01(shrinkElapsed / Mathf.Max(0.001f, shrinkDuration));
            float scaleFactor = Mathf.Lerp(1f, 0f, t);

            if (numTrA != null) numTrA.localScale = initScaleA * scaleFactor;
            if (numTrB != null) numTrB.localScale = initScaleB * scaleFactor;

            yield return null;
        }

        if (numTrA != null)
        {
            numTrA.gameObject.SetActive(false);
            numTrA.localScale = initScaleA;
        }
        if (numTrB != null)
        {
            numTrB.gameObject.SetActive(false);
            numTrB.localScale = initScaleB;
        }

        if (slotA.cellSprite != null) slotA.cellSprite.color = normalCellColor;
        if (slotB.cellSprite != null) slotB.cellSprite.color = normalCellColor;

        slotA.hasNumber = false;
        slotA.value = 0;
        slots[idxA] = slotA;

        slotB.hasNumber = false;
        slotB.value = 0;
        slots[idxB] = slotB;

        Vector3 popupPos = Vector3.Lerp(startPos, endPos, 0.5f);
        popupPos.z = -0.15f;
        StartCoroutine(ShowScorePopupRoutine(popupPos, earnedScore));

        for (int g = 0; g < beamSegmentGroups.Count; g++)
        {
            List<GameObject> group = beamSegmentGroups[g];
            if (group == null) continue;
            for (int i = 0; i < group.Count; i++)
            {
                if (group[i] != null)
                    Destroy(group[i]);
            }
        }

        RebuildSlotCache();

        // Nếu có hàng trống, dịch các hàng bên dưới lên và khóa input trong lúc dịch.
        if (board != null)
        {
            Coroutine collapse = board.CollapseEmptyRows(
                this,
                (points, pos) =>
                {
                    AddScore(points);
                    StartCoroutine(ShowScorePopupRoutine(pos, points));
                });
            if (collapse != null)
                yield return collapse;
            RebuildSlotCache();
        }

        isAnimatingMatch = false;
    }

    private int GetMatchScore(int idxA, int idxB)
    {
        if (idxA < 0 || idxB < 0 || idxA >= slots.Count || idxB >= slots.Count) return 0;

        CellSlot a = slots[idxA];
        CellSlot b = slots[idxB];

        int dRow = Mathf.Abs(b.row - a.row);
        int dCol = Mathf.Abs(b.col - a.col);

        // Khoảng cách trên lưới: ô kề nhau (kể cả chéo) = 1, cách đúng 1 ô = 2.
        int gridDistance = Mathf.Max(dRow, dCol);

        if (gridDistance <= 1)
            return scoreAdjacent;

        if (gridDistance == 2)
            return scoreGapOneCell;

        // Các cặp khớp xa hơn vẫn ăn được theo luật clear-path; dùng mốc +4.
        return scoreGapOneCell;
    }

    public int CurrentScore => currentScore;

    public void RestoreScore(int score)
    {
        currentScore = Mathf.Max(0, score);
        UpdateScoreText();
    }

    private void AddScore(int amount)
    {
        currentScore += Mathf.Max(0, amount);
        int bestBefore = GetBestScore();
        if (currentScore > bestBefore)
        {
            SaveBestScore(currentScore);
            Debug.Log($"[NumberMatchGameplay] BestScore cập nhật: {bestBefore} -> {currentScore}");
        }
        UpdateScoreText();
    }

    public void RefreshScoreUI()
    {
        UpdateScoreText();
    }

    private void UpdateScoreText()
    {
        if (scoreText != null)
            scoreText.text = currentScore.ToString();

        if (bestScoreText != null)
        {
            string format = string.IsNullOrEmpty(bestScoreFormat) ? "{0}" : bestScoreFormat;
            int best = Mathf.Max(GetBestScore(), currentScore);
            bestScoreText.text = string.Format(format, best);
        }
    }

    private int GetBestScore()
    {
        return PlayerPrefs.GetInt("NumberMatch_BestScore", 0);
    }

    private void SaveBestScore(int score)
    {
        PlayerPrefs.SetInt("NumberMatch_BestScore", Mathf.Max(0, score));
        PlayerPrefs.Save();
    }

    private IEnumerator ShowScorePopupRoutine(Vector3 worldPos, int amount)
    {
        GameObject go = new GameObject("__ScorePopup");
        go.transform.position = worldPos;

        TextMeshPro tmp = go.AddComponent<TextMeshPro>();
        tmp.text = "+" + Mathf.Max(0, amount);
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontSize = popupFontSize;
        tmp.color = popupColor;

        TMP_FontAsset font = popupFontAsset;
        if (font == null && board != null)
            font = board.customFontAsset;
        if (font != null)
            tmp.font = font;

        tmp.textWrappingMode = TextWrappingModes.NoWrap;

        RectTransform rect = go.GetComponent<RectTransform>();
        if (rect != null)
            rect.sizeDelta = new Vector2(4f, 2f);

        MeshRenderer mr = tmp.GetComponent<MeshRenderer>();
        if (mr != null)
            mr.sortingOrder = beamSortingOrder + 2;

        Vector3 startScale = Vector3.one * 0.6f;
        Vector3 targetScale = Vector3.one;
        go.transform.localScale = startScale;

        float elapsed = 0f;
        while (elapsed < popupDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.001f, popupDuration));

            float scaleT = t < 0.25f ? Mathf.InverseLerp(0f, 0.25f, t) : 1f;
            go.transform.localScale = Vector3.Lerp(startScale, targetScale, scaleT);
            go.transform.position = worldPos + Vector3.up * (popupRise * t);

            Color c = popupColor;
            c.a = 1f - t;
            tmp.color = c;

            yield return null;
        }

        if (go != null)
            Destroy(go);
    }

    public bool IsRowWrapPair(int idxA, int idxB, out int upperIdx, out int lowerIdx)
    {
        upperIdx = -1;
        lowerIdx = -1;

        int cols = board != null ? Mathf.Max(1, board.columns) : 1;
        if (cols <= 1) return false;
        if (idxA < 0 || idxB < 0 || idxA >= slots.Count || idxB >= slots.Count) return false;
        if (!slots[idxA].hasNumber || !slots[idxB].hasNumber) return false;

        int rowA = idxA / cols;
        int rowB = idxB / cols;
        if (Mathf.Abs(rowA - rowB) != 1) return false;

        bool aIsUpper = rowA < rowB;
        int candidateUpper = aIsUpper ? idxA : idxB;
        int candidateLower = aIsUpper ? idxB : idxA;

        // Use active numbers, not raw columns: eaten cells leave holes on both rows.
        if (!IsLastActiveNumberInRow(candidateUpper, cols)) return false;
        if (!IsFirstActiveNumberInRow(candidateLower, cols)) return false;

        upperIdx = candidateUpper;
        lowerIdx = candidateLower;
        return true;
    }

    private bool IsLastActiveNumberInRow(int slotIdx, int cols)
    {
        int row = slotIdx / cols;
        for (int i = slotIdx + 1; i < slots.Count; i++)
        {
            if (i / cols > row) break;
            if (i / cols == row && slots[i].hasNumber) return false;
        }
        return true;
    }

    private bool IsFirstActiveNumberInRow(int slotIdx, int cols)
    {
        int row = slotIdx / cols;
        for (int i = slotIdx - 1; i >= 0; i--)
        {
            if (i / cols < row) break;
            if (i / cols == row && slots[i].hasNumber) return false;
        }
        return true;
    }

    private List<List<Vector3>> BuildMatchBeamPaths(int idxA, int idxB)
    {
        Vector3 a = GetCellWorldPosition(slots[idxA]);
        Vector3 b = GetCellWorldPosition(slots[idxB]);
        a.z = -0.1f;
        b.z = -0.1f;

        if (!IsRowWrapPair(idxA, idxB, out int upperIdx, out int lowerIdx))
        {
            return new List<List<Vector3>> { new List<Vector3> { a, b } };
        }

        Vector3 upper = GetCellWorldPosition(slots[upperIdx]);
        Vector3 lower = GetCellWorldPosition(slots[lowerIdx]);
        upper.z = -0.1f;
        lower.z = -0.1f;

        float rightEdgeX = GetCameraWorldEdgeX(true, -0.1f);
        float leftEdgeX = GetCameraWorldEdgeX(false, -0.1f);

        // Upper number: beam goes left-to-right and exits off the right side of the screen.
        // Lower number: beam enters from the left side of the screen and goes to the number.
        Vector3 upperOut = new Vector3(rightEdgeX, upper.y, -0.1f);
        Vector3 lowerIn = new Vector3(leftEdgeX, lower.y, -0.1f);

        return new List<List<Vector3>>
        {
            new List<Vector3> { upper, upperOut },
            new List<Vector3> { lowerIn, lower }
        };
    }

    public float GetCameraWorldEdgeX(bool rightEdge, float worldZ)
    {
        Camera cam = ActiveCamera;
        if (cam == null) return rightEdge ? 100f : -100f;

        float zDist = Mathf.Abs(worldZ - cam.transform.position.z);
        Vector3 edge = cam.ViewportToWorldPoint(new Vector3(rightEdge ? 1f : 0f, 0.5f, zDist));
        float margin = Mathf.Max(0.5f, beamWidth * 4f);
        return rightEdge ? edge.x + margin : edge.x - margin;
    }

    private Vector3 GetCellWorldPosition(CellSlot slot)
    {
        if (slot.cellTransform != null) return slot.cellTransform.position;
        if (slot.numberText != null) return slot.numberText.transform.position;
        return Vector3.zero;
    }

    private List<GameObject> CreateBeamSegments(List<Vector3> points)
    {
        List<GameObject> beams = new List<GameObject>();

        for (int i = 0; i < points.Count - 1; i++)
        {
            GameObject beam = new GameObject("__MatchBeam");
            SpriteRenderer sr = beam.AddComponent<SpriteRenderer>();
            sr.sprite = GetBeamSprite();
            sr.color = matchHighlightColor;
            sr.sortingOrder = beamSortingOrder;

            Vector3 start = points[i];
            Vector3 end = points[i + 1];
            beam.transform.position = start;
            beam.transform.localScale = new Vector3(0f, beamWidth, 1f);

            Vector3 dir = end - start;
            if (dir.sqrMagnitude > 0.0001f)
            {
                float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                beam.transform.rotation = Quaternion.Euler(0f, 0f, angle);
            }

            beams.Add(beam);
        }

        return beams;
    }

    private static float GetPathLength(List<Vector3> points)
    {
        float total = 0f;
        for (int i = 0; i < points.Count - 1; i++)
            total += Vector3.Distance(points[i], points[i + 1]);
        return total;
    }

    private void UpdateBeamSegments(List<GameObject> beams, List<Vector3> points, float t, float totalLength)
    {
        if (beams == null || points == null || points.Count < 2) return;

        float grow = totalLength * Mathf.Clamp01(t);

        for (int i = 0; i < beams.Count && i < points.Count - 1; i++)
        {
            GameObject beam = beams[i];
            if (beam == null) continue;

            Vector3 start = points[i];
            Vector3 end = points[i + 1];
            float segmentLength = Vector3.Distance(start, end);
            float drawLength = Mathf.Clamp(grow, 0f, segmentLength);
            grow -= segmentLength;

            if (drawLength <= 0.0001f)
            {
                beam.SetActive(false);
                continue;
            }

            beam.SetActive(true);
            beam.transform.position = start;

            Vector3 dir = end - start;
            if (dir.sqrMagnitude > 0.0001f)
            {
                float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                beam.transform.rotation = Quaternion.Euler(0f, 0f, angle);
            }

            // Beam sprite pivot is left-center, so it spans start -> start + drawLength.
            beam.transform.localScale = new Vector3(drawLength, beamWidth, 1f);
        }
    }

    private static Sprite GetBeamSprite()
    {
        if (cachedBeamSprite != null) return cachedBeamSprite;

        Texture2D tex = new Texture2D(1, 1);
        tex.SetPixel(0, 0, Color.white);
        tex.Apply();

        cachedBeamSprite = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0f, 0.5f), 1f);
        return cachedBeamSprite;
    }

    private bool WasPointerPressedThisFrame(out Vector2 screenPos)
    {
#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            screenPos = Mouse.current.position.ReadValue();
            return true;
        }
        if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
        {
            screenPos = Touchscreen.current.primaryTouch.position.ReadValue();
            return true;
        }
        screenPos = Vector2.zero;
        return false;
#else
        if (Input.GetMouseButtonDown(0))
        {
            screenPos = Input.mousePosition;
            return true;
        }
        screenPos = Vector2.zero;
        return false;
#endif
    }
}