using System;
using System.Collections.Generic;
using UnityEngine;
using VRC.SDKBase;
using nadena.dev.modular_avatar.core;

#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using nadena.dev.ndmf;
using VRC.SDK3.Avatars.ScriptableObjects;

[assembly: ExportsPlugin(typeof(BJEyeMaterialPlugin))]

[InitializeOnLoad]
internal static class BJEyeSwitchShortcut
{
    static BJEyeSwitchShortcut()
    {
        BeiJiangTools.Workbench.BeiJiangWorkbench.EyeSwitchAction = Attach;
    }

    private static string Attach()
    {
        var obj = Selection.activeGameObject;
        if (!obj || Selection.gameObjects.Length != 1 || EditorUtility.IsPersistent(obj) ||
            !obj.scene.IsValid() || !obj.scene.isLoaded)
            return "请在层级中选中一个物体";
        if (obj.GetComponent<BJMaterialSwitch>())
            return "该物体已挂载眼睛材质切换器";
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("挂载眼睛材质切换器");
        try
        {
            return Undo.AddComponent<BJMaterialSwitch>(obj)
                ? "已挂载眼睛材质切换器" : "无法挂载眼睛材质切换器";
        }
        finally { Undo.CollapseUndoOperations(group); }
    }
}

#region 自定义编辑器

[CustomEditor(typeof(BJMaterialSwitch))]
public class BJMaterialSwitchEditor : Editor
{
    private BJMaterialSwitch tool;

    private Texture2D preview;

    private bool showMaterials = true;
    private bool showCamera = true;
    private bool showAdvanced = false;

    private readonly Color blue =
        new Color(0.48f, 0.78f, 1f);

    private readonly Color green =
        new Color(0.48f, 0.95f, 0.72f);

    private readonly Color pink =
        new Color(1f, 0.65f, 0.82f);

    private readonly Color red =
        new Color(1f, 0.45f, 0.45f);

    private readonly int[] resolutions =
    {
        64, 128, 256
    };

    private readonly string[] resolutionNames =
    {
        "64 × 64",
        "128 × 128",
        "256 × 256"
    };

    private SerializedProperty P(string name)
    {
        return serializedObject.FindProperty(name);
    }

    private void OnEnable()
    {
        tool = (BJMaterialSwitch)target;
    }

    private void OnDisable()
    {
        if (preview != null)
        {
            DestroyImmediate(preview);
        }
    }

    private bool Button(
        string text,
        Color color,
        float height = 28f)
    {
        Color old = GUI.backgroundColor;

        GUI.backgroundColor = color;

        bool clicked = GUILayout.Button(
            text,
            GUILayout.Height(height)
        );

        GUI.backgroundColor = old;

        return clicked;
    }

    private void Title(string title)
    {
        EditorGUILayout.Space(4);

        EditorGUILayout.LabelField(
            title,
            EditorStyles.boldLabel
        );

        EditorGUILayout.Space(3);
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        DrawHeader();
        DrawMenu();
        DrawRenderer();
        DrawMaterials();

        serializedObject.ApplyModifiedProperties();
        serializedObject.Update();

        DrawCamera();
        DrawAdvanced();

        serializedObject.ApplyModifiedProperties();

        DrawStatus();
    }

    #region 标题

    private void DrawHeader()
    {
        EditorGUILayout.Space(6);

        Rect rect = GUILayoutUtility.GetRect(
            0,
            48,
            GUILayout.ExpandWidth(true)
        );

        Color left = new Color(
            0.22f, 0.40f, 0.68f
        );

        Color right = new Color(
            0.58f, 0.34f, 0.72f
        );

        if (Event.current.type == EventType.Repaint)
        {
            for (int i = 0; i < 100; i++)
            {
                float width = rect.width / 100f;

                EditorGUI.DrawRect(
                    new Rect(
                        rect.x + i * width,
                        rect.y,
                        width + 1,
                        rect.height
                    ),
                    Color.Lerp(
                        left,
                        right,
                        i / 99f
                    )
                );
            }
        }

        GUIStyle style =
            new GUIStyle(EditorStyles.boldLabel);

        style.fontSize = 16;
        style.alignment = TextAnchor.MiddleCenter;
        style.normal.textColor = Color.white;

        GUI.Label(
            rect,
            "北酱 · 眼睛材质切换器",
            style
        );

        EditorGUILayout.Space(6);
    }

    #endregion

    #region 菜单设置

    private void DrawMenu()
    {
        EditorGUILayout.BeginVertical(
            EditorStyles.helpBox
        );

        Title("菜单设置");

        EditorGUILayout.PropertyField(
            P("createSubMenu"),
            new GUIContent("生成独立子菜单")
        );

        if (P("createSubMenu").boolValue)
        {
            EditorGUILayout.PropertyField(
                P("menuName"),
                new GUIContent("菜单名称")
            );

            EditorGUILayout.PropertyField(
                P("menuIcon"),
                new GUIContent("菜单图标")
            );
        }

        EditorGUILayout.Space(5);

        var installer =
            tool.GetComponent<ModularAvatarMenuInstaller>();

        if (installer != null)
        {
            var installerObject =
                new SerializedObject(installer);

            installerObject.Update();

            var targetMenu =
                installerObject.FindProperty(
                    "installTargetMenu"
                );

            // 支持直接拖入菜单资源
            EditorGUILayout.PropertyField(
                targetMenu,
                new GUIContent(
                    "菜单安装位置",
                    "直接拖入表情菜单资源，留空默认安装到主菜单"
                )
            );

            installerObject.ApplyModifiedProperties();

            EditorGUILayout.Space(3);

            EditorGUILayout.BeginHorizontal();

            if (Button("选择菜单位置", blue))
            {
                serializedObject.ApplyModifiedProperties();

                installer.OpenSelectMenu();

                GUIUtility.ExitGUI();
            }

            if (Button("清空菜单槽", pink))
            {
                installerObject.Update();

                targetMenu.objectReferenceValue = null;

                installerObject.ApplyModifiedProperties();
            }

            EditorGUILayout.EndHorizontal();

            if (installer.menuToAppend != null)
            {
                EditorGUILayout.HelpBox(
                    "请清空菜单安装器的源菜单。" +
                    "切换菜单将在构建时自动生成。",
                    MessageType.Warning
                );
            }

            if (!installer.enabled)
            {
                EditorGUILayout.HelpBox(
                    "菜单安装器当前未启用。",
                    MessageType.Warning
                );
            }
        }
        else
        {
            EditorGUILayout.HelpBox(
                "未检测到菜单安装器。",
                MessageType.Warning
            );

            if (Button("添加菜单安装器", green))
            {
                Undo.AddComponent<ModularAvatarMenuInstaller>(
                    tool.gameObject
                );
            }
        }

        EditorGUILayout.EndVertical();
    }

    #endregion

    #region 网格设置

    private void DrawRenderer()
    {
        EditorGUILayout.Space(6);

        EditorGUILayout.BeginVertical(
            EditorStyles.helpBox
        );

        Title("目标网格");

        EditorGUI.BeginChangeCheck();

        EditorGUILayout.PropertyField(
            P("targetRenderer"),
            new GUIContent("目标网格")
        );

        if (EditorGUI.EndChangeCheck())
        {
            P("materialSlot").intValue = 0;
        }

        Renderer renderer =
            P("targetRenderer").objectReferenceValue
            as Renderer;

        if (renderer != null)
        {
            var mats = renderer.sharedMaterials;

            if (mats.Length > 0)
            {
                string[] names =
                    new string[mats.Length];

                for (int i = 0; i < mats.Length; i++)
                {
                    string matName = mats[i] != null
                        ? mats[i].name
                        : "空材质";

                    names[i] =
                        $"材质槽 {i}  -  {matName}";
                }

                var slot = P("materialSlot");

                slot.intValue = EditorGUILayout.Popup(
                    "材质槽",
                    Mathf.Clamp(
                        slot.intValue,
                        0,
                        mats.Length - 1
                    ),
                    names
                );

                using (
                    new EditorGUI.DisabledScope(true)
                )
                {
                    EditorGUILayout.ObjectField(
                        "原始材质",
                        mats[slot.intValue],
                        typeof(Material),
                        false
                    );
                }
            }
            else
            {
                EditorGUILayout.HelpBox(
                    "该网格没有材质槽。",
                    MessageType.Warning
                );
            }
        }
        else
        {
            EditorGUILayout.HelpBox(
                "请拖入眼睛所在的网格。",
                MessageType.Info
            );
        }

        EditorGUILayout.EndVertical();
    }

    private Material GetOriginalMaterial()
    {
        Renderer renderer =
            P("targetRenderer").objectReferenceValue
            as Renderer;

        if (renderer == null)
            return null;

        int slot = P("materialSlot").intValue;

        var mats = renderer.sharedMaterials;

        if (slot < 0 || slot >= mats.Length)
            return null;

        return mats[slot];
    }

    #endregion

    #region 材质列表

    private void DrawMaterials()
    {
        EditorGUILayout.Space(7);

        var list = P("materials");

        var defaultIndex = P("defaultIndex");

        showMaterials = EditorGUILayout.Foldout(
            showMaterials,
            $"眼睛材质列表  ({list.arraySize})",
            true,
            EditorStyles.foldoutHeader
        );

        if (!showMaterials)
            return;

        EditorGUILayout.Space(4);

        for (int i = 0; i < list.arraySize; i++)
        {
            var item =
                list.GetArrayElementAtIndex(i);

            var mat =
                item.FindPropertyRelative("material");

            var name =
                item.FindPropertyRelative("menuName");

            var icon =
                item.FindPropertyRelative("icon");

            EditorGUILayout.BeginVertical(
                EditorStyles.helpBox
            );

            EditorGUILayout.BeginHorizontal();

            bool isDefault =
                defaultIndex.intValue == i;

            if (GUILayout.Toggle(
                isDefault,
                "默认",
                GUILayout.Width(52)))
            {
                defaultIndex.intValue = i;
            }

            EditorGUILayout.LabelField(
                $"材质 {i + 1}",
                EditorStyles.boldLabel
            );

            bool up;
            bool down;

            using (
                new EditorGUI.DisabledScope(i == 0)
            )
            {
                up = GUILayout.Button(
                    "↑",
                    GUILayout.Width(25)
                );
            }

            using (
                new EditorGUI.DisabledScope(
                    i == list.arraySize - 1
                )
            )
            {
                down = GUILayout.Button(
                    "↓",
                    GUILayout.Width(25)
                );
            }

            Color old = GUI.backgroundColor;

            GUI.backgroundColor = red;

            bool remove = GUILayout.Button(
                "×",
                GUILayout.Width(25)
            );

            GUI.backgroundColor = old;

            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(3);

            EditorGUILayout.BeginHorizontal();

            // 菜单图标
            icon.objectReferenceValue =
                EditorGUILayout.ObjectField(
                    icon.objectReferenceValue,
                    typeof(Texture2D),
                    false,
                    GUILayout.Width(65),
                    GUILayout.Height(65)
                );

            EditorGUILayout.BeginVertical();

            // 材质拖入框
            EditorGUI.BeginChangeCheck();

            EditorGUILayout.PropertyField(
                mat,
                GUIContent.none
            );

            // 每次拖入或替换材质，自动更新菜单名称
            if (EditorGUI.EndChangeCheck())
            {
                Material material =
                    mat.objectReferenceValue as Material;

                name.stringValue = material != null
                    ? material.name
                    : "";
            }

            // 菜单名称可自由编辑
            name.stringValue =
                EditorGUILayout.TextField(
                    name.stringValue
                );

            EditorGUILayout.BeginHorizontal();

            bool previewClicked;
            bool captureClicked;

            bool canCapture =
                tool.iconCamera != null &&
                tool.targetRenderer != null &&
                mat.objectReferenceValue != null &&
                !EditorApplication.isPlaying;

            using (
                new EditorGUI.DisabledScope(
                    !canCapture
                )
            )
            {
                previewClicked = Button(
                    "预览",
                    blue,
                    23
                );

                captureClicked = Button(
                    "生成图标",
                    pink,
                    23
                );
            }

            EditorGUILayout.EndHorizontal();

            EditorGUILayout.EndVertical();

            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(3);

            EditorGUILayout.EndVertical();

            if (previewClicked || captureClicked)
            {
                serializedObject.ApplyModifiedProperties();

                if (previewClicked)
                {
                    ShowPreview(
                        tool.materials[i].material
                    );
                }

                if (captureClicked)
                {
                    GenerateSingle(i);
                }

                serializedObject.Update();
            }

            // 删除
            if (remove)
            {
                list.DeleteArrayElementAtIndex(i);

                if (defaultIndex.intValue > i)
                    defaultIndex.intValue--;

                defaultIndex.intValue = Mathf.Clamp(
                    defaultIndex.intValue,
                    0,
                    Mathf.Max(0, list.arraySize - 1)
                );

                break;
            }

            // 排序
            int destination =
                up ? i - 1 : down ? i + 1 : i;

            if (destination != i &&
                destination >= 0 &&
                destination < list.arraySize)
            {
                list.MoveArrayElement(
                    i,
                    destination
                );

                if (defaultIndex.intValue == i)
                {
                    defaultIndex.intValue =
                        destination;
                }
                else if (
                    defaultIndex.intValue == destination
                )
                {
                    defaultIndex.intValue = i;
                }

                break;
            }
        }

        EditorGUILayout.Space(5);

        EditorGUILayout.BeginHorizontal();

        if (Button("+ 添加材质", blue))
        {
            AddMaterial(list, null);
        }

        Material original = GetOriginalMaterial();

        using (
            new EditorGUI.DisabledScope(
                original == null
            )
        )
        {
            if (Button("添加原始材质", green))
            {
                AddMaterial(list, original);
            }
        }

        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(5);

        DrawDropArea(list);

        if (list.arraySize > 0)
        {
            EditorGUILayout.Space(4);

            if (Button(
                "重新使用全部材质名称",
                pink,
                25))
            {
                for (int i = 0; i < list.arraySize; i++)
                {
                    var item =
                        list.GetArrayElementAtIndex(i);

                    Material mat =
                        item.FindPropertyRelative("material")
                            .objectReferenceValue as Material;

                    if (mat != null)
                    {
                        item.FindPropertyRelative("menuName")
                            .stringValue = mat.name;
                    }
                }
            }
        }
    }

    private void DrawDropArea(
        SerializedProperty list)
    {
        Rect area = GUILayoutUtility.GetRect(
            0,
            52,
            GUILayout.ExpandWidth(true)
        );

        Event evt = Event.current;

        bool hover = area.Contains(evt.mousePosition);

        EditorGUI.DrawRect(
            area,
            hover
                ? new Color(0.29f, 0.52f, 0.75f, 0.35f)
                : new Color(0.32f, 0.45f, 0.60f, 0.18f)
        );

        GUIStyle style =
            new GUIStyle(EditorStyles.boldLabel);

        style.alignment =
            TextAnchor.MiddleCenter;

        GUI.Label(
            area,
            "将一个或多个眼睛材质拖入此处",
            style
        );

        if (!hover)
            return;

        if (evt.type == EventType.DragUpdated ||
            evt.type == EventType.DragPerform)
        {
            DragAndDrop.visualMode =
                DragAndDropVisualMode.Copy;

            if (evt.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();

                foreach (
                    var obj in DragAndDrop.objectReferences
                )
                {
                    if (obj is Material material)
                    {
                        AddMaterial(list, material);
                    }
                }
            }

            evt.Use();
        }
    }

    private void AddMaterial(
        SerializedProperty list,
        Material material)
    {
        int index = list.arraySize;

        list.arraySize++;

        var item =
            list.GetArrayElementAtIndex(index);

        item.FindPropertyRelative("material")
            .objectReferenceValue = material;

        item.FindPropertyRelative("menuName")
            .stringValue = material != null
                ? material.name
                : "";

        item.FindPropertyRelative("icon")
            .objectReferenceValue = null;
    }

    #endregion

    #region 截图界面

    private void DrawCamera()
    {
        EditorGUILayout.Space(8);

        showCamera = EditorGUILayout.Foldout(
            showCamera,
            "眼睛图标自动生成",
            true,
            EditorStyles.foldoutHeader
        );

        if (!showCamera)
            return;

        EditorGUILayout.BeginVertical(
            EditorStyles.helpBox
        );

        EditorGUILayout.Space(4);

        EditorGUILayout.PropertyField(
            P("iconCamera"),
            new GUIContent("截图相机")
        );

        var resolution = P("iconResolution");

        resolution.intValue =
            EditorGUILayout.IntPopup(
                "图标分辨率",
                resolution.intValue,
                resolutionNames,
                resolutions
            );

        EditorGUILayout.PropertyField(
            P("iconBackground"),
            new GUIContent("背景颜色")
        );

        EditorGUILayout.PropertyField(
            P("overwriteIcons"),
            new GUIContent("覆盖已有图标")
        );

        serializedObject.ApplyModifiedProperties();

        EditorGUILayout.Space(5);

        EditorGUILayout.BeginHorizontal();

        if (Button("创建截图相机", blue))
        {
            CreateCamera();

            serializedObject.Update();
        }

        using (
            new EditorGUI.DisabledScope(
                tool.iconCamera == null
            )
        )
        {
            if (Button("对齐场景视角", blue))
            {
                AlignCamera(tool.iconCamera);
            }
        }

        EditorGUILayout.EndHorizontal();

        if (tool.iconCamera != null)
        {
            if (GUILayout.Button("定位截图相机"))
            {
                EditorGUIUtility.PingObject(
                    tool.iconCamera.gameObject
                );
            }
        }

        EditorGUILayout.Space(5);

        if (preview != null)
        {
            EditorGUILayout.BeginHorizontal();

            GUILayout.FlexibleSpace();

            float size = Mathf.Clamp(
                EditorGUIUtility.currentViewWidth - 60,
                64,
                220
            );

            Rect rect = GUILayoutUtility.GetRect(
                size,
                size,
                GUILayout.Width(size),
                GUILayout.Height(size)
            );

            EditorGUI.DrawTextureTransparent(
                rect,
                preview,
                ScaleMode.ScaleToFit
            );

            GUILayout.FlexibleSpace();

            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(5);
        }

        using (
            new EditorGUI.DisabledScope(!CanCapture())
        )
        {
            if (Button(
                "预览当前截图",
                blue,
                30))
            {
                ShowPreview(null);
            }

            if (Button(
                "一键批量生成眼睛图标",
                green,
                36))
            {
                GenerateAll();

                serializedObject.Update();
            }
        }

        EditorGUILayout.Space(4);

        EditorGUILayout.HelpBox(
            "在场景视图中调整好眼睛的角度和距离，" +
            "点击对齐场景视角，然后预览并生成图标。\n\n" +
            "保存目录：Assets/BeiJiangTools/EyeIcons",
            MessageType.Info
        );

        EditorGUILayout.EndVertical();
    }

    #endregion

    #region 高级设置

    private void DrawAdvanced()
    {
        EditorGUILayout.Space(6);

        showAdvanced = EditorGUILayout.Foldout(
            showAdvanced,
            "高级设置",
            true,
            EditorStyles.foldoutHeader
        );

        if (!showAdvanced)
            return;

        EditorGUILayout.BeginVertical(
            EditorStyles.helpBox
        );

        EditorGUILayout.PropertyField(
            P("parameterName"),
            new GUIContent("自定义参数名称")
        );

        if (string.IsNullOrWhiteSpace(
            P("parameterName").stringValue))
        {
            EditorGUILayout.HelpBox(
                "自动参数名称：BJ_Eye_" +
                tool.uniqueId,
                MessageType.None
            );
        }

        EditorGUILayout.PropertyField(
            P("saved"),
            new GUIContent("保存参数")
        );

        EditorGUILayout.PropertyField(
            P("synced"),
            new GUIContent("网络同步")
        );

        EditorGUILayout.EndVertical();
    }

    #endregion

    #region 状态检测

    private void DrawStatus()
    {
        EditorGUILayout.Space(6);

        if (tool.targetRenderer == null)
        {
            EditorGUILayout.HelpBox(
                "请设置目标网格。",
                MessageType.Warning
            );

            return;
        }

        if (tool.materials.Count < 2)
        {
            EditorGUILayout.HelpBox(
                "请至少添加两个眼睛材质。",
                MessageType.Warning
            );

            return;
        }

        foreach (var entry in tool.materials)
        {
            if (entry == null ||
                entry.material == null)
            {
                EditorGUILayout.HelpBox(
                    "材质列表中存在空材质。",
                    MessageType.Error
                );

                return;
            }
        }

        int iconCount = 0;

        foreach (var entry in tool.materials)
        {
            if (entry.icon != null)
                iconCount++;
        }

        EditorGUILayout.HelpBox(
            $"眼睛材质：{tool.materials.Count} 个\n" +
            $"已设置图标：{iconCount} 个\n" +
            "构建模型时自动生成切换菜单。",
            MessageType.Info
        );

        EditorGUILayout.Space(5);
    }

    #endregion

    #region 截图相机

    private bool CanCapture()
    {
        return
            tool.iconCamera != null &&
            tool.targetRenderer != null &&
            tool.materialSlot >= 0 &&
            tool.materialSlot <
                tool.targetRenderer.sharedMaterials.Length &&
            !EditorUtility.IsPersistent(tool.targetRenderer) &&
            !EditorUtility.IsPersistent(tool.iconCamera) &&
            !EditorApplication.isPlaying;
    }

    private void CreateCamera()
    {
        if (tool.iconCamera != null)
        {
            EditorGUIUtility.PingObject(
                tool.iconCamera.gameObject
            );

            return;
        }

        var obj = new GameObject("北酱_眼睛截图相机");

        Undo.RegisterCreatedObjectUndo(
            obj,
            "创建眼睛截图相机"
        );

        obj.tag = "EditorOnly";

        Camera cam = obj.AddComponent<Camera>();

        cam.enabled = false;
        cam.nearClipPlane = 0.001f;
        cam.farClipPlane = 20f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.clear;
        cam.aspect = 1f;

        Undo.RecordObject(
            tool,
            "设置眼睛截图相机"
        );

        tool.iconCamera = cam;

        MarkChanged();

        AlignCamera(cam);
    }

    private void AlignCamera(Camera camera)
    {
        var view = SceneView.lastActiveSceneView;

        if (view == null || view.camera == null)
        {
            Debug.LogWarning(
                "请先打开场景视图。"
            );

            return;
        }

        Camera sceneCamera = view.camera;

        Undo.RecordObject(
            camera,
            "调整截图相机"
        );

        Undo.RecordObject(
            camera.transform,
            "调整截图相机位置"
        );

        camera.transform.SetPositionAndRotation(
            sceneCamera.transform.position,
            sceneCamera.transform.rotation
        );

        camera.orthographic =
            sceneCamera.orthographic;

        camera.orthographicSize =
            sceneCamera.orthographicSize;

        camera.fieldOfView =
            sceneCamera.fieldOfView;

        camera.aspect = 1f;

        EditorUtility.SetDirty(camera);

        SceneView.RepaintAll();

        ShowPreview(null);
    }

    private void ShowPreview(Material material)
    {
        if (!CanCapture())
            return;

        try
        {
            Texture2D image = Capture(material);

            if (preview != null)
            {
                DestroyImmediate(preview);
            }

            preview = image;

            preview.hideFlags =
                HideFlags.HideAndDontSave;

            showCamera = true;

            Repaint();
        }
        catch (Exception e)
        {
            Debug.LogException(e);
        }
    }

    private Texture2D Capture(Material material)
    {
        if (!CanCapture())
        {
            throw new InvalidOperationException(
                "截图相机或目标网格无效。"
            );
        }

        Renderer renderer = tool.targetRenderer;

        Camera camera = tool.iconCamera;

        int size = Mathf.Clamp(
            tool.iconResolution,
            64,
            256
        );

        Material[] original =
            renderer.sharedMaterials;

        RenderTexture oldTarget =
            camera.targetTexture;

        RenderTexture oldActive =
            RenderTexture.active;

        Color oldBackground =
            camera.backgroundColor;

        CameraClearFlags oldFlags =
            camera.clearFlags;

        float oldAspect = camera.aspect;

        RenderTexture rt =
            RenderTexture.GetTemporary(
                size,
                size,
                24,
                RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.Default
            );

        Texture2D result = null;

        try
        {
            if (material != null)
            {
                Material[] changed =
                    (Material[])original.Clone();

                changed[tool.materialSlot] =
                    material;

                renderer.sharedMaterials =
                    changed;
            }

            camera.targetTexture = rt;
            camera.aspect = 1f;

            camera.clearFlags =
                CameraClearFlags.SolidColor;

            camera.backgroundColor =
                tool.iconBackground;

            camera.Render();

            RenderTexture.active = rt;

            result = new Texture2D(
                size,
                size,
                TextureFormat.RGBA32,
                false
            );

            result.ReadPixels(
                new Rect(0, 0, size, size),
                0,
                0
            );

            result.Apply();

            return result;
        }
        catch
        {
            if (result != null)
            {
                DestroyImmediate(result);
            }

            throw;
        }
        finally
        {
            // 无论截图是否成功，恢复原始材质
            renderer.sharedMaterials =
                original;

            camera.targetTexture =
                oldTarget;

            camera.backgroundColor =
                oldBackground;

            camera.clearFlags =
                oldFlags;

            camera.aspect = oldAspect;

            RenderTexture.active =
                oldActive;

            RenderTexture.ReleaseTemporary(rt);
        }
    }

    #endregion

    #region 图标生成

    private void MarkChanged()
    {
        EditorUtility.SetDirty(tool);

        PrefabUtility
            .RecordPrefabInstancePropertyModifications(
                tool
            );
    }

    private void GenerateSingle(int index)
    {
        if (!CanCapture())
            return;

        try
        {
            Undo.RecordObject(
                tool,
                "生成眼睛图标"
            );

            SaveIcon(index);

            MarkChanged();

            Repaint();
        }
        catch (Exception e)
        {
            Debug.LogException(e);
        }
    }

    private void GenerateAll()
    {
        if (!CanCapture())
            return;

        int count = 0;

        bool cancelled = false;

        Undo.RecordObject(
            tool,
            "批量生成眼睛图标"
        );

        try
        {
            for (int i = 0;
                 i < tool.materials.Count;
                 i++)
            {
                var entry = tool.materials[i];

                if (entry == null ||
                    entry.material == null)
                    continue;

                if (!tool.overwriteIcons &&
                    entry.icon != null)
                    continue;

                cancelled =
                    EditorUtility
                        .DisplayCancelableProgressBar(
                            "北酱 · 眼睛材质切换器",
                            $"正在生成 {entry.material.name}",
                            (float)i /
                            tool.materials.Count
                        );

                if (cancelled)
                    break;

                SaveIcon(i);

                count++;
            }

            Debug.Log(
                "[眼睛材质切换器] " +
                (cancelled ? "已取消" : "生成完成") +
                $"，共生成 {count} 个图标。"
            );
        }
        catch (Exception e)
        {
            Debug.LogException(e);
        }
        finally
        {
            EditorUtility.ClearProgressBar();

            MarkChanged();

            Repaint();
        }
    }

    private void SaveIcon(int index)
    {
        var entry = tool.materials[index];

        const string folder =
            "Assets/BeiJiangTools/EyeIcons";

        if (!Directory.Exists(folder))
        {
            Directory.CreateDirectory(folder);

            AssetDatabase.Refresh();
        }

        string fileName = entry.material.name;

        foreach (
            char c in Path.GetInvalidFileNameChars()
        )
        {
            fileName = fileName.Replace(c, '_');
        }

        string path =
            AssetDatabase.GenerateUniqueAssetPath(
                $"{folder}/{fileName}.png"
            );

        Texture2D image =
            Capture(entry.material);

        try
        {
            File.WriteAllBytes(
                path,
                image.EncodeToPNG()
            );
        }
        finally
        {
            DestroyImmediate(image);
        }

        AssetDatabase.ImportAsset(
            path,
            ImportAssetOptions.ForceSynchronousImport
        );

        TextureImporter importer =
            AssetImporter.GetAtPath(path)
            as TextureImporter;

        if (importer != null)
        {
            importer.textureType =
                TextureImporterType.Default;

            importer.mipmapEnabled = false;

            importer.alphaIsTransparency = true;

            importer.maxTextureSize = 256;

            importer.textureCompression =
                TextureImporterCompression.Compressed;

            importer.SaveAndReimport();
        }

        entry.icon =
            AssetDatabase.LoadAssetAtPath<Texture2D>(
                path
            );

        if (entry.icon == null)
        {
            throw new InvalidOperationException(
                "生成图标失败：" + path
            );
        }
    }

    #endregion
}

#endregion

#region 模型构建处理

public class BJEyeMaterialPlugin
    : Plugin<BJEyeMaterialPlugin>
{
    public override string QualifiedName =>
        "beijiang.eye-material-switch";

    public override string DisplayName =>
        "北酱 · 眼睛材质切换器";

    protected override void Configure()
    {
        InPhase(BuildPhase.Resolving)
            .BeforePlugin("nadena.dev.modular-avatar")
            .Run("生成眼睛材质切换菜单", context =>
            {
                GameObject avatar =
                    context.AvatarRootObject;

                var switches =
                    avatar.GetComponentsInChildren
                    <BJMaterialSwitch>(true);

                var usedParameters =
                    new HashSet<string>();

                var usedSlots =
                    new HashSet<(Renderer, int)>();

                foreach (var source in switches)
                {
                    if (source == null)
                        continue;

                    if (source.enabled &&
                        source.gameObject.activeInHierarchy &&
                        !IsEditorOnly(
                            source.transform,
                            avatar.transform
                        ))
                    {
                        Generate(
                            avatar,
                            source,
                            usedParameters,
                            usedSlots
                        );
                    }

                    // 只删除构建副本中的自定义组件
                    UnityEngine.Object.DestroyImmediate(
                        source
                    );
                }
            });
    }

    private static bool IsEditorOnly(
        Transform current,
        Transform root)
    {
        while (current != null)
        {
            if (current.CompareTag("EditorOnly"))
                return true;

            if (current == root)
                break;

            current = current.parent;
        }

        return false;
    }

    private static void Generate(
        GameObject avatar,
        BJMaterialSwitch source,
        HashSet<string> usedParameters,
        HashSet<(Renderer, int)> usedSlots)
    {
        Renderer renderer =
            source.targetRenderer;

        var installer =
            source.GetComponent
            <ModularAvatarMenuInstaller>();

        // 缺少安装器时，仅在构建副本上补充
        if (installer == null)
        {
            installer =
                source.gameObject.AddComponent
                <ModularAvatarMenuInstaller>();
        }

        if (!installer.enabled)
            return;

        if (installer.menuToAppend != null)
        {
            throw Error(
                source,
                "请清空菜单安装器的源菜单，" +
                "保留菜单安装位置即可。"
            );
        }

        if (renderer == null)
        {
            throw Error(
                source,
                "未设置目标网格。"
            );
        }

        if (!renderer.transform.IsChildOf(
            avatar.transform))
        {
            throw Error(
                source,
                "目标网格不属于当前模型。"
            );
        }

        Material[] slots =
            renderer.sharedMaterials;

        if (source.materialSlot < 0 ||
            source.materialSlot >= slots.Length)
        {
            throw Error(
                source,
                "目标材质槽无效。"
            );
        }

        if (!usedSlots.Add(
            (renderer, source.materialSlot)))
        {
            throw Error(
                source,
                "多个切换器控制了相同的材质槽。"
            );
        }

        if (source.materials == null ||
            source.materials.Count < 2 ||
            source.materials.Count > 256)
        {
            throw Error(
                source,
                "材质数量需要在 2 到 256 之间。"
            );
        }

        foreach (var entry in source.materials)
        {
            if (entry == null ||
                entry.material == null)
            {
                throw Error(
                    source,
                    "材质列表中存在空材质。"
                );
            }
        }

        if (source.GetComponent
            <ModularAvatarMenuItem>() != null ||
            source.GetComponent
            <ModularAvatarMenuGroup>() != null)
        {
            throw Error(
                source,
                "切换器所在物体已有菜单项或菜单组，" +
                "请使用独立空物体。"
            );
        }

        // 自动生成独立参数
        string parameter;

        if (string.IsNullOrWhiteSpace(
            source.parameterName))
        {
            string baseName =
                "BJ_Eye_" + source.uniqueId;

            parameter = baseName;

            int suffix = 1;

            while (!usedParameters.Add(parameter))
            {
                parameter =
                    baseName + "_" + suffix;

                suffix++;
            }
        }
        else
        {
            parameter =
                source.parameterName.Trim();

            if (!usedParameters.Add(parameter))
            {
                throw Error(
                    source,
                    "自定义参数名称重复：" +
                    parameter
                );
            }
        }

        int selected = Mathf.Clamp(
            source.defaultIndex,
            0,
            source.materials.Count - 1
        );

        // 设置构建副本的默认材质
        slots[source.materialSlot] =
            source.materials[selected].material;

        renderer.sharedMaterials = slots;

        string title =
            string.IsNullOrWhiteSpace(source.menuName)
                ? "眼睛换色"
                : source.menuName.Trim();

        // 创建独立菜单容器
        var container =
            new GameObject("眼睛材质菜单");

        container.transform.SetParent(
            source.transform,
            false
        );

        // 复用现有菜单安装器
        if (source.createSubMenu)
        {
            var submenu =
                source.gameObject.AddComponent
                <ModularAvatarMenuItem>();

            submenu.label = title;

            submenu.Control =
                new VRCExpressionsMenu.Control
                {
                    name = title,

                    icon = source.menuIcon,

                    type = VRCExpressionsMenu
                        .Control.ControlType.SubMenu
                };

            submenu.MenuSource =
                SubmenuSource.Children;

            submenu.menuSource_otherObjectChildren =
                container;
        }
        else
        {
            var group =
                source.gameObject.AddComponent
                <ModularAvatarMenuGroup>();

            group.targetObject = container;
        }

        // 创建参数
        var parameters =
            container.AddComponent
            <ModularAvatarParameters>();

        parameters.parameters.Add(
            new ParameterConfig
            {
                nameOrPrefix = parameter,

                syncType =
                    ParameterSyncType.Int,

                defaultValue = 0,

                hasExplicitDefaultValue = true,

                saved = source.saved,

                localOnly = !source.synced,

                internalParameter = false
            }
        );

        int nextValue = 1;

        // 创建每个材质对应的菜单项
        for (int i = 0;
             i < source.materials.Count;
             i++)
        {
            var entry = source.materials[i];

            string itemName =
                string.IsNullOrWhiteSpace(
                    entry.menuName
                )
                    ? entry.material.name
                    : entry.menuName;

            int value =
                i == selected ? 0 : nextValue++;

            var child =
                new GameObject($"眼睛材质_{i:D3}");

            child.transform.SetParent(
                container.transform,
                false
            );

            var menu =
                child.AddComponent
                <ModularAvatarMenuItem>();

            menu.label = itemName;

            menu.Control =
                new VRCExpressionsMenu.Control
                {
                    name = itemName,

                    type = VRCExpressionsMenu
                        .Control.ControlType.Toggle,

                    parameter =
                        new VRCExpressionsMenu
                            .Control.Parameter
                        {
                            name = parameter
                        },

                    value = value,

                    icon = entry.icon
                };

            menu.automaticValue = false;

            menu.isDefault = i == selected;

            menu.isSaved = source.saved;

            menu.isSynced = source.synced;

            // 创建材质设置器
            var setter =
                child.AddComponent
                <ModularAvatarMaterialSetter>();

            var reference =
                new AvatarObjectReference();

            reference.Set(renderer.gameObject);

            setter.Objects.Add(
                new MaterialSwitchObject
                {
                    Object = reference,

                    MaterialIndex =
                        source.materialSlot,

                    Material = entry.material
                }
            );
        }
    }

    private static InvalidOperationException Error(
        BJMaterialSwitch source,
        string message)
    {
        return new InvalidOperationException(
            $"[北酱眼睛材质切换器] " +
            $"{source.gameObject.name}：{message}"
        );
    }
}

#endregion

#endif