using System;
using System.IO;
using UnityEngine;

[DefaultExecutionOrder(50)]
public class NumberMatchSaveManager : MonoBehaviour
{
    [Serializable]
    private class SaveData
    {
        public int version = 1;
        public bool hasSave;
        public int score;
        public int bestScore;
        public int usedHintCount;
        public int usedPlusCount;
        public int columns;
        public int rows;
        public int[] cellValues;
    }

    [Header("Tham chiếu")]
    public NumberMatchBoard board;
    public NumberMatchGameplay gameplay;
    public NumberMatchHintController hintController;
    public NumberMatchPlusController plusController;

    [Header("Cấu hình")]
    public bool autoRestoreOnStart = false; // GDD menu flow: menu quyết định Continue/New Game
    public bool saveOnQuit = true;
    public bool saveOnPause = true;
    public bool saveOnFocusLoss = true;

    private SaveData pendingLoad;
    private bool hasRestored;
    private bool skipNextSave;
    private bool suppressSave;

    private static string SavePath =>
        Path.Combine(Application.persistentDataPath, "number_match_save.json");

    private void Awake()
    {
        ResolveReferences();
        pendingLoad = LoadFromDisk();

        // Auto-restore mode (không dùng menu): ngăn board fill random ở lần Start này.
        if (autoRestoreOnStart && pendingLoad != null && pendingLoad.hasSave && board != null)
        {
            board.fillOnPlayStart = false;
        }
    }

    private void Start()
    {
        if (!autoRestoreOnStart)
            return;

        if (pendingLoad != null && pendingLoad.hasSave)
        {
            Restore(pendingLoad);
            pendingLoad = null;
            hasRestored = true;
            return;
        }

        pendingLoad = null;
        hasRestored = true;
    }

    private void OnApplicationPause(bool pauseStatus)
    {
        if (saveOnPause && pauseStatus)
            Save();
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (saveOnFocusLoss && !hasFocus)
            Save();
    }

    private void OnApplicationQuit()
    {
        if (saveOnQuit)
            Save();
    }

    private void ResolveReferences()
    {
        if (board == null) board = FindFirstObjectByType<NumberMatchBoard>();
        if (gameplay == null) gameplay = FindFirstObjectByType<NumberMatchGameplay>();
        if (hintController == null) hintController = FindFirstObjectByType<NumberMatchHintController>();
        if (plusController == null) plusController = FindFirstObjectByType<NumberMatchPlusController>();
    }

    public void SetSaveSuppressed(bool suppressed)
    {
        suppressSave = suppressed;
    }

    public void Save()
    {
        if (!Application.isPlaying) return;
        if (suppressSave) return;
        if (skipNextSave) { skipNextSave = false; return; }

        ResolveReferences();
        if (board == null) return;

        // Đảm bảo board có đủ cell trước khi capture.
        int expected = Mathf.Max(1, board.columns) * Mathf.Max(1, board.rows);
        if (board.transform.childCount == 0) return;

        int currentScore = gameplay != null ? gameplay.CurrentScore : 0;
        int bestScore = Mathf.Max(PlayerPrefs.GetInt("NumberMatch_BestScore", 0), currentScore);

        SaveData data = new SaveData
        {
            version = 1,
            hasSave = true,
            score = currentScore,
            bestScore = bestScore,
            usedHintCount = hintController != null ? hintController.UsedHintCount : 0,
            usedPlusCount = plusController != null ? plusController.UsedPlusCount : 0,
            columns = Mathf.Max(1, board.columns),
            rows = Mathf.Max(1, board.rows),
            cellValues = board.CaptureCellValues()
        };

        try
        {
            string json = JsonUtility.ToJson(data);
            string dir = Path.GetDirectoryName(SavePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            string tmpPath = SavePath + ".tmp";
            File.WriteAllText(tmpPath, json);
            File.Copy(tmpPath, SavePath, true);
            File.Delete(tmpPath);
            Debug.Log($"[NumberMatchSaveManager] Save OK: score={data.score}, bestScore={data.bestScore}, hintUsed={data.usedHintCount}, plusUsed={data.usedPlusCount}");
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[NumberMatchSaveManager] Không thể lưu game: {e.Message}");
        }
    }

    private SaveData LoadFromDisk()
    {
        try
        {
            if (!File.Exists(SavePath)) return null;
            string json = File.ReadAllText(SavePath);
            if (string.IsNullOrWhiteSpace(json)) return null;

            SaveData data = JsonUtility.FromJson<SaveData>(json);
            if (data == null || !data.hasSave) return null;
            return data;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[NumberMatchSaveManager] Không thể đọc save: {e.Message}");
            return null;
        }
    }

    private void Restore(SaveData data)
    {
        ResolveReferences();
        if (board == null || data == null) return;

        // Đồng bộ best score từ save (giữ giá trị lớn hơn).
        int savedBest = Mathf.Max(0, Mathf.Max(data.bestScore, data.score));
        int prefBest = PlayerPrefs.GetInt("NumberMatch_BestScore", 0);
        int finalBest = Mathf.Max(savedBest, prefBest);
        if (finalBest != prefBest)
        {
            PlayerPrefs.SetInt("NumberMatch_BestScore", finalBest);
            PlayerPrefs.Save();
        }
        Debug.Log($"[NumberMatchSaveManager] Restore best: save.best={data.bestScore}, save.score={data.score}, pref={prefBest}, final={finalBest}");

        int currentCols = Mathf.Max(1, board.columns);
        int currentRows = Mathf.Max(1, board.rows);

        bool sameSize = data.columns == currentCols && data.rows == currentRows;
        bool hasCells = data.cellValues != null && data.cellValues.Length > 0;

        if (sameSize && hasCells)
        {
            board.RestoreCellValues(data.cellValues);
        }
        else
        {
            Debug.LogWarning("[NumberMatchSaveManager] Save board size không khớp config hiện tại, bỏ qua trạng thái board. Tạo board ngẫu nhiên mới.");
            board.FillRandomNumbersInRange();
        }

        if (gameplay != null)
        {
            gameplay.RestoreScore(data.score);
            gameplay.ClearSelectedCell();
            gameplay.RebuildSlotCache();
        }

        if (hintController != null)
        {
            hintController.StopHint();
            hintController.RestoreUsedCount(data.usedHintCount);
        }

        if (plusController != null)
        {
            plusController.RestoreUsedCount(data.usedPlusCount);
        }

        Debug.Log($"[NumberMatchSaveManager] Đã khôi phục save: score={data.score}, hintUsed={data.usedHintCount}, plusUsed={data.usedPlusCount}.");
    }

    public void ClearSave()
    {
        skipNextSave = true;
        suppressSave = true;
        pendingLoad = null;
        try
        {
            if (File.Exists(SavePath))
                File.Delete(SavePath);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[NumberMatchSaveManager] Không thể xóa save: {e.Message}");
        }
    }

    public bool HasSave()
    {
        return File.Exists(SavePath);
    }

    public bool HasSaveData()
    {
        if (pendingLoad != null && pendingLoad.hasSave) return true;
        return HasSave();
    }

    /// <summary>
    /// Continue: tải dữ liệu save và khôi phục trạng thái game.
    /// Gọi sau khi InGameRoot đã được kích hoạt và board đã sẵn sàng.
    /// </summary>
    public bool ContinueGame()
    {
        ResolveReferences();

        suppressSave = false;
        SaveData data = pendingLoad != null && pendingLoad.hasSave ? pendingLoad : LoadFromDisk();
        pendingLoad = null;

        if (data == null || !data.hasSave)
        {
            Debug.LogWarning("[NumberMatchSaveManager] Không có dữ liệu save để Continue.");
            return false;
        }

        PrepareBoardForRestore();
        Restore(data);
        hasRestored = true;
        return true;
    }

    /// <summary>
    /// New Game: tạo màn mới, ghi đè save cũ bằng tiến trình mới.
    /// Gọi sau khi InGameRoot đã được kích hoạt.
    /// </summary>
    public void NewGame()
    {
        ResolveReferences();

        suppressSave = false;
        pendingLoad = null;
        hasRestored = true;

        if (board == null)
        {
            Debug.LogWarning("[NumberMatchSaveManager] Không tìm thấy Board để bắt đầu New Game.");
            return;
        }

        board.fillOnPlayStart = true;
        EnsureBoardGenerated();

        // Tạo số mới cho game mới.
        board.ClearNumbers();
        board.FillRandomNumbersInRange();

        if (gameplay != null)
        {
            gameplay.RestoreScore(0);
            gameplay.ClearSelectedCell();
            gameplay.RebuildSlotCache();
        }

        if (hintController != null)
        {
            hintController.StopHint();
            // New Game: giữ nguyên số hint từ phiên chơi trước theo yêu cầu.
        }

        if (plusController != null)
        {
            plusController.RestoreUsedCount(0);
        }

        Save();
        Debug.Log("[NumberMatchSaveManager] New Game: đã khởi tạo màn chơi mới và ghi đè save.");
    }

    public void PrepareBoardForContinue()
    {
        ResolveReferences();
        if (board == null) return;
        board.fillOnPlayStart = false;
    }

    private void PrepareBoardForRestore()
    {
        if (board == null) return;
        board.fillOnPlayStart = false;
        EnsureBoardGenerated();
    }

    private void EnsureBoardGenerated()
    {
        if (board == null) return;

        int expected = Mathf.Max(1, board.columns) * Mathf.Max(1, board.rows);
        int cellCount = 0;
        for (int i = 0; i < board.transform.childCount; i++)
        {
            Transform child = board.transform.GetChild(i);
            if (child != null && child.name != "__BoardBorder")
                cellCount++;
        }

        if (cellCount != expected)
        {
            board.GenerateBoard();
        }
        else
        {
            board.RecalculateLayout();
        }
    }
}
