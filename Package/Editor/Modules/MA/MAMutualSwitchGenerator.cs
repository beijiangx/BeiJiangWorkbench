#if UNITY_EDITOR

using BeiJiangTools.Workbench;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;

using nadena.dev.modular_avatar.core;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

[System.Serializable]
[BeiJiangTool("ma.switch", "MA 互斥开关生成器", "材质与功能", 30, "根据层级选中对象生成 MA 互斥开关", "北酱工具/MA互斥开关生成器")]
public partial class MAMutualSwitchModule : BeiJiangToolModule
{
    // =========================
    // 预设类型
    // =========================

    private enum NamePreset
    {
        衣服,
        发型,
        饰品,
        特效,
        自定义
    }

    private NamePreset namePreset = NamePreset.衣服;
    private string customName = "尾巴";

    // =========================
    // 生成设置
    // =========================

    private int objectCount = 5;

    private string rootName = "衣服MA";
    private string targetPrefix = "cloth";
    private string menuGroupName = "衣服菜单";
    private string menuPrefix = "衣服";
    private string parameterName = "衣服BJ";

    private bool isSaved = true;
    private bool isSynced = true;

    // =========================
    // Unity 菜单入口
    // =========================



    // =========================
    // 窗口 UI
    // =========================

    public override void DrawGUI()
    {
        EditorGUILayout.Space(8);

        EditorGUILayout.LabelField(
            "MA 互斥开关生成器",
            EditorStyles.boldLabel
        );

        EditorGUILayout.HelpBox(
            "选择 Avatar 内的一个物体作为生成位置，" +
            "工具会在该物体下面创建互斥开关结构。",
            MessageType.Info
        );

        EditorGUILayout.Space(8);

        // 预设区域
        EditorGUILayout.LabelField("名称预设", EditorStyles.boldLabel);

        EditorGUI.BeginChangeCheck();

        namePreset = (NamePreset)EditorGUILayout.EnumPopup(
            "预设类型",
            namePreset
        );

        if (EditorGUI.EndChangeCheck())
        {
            ApplyNamePreset();
        }

        if (namePreset == NamePreset.自定义)
        {
            EditorGUI.BeginChangeCheck();

            customName = EditorGUILayout.TextField(
                "自定义名称",
                customName
            );

            if (EditorGUI.EndChangeCheck())
            {
                ApplyNamePreset();
            }
        }

        EditorGUILayout.Space(5);

        // 数量
        objectCount = EditorGUILayout.IntField(
            "生成数量",
            objectCount
        );

        objectCount = Mathf.Max(1, objectCount);

        EditorGUILayout.Space(8);

        // 命名设置
        EditorGUILayout.LabelField("命名设置", EditorStyles.boldLabel);

        rootName = EditorGUILayout.TextField(
            "总父级名称",
            rootName
        );

        targetPrefix = EditorGUILayout.TextField(
            "目标对象前缀",
            targetPrefix
        );

        menuGroupName = EditorGUILayout.TextField(
            "菜单父级名称",
            menuGroupName
        );

        menuPrefix = EditorGUILayout.TextField(
            "菜单项前缀",
            menuPrefix
        );

        parameterName = EditorGUILayout.TextField(
            "参数名称",
            parameterName
        );

        EditorGUILayout.Space(8);

        // 参数设置
        EditorGUILayout.LabelField("参数设置", EditorStyles.boldLabel);

        isSaved = EditorGUILayout.Toggle(
            "保存参数",
            isSaved
        );

        isSynced = EditorGUILayout.Toggle(
            "同步参数",
            isSynced
        );

        EditorGUILayout.Space(12);

        // 生成按钮
        GUI.backgroundColor = new Color(0.65f, 0.85f, 1f);

        if (GUILayout.Button("生成 MA 互斥开关", GUILayout.Height(35)))
        {
            Generate();
        }

        GUI.backgroundColor = Color.white;
        DrawIconTools();
    }

    // =========================
    // 应用名称预设
    // =========================

    private void ApplyNamePreset()
    {
        string name;

        if (namePreset == NamePreset.自定义)
        {
            name = customName.Trim();
        }
        else
        {
            name = namePreset.ToString();
        }

        if (string.IsNullOrEmpty(name))
            return;

        rootName = name + "MA";

        // 保留衣服预设原本的 cloth 命名方式
        // 其他预设和自定义名称使用对应中文前缀
        targetPrefix = name == "衣服" ? "cloth" : name;

        menuGroupName = name + "菜单";
        menuPrefix = name;
        parameterName = name + "BJ";
    }

    // =========================
    // 生成结构
    // =========================

    private void Generate()
    {
        Transform selectedParent = Selection.activeTransform;

        if (selectedParent == null)
        {
            EditorUtility.DisplayDialog(
                "生成失败",
                "请先在 Hierarchy 中选择一个 Avatar 内的物体，作为生成位置。",
                "确定"
            );

            return;
        }

        // 检查是否位于 Avatar 内
        VRCAvatarDescriptor avatar =
            selectedParent.GetComponentInParent<VRCAvatarDescriptor>();

        if (avatar == null)
        {
            EditorUtility.DisplayDialog(
                "生成失败",
                "当前选择的物体不属于 VRChat Avatar。",
                "确定"
            );

            return;
        }

        if (objectCount < 1)
        {
            EditorUtility.DisplayDialog(
                "生成失败",
                "生成数量至少为 1。",
                "确定"
            );

            return;
        }

        if (string.IsNullOrWhiteSpace(parameterName))
        {
            EditorUtility.DisplayDialog(
                "生成失败",
                "参数名称不能为空。",
                "确定"
            );

            return;
        }

        Undo.IncrementCurrentGroup();

        int undoGroup = Undo.GetCurrentGroup();

        Undo.SetCurrentGroupName("生成 MA 互斥开关");

        // =========================
        // 创建总父级
        // =========================

        GameObject root = new GameObject(rootName);

        Undo.RegisterCreatedObjectUndo(root, "创建总父级");

        root.transform.SetParent(selectedParent, false);

        // =========================
        // 创建目标空物体
        // =========================

        List<GameObject> targets = new List<GameObject>();

        for (int i = 0; i < objectCount; i++)
        {
            GameObject target = new GameObject(
                targetPrefix + i
            );

            Undo.RegisterCreatedObjectUndo(
                target,
                "创建目标对象"
            );

            target.transform.SetParent(root.transform, false);

            targets.Add(target);
        }

        // =========================
        // 创建菜单父级
        // =========================

        GameObject menuGroup = new GameObject(menuGroupName);

        Undo.RegisterCreatedObjectUndo(
            menuGroup,
            "创建菜单父级"
        );

        menuGroup.transform.SetParent(root.transform, false);

        // 菜单父级添加 MA Menu Item
        ModularAvatarMenuItem groupMenuItem =
            Undo.AddComponent<ModularAvatarMenuItem>(menuGroup);

        groupMenuItem.Control = new VRCExpressionsMenu.Control
        {
            name = menuGroupName,
            type = VRCExpressionsMenu.Control.ControlType.SubMenu
        };

        groupMenuItem.MenuSource = SubmenuSource.Children;

        // 菜单父级添加 MA Menu Installer
        Undo.AddComponent<ModularAvatarMenuInstaller>(menuGroup);

        // =========================
        // 创建每个菜单项
        // =========================

        for (int i = 0; i < objectCount; i++)
        {
            GameObject menuItemObject = new GameObject(
                menuPrefix + i
            );

            Undo.RegisterCreatedObjectUndo(
                menuItemObject,
                "创建菜单项"
            );

            menuItemObject.transform.SetParent(
                menuGroup.transform,
                false
            );

            // 添加 MA Menu Item
            ModularAvatarMenuItem menuItem =
                Undo.AddComponent<ModularAvatarMenuItem>(
                    menuItemObject
                );

            menuItem.Control = new VRCExpressionsMenu.Control
            {
                name = menuPrefix + i,
                type = VRCExpressionsMenu.Control.ControlType.Toggle,

                parameter = new VRCExpressionsMenu.Control.Parameter
                {
                    name = parameterName
                },

                value = 1f
            };

            menuItem.automaticValue = true;
            menuItem.isSaved = isSaved;
            menuItem.isSynced = isSynced;

            // 第一个菜单项设为默认
            menuItem.isDefault = (i == 0);

            // =========================
            // 添加 MA Object Toggle
            // =========================

            ModularAvatarObjectToggle objectToggle =
                Undo.AddComponent<ModularAvatarObjectToggle>(
                    menuItemObject
                );

            objectToggle.Objects = new List<ToggledObject>();

            // 每个菜单项引用全部目标对象
            // 只有对应编号的目标对象为 Active
            for (int j = 0; j < targets.Count; j++)
            {
                objectToggle.Objects.Add(
                    new ToggledObject
                    {
                        Object = new AvatarObjectReference(targets[j]),
                        Active = (j == i)
                    }
                );
            }
        }

        // =========================
        // 完成
        // =========================

        EditorUtility.SetDirty(root);
        EditorUtility.SetDirty(menuGroup);

        Undo.CollapseUndoOperations(undoGroup);

        iconRoot = root;
        Selection.activeGameObject = root;

        Debug.Log(
            "MA 互斥开关生成完成！" +
            "共生成 " + objectCount + " 个目标对象和菜单项。"
        );

        EditorUtility.DisplayDialog(
            "生成完成",
            "MA 互斥开关生成成功！\n\n" +
            "目标对象数量：" + objectCount + "\n" +
            "参数名称：" + parameterName + "\n" +
            "生成位置：" + selectedParent.name,
            "确定"
        );
    }
}


public sealed class MAMutualSwitchGenerator : BeiJiangToolWindow
{
    protected override BeiJiangToolModule CreateModule() => new MAMutualSwitchModule();
    protected override Vector2 MinimumWindowSize => new Vector2(420, 500);
    [MenuItem("北酱工具/MA互斥开关生成器")]
    public static void ShowWindow()
    {
        GetWindow<MAMutualSwitchGenerator>("MA 互斥开关生成器");
    }
}

#endif
