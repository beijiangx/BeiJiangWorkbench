#if UNITY_EDITOR

using BeiJiangTools.Workbench;
using System.Collections.Generic;
using System.Linq;
using System;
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

    [SerializeField] private bool editExisting;
    [SerializeField] private GameObject editRoot;
    [SerializeField] private int addCount = 1;
    public override void DrawGUI()
    {
        editExisting = GUILayout.Toolbar(editExisting ? 1 : 0, new[] { "新建互斥开关", "编辑已有开关" }) == 1;
        if (editExisting) { DrawExisting(); DrawIconTools(); return; }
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

    private bool ReadExisting(out ModularAvatarMenuItem[] items, out GameObject[] slots, out string error)
    {
        items = Array.Empty<ModularAvatarMenuItem>(); slots = Array.Empty<GameObject>(); error = "";
        if (!editRoot || EditorUtility.IsPersistent(editRoot) || !editRoot.GetComponentInParent<VRCAvatarDescriptor>(true))
        { error = "请选择 Avatar 内的互斥组总父级。"; return false; }
        var groups = editRoot.GetComponentsInChildren<ModularAvatarMenuItem>(true)
            .Where(m => m.transform.parent == editRoot.transform && m.Control != null &&
                m.Control.type == VRCExpressionsMenu.Control.ControlType.SubMenu && m.MenuSource == SubmenuSource.Children &&
                m.GetComponent<ModularAvatarMenuInstaller>()).ToArray();
        if (groups.Length != 1) { error = "需要唯一的生成器菜单父级。"; return false; }
        var group = groups[0];
        items = group.GetComponentsInChildren<ModularAvatarMenuItem>(true).Where(m => m.transform.parent == group.transform).ToArray();
        if (items.Length == 0 || items.Length + group.transform.Cast<Transform>().Count(t=>t.GetComponents<Component>().Any(x=>x && x.GetType().FullName=="nadena.dev.modular_avatar.core.ModularAvatarMenuInstallTarget")) != group.transform.childCount) { error = "菜单结构不完整。"; return false; }
        var found = new List<GameObject>();
        string parameter = items[0].Control?.parameter?.name;
        foreach (var item in items)
        {
            var t = item.GetComponent<ModularAvatarObjectToggle>();
            if (!t || item.Control == null || item.Control.type != VRCExpressionsMenu.Control.ControlType.Toggle ||
                !item.automaticValue || string.IsNullOrWhiteSpace(parameter) || item.Control.parameter?.name != parameter ||
                t.Objects == null || t.Objects.Count(o => o.Active) != 1)
            { error = "存在非标准互斥菜单项，已停止编辑以保护原结构。"; return false; }
            var slot = t.Objects.First(o => o.Active).Object.Get(t);
            if (!slot || slot.transform.parent != editRoot.transform || slot == group.gameObject || found.Contains(slot))
            { error = "开启目标无效或重复。"; return false; }
            found.Add(slot);
        }
        slots = found.ToArray();
        foreach (var item in items)
        {
            var t = item.GetComponent<ModularAvatarObjectToggle>();
            var refs = t.Objects.Select(o => o.Object.Get(t)).ToArray();
            if (refs.Length != found.Count || refs.Distinct().Count() != found.Count || refs.Any(o => !found.Contains(o)))
            { error = "检测到额外或缺失的控制目标，已停止编辑。"; return false; }
        }
        return true;
    }

    private void DrawExisting()
    {
        EditorGUILayout.HelpBox("读取已有生成器结构，保留物品、图标和菜单参数。删除开关时保留原目标槽位及其全部子物体。", MessageType.Info);
        using (new EditorGUILayout.HorizontalScope())
        {
            editRoot = (GameObject)EditorGUILayout.ObjectField("互斥组总父级", editRoot, typeof(GameObject), true);
            if (GUILayout.Button("使用选中", GUILayout.Width(80)))
            {
                editRoot = Selection.activeGameObject;
                for (var t = editRoot ? editRoot.transform : null; t; t = t.parent)
                {
                    editRoot = t.gameObject;
                    if (ReadExisting(out _, out _, out _)) break;
                }
            }
        }
        if (!ReadExisting(out var items, out var slots, out var error))
        { EditorGUILayout.HelpBox(error, MessageType.Warning); return; }
        if (iconRoot != editRoot) { iconRoot = editRoot; dirtyShot = true; }
        EditorGUILayout.LabelField("已识别 " + items.Length + " 个开关", EditorStyles.boldLabel);
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling))
        {
            for (int n = 0; n < items.Length; n++)
            {
                var item = items[n]; var slot = slots[n];
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (item.Control.icon) GUILayout.Label(item.Control.icon, GUILayout.Width(32), GUILayout.Height(32));
                    var currentName = string.IsNullOrEmpty(item.label) ? item.Control.name : item.label;
                    var name = EditorGUILayout.DelayedTextField(currentName);
                    if (name != currentName) { Undo.RecordObject(item, "修改菜单名称"); item.Control.name = name; item.label = name; EditorUtility.SetDirty(item); PrefabUtility.RecordPrefabInstancePropertyModifications(item); }
                    SyncAccessoryMenuName(item,slot);
                    if (GUILayout.Button(slot.name + " (" + slot.transform.childCount + ")", GUILayout.Width(125))) { accessorySlot = slot; Selection.activeGameObject = slot; EditorGUIUtility.PingObject(slot); }
                    using (new EditorGUI.DisabledScope(items.Length <= 1 || slot.transform.Find("__BJ_配件子菜单") || item.transform.childCount != 0 || item.GetComponents<Component>().Length != 3))
                        if (GUILayout.Button("删除", GUILayout.Width(48)))
                        {
                            if (EditorUtility.DisplayDialog("删除开关", "保留目标槽位及物品，但它将不再受互斥开关控制。继续？", "删除", "取消"))
                            { ChangeExisting(items, slots, n, 0); GUIUtility.ExitGUI(); }
                        }
                }
            }
            DrawAccessories(items, slots);
            addCount = Mathf.Clamp(EditorGUILayout.IntField("新增数量", addCount), 1, 255);
            using (new EditorGUI.DisabledScope(items.Length + addCount > 255))
                if (GUILayout.Button("添加开关", GUILayout.Height(30))) { ChangeExisting(items, slots, -1, addCount); GUIUtility.ExitGUI(); }
        }
    }

    [SerializeField] private GameObject accessorySlot;
    [SerializeField] private bool accessoryGroupSelection;
    [SerializeField] private bool accessoryAutoIcon = true;
    private static string AccessoryMenuName(ModularAvatarMenuItem source)
    {
        return (string.IsNullOrEmpty(source.label) ? source.Control.name : source.label) + " 开关";
    }

    private static void SyncAccessoryMenuName(ModularAvatarMenuItem source, GameObject slot)
    {
        var child=slot.transform.Find("__BJ_配件子菜单");
        if(!child) return;
        var group=child.GetComponent<ModularAvatarMenuItem>();
        if(!group || group.Control==null || !child.GetComponent<ModularAvatarMenuInstaller>()) return;
        var name=AccessoryMenuName(source);
        if(group.Control.name==name && group.label==name) return;
        Undo.RecordObject(group,"同步子菜单名称");
        group.Control.name=name; group.label=name;
        EditorUtility.SetDirty(group); PrefabUtility.RecordPrefabInstancePropertyModifications(group);
    }

    private void DrawAccessories(ModularAvatarMenuItem[] items, GameObject[] slots)
    {
        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("独立开关 · 子菜单", EditorStyles.boldLabel);
        int index = Array.IndexOf(slots, accessorySlot);
        using (new EditorGUILayout.HorizontalScope())
        {
            index = EditorGUILayout.Popup("所属父级", Mathf.Max(0,index), items.Select(m => string.IsNullOrEmpty(m.label) ? m.Control.name : m.label).ToArray());
            using (new EditorGUI.DisabledScope(index==0))
                if (GUILayout.Button("◀",GUILayout.Width(30))) index--;
            using (new EditorGUI.DisabledScope(index==slots.Length-1))
                if (GUILayout.Button("▶",GUILayout.Width(30))) index++;
        }
        accessorySlot = slots[index];
        var selected = Selection.gameObjects.Where(g => g && g != accessorySlot &&
            g.transform.IsChildOf(accessorySlot.transform) && !EditorUtility.IsPersistent(g)).Distinct().ToArray();
        selected = selected.Where(g => !selected.Any(p => p != g && g.transform.IsChildOf(p.transform)) && !g.GetComponentInParent<ModularAvatarMenuItem>(true) && !g.GetComponentInChildren<ModularAvatarMenuItem>(true)).ToArray();
        var container = accessorySlot.transform;
        var group = container ? container.GetComponentsInChildren<ModularAvatarMenuItem>(true)
            .FirstOrDefault(m => m.transform.parent == container && m.Control != null &&
                m.Control.type == VRCExpressionsMenu.Control.ControlType.SubMenu &&
                m.name == "__BJ_配件子菜单" && m.GetComponent<ModularAvatarMenuInstaller>()) : null;
        var existing = group ? group.GetComponentsInChildren<ModularAvatarMenuItem>(true)
            .Where(m => m.transform.parent == group.transform && m.Control != null).ToArray() : Array.Empty<ModularAvatarMenuItem>();
        foreach (var m in existing)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (m.Control.icon) GUILayout.Label(m.Control.icon,GUILayout.Width(32),GUILayout.Height(32));
                var name = EditorGUILayout.DelayedTextField(m.Control.name);
                if (name != m.Control.name) { Undo.RecordObject(m,"修改配件菜单"); m.Control.name=name; EditorUtility.SetDirty(m); PrefabUtility.RecordPrefabInstancePropertyModifications(m); }
                if (GUILayout.Button("定位",GUILayout.Width(48))) { Selection.activeGameObject=m.gameObject; EditorGUIUtility.PingObject(m); }
            }
        }
        EditorGUILayout.HelpBox("在层级中选择所属服装内部的部件。子菜单安装在所属服装开关之后；请注意 VRChat 每级菜单最多 8 项。",MessageType.Info);
        accessoryGroupSelection = EditorGUILayout.ToggleLeft("将选中部件合并为一个开关",accessoryGroupSelection);
        accessoryAutoIcon = EditorGUILayout.ToggleLeft("自动拍摄新开关图标",accessoryAutoIcon);
        EditorGUILayout.LabelField("已选部件",selected.Length.ToString());
        using (new EditorGUI.DisabledScope(selected.Length==0 || existing.Length+(accessoryGroupSelection?1:selected.Length)>8))
            if (GUILayout.Button("添加独立开关",GUILayout.Height(30)))
            {
                AddAccessories(items[index],accessorySlot,selected,group,container);
                GUIUtility.ExitGUI();
            }
    }

    private void AddAccessories(ModularAvatarMenuItem source, GameObject slot, GameObject[] selected, ModularAvatarMenuItem group, Transform container)
    {
        Undo.IncrementCurrentGroup(); int undo=Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("生成独立开关");
        var created = new List<ModularAvatarMenuItem>();
        GameObject NewChild(string name, Transform parent)
        {
            var go=new GameObject(name); Undo.RegisterCreatedObjectUndo(go,"新增配件菜单");
            Undo.SetTransformParent(go.transform,parent,"新增配件菜单");
            go.transform.localPosition=Vector3.zero; go.transform.localRotation=Quaternion.identity; go.transform.localScale=Vector3.one;
            return go;
        }
        try
        {
            container=slot.transform;
            if (!group)
            {
                var go=NewChild("__BJ_配件子菜单",container);
                group=Undo.AddComponent<ModularAvatarMenuItem>(go);
                group.Control=new VRCExpressionsMenu.Control { name=AccessoryMenuName(source),type=VRCExpressionsMenu.Control.ControlType.SubMenu };
                group.label=AccessoryMenuName(source);
                group.MenuSource=SubmenuSource.Children;
                var installer=Undo.AddComponent<ModularAvatarMenuInstaller>(go);
                var targetGo=NewChild(source.name+" 配件菜单安装位置",source.transform.parent);
                targetGo.transform.SetSiblingIndex(source.transform.GetSiblingIndex()+1);
                var targetType=typeof(ModularAvatarMenuInstaller).Assembly.GetType("nadena.dev.modular_avatar.core.ModularAvatarMenuInstallTarget");
                if(targetType==null) throw new InvalidOperationException("当前 MA 不支持 Menu Install Target");
                var target=Undo.AddComponent(targetGo,targetType);
                var targetSO=new SerializedObject(target);
                var reference=targetSO.FindProperty("installer");
                if(reference==null) throw new InvalidOperationException("未找到菜单安装引用");
                reference.objectReferenceValue=installer;
                targetSO.ApplyModifiedProperties();
            }
            var batches=accessoryGroupSelection ? new[]{selected} : selected.Select(g=>new[]{g}).ToArray();
            foreach(var batch in batches)
            {
                var go=NewChild(batch[0].name,group.transform);
                var item=Undo.AddComponent<ModularAvatarMenuItem>(go);
                item.Control=new VRCExpressionsMenu.Control { name=go.name,type=VRCExpressionsMenu.Control.ControlType.Toggle,
                    parameter=new VRCExpressionsMenu.Control.Parameter { name="" },value=1 };
                item.automaticValue=true; item.isSaved=source.isSaved; item.isSynced=source.isSynced;
                item.isDefault=false;
                var toggle=Undo.AddComponent<ModularAvatarObjectToggle>(go);
                toggle.Objects=batch.Select(g=>new ToggledObject { Object=new AvatarObjectReference(g),Active=false }).ToList();
                var serializedToggle=new SerializedObject(toggle);
                var inverse=serializedToggle.FindProperty("m_inverted");
                if(inverse==null) throw new InvalidOperationException("当前 MA 版本未找到反转条件字段");
                inverse.boolValue=true; serializedToggle.ApplyModifiedProperties();
                created.Add(item);
            }
            Undo.CollapseUndoOperations(undo);
        }
        catch(Exception ex) { Undo.RevertAllDownToGroup(undo); Debug.LogException(ex); return; }
        dirtyShot=true;
        if(accessoryAutoIcon)
        {
            var previous=iconMode;
            try { iconMode=WriteMode.MissingOnly; CaptureIcons(created.ToArray()); }
            finally { iconMode=previous; }
        }
    }

    private void ChangeExisting(ModularAvatarMenuItem[] items, GameObject[] slots, int remove, int count)
    {
        Undo.IncrementCurrentGroup(); int undo = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("编辑 MA 互斥开关");
        try
        {
            var menu = items.ToList(); var targets = slots.ToList();
            var template = items[0]; var parent = template.transform.parent;
            if (remove >= 0)
            {
                var old = menu[remove]; var slot = targets[remove];
                menu.RemoveAt(remove); targets.RemoveAt(remove);
                // Preserve the slot and all children; disable the unmanaged slot.
                Undo.RecordObject(slot, "关闭已移除的目标槽位"); slot.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(slot);
                Undo.DestroyObjectImmediate(old.gameObject);
            }
            for (int n = 0; n < count; n++)
            {
                string NextName(string previous, IEnumerable<string> names, string fallback)
                {
                    var match = System.Text.RegularExpressions.Regex.Match(previous ?? "", @"^(.*?)([0-9]+)$");
                    string prefix = match.Success ? match.Groups[1].Value : (string.IsNullOrEmpty(previous) ? fallback : previous);
                    int max = -1;
                    foreach (var name in names)
                    {
                        var m = System.Text.RegularExpressions.Regex.Match(name ?? "", @"^(.*?)([0-9]+)$");
                        if (m.Success && m.Groups[1].Value == prefix && int.TryParse(m.Groups[2].Value, out int value))
                            max = Math.Max(max, value);
                    }
                    return prefix + (max + 1);
                }
                string slotName = NextName(targets.Last().name, targets.Select(t => t.name), "Slot");
                string menuName = NextName(menu.Last().Control.name, menu.Select(m => m.Control.name), "开关");
                // Removed slots are retained for safety. Move their name aside, never reuse their contents silently.
                foreach (Transform child in editRoot.transform)
                {
                    if (child.name != slotName || targets.Contains(child.gameObject)) continue;
                    Undo.RecordObject(child.gameObject, "保留旧目标槽位");
                    string archived = slotName + "（已移除）";
                    int suffix = 1;
                    while (editRoot.transform.Find(archived)) archived = slotName + "（已移除" + suffix++ + "）";
                    child.gameObject.name = archived;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(child.gameObject);
                }
                var slot = new GameObject(slotName); Undo.RegisterCreatedObjectUndo(slot, "新增目标");
                Undo.SetTransformParent(slot.transform, editRoot.transform, "新增目标");
                slot.transform.localPosition = Vector3.zero; slot.transform.localRotation = Quaternion.identity; slot.transform.localScale = Vector3.one;
                var go = new GameObject(menuName); Undo.RegisterCreatedObjectUndo(go, "新增菜单");
                Undo.SetTransformParent(go.transform, parent, "新增菜单");
                var item = Undo.AddComponent<ModularAvatarMenuItem>(go);
                item.Control = new VRCExpressionsMenu.Control { name = go.name, type = VRCExpressionsMenu.Control.ControlType.Toggle,
                    parameter = new VRCExpressionsMenu.Control.Parameter { name = template.Control.parameter.name }, value = 1f };
                item.automaticValue = true; item.isSaved = template.isSaved; item.isSynced = template.isSynced; item.isDefault = false;
                Undo.AddComponent<ModularAvatarObjectToggle>(go);
                menu.Add(item); targets.Add(slot);
            }
            bool hasDefault = menu.Any(m => m.isDefault);
            for (int n = 0; n < menu.Count; n++)
            {
                var item = menu[n]; var toggle = item.GetComponent<ModularAvatarObjectToggle>();
                Undo.RegisterCompleteObjectUndo(toggle, "更新互斥引用");
                toggle.Objects = targets.Select((slot,j) => new ToggledObject { Object = new AvatarObjectReference(slot), Active = n == j }).ToList();
                EditorUtility.SetDirty(toggle); PrefabUtility.RecordPrefabInstancePropertyModifications(toggle);
                if (!hasDefault && n == 0) { Undo.RecordObject(item, "恢复默认开关"); item.isDefault = true; EditorUtility.SetDirty(item); PrefabUtility.RecordPrefabInstancePropertyModifications(item); }
            }
            dirtyShot = true; iconMode = WriteMode.MissingOnly;
            Undo.CollapseUndoOperations(undo);
        }
        catch (Exception ex) { Undo.RevertAllDownToGroup(undo); Debug.LogException(ex); EditorUtility.DisplayDialog("修改失败", ex.Message, "确定"); }
    }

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
