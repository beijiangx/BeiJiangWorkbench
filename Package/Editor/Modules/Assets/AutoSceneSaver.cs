#if UNITY_EDITOR
using UnityEditor;
using BeiJiangTools.Workbench;
using UnityEngine;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using System.IO;
using System;
using System.Collections.Generic;
using System.Linq;

// 添加这个属性确保Unity启动时就初始化
[InitializeOnLoad]
[Serializable]
[BeiJiangTool("autosave", "自动保存", "工程管理", 60, "定时备份、播放前备份、场景恢复与回收站", "北酱工具/自动保存")]
public sealed class BeiJiangAutoSaveModule : BeiJiangToolModule
{
    private static bool isEnabled = true;
    private static bool playmodeBackupEnabled = true;
    private static bool onlyBackupWhenChanged = true;
    private static float saveInterval = 300f;
    private static float lastSaveTime;
    private static int maxBackupFiles = 10;
    
    // 存储每个场景的层级变化哈希值
    private static Dictionary<string, string> sceneHierarchyHashes = new Dictionary<string, string>();

    private static string backupFolder => global::BeiJiangTools.Workbench.BJOutputPaths.SceneBackups;
    private static string recycleBinFolder => Path.Combine(backupFolder, "RecycleBin");

    private Vector2 scrollPos;
    private Vector2 recycleScrollPos;

    private List<string> openedSceneNames = new List<string>();

    private static string selectedSceneName = "";

    private enum Tab { Backups, RecycleBin }
    private Tab currentTab = Tab.Backups;

    // 静态构造函数 - 现在会在Unity启动时自动调用
    static BeiJiangAutoSaveModule()
    {
        lastSaveTime = (float)EditorApplication.timeSinceStartup;
        EditorApplication.update -= OnEditorUpdate;
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.update += OnEditorUpdate;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        
        // 添加日志确认初始化
        Debug.Log("[AutoSceneSaver] 自动保存功能已初始化");
    }

    [NonSerialized] private double nextRefresh;
    [NonSerialized] private double visibleUntil;
    [NonSerialized] private string sceneKey;
    protected override void OnEnable()
    {
        RefreshOpenedScenes();
        OnSelectionChanged();
        EditorApplication.update += RefreshVisible;
    }

    protected override void OnDisable()
    {
        EditorApplication.update -= RefreshVisible;
    }

    protected override void OnSelectionChange() => OnSelectionChanged();

    private void RefreshVisible()
    {
        double now = EditorApplication.timeSinceStartup;
        if (now > visibleUntil || now < nextRefresh) return;
        nextRefresh = now + 1;
        Repaint();
    }

    private void CheckScenes()
    {
        string key = string.Join("|", Enumerable.Range(0, SceneManager.sceneCount)
            .Select(i => SceneManager.GetSceneAt(i)).Where(x => x.isLoaded).Select(x => x.path));
        if (key == sceneKey) return;
        sceneKey = key;
        RefreshOpenedScenes();
        OnSelectionChanged();
    }

    private void RefreshOpenedScenes()
    {
        openedSceneNames.Clear();

        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);
            if (scene.isLoaded && !string.IsNullOrEmpty(scene.path))
            {
                string name = Path.GetFileNameWithoutExtension(scene.path);
                openedSceneNames.Add(name);
            }
        }

        if (openedSceneNames.Count == 1)
        {
            selectedSceneName = openedSceneNames[0];
        }
        else if (openedSceneNames.Count > 1)
        {
            if (string.IsNullOrEmpty(selectedSceneName) || !openedSceneNames.Contains(selectedSceneName))
            {
                selectedSceneName = openedSceneNames[0];
            }
        }
        else
        {
            selectedSceneName = "";
        }

        Repaint();
    }

    private void OnSelectionChanged()
    {
        if (openedSceneNames.Count <= 1)
            return;

        var obj = Selection.activeObject as GameObject;
        if (obj != null && obj.scene.IsValid())
        {
            string sceneName = Path.GetFileNameWithoutExtension(obj.scene.path);
            if (openedSceneNames.Contains(sceneName) && sceneName != selectedSceneName)
            {
                selectedSceneName = sceneName;
                Repaint();
            }
        }
    }

    public override void DrawGUI()
    {
        visibleUntil = EditorApplication.timeSinceStartup + 2;
        if (Event.current.type == EventType.Layout) CheckScenes();
        GUILayout.Label("自动场景保存设置", EditorStyles.boldLabel);

        // 添加状态显示
        EditorGUILayout.BeginHorizontal();
        isEnabled = EditorGUILayout.Toggle("启用自动保存", isEnabled);
        if (isEnabled)
        {
            GUILayout.Label("✓ 运行中", EditorStyles.miniLabel);
        }
        else
        {
            GUILayout.Label("✗ 已停止", EditorStyles.miniLabel);
        }
        EditorGUILayout.EndHorizontal();

        playmodeBackupEnabled = EditorGUILayout.Toggle("进入播放模式前备份", playmodeBackupEnabled);
        onlyBackupWhenChanged = EditorGUILayout.Toggle("仅在层级变化时备份", onlyBackupWhenChanged);
        saveInterval = Mathf.Max(1f, EditorGUILayout.DelayedFloatField("保存间隔（秒）", saveInterval));
        maxBackupFiles = Mathf.Max(1, EditorGUILayout.DelayedIntField("每个场景最多保留备份数", maxBackupFiles));

        // 显示下次保存倒计时
        if (isEnabled)
        {
            float timeUntilNextSave = saveInterval - ((float)EditorApplication.timeSinceStartup - lastSaveTime);
            if (timeUntilNextSave > 0)
            {
                EditorGUILayout.LabelField($"下次自动保存: {timeUntilNextSave:F0} 秒", EditorStyles.miniLabel);
            }
            
            // 添加调试信息显示
            EditorGUILayout.Space(5);
            EditorGUILayout.LabelField("调试信息:", EditorStyles.boldLabel);
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded && !string.IsNullOrEmpty(scene.path))
                {
                    string sceneName = Path.GetFileNameWithoutExtension(scene.path);
                    bool isDirty = EditorSceneManager.GetSceneByPath(scene.path).isDirty;
                    bool hierarchyChanged = HasSceneHierarchyChanged(scene);
                    
                    string status = isDirty ? "已修改" : "未修改";
                    string hierarchyStatus = hierarchyChanged ? "层级已变化" : "层级未变化";
                    
                    EditorGUILayout.LabelField($"  {sceneName}: {status}, {hierarchyStatus}", EditorStyles.miniLabel);
                }
            }
        }

        EditorGUILayout.Space();

        if (GUILayout.Button("立即保存并备份所有已加载场景"))
        {
            SaveAllOpenScenesWithBackups(forceBackup: true);
            RefreshOpenedScenes();
        }

        EditorGUILayout.Space();
        currentTab = (Tab)GUILayout.Toolbar((int)currentTab, new string[] { "备份列表", "回收站" });

        GUILayout.Space(10);

        if (currentTab == Tab.Backups)
        {
            if (openedSceneNames.Count == 0)
            {
                GUILayout.Label("当前无已打开场景");
                return;
            }

            if (openedSceneNames.Count > 1)
            {
                int selectedIndex = openedSceneNames.IndexOf(selectedSceneName);
                int newIndex = EditorGUILayout.Popup("选择场景", selectedIndex, openedSceneNames.ToArray());
                if (newIndex >= 0 && newIndex < openedSceneNames.Count && newIndex != selectedIndex)
                {
                    selectedSceneName = openedSceneNames[newIndex];
                }
            }
            else
            {
                GUILayout.Label($"当前打开的唯一场景：{selectedSceneName}");
            }

            GUILayout.Label($"【{selectedSceneName}】的备份列表", EditorStyles.boldLabel);
            ShowLatestBackupTime(selectedSceneName);
            EditorGUILayout.Space(5);
            EditorGUILayout.LabelField("", GUI.skin.horizontalSlider);
            ShowBackupFileList(selectedSceneName);

            if (openedSceneNames.Count > 1 && !string.IsNullOrEmpty(selectedSceneName))
            {
                if (GUILayout.Button($"保存并移除场景 [{selectedSceneName}]"))
                {
                    if (EditorUtility.DisplayDialog("确认操作", $"是否保存并移除场景 [{selectedSceneName}]？", "是", "否"))
                    {
                        SaveAndRemoveScene(selectedSceneName);
                    }
                }
            }

            if (GUILayout.Button("删除所有备份"))
            {
                if (EditorUtility.DisplayDialog("警告", "确定永久删除所有场景的全部备份？此操作不经过回收站。", "是", "否"))
                {
                    DeleteAllBackups();
                }
            }
        }
        else if (currentTab == Tab.RecycleBin)
        {
            GUILayout.Label("回收站文件", EditorStyles.boldLabel);
            ShowRecycleBinList();
            if (GUILayout.Button("清空回收站"))
            {
                if (EditorUtility.DisplayDialog("警告", "是否确定清空回收站？", "是", "否"))
                {
                    DeleteAllRecycleFiles();
                }
            }
        }

        EditorGUILayout.HelpBox("所有场景备份保存在：\n" + backupFolder + "\n回收站文件夹：" + recycleBinFolder, MessageType.Info);
    }

    private void ShowLatestBackupTime(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName)) return;

        if (!Directory.Exists(backupFolder))
            return;

        var backups = Directory.GetFiles(backupFolder, $"{sceneName}_*.unity")
                               .OrderByDescending(f => File.GetLastWriteTime(f))
                               .ToList();

        if (backups.Count > 0)
        {
            DateTime last = File.GetLastWriteTime(backups[0]);
            TimeSpan delta = DateTime.Now - last;

            Texture2D icon = EditorGUIUtility.IconContent("console.infoicon").image as Texture2D;

            GUIStyle textStyle = new GUIStyle(EditorStyles.label);
            textStyle.fontSize = 14;
            textStyle.normal.textColor = Color.cyan;
            textStyle.wordWrap = true;

            EditorGUILayout.BeginHorizontal("HelpBox", GUILayout.Height(28));
            GUILayout.Label(icon, GUILayout.Width(28), GUILayout.Height(28));
            EditorGUILayout.BeginVertical();
            GUILayout.Space(6);
            GUILayout.Label($"最近一次备份时间：{last:yyyy-MM-dd HH:mm:ss}（{FormatTimeSpan(delta)}前）", textStyle);
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndHorizontal();
        }
    }

    private void ShowBackupFileList(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName))
        {
            GUILayout.Label("请先打开场景或选择场景。");
            return;
        }

        if (!Directory.Exists(backupFolder))
        {
            GUILayout.Label("备份文件夹不存在。");
            return;
        }

        string[] backups = Directory.GetFiles(backupFolder, $"{sceneName}_*.unity")
                                    .OrderByDescending(f => File.GetLastWriteTime(f))
                                    .ToArray();

        if (backups.Length == 0)
        {
            GUILayout.Label("暂无备份。");
            return;
        }

        scrollPos = EditorGUILayout.BeginScrollView(scrollPos, GUILayout.Height(300));

        foreach (var path in backups)
        {
            string fileName = Path.GetFileName(path);
            string timestamp = File.GetLastWriteTime(path).ToString("MM-dd HH:mm:ss");

            EditorGUILayout.BeginHorizontal();
            GUILayout.Label($"{fileName}", GUILayout.MaxWidth(400));
            GUILayout.Label($"({timestamp})", EditorStyles.miniLabel);

            if (GUILayout.Button("加载为新场景", GUILayout.Width(120)))
            {
                if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                {
                    EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                    RefreshOpenedScenes();
                }
            }

            if (GUILayout.Button("删除备份", GUILayout.Width(80)))
            {
                if (EditorUtility.DisplayDialog("确认删除", $"确认将备份文件移动到回收站？\n{fileName}", "是", "否"))
                {
                    MoveBackupToRecycleBin(path);
                    RefreshOpenedScenes();
                }
            }

            EditorGUILayout.EndHorizontal();
        }

        EditorGUILayout.EndScrollView();
    }

    private void ShowRecycleBinList()
    {
        if (!Directory.Exists(recycleBinFolder))
        {
            GUILayout.Label("回收站为空。");
            return;
        }

        string[] recycleFiles = Directory.GetFiles(recycleBinFolder, "*.unity")
                                         .OrderByDescending(f => File.GetLastWriteTime(f))
                                         .ToArray();

        if (recycleFiles.Length == 0)
        {
            GUILayout.Label("回收站为空。");
            return;
        }

        recycleScrollPos = EditorGUILayout.BeginScrollView(recycleScrollPos, GUILayout.Height(300));

        foreach (var path in recycleFiles)
        {
            string fileName = Path.GetFileName(path);
            string timestamp = File.GetLastWriteTime(path).ToString("MM-dd HH:mm:ss");

            EditorGUILayout.BeginHorizontal();
            GUILayout.Label($"{fileName}", GUILayout.MaxWidth(400));
            GUILayout.Label($"({timestamp})", EditorStyles.miniLabel);

            if (GUILayout.Button("恢复", GUILayout.Width(80)))
            {
                if (EditorUtility.DisplayDialog("确认恢复", $"确认恢复此文件？\n{fileName}", "是", "否"))
                {
                    RestoreBackupFromRecycleBin(fileName);
                    RefreshOpenedScenes();
                }
            }

            if (GUILayout.Button("彻底删除", GUILayout.Width(80)))
            {
                if (EditorUtility.DisplayDialog("确认删除", $"确认彻底删除此文件？此操作不可撤销。\n{fileName}", "是", "否"))
                {
                    DeleteBackupPermanently(path);
                    RefreshOpenedScenes();
                }
            }

            EditorGUILayout.EndHorizontal();
        }

        EditorGUILayout.EndScrollView();
    }

    private static void OnEditorUpdate()
    {
        if (!isEnabled || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        if (EditorApplication.timeSinceStartup - lastSaveTime > saveInterval)
        {
            lastSaveTime = (float)EditorApplication.timeSinceStartup;
            SaveAllOpenScenesWithBackups(forceBackup: false);
        }
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode && isEnabled && playmodeBackupEnabled)
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded && scene.isDirty && !string.IsNullOrEmpty(scene.path))
                {
                    if (SaveSingleSceneWithBackup(scene, playmodeSuffix: "_Playmode")) UpdateSceneHierarchyHash(scene);
                }
            }
        }
    }

    private static void SaveAllOpenScenesWithBackups(bool forceBackup)
    {
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);
            if (scene.isLoaded && !string.IsNullOrEmpty(scene.path))
            {
                bool isDirty = EditorSceneManager.GetSceneByPath(scene.path).isDirty;
                bool hierarchyChanged = HasSceneHierarchyChanged(scene);
                
                // 修复逻辑：
                // - 如果是强制备份，直接备份
                // - 如果启用了"仅在层级变化时备份"，只有层级变化才备份
                // - 如果关闭了"仅在层级变化时备份"，场景dirty就备份
                bool shouldBackup = forceBackup || 
                                  (onlyBackupWhenChanged ? hierarchyChanged : isDirty);

                if (shouldBackup)
                {
                    if (SaveSingleSceneWithBackup(scene)) UpdateSceneHierarchyHash(scene);
                }
                else if (!onlyBackupWhenChanged && !isDirty)
                {
                    // 如果关闭了"仅在层级变化时备份"但场景不dirty，
                    // 我们仍然需要更新哈希值以便下次比较
                    UpdateSceneHierarchyHash(scene);
                }
            }
        }
    }

    private static bool SaveSingleSceneWithBackup(Scene scene, string playmodeSuffix = "")
    {
        try { return WriteBackup(scene, playmodeSuffix); }
        catch (Exception ex)
        {
            Debug.LogError("[自动保存] 备份失败 " + scene.path + " / " + ex.Message);
            return false;
        }
    }

    private static bool WriteBackup(Scene scene, string playmodeSuffix)
    {
        if (!Directory.Exists(backupFolder))
            Directory.CreateDirectory(backupFolder);

        string sceneName = Path.GetFileNameWithoutExtension(scene.path);
        string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string backupName = $"{sceneName}_{timestamp}{playmodeSuffix}.unity";
        string backupPath = Path.Combine(backupFolder, backupName);

        if (!EditorSceneManager.SaveScene(scene))
        {
            Debug.LogWarning("[自动保存] 场景保存失败，未生成备份 " + scene.path);
            return false;
        }
        for (int n = 1; File.Exists(backupPath); n++)
            backupPath = Path.Combine(backupFolder, $"{sceneName}_{timestamp}_{n}{playmodeSuffix}.unity");
        File.Copy(scene.path, backupPath, false);

        var backups = Directory.GetFiles(backupFolder, $"{sceneName}_*.unity")
                               .OrderByDescending(f => File.GetLastWriteTime(f))
                               .ToList();

        while (backups.Count > maxBackupFiles)
        {
            try
            {
                File.Delete(backups[backups.Count - 1]);
                backups.RemoveAt(backups.Count - 1);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"删除旧备份失败: {e.Message}");
                break;
            }
        }
        return true;
    }

    private static void MoveBackupToRecycleBin(string path)
    {
        if (!Directory.Exists(recycleBinFolder))
            Directory.CreateDirectory(recycleBinFolder);

        string fileName = Path.GetFileName(path);
        string dest = Path.Combine(recycleBinFolder, fileName);

        if (File.Exists(dest))
            File.Delete(dest);

        File.Move(path, dest);
    }

    private static void RestoreBackupFromRecycleBin(string fileName)
    {
        string recyclePath = Path.Combine(recycleBinFolder, fileName);
        string restorePath = Path.Combine(backupFolder, fileName);

        if (File.Exists(restorePath))
            File.Delete(restorePath);

        File.Move(recyclePath, restorePath);
    }

    private static void DeleteBackupPermanently(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private static void DeleteAllBackups()
    {
        if (!Directory.Exists(backupFolder))
            return;

        var files = Directory.GetFiles(backupFolder, "*.unity");
        foreach (var f in files)
        {
            try { File.Delete(f); } catch { }
        }
    }

    private static void DeleteAllRecycleFiles()
    {
        if (!Directory.Exists(recycleBinFolder))
            return;

        var files = Directory.GetFiles(recycleBinFolder, "*.unity");
        foreach (var f in files)
        {
            try { File.Delete(f); } catch { }
        }
    }

    private void SaveAndRemoveScene(string sceneName)
    {
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);
            if (scene.isLoaded && Path.GetFileNameWithoutExtension(scene.path) == sceneName)
            {
                if (!EditorSceneManager.SaveScene(scene)) return; // 保存失败时保留场景
                EditorSceneManager.CloseScene(scene, true);
                RefreshOpenedScenes();
                break;
            }
        }
    }

    private static string FormatTimeSpan(TimeSpan timeSpan)
    {
        if (timeSpan.TotalMinutes < 1)
        {
            return "不到1分钟";
        }

        var parts = new List<string>();

        if (timeSpan.Days >= 365)
        {
            int years = timeSpan.Days / 365;
            parts.Add($"{years}年");
            int remainingDays = timeSpan.Days % 365;
            
            if (remainingDays >= 30)
            {
                int months = remainingDays / 30;
                parts.Add($"{months}个月");
                remainingDays = remainingDays % 30;
            }
            
            if (remainingDays > 0)
            {
                parts.Add($"{remainingDays}天");
            }
        }
        else if (timeSpan.Days >= 30)
        {
            int months = timeSpan.Days / 30;
            parts.Add($"{months}个月");
            int remainingDays = timeSpan.Days % 30;
            
            if (remainingDays > 0)
            {
                parts.Add($"{remainingDays}天");
            }
        }
        else if (timeSpan.Days > 0)
        {
            parts.Add($"{timeSpan.Days}天");
        }

        if (timeSpan.Hours > 0 && parts.Count < 2)
        {
            parts.Add($"{timeSpan.Hours}小时");
        }

        if (timeSpan.Minutes > 0 && parts.Count < 2)
        {
            parts.Add($"{timeSpan.Minutes}分钟");
        }

        return string.Join("", parts);
    }

    private static bool HasSceneHierarchyChanged(Scene scene)
    {
        string scenePath = scene.path;
        string currentHash = GenerateSceneHierarchyHash(scene);
        
        if (!sceneHierarchyHashes.ContainsKey(scenePath))
        {
            // 首次检查，认为已变化
            return true;
        }
        
        return sceneHierarchyHashes[scenePath] != currentHash;
    }

    private static void UpdateSceneHierarchyHash(Scene scene)
    {
        string scenePath = scene.path;
        string currentHash = GenerateSceneHierarchyHash(scene);
        sceneHierarchyHashes[scenePath] = currentHash;
    }

    private static string GenerateSceneHierarchyHash(Scene scene)
    {
        // 获取场景中所有根物体
        GameObject[] rootObjects = scene.GetRootGameObjects();
        var hierarchyData = new System.Text.StringBuilder();
        
        foreach (var rootObj in rootObjects)
        {
            BuildHierarchyString(rootObj.transform, hierarchyData, 0);
        }
        
        // 生成哈希值
        string hierarchyString = hierarchyData.ToString();
        return hierarchyString.GetHashCode().ToString();
    }

    private static void BuildHierarchyString(Transform transform, System.Text.StringBuilder sb, int depth)
    {
        // 添加物体信息：名称、位置、旋转、缩放、激活状态
        sb.AppendLine($"{new string(' ', depth * 2)}{transform.name}|{transform.position}|{transform.rotation}|{transform.localScale}|{transform.gameObject.activeSelf}");
        
        // 递归处理子物体
        for (int i = 0; i < transform.childCount; i++)
        {
            BuildHierarchyString(transform.GetChild(i), sb, depth + 1);
        }
    }
}

public sealed class AutoSceneSaver : BeiJiangToolWindow
{
    protected override BeiJiangToolModule CreateModule() => new BeiJiangAutoSaveModule();
    protected override Vector2 MinimumWindowSize => new Vector2(480, 480);
    [MenuItem("北酱工具/自动保存")]
    public static void ShowWindow() => GetWindow<AutoSceneSaver>("自动保存");
}
#endif