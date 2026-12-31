#if UNITY_EDITOR
using BeiJiangTools.Workbench;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// 使用 ProjectSettings 保存每个 Unity 工程独立的导入记录。
// 不依赖静态字段，不受脚本重编译、Domain Reload 或 Unity 重启影响。
[Serializable]
internal sealed class BeiJiangRecentImportedAssetsHistory
{
    [Serializable]
    internal sealed class Entry
    {
        public string folderGuid;
        public string lastKnownPath;
        public long importTimeUtcTicks;

        public string GetCurrentPath()
        {
            if (string.IsNullOrEmpty(folderGuid))
                return string.Empty;

            string path = AssetDatabase.GUIDToAssetPath(folderGuid);
            return !string.IsNullOrEmpty(path) && AssetDatabase.IsValidFolder(path)
                ? path
                : string.Empty;
        }

        public string GetDisplayTime()
        {
            if (importTimeUtcTicks <= 0 || importTimeUtcTicks > DateTime.MaxValue.Ticks)
                return "未知";

            return new DateTime(importTimeUtcTicks, DateTimeKind.Utc)
                .ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
        }
    }

    [Serializable]
    internal sealed class Operation
    {
        public long timeUtcTicks;
        public string message;
        public string targetGuid;

        public string TargetPath => string.IsNullOrEmpty(targetGuid)
            ? string.Empty : AssetDatabase.GUIDToAssetPath(targetGuid);

        public string DisplayTime => timeUtcTicks > 0 && timeUtcTicks <= DateTime.MaxValue.Ticks
            ? new DateTime(timeUtcTicks, DateTimeKind.Utc).ToLocalTime().ToString("MM-dd HH:mm:ss")
            : "未知时间";
    }

    [SerializeField]
    private List<Operation> operations = new List<Operation>();
    private const int MaxOperations = 10;

    internal List<Operation> GetOperations()
    {
        if (operations == null)
            operations = new List<Operation>();
        return operations.Where(op => op != null).OrderByDescending(op => op.timeUtcTicks).ToList();
    }

    internal void AddOperation(string message, string targetPath = null)
    {
        if (operations == null)
            operations = new List<Operation>();

        operations.Add(new Operation
        {
            timeUtcTicks = DateTime.UtcNow.Ticks,
            message = message,
            targetGuid = string.IsNullOrEmpty(targetPath) ? string.Empty : AssetDatabase.AssetPathToGUID(targetPath)
        });
        if (operations.Count > MaxOperations)
            operations.RemoveRange(0, operations.Count - MaxOperations);
        Save();
    }

    internal bool ClearOperations()
    {
        var previous = operations;
        operations = new List<Operation>();
        if (Save())
            return true;
        operations = previous;
        return false;
    }

    internal long GetImportTime(string guid)
    {
        if (records == null || string.IsNullOrEmpty(guid))
            return 0;
        return records.Where(e => e != null && e.folderGuid == guid)
            .Select(e => e.importTimeUtcTicks).DefaultIfEmpty(0L).Max();
    }

    // 同名文件夹合并时原 GUID 会被删除，因此显式将历史及操作定位迁移到目标文件夹。
    internal void RedirectMergedFolder(string sourceGuid, string targetPath, long sourceTime)
    {
        if (string.IsNullOrEmpty(sourceGuid) || !AssetDatabase.IsValidFolder(targetPath))
            return;

        string targetGuid = AssetDatabase.AssetPathToGUID(targetPath);
        if (string.IsNullOrEmpty(targetGuid) || sourceGuid == targetGuid)
            return;

        if (records == null)
            records = new List<Entry>();

        bool changed = false;
        sourceTime = Math.Max(sourceTime, GetImportTime(sourceGuid));
        changed |= records.RemoveAll(e => e != null && e.folderGuid == sourceGuid) > 0;

        if (sourceTime > 0)
        {
            Entry target = records.FirstOrDefault(e => e != null && e.folderGuid == targetGuid);
            if (target == null)
            {
                target = new Entry { folderGuid = targetGuid };
                records.Add(target);
            }
            target.lastKnownPath = targetPath;
            target.importTimeUtcTicks = Math.Max(sourceTime, target.importTimeUtcTicks);
            changed = true;
        }

        if (operations != null)
        {
            foreach (Operation op in operations)
            {
                if (op != null && op.targetGuid == sourceGuid)
                {
                    op.targetGuid = targetGuid;
                    changed = true;
                }
            }
        }

        if (changed)
            Save();
    }

    private static BeiJiangRecentImportedAssetsHistory cached;
    private static string HistoryPath => Path.Combine(
        Path.GetDirectoryName(Application.dataPath),
        "ProjectSettings", "BeiJiangRecentImportedAssets.json");

    internal static BeiJiangRecentImportedAssetsHistory instance
    {
        get
        {
            if (cached == null)
                cached = Load();

            return cached;
        }
    }

    [SerializeField]
    private List<Entry> records = new List<Entry>();

    private static BeiJiangRecentImportedAssetsHistory Load()
    {
        // 主文件损坏时尝试恢复上一版备份。
        foreach (string path in new[] { HistoryPath, HistoryPath + ".bak" })
        {
            if (!File.Exists(path))
                continue;

            try
            {
                var history = JsonUtility.FromJson<BeiJiangRecentImportedAssetsHistory>(
                    File.ReadAllText(path, System.Text.Encoding.UTF8));

                if (history != null && history.records != null)
                    return history;

                Debug.LogWarning("最近导入文件：历史格式无效：" + path);
            }
            catch (Exception e)
            {
                Debug.LogWarning("最近导入文件：读取历史失败：" + e.Message);
            }
        }

        return new BeiJiangRecentImportedAssetsHistory();
    }

    private bool Save()
    {
        string path = HistoryPath;
        string tempPath = path + ".tmp";

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(tempPath, JsonUtility.ToJson(this, true),
                new System.Text.UTF8Encoding(false));

            // 先完整写入临时文件，再替换主文件，降低中途崩溃损坏记录的风险。
            if (File.Exists(path))
                File.Replace(tempPath, path, path + ".bak");
            else
                File.Move(tempPath, path);

            return true;
        }
        catch (Exception e)
        {
            Debug.LogError("最近导入文件：保存历史失败：" + e.Message);
            return false;
        }
    }

    internal List<Entry> GetSortedRecords()
    {
        if (records == null)
            records = new List<Entry>();

        return records.Where(entry => entry != null)
            .OrderByDescending(entry => entry.importTimeUtcTicks).ToList();
    }

    internal void ProcessChanges(IEnumerable<string> importedFolders, string[] deletedAssets)
    {
        if (records == null)
            records = new List<Entry>();

        bool changed = records.RemoveAll(entry => entry == null) > 0;
        var byGuid = new Dictionary<string, Entry>(StringComparer.Ordinal);

        // 通过 GUID 更新移动或改名后的路径，不改变原始导入时间。
        foreach (Entry entry in records)
        {
            if (!string.IsNullOrEmpty(entry.folderGuid))
                byGuid[entry.folderGuid] = entry;

            string currentPath = entry.GetCurrentPath();
            if (!string.IsNullOrEmpty(currentPath) && currentPath != entry.lastKnownPath)
            {
                entry.lastKnownPath = currentPath;
                changed = true;
            }
        }

        // 只在 AssetDatabase 明确报告删除时自动清理。
        // 临时无法解析的 GUID 不直接删除，以免误丢历史记录。
        if (deletedAssets != null && deletedAssets.Length > 0)
        {
            int removed = records.RemoveAll(entry =>
                string.IsNullOrEmpty(entry.GetCurrentPath()) &&
                deletedAssets.Any(deleted =>
                    IsSameOrChildPath(entry.lastKnownPath, deleted)));

            if (removed > 0)
            {
                changed = true;
                byGuid.Clear();
                foreach (Entry entry in records)
                {
                    if (!string.IsNullOrEmpty(entry.folderGuid))
                        byGuid[entry.folderGuid] = entry;
                }
            }
        }

        long now = DateTime.UtcNow.Ticks;

        foreach (string folder in importedFolders)
        {
            if (!AssetDatabase.IsValidFolder(folder))
                continue;

            string guid = AssetDatabase.AssetPathToGUID(folder);
            if (string.IsNullOrEmpty(guid))
                continue;

            if (!byGuid.TryGetValue(guid, out Entry entry))
            {
                entry = new Entry { folderGuid = guid };
                records.Add(entry);
                byGuid.Add(guid, entry);
            }

            entry.lastKnownPath = folder;
            entry.importTimeUtcTicks = now;
            changed = true;
        }

        // 只有数据发生变化才写入磁盘。无记录数量上限。
        if (changed)
            Save();
    }

    private static bool IsSameOrChildPath(string path, string parent)
    {
        if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(parent))
            return false;

        return string.Equals(path, parent, StringComparison.Ordinal)
            || path.StartsWith(parent + "/", StringComparison.Ordinal);
    }

    internal bool ClearAll()
    {
        var previous = records;
        records = new List<Entry>();

        if (!Save())
        {
            records = previous;
            return false;
        }

        // 清空后不再从旧备份恢复已清除的历史。
        try
        {
            string backup = HistoryPath + ".bak";
            if (File.Exists(backup))
                File.Delete(backup);
        }
        catch (Exception e)
        {
            Debug.LogWarning("最近导入文件：删除旧历史备份失败：" + e.Message);
        }

        return true;
    }

    internal int RemoveMissingRecords()
    {
        if (records == null)
            records = new List<Entry>();

        var previous = new List<Entry>(records);
        int removed = records.RemoveAll(entry =>
            entry == null || string.IsNullOrEmpty(entry.GetCurrentPath()));

        if (removed > 0 && !Save())
        {
            records = previous;
            return 0;
        }

        return removed;
    }
}

// 资源分类与导入历史共用一个 EditorWindow。
[System.Serializable]
[BeiJiangTool("assets", "资源管理器", "工程管理", 50, "资源分类、导入历史与操作记录", "北酱工具/资源管理器")]
public class BeiJiangAssetManagerModule : BeiJiangToolModule
{
    public override bool OwnsScroll => true;

    internal const string CategoryRoot = "Assets/#资源整理";
    private static readonly string[] Categories =
    {
        "#0 模型", "#1 衣服", "#2 头发", "#3 配件",
        "#4 特效", "#5 动作&AFK", "#6 玩具&功能", "#7 其他"
    };

    // 分类、创建目录期间不把自己的移动操作当成外部导入。
    internal static bool IsOrganizing { get; private set; }
    internal static event Action HistoryChanged;
    internal static void NotifyHistoryChanged() => HistoryChanged?.Invoke();

    private readonly List<string> draggedGuids = new List<string>();
    private Vector2 historyScroll;
    private Vector2 operationsScroll;
    private int historyTab;
    private string searchText = "";
    private string statusText = "";



    protected override void OnEnable()
    {
        // 延迟到 EditorWindow 初始化后，避免在布局/脚本重载阶段修改资源库。
        HistoryChanged += Repaint;
        EditorApplication.delayCall += InitializeFolders;
    }

    protected override void OnDisable()
    {
        HistoryChanged -= Repaint;
        EditorApplication.delayCall -= InitializeFolders;
    }

    private void InitializeFolders()
    {
        if (!IsAttached)
            return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            EditorApplication.delayCall += InitializeFolders;
            return;
        }
        try
        {
            IsOrganizing = true;
            EnsureCategoryStructure();
        }
        catch (Exception e)
        {
            Debug.LogError("资源管理器：创建分类目录失败：" + e.Message);
        }
        finally
        {
            IsOrganizing = false;
        }
        Repaint();
    }

    protected override void OnSelectionChange() { Repaint(); }
    protected override void OnProjectChange() { Repaint(); }

    public override void DrawGUI()
    {
        GUILayout.Label("Unity 资源分类工具", EditorStyles.boldLabel);
        DrawDropArea();

        List<string> selected = GetCandidateFolders();
        EditorGUILayout.BeginHorizontal();
        GUILayout.Label("快速分类（已选中 " + selected.Count + " 个文件夹）", EditorStyles.boldLabel);
        GUILayout.FlexibleSpace();
        if (draggedGuids.Count > 0 && GUILayout.Button("清除拖拽", GUILayout.Width(78)))
        {
            draggedGuids.Clear();
            selected = GetCandidateFolders();
        }
        EditorGUILayout.EndHorizontal();

        int clickedCategory = -1;
        using (new EditorGUI.DisabledScope(selected.Count == 0 || EditorApplication.isCompiling || EditorApplication.isUpdating))
        {
            for (int i = 0; i < Categories.Length; i += 4)
            {
                EditorGUILayout.BeginHorizontal();
                for (int j = i; j < Math.Min(i + 4, Categories.Length); j++)
                {
                    if (GUILayout.Button(Categories[j], GUILayout.Height(31), GUILayout.ExpandWidth(true)))
                        clickedCategory = j;
                }
                EditorGUILayout.EndHorizontal();
            }
        }

        if (clickedCategory >= 0)
        {
            ClassifyFolders(selected, clickedCategory);
            GUIUtility.ExitGUI();
        }

        DrawQuickActions();
        if (!string.IsNullOrEmpty(statusText))
            EditorGUILayout.HelpBox(statusText, MessageType.Info);

        GUILayout.Space(6);
        DrawSeparator();
        historyTab = GUILayout.Toolbar(historyTab, new[] { "导入历史", "最近操作" }, GUILayout.Height(25));

        if (historyTab == 0)
            DrawImportHistory();
        else
            DrawOperationHistory();
    }

    private void DrawDropArea()
    {
        Rect area = GUILayoutUtility.GetRect(0f, 38f, GUILayout.ExpandWidth(true));
        GUI.Box(area, draggedGuids.Count == 0
            ? "在 Project 选中文件夹，或拖拽文件夹到这里"
            : "已拖入 " + draggedGuids.Count + " 个文件夹（可与 Project 多选一起使用）",
            EditorStyles.helpBox);

        Event evt = Event.current;
        if (!area.Contains(evt.mousePosition) ||
            (evt.type != EventType.DragUpdated && evt.type != EventType.DragPerform))
            return;

        var valid = DragAndDrop.objectReferences
            .Select(AssetDatabase.GetAssetPath)
            .Where(IsClassifiableFolder)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        DragAndDrop.visualMode = valid.Count > 0 ? DragAndDropVisualMode.Move : DragAndDropVisualMode.Rejected;
        if (evt.type == EventType.DragPerform && valid.Count > 0)
        {
            DragAndDrop.AcceptDrag();
            foreach (string path in valid)
            {
                string guid = AssetDatabase.AssetPathToGUID(path);
                if (!string.IsNullOrEmpty(guid) && !draggedGuids.Contains(guid))
                    draggedGuids.Add(guid);
            }
            Repaint();
        }
        evt.Use();
    }

    private void DrawQuickActions()
    {
        GUILayout.Space(5);
        EditorGUILayout.BeginHorizontal();
        bool reveal = GUILayout.Button("打开资源整理文件夹");
        bool refresh = GUILayout.Button("刷新AssetDatabase");
        bool create = GUILayout.Button("创建分类文件夹结构");
        EditorGUILayout.EndHorizontal();

        try
        {
            if (reveal || create)
            {
                IsOrganizing = true;
                EnsureCategoryStructure();
                if (reveal)
                    EditorUtility.RevealInFinder(ToAbsolutePath(CategoryRoot));
                if (create)
                {
                    AssetDatabase.Refresh();
                    BeiJiangRecentImportedAssetsHistory.instance.AddOperation("创建了完整的分类文件夹结构", CategoryRoot);
                    statusText = "分类文件夹结构已创建或确认存在。";
                }
            }
            if (refresh)
            {
                AssetDatabase.Refresh();
                BeiJiangRecentImportedAssetsHistory.instance.AddOperation("刷新了AssetDatabase");
                statusText = "AssetDatabase 已刷新。";
            }
        }
        catch (Exception e)
        {
            Debug.LogError("资源管理器：" + e.Message);
            statusText = "操作失败，请查看 Console。";
        }
        finally
        {
            IsOrganizing = false;
        }
    }

    private void DrawImportHistory()
    {
        var history = BeiJiangRecentImportedAssetsHistory.instance;
        List<BeiJiangRecentImportedAssetsHistory.Entry> records = history.GetSortedRecords();

        EditorGUILayout.BeginHorizontal();
        GUILayout.Label("导入记录：" + records.Count, EditorStyles.miniLabel, GUILayout.Width(102));
        GUILayout.Label("搜索", GUILayout.Width(32));
        searchText = EditorGUILayout.TextField(searchText, GUILayout.ExpandWidth(true));
        if (GUILayout.Button("清除搜索", GUILayout.Width(70)))
            searchText = "";
        EditorGUILayout.EndHorizontal();

        historyScroll = EditorGUILayout.BeginScrollView(historyScroll, GUILayout.ExpandHeight(true));
        bool anyShown = false;
        bool hasMissing = false;
        foreach (var entry in records)
        {
            string currentPath = entry.GetCurrentPath();
            bool exists = !string.IsNullOrEmpty(currentPath);
            hasMissing |= !exists;
            string path = exists ? currentPath : entry.lastKnownPath ?? "";
            if (!string.IsNullOrWhiteSpace(searchText) &&
                path.IndexOf(searchText.Trim(), StringComparison.OrdinalIgnoreCase) < 0)
                continue;

            if (anyShown)
                DrawSeparator();
            anyShown = true;

            GUILayout.Label("导入时间：" + entry.GetDisplayTime(), EditorStyles.miniLabel);
            using (new EditorGUI.DisabledScope(!exists))
            {
                if (GUILayout.Button(new GUIContent(exists ? path : path + "（无法定位）", path), GUILayout.Height(24)))
                {
                    draggedGuids.Clear();
                    PingPath(currentPath);
                }
            }
        }

        if (!anyShown)
            EditorGUILayout.HelpBox(records.Count == 0 ? "暂无记录，请导入新资源。" : "没有匹配的导入记录。", MessageType.Info);
        EditorGUILayout.EndScrollView();

        EditorGUILayout.BeginHorizontal();
        using (new EditorGUI.DisabledScope(!hasMissing || EditorApplication.isUpdating))
        {
            if (GUILayout.Button("移除失效记录", GUILayout.Height(25)) &&
                EditorUtility.DisplayDialog("移除失效记录", "确定删除无法定位的记录？不会删除资源。", "移除", "取消"))
            {
                history.RemoveMissingRecords();
                Repaint();
            }
        }

        using (new EditorGUI.DisabledScope(records.Count == 0))
        {
            if (GUILayout.Button("清除所有导入记录", GUILayout.Height(25)) &&
                EditorUtility.DisplayDialog("清除所有导入记录", "确定清空导入历史？不会删除工程资源或最近操作。", "清空", "取消"))
            {
                if (history.ClearAll())
                    historyScroll = Vector2.zero;
                else
                    EditorUtility.DisplayDialog("保存失败", "清空失败，原记录已保留，请查看 Console。", "确定");
                Repaint();
            }
        }
        EditorGUILayout.EndHorizontal();
    }

    private void DrawOperationHistory()
    {
        var history = BeiJiangRecentImportedAssetsHistory.instance;
        var operations = history.GetOperations();
        GUILayout.Label("最近操作（最多 10 条，重启后保留）", EditorStyles.miniLabel);
        operationsScroll = EditorGUILayout.BeginScrollView(operationsScroll, GUILayout.ExpandHeight(true));

        if (operations.Count == 0)
            EditorGUILayout.HelpBox("暂无操作记录。", MessageType.Info);

        foreach (var op in operations)
        {
            string path = op.TargetPath;
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(path)))
            {
                if (GUILayout.Button("定位", GUILayout.Width(45), GUILayout.Height(25)))
                {
                    draggedGuids.Clear();
                    PingPath(path);
                }
            }
            EditorGUILayout.LabelField(new GUIContent("[" + op.DisplayTime + "] " + op.message, op.message),
                EditorStyles.wordWrappedLabel, GUILayout.ExpandHeight(false));
            EditorGUILayout.EndHorizontal();
            DrawSeparator();
        }
        EditorGUILayout.EndScrollView();

        using (new EditorGUI.DisabledScope(operations.Count == 0))
        {
            if (GUILayout.Button("清除最近操作", GUILayout.Height(25)) &&
                EditorUtility.DisplayDialog("清除最近操作", "确定清空分类操作记录？不会删除导入历史或资源。", "清空", "取消"))
            {
                if (!history.ClearOperations())
                    EditorUtility.DisplayDialog("保存失败", "清空失败，请查看 Console。", "确定");
                Repaint();
            }
        }
    }

    private static void PingPath(string path)
    {
        if (string.IsNullOrEmpty(path))
            return;
        UnityEngine.Object obj = AssetDatabase.LoadMainAssetAtPath(path);
        if (obj == null)
            return;
        EditorUtility.FocusProjectWindow();
        Selection.activeObject = obj;
        EditorGUIUtility.PingObject(obj);
    }

    private static void DrawSeparator()
    {
        Rect rect = EditorGUILayout.GetControlRect(false, 1);
        EditorGUI.DrawRect(rect, new Color(0.5f, 0.5f, 0.5f, 0.35f));
    }

    private List<string> GetCandidateFolders()
    {
        var all = Selection.objects.Select(AssetDatabase.GetAssetPath)
            .Concat(draggedGuids.Select(AssetDatabase.GUIDToAssetPath))
            .Where(IsClassifiableFolder)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(p => p.Length).ThenBy(p => p, StringComparer.OrdinalIgnoreCase);

        var result = new List<string>();
        foreach (string path in all)
        {
            // 同时选中父文件夹与子文件夹时，只移动父文件夹，避免重复处理。
            if (!result.Any(parent => IsSameOrChild(path, parent)))
                result.Add(path);
        }
        return result;
    }

    private static bool IsClassifiableFolder(string path)
    {
        if (string.IsNullOrEmpty(path) ||
            !path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) ||
            !AssetDatabase.IsValidFolder(path) ||
            IsSameOrChild(CategoryRoot, path))
            return false;

        // 不允许移动分类容器本身，但允许重新分类其内部的资源文件夹。
        return !Categories.Any(c => string.Equals(path, CategoryRoot + "/" + c, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsSameOrChild(string path, string parent)
    {
        return string.Equals(path, parent, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(parent + "/", StringComparison.OrdinalIgnoreCase);
    }

    private static string ToAbsolutePath(string assetPath)
    {
        return Path.Combine(Path.GetDirectoryName(Application.dataPath), assetPath);
    }

    private static void EnsureCategoryStructure()
    {
        EnsureFolder(CategoryRoot);
        foreach (string category in Categories)
            EnsureFolder(CategoryRoot + "/" + category);
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        if (string.IsNullOrEmpty(parent))
            throw new IOException("无效目录：" + path);
        if (!AssetDatabase.IsValidFolder(parent))
            EnsureFolder(parent);
        string guid = AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        if (string.IsNullOrEmpty(guid) || !AssetDatabase.IsValidFolder(path))
            throw new IOException("无法创建目录：" + path);
    }

    private void ClassifyFolders(List<string> paths, int categoryIndex)
    {
        int succeeded = 0, skipped = 0, failed = 0;
        var resultPaths = new List<string>();
        var history = BeiJiangRecentImportedAssetsHistory.instance;
        string categoryPath = CategoryRoot + "/" + Categories[categoryIndex];

        try
        {
            IsOrganizing = true;
            EnsureCategoryStructure();
            foreach (string source in paths)
            {
                string name = Path.GetFileName(source);
                string destination = categoryPath + "/" + name;

                // 避免自我合并、把父目录移动到自身内部、处理已不存在的路径。
                if (!IsClassifiableFolder(source) || IsSameOrChild(destination, source) ||
                    IsSameOrChild(source, destination))
                {
                    skipped++;
                    continue;
                }

                try
                {
                    if (AssetDatabase.IsValidFolder(destination))
                    {
                        if (!EditorUtility.DisplayDialog("文件夹已存在",
                            "目标位置已存在同名文件夹：" + name +
                            "\n是否合并内容？同名文件会自动重命名，不会覆盖。",
                            "合并", "跳过"))
                        {
                            skipped++;
                            continue;
                        }

                        if (!MergeFoldersSafely(source, destination, history))
                        {
                            failed++;
                            resultPaths.Add(destination);
                            history.AddOperation("部分合并或合并失败：" + name + "（剩余源文件已保留）", destination);
                            continue;
                        }
                    }
                    else
                    {
                        // 目标被非文件夹资源占用时，不尝试覆盖。
                        if (PathOccupied(destination) || !TryMoveAsset(source, destination))
                        {
                            failed++;
                            Debug.LogError("无法移动文件夹：" + source + " → " + destination);
                            continue;
                        }
                    }

                    succeeded++;
                    resultPaths.Add(destination);
                    history.AddOperation("将 '" + name + "' 分类到 '" + Categories[categoryIndex] + "'", destination);
                }
                catch (Exception e)
                {
                    failed++;
                    Debug.LogError("分类失败：" + source + "\n" + e);
                }
            }
            AssetDatabase.Refresh();
        }
        catch (Exception e)
        {
            failed++;
            Debug.LogError("资源分类失败：" + e);
        }
        finally
        {
            IsOrganizing = false;
            draggedGuids.Clear();
        }

        statusText = "分类完成：成功 " + succeeded + "，跳过 " + skipped + "，失败 " + failed +
            (failed > 0 ? "。请查看 Console，失败的源文件不会主动删除。" : "。");

        if (resultPaths.Count > 0)
        {
            var objects = resultPaths.Distinct().Select(AssetDatabase.LoadMainAssetAtPath)
                .Where(o => o != null).ToArray();
            Selection.objects = objects;
            if (objects.Length > 0)
                EditorGUIUtility.PingObject(objects[0]);
        }
        Repaint();
    }

    private static bool PathOccupied(string path)
    {
        string absolute = ToAbsolutePath(path);
        return File.Exists(absolute) || Directory.Exists(absolute) ||
            File.Exists(absolute + ".meta") || AssetDatabase.LoadMainAssetAtPath(path) != null;
    }

    private static string UniquePath(string path, bool folder)
    {
        if (!PathOccupied(path))
            return path;
        string dir = Path.GetDirectoryName(path).Replace('\\', '/');
        string ext = folder ? "" : Path.GetExtension(path);
        string name = folder ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path);
        int i = 1;
        string candidate;
        do
        {
            candidate = dir + "/" + name + "_" + i++ + ext;
        } while (PathOccupied(candidate));
        return candidate;
    }

    private static bool TryMoveAsset(string source, string destination)
    {
        string error = AssetDatabase.MoveAsset(source, destination);
        if (string.IsNullOrEmpty(error))
            return true;
        Debug.LogError("移动失败：" + source + " → " + destination + "\n" + error);
        return false;
    }

    // 只在子项全部安全移动完毕，且源目录确实为空时删除源目录。
    // 整个子文件夹可直接移动时优先保留其 GUID；同名文件绝不覆盖。
    private static bool MergeFoldersSafely(string source, string target, BeiJiangRecentImportedAssetsHistory history)
    {
        if (!AssetDatabase.IsValidFolder(source) || !AssetDatabase.IsValidFolder(target) ||
            IsSameOrChild(source, target) || IsSameOrChild(target, source))
            return false;

        string absolute = ToAbsolutePath(source);
        // 不递归进入符号链接或联接，避免操作到工程之外。
        if ((File.GetAttributes(absolute) & FileAttributes.ReparsePoint) != 0)
        {
            Debug.LogWarning("跳过链接目录：" + source);
            return false;
        }

        string sourceGuid = AssetDatabase.AssetPathToGUID(source);
        long importTime = history.GetImportTime(sourceGuid);
        bool allMoved = true;

        foreach (string subdir in Directory.GetDirectories(absolute))
        {
            if ((File.GetAttributes(subdir) & FileAttributes.ReparsePoint) != 0)
            {
                Debug.LogWarning("跳过链接目录：" + subdir);
                allMoved = false;
                continue;
            }

            string name = Path.GetFileName(subdir);
            string sourceChild = source + "/" + name;
            string targetChild = target + "/" + name;

            if (!AssetDatabase.IsValidFolder(sourceChild))
            {
                Debug.LogWarning("未被 Unity 识别的目录已保留：" + sourceChild);
                allMoved = false;
                continue;
            }

            if (AssetDatabase.IsValidFolder(targetChild))
            {
                if (!MergeFoldersSafely(sourceChild, targetChild, history))
                    allMoved = false;
            }
            else if (!TryMoveAsset(sourceChild, UniquePath(targetChild, true)))
                allMoved = false;
        }

        foreach (string file in Directory.GetFiles(absolute))
        {
            if (file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                continue;
            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
            {
                Debug.LogWarning("跳过链接文件：" + file);
                allMoved = false;
                continue;
            }

            string name = Path.GetFileName(file);
            string sourceFile = source + "/" + name;
            string targetFile = UniquePath(target + "/" + name, false);
            if (!TryMoveAsset(sourceFile, targetFile))
                allMoved = false;
        }

        // 即使 MoveAsset 没有报错，也检查磁盘是否仍有资源，禁止误删。
        if (!allMoved || Directory.GetDirectories(absolute).Length > 0 ||
            Directory.GetFiles(absolute).Any(f => !f.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)))
        {
            Debug.LogWarning("合并未全部完成，源目录保留：" + source);
            return false;
        }

        if (!AssetDatabase.IsValidFolder(source) ||
            AssetDatabase.AssetPathToGUID(source) != sourceGuid ||
            !AssetDatabase.DeleteAsset(source))
        {
            Debug.LogWarning("无法删除已清空的源目录：" + source);
            return false;
        }

        // 删除事件可能已清理原记录；使用先前捕获的导入时间重新关联到目标。
        history.RedirectMergedFolder(sourceGuid, target, importTime);
        return true;
    }
}

internal sealed class BeiJiangRecentImportedAssetsPostprocessor : AssetPostprocessor
{
    // 保留原工具的资源筛选规则，忽略常见的 Unity 内部生成文件。
    private static readonly HashSet<string> UnityCreatedExtensions =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".mat", ".prefab", ".unity", ".asset", ".cs", ".js", ".boo", ".shader", ".compute",
            ".cginc", ".hlsl", ".anim", ".controller", ".overrideController", ".mask",
            ".physicMaterial", ".physicsMaterial2D", ".guiskin", ".fontsettings", ".preset",
            ".playable", ".signal", ".mixer", ".spriteatlas"
        };

    private static readonly HashSet<string> CommonImportExtensions =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".fbx", ".obj", ".dae", ".3ds", ".blend", ".ma", ".mb", ".max",
            ".png", ".jpg", ".jpeg", ".tga", ".bmp", ".tiff", ".gif", ".psd", ".exr", ".hdr",
            ".wav", ".mp3", ".ogg", ".aiff", ".flac", ".m4a",
            ".mp4", ".mov", ".avi", ".webm", ".ogv",
            ".ttf", ".otf", ".dfont",
            ".txt", ".json", ".xml", ".csv", ".bytes"
        };

    private static void OnPostprocessAllAssets(
        string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        if (imported.Length == 0 && deleted.Length == 0 && moved.Length == 0)
            return;

        var topLevelFolders = new HashSet<string>(StringComparer.Ordinal);
        var movedPaths = new HashSet<string>(moved, StringComparer.Ordinal);

        foreach (string path in imported)
        {
            // 不把同一批次报告的移动目标当作新导入。
            if (BeiJiangAssetManagerModule.IsOrganizing ||
                !path.StartsWith("Assets/", StringComparison.Ordinal) ||
                movedPaths.Any(m => path == m || path.StartsWith(m + "/", StringComparison.Ordinal)))
                continue;

            if (!IsExternalImport(path))
                continue;

            string folder = GetTopLevelFolder(path);
            if (!string.IsNullOrEmpty(folder) && AssetDatabase.IsValidFolder(folder))
                topLevelFolders.Add(folder);
        }

        // 每次有变化就读取或更新持久化历史，而非静态内存列表。
        BeiJiangRecentImportedAssetsHistory.instance.ProcessChanges(topLevelFolders, deleted);

        BeiJiangAssetManagerModule.NotifyHistoryChanged();
    }

    private static bool IsExternalImport(string assetPath)
    {
        if (AssetDatabase.IsValidFolder(assetPath))
            return true;

        string extension = Path.GetExtension(assetPath);
        if (UnityCreatedExtensions.Contains(extension))
            return false;

        // AssetDatabase 不提供原始的外部导入标志。
        // 沿用原有文件时间和扩展名的启发式判断。
        try
        {
            string fullPath = Path.GetFullPath(assetPath);
            if (File.Exists(fullPath))
            {
                var fileInfo = new FileInfo(fullPath);
                double age = (DateTime.UtcNow - fileInfo.CreationTimeUtc).TotalSeconds;

                if (age >= 0 && age < 5)
                    return CommonImportExtensions.Contains(extension);
            }
        }
        catch (IOException)
        {
            // 文件暂时无法访问时，不阻断 Unity 的整个导入流程。
        }
        catch (UnauthorizedAccessException)
        {
        }

        return true;
    }

    private static string GetTopLevelFolder(string assetPath)
    {
        if (!assetPath.StartsWith("Assets/", StringComparison.Ordinal))
            return null;

        // 分类容器本身不是待分类资源；在分类目录内直接导入的包仍按包文件夹记录。
        string root = BeiJiangAssetManagerModule.CategoryRoot;
        if (assetPath == root)
            return null;
        if (assetPath.StartsWith(root + "/", StringComparison.Ordinal))
        {
            string rest = assetPath.Substring(root.Length + 1);
            int categorySeparator = rest.IndexOf('/');
            if (categorySeparator < 0)
                return null;
            string package = rest.Substring(categorySeparator + 1);
            int packageSeparator = package.IndexOf('/');
            string folder = root + "/" + rest.Substring(0, categorySeparator) + "/" +
                (packageSeparator >= 0 ? package.Substring(0, packageSeparator) : package);
            return AssetDatabase.IsValidFolder(folder) ? folder : null;
        }

        int nextSlash = assetPath.IndexOf('/', "Assets/".Length);
        if (nextSlash >= 0)
            return assetPath.Substring(0, nextSlash);

        // 只记录文件夹，不将 Assets 根目录中的单个文件误当作文件夹。
        return AssetDatabase.IsValidFolder(assetPath) ? assetPath : null;
    }
}

public sealed class BeiJiangAssetManager : BeiJiangToolWindow
{
    protected override BeiJiangToolModule CreateModule() => new BeiJiangAssetManagerModule();
    protected override Vector2 MinimumWindowSize => new Vector2(420, 360);
    [MenuItem("北酱工具/资源管理器")]
    public static void ShowWindow()
    {
        GetWindow<BeiJiangAssetManager>("资源管理器");
    }
    internal const string CategoryRoot = BeiJiangAssetManagerModule.CategoryRoot;
    internal static bool IsOrganizing => BeiJiangAssetManagerModule.IsOrganizing;
}
#endif
