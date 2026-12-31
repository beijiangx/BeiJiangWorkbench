#if UNITY_EDITOR
using BeiJiangTools.Workbench;
using UnityEngine;
using UnityEditor;
using System.Collections.Generic;

[System.Serializable]
[BeiJiangTool("rename", "批量重命名工具", "Avatar 与骨骼", 40, "按层级选择批量重命名，可包含子物体", "北酱工具/批量重命名工具")]
public class BatchRenameModule : BeiJiangToolModule
{
    private string namePrefix = "GameObject_";
    private int startNumber = 0;
    private bool includeChildren = false;
    private List<GameObject> selectedObjects = new List<GameObject>();
    private Vector2 scrollPosition;



    protected override void OnEnable()
    {
        RefreshSelectedObjects();
    }

    protected override void OnSelectionChange()
    {
        RefreshSelectedObjects();
        Repaint();
    }

    private void RefreshSelectedObjects()
    {
        selectedObjects.Clear();
        GameObject[] selected = Selection.gameObjects;
        
        foreach (GameObject obj in selected)
        {
            if (obj != null)
            {
                selectedObjects.Add(obj);
                
                // 如果包含子物体，添加所有子物体
                if (includeChildren)
                {
                    Transform[] children = obj.GetComponentsInChildren<Transform>();
                    foreach (Transform child in children)
                    {
                        if (child != obj.transform && !selectedObjects.Contains(child.gameObject))
                        {
                            selectedObjects.Add(child.gameObject);
                        }
                    }
                }
            }
        }
    }

    public override void DrawGUI()
    {
        GUILayout.Label("批量重命名工具", EditorStyles.boldLabel);
        
        EditorGUILayout.Space();
        
        // 设置区域
        GUILayout.Label("设置", EditorStyles.boldLabel);
        namePrefix = EditorGUILayout.TextField("名称前缀:", namePrefix);
        startNumber = EditorGUILayout.IntField("起始编号:", startNumber);
        
        bool newIncludeChildren = EditorGUILayout.Toggle("包含子物体:", includeChildren);
        if (newIncludeChildren != includeChildren)
        {
            includeChildren = newIncludeChildren;
            RefreshSelectedObjects();
        }
        
        EditorGUILayout.Space();
        
        // 预览区域
        GUILayout.Label($"选中的物体 ({selectedObjects.Count}个):", EditorStyles.boldLabel);
        
        if (selectedObjects.Count == 0)
        {
            EditorGUILayout.HelpBox("请在Hierarchy中选择要重命名的GameObject", MessageType.Info);
        }
        else
        {
            // 显示预览
            scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition, GUILayout.Height(150));
            
            for (int i = 0; i < selectedObjects.Count; i++)
            {
                if (selectedObjects[i] != null)
                {
                    string newName = namePrefix + (startNumber + i).ToString();
                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.LabelField(selectedObjects[i].name, GUILayout.Width(150));
                    EditorGUILayout.LabelField("→", GUILayout.Width(20));
                    EditorGUILayout.LabelField(newName, EditorStyles.boldLabel);
                    EditorGUILayout.EndHorizontal();
                }
            }
            
            EditorGUILayout.EndScrollView();
            
            EditorGUILayout.Space();
            
            // 操作按钮
            EditorGUILayout.BeginHorizontal();
            
            if (GUILayout.Button("执行重命名", GUILayout.Height(30)))
            {
                RenameObjects();
            }
            
            if (GUILayout.Button("重置设置", GUILayout.Height(30)))
            {
                ResetSettings();
            }
            
            EditorGUILayout.EndHorizontal();
            
            EditorGUILayout.Space();
            
            // 提示信息
            EditorGUILayout.HelpBox("提示：此操作支持Undo(Ctrl+Z)撤销", MessageType.Info);
        }
    }

    private void RenameObjects()
    {
        if (selectedObjects.Count == 0)
        {
            EditorUtility.DisplayDialog("提示", "没有选中的对象需要重命名", "确定");
            return;
        }

        // 记录Undo操作
        Undo.RecordObjects(selectedObjects.ToArray(), "批量重命名GameObject");
        
        for (int i = 0; i < selectedObjects.Count; i++)
        {
            if (selectedObjects[i] != null)
            {
                string newName = namePrefix + (startNumber + i).ToString();
                selectedObjects[i].name = newName;
            }
        }
        
        EditorUtility.DisplayDialog("完成", $"成功重命名了 {selectedObjects.Count} 个对象", "确定");
        
        // 标记场景为已修改
        EditorUtility.SetDirty(Selection.activeGameObject);
    }

    private void ResetSettings()
    {
        namePrefix = "GameObject_";
        startNumber = 0;
        includeChildren = false;
        RefreshSelectedObjects();
    }
}

// 扩展功能：右键菜单快捷方式
public class BatchRenameContextMenu
{
    [MenuItem("GameObject/北酱工具/批量重命名", false, 0)]
    private static void BatchRenameFromContext()
    {
        BatchRenameWindow.ShowWindow();
    }
}

public sealed class BatchRenameWindow : BeiJiangToolWindow
{
    protected override BeiJiangToolModule CreateModule() => new BatchRenameModule();
    protected override Vector2 MinimumWindowSize => new Vector2(400, 300);
    [MenuItem("北酱工具/批量重命名工具")]
    public static void ShowWindow()
    {
        GetWindow<BatchRenameWindow>("批量重命名工具");
    }
}

#endif
