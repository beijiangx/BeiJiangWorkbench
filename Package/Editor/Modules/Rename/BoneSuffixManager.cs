#if UNITY_EDITOR
using BeiJiangTools.Workbench;
using UnityEngine;
using UnityEditor;
using System.Collections.Generic;
using System.Linq;

[System.Serializable]
[BeiJiangTool("suffix", "骨骼后缀管理器", "Avatar 与骨骼", 35, "添加或清除骨骼前后缀、预览及撤销", "北酱工具/骨骼后缀管理器")]
public class BoneSuffixModule : BeiJiangToolModule
{
    public override bool SupportsAvatarTarget => true;
    public override GameObject CurrentAvatarTarget => targetObject;
    public override void SetAvatarTarget(GameObject value)
    {
        if (targetObject == value) return;
        targetObject = value;
        UpdatePreview();
        Repaint();
    }



    private GameObject targetObject;
    private string suffix = "_L";
    private string prefix = "Bone_";
    private string previousSuffix = "";
    private bool includeChildren = true;
    private bool onlyTransforms = false;
    private bool showPreview = true;
    private bool caseSensitive = false;
    
    // 预览相关
    private List<Transform> previewTransforms = new List<Transform>();
    private Vector2 scrollPosition;
    
    // 历史记录
    private List<string> suffixHistory = new List<string> { "_L", "_R", "_Top", "_Bottom", "_Front", "_Back" };
    private List<string> prefixHistory = new List<string> { "Bone_", "Joint_", "Ctrl_", "IK_", "FK_", "Root_" };
    private List<RenameOperation> undoHistory = new List<RenameOperation>();
    
    private struct RenameOperation
    {
        public Transform transform;
        public string oldName;
        public string newName;
        public System.DateTime timestamp;
    }

    public override void DrawGUI()
    {
        EditorGUILayout.Space(10);
        
        // 标题
        EditorGUILayout.LabelField("骨骼后缀管理器", EditorStyles.boldLabel);
        EditorGUILayout.Space(5);
        
        // 目标对象
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("目标对象:", GUILayout.Width(80));
        GameObject newTarget = (GameObject)EditorGUILayout.ObjectField(targetObject, typeof(GameObject), true);
        if (newTarget != targetObject)
        {
            targetObject = newTarget;
            UpdatePreview();
        }
        EditorGUILayout.EndHorizontal();
        
        EditorGUILayout.Space(5);
        
        // 后缀设置
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("后缀:", GUILayout.Width(80));
        string newSuffix = EditorGUILayout.TextField(suffix);
        if (newSuffix != suffix)
        {
            suffix = newSuffix;
            UpdatePreview();
        }
        
        // 快速选择按钮
        if (GUILayout.Button("▼", GUILayout.Width(20)))
        {
            ShowSuffixMenu();
        }
        EditorGUILayout.EndHorizontal();
        
        // 前缀设置
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("前缀:", GUILayout.Width(80));
        string newPrefix = EditorGUILayout.TextField(prefix);
        if (newPrefix != prefix)
        {
            prefix = newPrefix;
            UpdatePreview();
        }
        
        // 快速选择按钮
        if (GUILayout.Button("▼", GUILayout.Width(20)))
        {
            ShowPrefixMenu();
        }
        EditorGUILayout.EndHorizontal();
        
        EditorGUILayout.Space(5);
        
        // 选项设置
        EditorGUILayout.LabelField("选项设置:", EditorStyles.boldLabel);
        
        bool newIncludeChildren = EditorGUILayout.Toggle("包含子对象", includeChildren);
        if (newIncludeChildren != includeChildren)
        {
            includeChildren = newIncludeChildren;
            UpdatePreview();
        }
        
        bool newOnlyTransforms = EditorGUILayout.Toggle("仅Transform组件", onlyTransforms);
        if (newOnlyTransforms != onlyTransforms)
        {
            onlyTransforms = newOnlyTransforms;
            UpdatePreview();
        }
        
        showPreview = EditorGUILayout.Toggle("显示预览", showPreview);
        caseSensitive = EditorGUILayout.Toggle("大小写敏感", caseSensitive);
        
        EditorGUILayout.Space(10);
        
        // 操作按钮
        EditorGUILayout.LabelField("操作:", EditorStyles.boldLabel);
        
        EditorGUILayout.BeginHorizontal();
        
        GUI.enabled = targetObject != null && !string.IsNullOrEmpty(suffix);
        if (GUILayout.Button("添加后缀", GUILayout.Height(30)))
        {
            AddSuffix();
        }
        
        GUI.enabled = targetObject != null && !string.IsNullOrEmpty(prefix);
        if (GUILayout.Button("添加前缀", GUILayout.Height(30)))
        {
            AddPrefix();
        }
        
        GUI.enabled = targetObject != null;
        if (GUILayout.Button("清除后缀", GUILayout.Height(30)))
        {
            ShowRemoveSuffixDialog();
        }
        
        EditorGUILayout.EndHorizontal();
        
        EditorGUILayout.BeginHorizontal();
        
        GUI.enabled = targetObject != null;
        if (GUILayout.Button("清除前缀", GUILayout.Height(30)))
        {
            ShowRemovePrefixDialog();
        }
        
        GUI.enabled = undoHistory.Count > 0;
        if (GUILayout.Button("撤销", GUILayout.Height(30)))
        {
            UndoLastOperation();
        }
        
        GUI.enabled = targetObject != null && (!string.IsNullOrEmpty(prefix) || !string.IsNullOrEmpty(suffix));
        if (GUILayout.Button("添加前后缀", GUILayout.Height(30)))
        {
            AddPrefixAndSuffix();
        }
        
        GUI.enabled = true;
        EditorGUILayout.EndHorizontal();
        
        // 批量操作
        EditorGUILayout.Space(5);
        EditorGUILayout.BeginHorizontal();
        
        if (GUILayout.Button("替换后缀"))
        {
            ShowReplaceSuffixDialog();
        }
        
        if (GUILayout.Button("批量重命名"))
        {
            ShowBatchRenameDialog();
        }
        
        EditorGUILayout.EndHorizontal();
        
        // 预览
        if (showPreview && targetObject != null)
        {
            ShowPreview();
        }
        
        // 历史记录
        ShowHistory();
    }
    
    private void ShowSuffixMenu()
    {
        GenericMenu menu = new GenericMenu();
        foreach (string historySuffix in suffixHistory)
        {
            menu.AddItem(new GUIContent(historySuffix), suffix == historySuffix, () => {
                suffix = historySuffix;
                UpdatePreview();
            });
        }
        menu.AddSeparator("");
        menu.AddItem(new GUIContent("清除历史"), false, () => suffixHistory.Clear());
        menu.ShowAsContext();
    }
    
    private void ShowPrefixMenu()
    {
        GenericMenu menu = new GenericMenu();
        foreach (string historyPrefix in prefixHistory)
        {
            menu.AddItem(new GUIContent(historyPrefix), prefix == historyPrefix, () => {
                prefix = historyPrefix;
                UpdatePreview();
            });
        }
        menu.AddSeparator("");
        menu.AddItem(new GUIContent("清除历史"), false, () => prefixHistory.Clear());
        menu.ShowAsContext();
    }
    
    private void UpdatePreview()
    {
        previewTransforms.Clear();
        
        if (targetObject == null) return;
        
        if (includeChildren)
        {
            Transform[] allTransforms = targetObject.GetComponentsInChildren<Transform>();
            previewTransforms.AddRange(allTransforms);
        }
        else
        {
            previewTransforms.Add(targetObject.transform);
        }
        
        if (onlyTransforms)
        {
            previewTransforms = previewTransforms.Where(t => t.GetComponents<Component>().Length == 1).ToList();
        }
    }
    
    private void ShowPreview()
    {
        EditorGUILayout.Space(10);
        EditorGUILayout.LabelField("预览 (" + previewTransforms.Count + " 个对象):", EditorStyles.boldLabel);
        
        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition, GUILayout.Height(150));
        
        foreach (Transform t in previewTransforms)
        {
            EditorGUILayout.BeginHorizontal();
            
            // 显示层级
            string indent = new string(' ', GetDepth(t, targetObject.transform) * 2);
            EditorGUILayout.LabelField(indent + t.name, GUILayout.Width(150));
            
            // 显示预览结果
            string previewName = t.name;
            if (!string.IsNullOrEmpty(prefix) && !string.IsNullOrEmpty(suffix))
            {
                previewName = prefix + t.name + suffix;
            }
            else if (!string.IsNullOrEmpty(prefix))
            {
                previewName = prefix + t.name;
            }
            else if (!string.IsNullOrEmpty(suffix))
            {
                previewName = t.name + suffix;
            }
            
            EditorGUILayout.LabelField("→", GUILayout.Width(20));
            EditorGUILayout.LabelField(previewName);
            
            EditorGUILayout.EndHorizontal();
        }
        
        EditorGUILayout.EndScrollView();
    }
    
    private int GetDepth(Transform target, Transform root)
    {
        int depth = 0;
        Transform current = target;
        while (current != root && current.parent != null)
        {
            depth++;
            current = current.parent;
        }
        return depth;
    }
    
    private void AddSuffix()
    {
        if (targetObject == null || string.IsNullOrEmpty(suffix)) return;
        
        List<RenameOperation> operations = new List<RenameOperation>();
        
        foreach (Transform t in previewTransforms)
        {
            string oldName = t.name;
            string newName = oldName + suffix;
            
            operations.Add(new RenameOperation
            {
                transform = t,
                oldName = oldName,
                newName = newName,
                timestamp = System.DateTime.Now
            });
            
            t.name = newName;
        }
        
        undoHistory.AddRange(operations);
        
        // 添加到历史记录
        if (!suffixHistory.Contains(suffix))
        {
            suffixHistory.Insert(0, suffix);
            if (suffixHistory.Count > 10) suffixHistory.RemoveAt(10);
        }
        
        EditorUtility.SetDirty(targetObject);
        UpdatePreview();
        
        Debug.Log($"已为 {operations.Count} 个对象添加后缀 '{suffix}'");
    }
    
    private void AddPrefix()
    {
        if (targetObject == null || string.IsNullOrEmpty(prefix)) return;
        
        List<RenameOperation> operations = new List<RenameOperation>();
        
        foreach (Transform t in previewTransforms)
        {
            string oldName = t.name;
            string newName = prefix + oldName;
            
            operations.Add(new RenameOperation
            {
                transform = t,
                oldName = oldName,
                newName = newName,
                timestamp = System.DateTime.Now
            });
            
            t.name = newName;
        }
        
        undoHistory.AddRange(operations);
        
        // 添加到历史记录
        if (!prefixHistory.Contains(prefix))
        {
            prefixHistory.Insert(0, prefix);
            if (prefixHistory.Count > 10) prefixHistory.RemoveAt(10);
        }
        
        EditorUtility.SetDirty(targetObject);
        UpdatePreview();
        
        Debug.Log($"已为 {operations.Count} 个对象添加前缀 '{prefix}'");
    }
    
    private void AddPrefixAndSuffix()
    {
        if (targetObject == null) return;
        
        List<RenameOperation> operations = new List<RenameOperation>();
        
        foreach (Transform t in previewTransforms)
        {
            string oldName = t.name;
            string newName = oldName;
            
            if (!string.IsNullOrEmpty(prefix))
                newName = prefix + newName;
            if (!string.IsNullOrEmpty(suffix))
                newName = newName + suffix;
            
            if (oldName != newName)
            {
                operations.Add(new RenameOperation
                {
                    transform = t,
                    oldName = oldName,
                    newName = newName,
                    timestamp = System.DateTime.Now
                });
                
                t.name = newName;
            }
        }
        
        undoHistory.AddRange(operations);
        
        // 添加到历史记录
        if (!string.IsNullOrEmpty(prefix) && !prefixHistory.Contains(prefix))
        {
            prefixHistory.Insert(0, prefix);
            if (prefixHistory.Count > 10) prefixHistory.RemoveAt(10);
        }
        if (!string.IsNullOrEmpty(suffix) && !suffixHistory.Contains(suffix))
        {
            suffixHistory.Insert(0, suffix);
            if (suffixHistory.Count > 10) suffixHistory.RemoveAt(10);
        }
        
        EditorUtility.SetDirty(targetObject);
        UpdatePreview();
        
        Debug.Log($"已为 {operations.Count} 个对象添加前缀 '{prefix}' 和后缀 '{suffix}'");
    }
    
    private void ShowRemoveSuffixDialog()
    {
        string suffixToRemove = EditorUtility.DisplayDialog("清除后缀", 
            "选择要清除的后缀类型:", 
            "指定后缀", "所有后缀") ? suffix : "";
            
        RemoveSuffix(suffixToRemove);
    }
    
    private void ShowRemovePrefixDialog()
    {
        string prefixToRemove = EditorUtility.DisplayDialog("清除前缀", 
            "选择要清除的前缀类型:", 
            "指定前缀", "所有前缀") ? prefix : "";
            
        RemovePrefix(prefixToRemove);
    }
    
    private void RemoveSuffix(string suffixToRemove = "")
    {
        if (targetObject == null) return;
        
        List<RenameOperation> operations = new List<RenameOperation>();
        
        foreach (Transform t in previewTransforms)
        {
            string oldName = t.name;
            string newName = oldName;
            
            if (string.IsNullOrEmpty(suffixToRemove))
            {
                // 清除所有已知后缀
                foreach (string knownSuffix in suffixHistory)
                {
                    if (newName.EndsWith(knownSuffix))
                    {
                        newName = newName.Substring(0, newName.Length - knownSuffix.Length);
                        break;
                    }
                }
            }
            else
            {
                // 清除指定后缀
                if (newName.EndsWith(suffixToRemove))
                {
                    newName = newName.Substring(0, newName.Length - suffixToRemove.Length);
                }
            }
            
            if (oldName != newName)
            {
                operations.Add(new RenameOperation
                {
                    transform = t,
                    oldName = oldName,
                    newName = newName,
                    timestamp = System.DateTime.Now
                });
                
                t.name = newName;
            }
        }
        
        undoHistory.AddRange(operations);
        EditorUtility.SetDirty(targetObject);
        UpdatePreview();
        
        Debug.Log($"已清除 {operations.Count} 个对象的后缀");
    }
    
    private void RemovePrefix(string prefixToRemove = "")
    {
        if (targetObject == null) return;
        
        List<RenameOperation> operations = new List<RenameOperation>();
        
        foreach (Transform t in previewTransforms)
        {
            string oldName = t.name;
            string newName = oldName;
            
            if (string.IsNullOrEmpty(prefixToRemove))
            {
                // 清除所有已知前缀
                foreach (string knownPrefix in prefixHistory)
                {
                    if (newName.StartsWith(knownPrefix))
                    {
                        newName = newName.Substring(knownPrefix.Length);
                        break;
                    }
                }
            }
            else
            {
                // 清除指定前缀
                if (newName.StartsWith(prefixToRemove))
                {
                    newName = newName.Substring(prefixToRemove.Length);
                }
            }
            
            if (oldName != newName)
            {
                operations.Add(new RenameOperation
                {
                    transform = t,
                    oldName = oldName,
                    newName = newName,
                    timestamp = System.DateTime.Now
                });
                
                t.name = newName;
            }
        }
        
        undoHistory.AddRange(operations);
        EditorUtility.SetDirty(targetObject);
        UpdatePreview();
        
        Debug.Log($"已清除 {operations.Count} 个对象的前缀");
    }
    
    private void ShowReplaceSuffixDialog()
    {
        // 这里可以创建一个更复杂的对话框
        // 为了简化，直接使用输入对话框
        previousSuffix = EditorUtility.DisplayDialog("替换后缀", 
            "是否要替换现有后缀?", "是", "否") ? suffix : "";
    }
    
    private void ShowBatchRenameDialog()
    {
        // 批量重命名功能 - 可以后续扩展
        EditorUtility.DisplayDialog("批量重命名", "此功能正在开发中...", "确定");
    }
    
    private void UndoLastOperation()
    {
        if (undoHistory.Count == 0) return;
        
        // 获取最后一次操作的时间戳
        System.DateTime lastTimestamp = undoHistory.Last().timestamp;
        
        // 撤销同一时间戳的所有操作
        var operationsToUndo = undoHistory.Where(op => op.timestamp == lastTimestamp).ToList();
        
        foreach (var operation in operationsToUndo)
        {
            if (operation.transform != null)
            {
                operation.transform.name = operation.oldName;
            }
        }
        
        undoHistory.RemoveAll(op => op.timestamp == lastTimestamp);
        
        if (targetObject != null)
        {
            EditorUtility.SetDirty(targetObject);
        }
        
        UpdatePreview();
        Debug.Log($"已撤销 {operationsToUndo.Count} 个重命名操作");
    }
    
    private void ShowHistory()
    {
        if (undoHistory.Count > 0)
        {
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("操作历史:", EditorStyles.boldLabel);
            
            var groupedOperations = undoHistory.GroupBy(op => op.timestamp).Take(3);
            
            foreach (var group in groupedOperations)
            {
                EditorGUILayout.LabelField($"{group.Key:HH:mm:ss} - {group.Count()} 个操作", EditorStyles.miniLabel);
            }
            
            if (GUILayout.Button("清除历史"))
            {
                undoHistory.Clear();
            }
        }
    }
}

public sealed class BoneSuffixManager : BeiJiangToolWindow
{
    protected override BeiJiangToolModule CreateModule() => new BoneSuffixModule();
    protected override Vector2 MinimumWindowSize => new Vector2(440, 420);
    [MenuItem("北酱工具/骨骼后缀管理器")]
    public static void ShowWindow()
    {
        GetWindow<BoneSuffixManager>("骨骼后缀管理器");
    }
}
#endif