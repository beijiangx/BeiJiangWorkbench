
#if UNITY_EDITOR
using BeiJiangTools.Workbench;
using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditorInternal;
using UnityEditor.SceneManagement;
using VRC.SDK3.Dynamics.PhysBone.Components;

using Object = UnityEngine.Object;

[System.Serializable]
[BeiJiangTool("physbone", "PhysBone 优化工具", "Avatar 与骨骼", 10, "普通合并、强劲合并、批量及单独提取", "北酱工具/自动合并 PhysBone")]
public class PhysBoneMergerModule : BeiJiangToolModule
{
    public override bool SupportsAvatarTarget => true;
    public override GameObject CurrentAvatarTarget => targetRoot;
    public override void SetAvatarTarget(GameObject value)
    {
        if (targetRoot == value) return;
        targetRoot = value;
        targetScope = null;
        selectedPhysBone = null;
        Repaint();
    }

    private GameObject targetRoot;
    private GameObject targetScope;
    private VRCPhysBone selectedPhysBone;

    private bool strictMode = false;
    private bool keepBackup = true;
    private bool extractRemaining = false;
    private bool protectAnimationPaths = true;

    private const string FolderName = "__PhysBones";

    private enum MergeMode
    {
        Normal,
        Strong,
        Extract
    }

    private enum CompareMode
    {
        ForcesAndLimits,
        ForcesOnly,
        CollisionOnly,
        Strict
    }

    private class ProtectionData
    {
        public HashSet<Transform> bodyBones =
            new HashSet<Transform>();

        public HashSet<Transform> animatedTransforms =
            new HashSet<Transform>();

        public HashSet<Transform> activationTransforms =
            new HashSet<Transform>();

        public HashSet<VRCPhysBone> protectedComponents =
            new HashSet<VRCPhysBone>();

        public Transform head;
        public bool hasHumanoid;
    }

    // ========================================
    // 编辑器界面
    // ========================================



    public override void DrawGUI()
    {
        EditorGUILayout.Space(8);

        GUILayout.Label(
            "PhysBone 优化工具 V4.0",
            EditorStyles.boldLabel
        );

        EditorGUI.BeginChangeCheck();

        targetRoot = (GameObject)EditorGUILayout.ObjectField(
            "Avatar 根节点",
            targetRoot,
            typeof(GameObject),
            true
        );

        if (EditorGUI.EndChangeCheck())
        {
            targetScope = null;
            selectedPhysBone = null;
        }

        targetScope = (GameObject)EditorGUILayout.ObjectField(
            "指定优化范围",
            targetScope,
            typeof(GameObject),
            true
        );

        if (targetRoot != null)
        {
            var bones = targetRoot
                .GetComponentsInChildren<VRCPhysBone>(true);

            EditorGUILayout.Space(5);

            EditorGUILayout.LabelField(
                "当前动骨数量",
                bones.Length.ToString(),
                EditorStyles.boldLabel
            );

            EditorGUILayout.LabelField(
                "已设置 Root Transform",
                bones.Count(pb => pb.rootTransform != null)
                    .ToString()
            );
        }

        EditorGUILayout.Space(10);

        GUILayout.Label(
            "普通合并设置",
            EditorStyles.boldLabel
        );

        strictMode = EditorGUILayout.ToggleLeft(
            "精细合并（比较全部参数）",
            strictMode
        );

        protectAnimationPaths = EditorGUILayout.ToggleLeft(
            "保护已有骨骼动画路径",
            protectAnimationPaths
        );

        keepBackup = EditorGUILayout.ToggleLeft(
            "原始 Avatar 标记为 EditorOnly",
            keepBackup
        );

        extractRemaining = EditorGUILayout.ToggleLeft(
            "合并后提取剩余动骨",
            extractRemaining
        );

        EditorGUILayout.Space(8);

        using (new EditorGUI.DisabledScope(
            targetRoot == null ||
            EditorApplication.isPlayingOrWillChangePlaymode))
        {
            EditorGUILayout.HelpBox(
                "普通合并：\n" +
                "按照实际骨骼的直接父级进行分组。\n" +
                "默认比较 Forces 和 Limits。",
                MessageType.Info
            );

            if (GUILayout.Button(
                "开始普通合并",
                GUILayout.Height(36)))
            {
                ProcessAvatar(MergeMode.Normal);
            }

            EditorGUILayout.Space(8);

            EditorGUILayout.HelpBox(
                "强劲合并：专门用于头发。\n" +
                "仅比较 Forces，允许跨父级合并。\n" +
                "Collision 使用数量最多的配置。\n" +
                "只处理 Head 下的非身体骨骼。",
                MessageType.Warning
            );

            if (GUILayout.Button(
                "强劲合并（头发专用）",
                GUILayout.Height(36)))
            {
                ProcessAvatar(MergeMode.Strong);
            }

            EditorGUILayout.Space(8);

            if (GUILayout.Button(
                "批量提取 PhysBone",
                GUILayout.Height(32)))
            {
                ProcessAvatar(MergeMode.Extract);
            }
        }

        EditorGUILayout.Space(12);

        EditorGUILayout.LabelField(
            "",
            GUI.skin.horizontalSlider
        );

        GUILayout.Label(
            "单独提取动骨",
            EditorStyles.boldLabel
        );

        selectedPhysBone =
            (VRCPhysBone)EditorGUILayout.ObjectField(
                "指定 PhysBone",
                selectedPhysBone,
                typeof(VRCPhysBone),
                true
            );

        if (selectedPhysBone != null)
        {
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.ObjectField(
                    "实际控制骨骼",
                    GetRoot(selectedPhysBone),
                    typeof(Transform),
                    true
                );
            }
        }

        using (new EditorGUI.DisabledScope(
            targetRoot == null ||
            selectedPhysBone == null ||
            EditorApplication.isPlayingOrWillChangePlaymode))
        {
            if (GUILayout.Button(
                "提取指定动骨",
                GUILayout.Height(32)))
            {
                ExtractSelected();
            }
        }

        EditorGUILayout.HelpBox(
            "所有模式均支持已经设置 Root Transform 的动骨。\n" +
            "单独提取不会复制 Avatar，也不会移动骨骼。",
            MessageType.Info
        );
    }

    // ========================================
    // 批量处理
    // ========================================

    private void ProcessAvatar(MergeMode mode)
    {
        if (targetRoot == null ||
            EditorUtility.IsPersistent(targetRoot))
        {
            EditorUtility.DisplayDialog(
                "提示",
                "请选择场景中的 Avatar。",
                "确定"
            );

            return;
        }

        if (targetRoot.CompareTag("EditorOnly"))
        {
            EditorUtility.DisplayDialog(
                "提示",
                "当前 Avatar 已标记为 EditorOnly。",
                "确定"
            );

            return;
        }

        Transform originalRoot = targetRoot.transform;

        Transform originalScope = targetScope != null
            ? targetScope.transform
            : originalRoot;

        if (!IsWithin(originalScope, originalRoot))
        {
            EditorUtility.DisplayDialog(
                "提示",
                "指定的优化范围不属于当前 Avatar。",
                "确定"
            );

            return;
        }

        int originalCount = targetRoot
            .GetComponentsInChildren<VRCPhysBone>(true)
            .Length;

        if (originalCount == 0)
        {
            EditorUtility.DisplayDialog(
                "提示",
                "没有找到 PhysBone。",
                "确定"
            );

            return;
        }

        if (mode == MergeMode.Strong)
        {
            if (!EditorUtility.DisplayDialog(
                "强劲合并",
                "此模式将 Head 下符合条件的附属骨骼" +
                "重新整理至共同的 Group。\n\n" +
                "只比较 Forces，其他设置采用多数碰撞配置" +
                "对应组件的设置。\n\n" +
                "原始头发父级关系可能发生变化。",
                "开始合并",
                "取消"))
            {
                return;
            }
        }

        if (mode != MergeMode.Extract &&
            !protectAnimationPaths)
        {
            if (!EditorUtility.DisplayDialog(
                "注意",
                "当前已关闭动画路径保护，" +
                "调整骨骼层级可能影响现有动画。",
                "继续",
                "取消"))
            {
                return;
            }
        }

        List<int> scopePath = GetHierarchyPath(
            originalRoot,
            originalScope
        );

        Undo.IncrementCurrentGroup();

        int undoGroup = Undo.GetCurrentGroup();

        Undo.SetCurrentGroupName("PhysBone 优化");

        GameObject original = targetRoot;

        try
        {
            GameObject clone = Object.Instantiate(
                original,
                original.transform.parent,
                false
            );

            switch (mode)
            {
                case MergeMode.Normal:
                    clone.name = original.name + "_Merged";
                    break;

                case MergeMode.Strong:
                    clone.name = original.name + "_StrongMerged";
                    break;

                case MergeMode.Extract:
                    clone.name = original.name + "_Extracted";
                    break;
            }

            Undo.RegisterCreatedObjectUndo(
                clone,
                "创建 Avatar 副本"
            );

            clone.transform.SetSiblingIndex(
                original.transform.GetSiblingIndex() + 1
            );

            Transform scope = ResolveHierarchyPath(
                clone.transform,
                scopePath
            );

            ProtectionData protection =
                BuildProtectionData(clone);

            if (mode == MergeMode.Strong &&
                protection.head == null)
            {
                throw new InvalidOperationException(
                    "没有找到 Head 骨骼，无法使用强劲合并。"
                );
            }

            if (mode != MergeMode.Strong &&
                !protection.hasHumanoid &&
                targetScope == null)
            {
                throw new InvalidOperationException(
                    "没有检测到有效的 Humanoid 骨架。\n" +
                    "请指定头发或衣服的优化范围。"
                );
            }

            var allBones = clone
                .GetComponentsInChildren<VRCPhysBone>(true)
                .ToList();

            if (allBones.Any(pb =>
                IsWithin(clone.transform, GetRoot(pb))))
            {
                throw new InvalidOperationException(
                    "检测到覆盖 Avatar 根节点的 PhysBone，" +
                    "请先检查其 Root Transform。"
                );
            }

            GameObject folder = CreateObject(
                FolderName,
                clone.transform
            );

            int mergedGroups = 0;
            int extractedCount = 0;

            if (mode == MergeMode.Normal ||
                mode == MergeMode.Strong)
            {
                mergedGroups = MergeBones(
                    clone.transform,
                    scope,
                    folder.transform,
                    allBones,
                    protection,
                    mode
                );
            }

            if (mode == MergeMode.Extract ||
                extractRemaining)
            {
                extractedCount = ExtractAll(
                    clone.transform,
                    scope,
                    folder.transform,
                    protection,
                    mode == MergeMode.Strong
                        ? protection.head
                        : null
                );
            }

            int finalCount = clone
                .GetComponentsInChildren<VRCPhysBone>(true)
                .Length;

            if (mergedGroups == 0 &&
                extractedCount == 0)
            {
                Undo.RevertAllDownToGroup(undoGroup);

                EditorUtility.DisplayDialog(
                    "未找到可处理的动骨",
                    "没有符合条件的动骨。\n\n" +
                    "请查看 Console 中的跳过原因。",
                    "确定"
                );

                return;
            }

            if (keepBackup)
            {
                Undo.RecordObject(
                    original,
                    "保留原始 Avatar"
                );

                original.tag = "EditorOnly";

                PrefabUtility
                    .RecordPrefabInstancePropertyModifications(
                        original
                    );
            }

            Undo.FlushUndoRecordObjects();
            Undo.CollapseUndoOperations(undoGroup);

            EditorSceneManager.MarkSceneDirty(clone.scene);

            targetRoot = clone;

            targetScope =
                scope == clone.transform
                    ? null
                    : scope.gameObject;

            selectedPhysBone = null;

            Selection.activeGameObject = clone;

            EditorUtility.DisplayDialog(
                "PhysBone 优化完成",
                $"优化前：{originalCount}\n" +
                $"优化后：{finalCount}\n" +
                $"减少动骨：{originalCount - finalCount}\n\n" +
                $"成功合并：{mergedGroups} 组\n" +
                $"提取数量：{extractedCount}",
                "确定"
            );
        }
        catch (Exception e)
        {
            Undo.RevertAllDownToGroup(undoGroup);

            Debug.LogException(e);

            EditorUtility.DisplayDialog(
                "处理失败",
                e.Message,
                "确定"
            );
        }
    }

    // ========================================
    // 核心合并逻辑
    // ========================================

    private int MergeBones(
        Transform avatarRoot,
        Transform scope,
        Transform folder,
        List<VRCPhysBone> allBones,
        ProtectionData protection,
        MergeMode mode)
    {
        bool strong = mode == MergeMode.Strong;

        var candidates = new List<VRCPhysBone>();

        foreach (var pb in allBones)
        {
            if (pb == null)
                continue;

            Transform boneRoot = GetRoot(pb);

            if (!IsWithin(boneRoot, scope))
            {
                LogSkip(pb, "实际 Root Transform 不在指定范围内");
                continue;
            }

            if (strong &&
                (
                    boneRoot == protection.head ||
                    !IsWithin(boneRoot, protection.head)
                ))
            {
                LogSkip(pb, "不属于 Head 下的附属动骨");
                continue;
            }

            string reason = GetRejectReason(
                pb,
                avatarRoot,
                allBones,
                protection,
                true,
                strong
            );

            if (!string.IsNullOrEmpty(reason))
            {
                LogSkip(pb, reason);
                continue;
            }

            candidates.Add(pb);
        }

        Debug.Log(
            $"[PhysBone] 符合基础合并条件：{candidates.Count} 个"
        );

        // 普通模式：根据实际骨骼父级分组。
        // 强劲模式：统一按照 Head 分组，不限制原始父级。
        var parentGroups = candidates
            .GroupBy(pb =>
                strong
                    ? protection.head
                    : GetRoot(pb).parent
            )
            .ToList();

        CompareMode compareMode = strong
            ? CompareMode.ForcesOnly
            : strictMode
                ? CompareMode.Strict
                : CompareMode.ForcesAndLimits;

        int mergedGroups = 0;
        int groupIndex = 1;

        foreach (var parentGroup in parentGroups)
        {
            Transform groupParent = parentGroup.Key;

            if (groupParent == null)
                continue;

            var configGroups = GroupByConfig(
                parentGroup,
                compareMode
            );

            foreach (var configGroup in configGroups)
            {
                if (configGroup.Count < 2)
                {
                    LogSkip(
                        configGroup[0],
                        "没有找到匹配参数的其他动骨"
                    );

                    continue;
                }

                VRCPhysBone majoritySource = null;

                if (strong)
                {
                    // 找到数量最多的 Collision 配置。
                    var collisionGroups = GroupByConfig(
                        configGroup,
                        CompareMode.CollisionOnly
                    );

                    var majorityGroup = collisionGroups
                        .OrderByDescending(g => g.Count)
                        .First();

                    majoritySource = majorityGroup[0];

                    Debug.Log(
                        $"[PhysBone] 强劲合并参数组：" +
                        $"{configGroup.Count} 个动骨，" +
                        $"{collisionGroups.Count} 种碰撞配置，" +
                        $"采用 {majorityGroup.Count} 个动骨共用的配置。",
                        majoritySource
                    );
                }

                // 避免单个 PhysBone 控制过多骨骼。
                var batches = SplitGroups(configGroup);

                if (strong)
                {
                    // 最后处理配置来源所在的批次，
                    // 防止复制配置前该组件已经被删除。
                    batches = batches
                        .OrderBy(batch =>
                            batch.Contains(majoritySource)
                                ? 1
                                : 0)
                        .ToList();
                }

                foreach (var group in batches)
                {
                    if (group.Count < 2)
                    {
                        LogSkip(
                            group[0],
                            "骨骼数量分批后不足两个组件"
                        );

                        continue;
                    }

                    VRCPhysBone source = strong
                        ? majoritySource
                        : group[0];

                    if (!strong &&
                        !strictMode &&
                        group.Skip(1).Any(pb =>
                            !IsSameConfig(
                                source,
                                pb,
                                CompareMode.Strict)))
                    {
                        Debug.LogWarning(
                            "[PhysBone] 普通合并组存在其他参数差异，" +
                            "将采用第一个组件的设置。",
                            source
                        );
                    }

                    string groupName = strong
                        ? $"HairGroup{groupIndex}"
                        : $"Group{groupIndex}";

                    string holderName = strong
                        ? $"Hair_StrongPB_{groupIndex}"
                        : $"{groupParent.name}_MergedPB_{groupIndex}";

                    bool success = MergeOneGroup(
                        group,
                        source,
                        groupParent,
                        folder,
                        groupName,
                        holderName,
                        strong
                    );

                    if (success)
                    {
                        mergedGroups++;
                        groupIndex++;
                    }
                }
            }
        }

        return mergedGroups;
    }

    // ========================================
    // 合并单组动骨
    // ========================================

    private static bool MergeOneGroup(
        List<VRCPhysBone> group,
        VRCPhysBone source,
        Transform groupParent,
        Transform folder,
        string groupName,
        string holderName,
        bool strong)
    {
        if (source == null)
            return false;

        var roots = group
            .Select(pb => GetRoot(pb))
            .ToList();

        if (roots.Any(root => root == null) ||
            roots.Distinct().Count() != roots.Count)
        {
            Debug.LogWarning(
                "[PhysBone] 跳过重复控制相同骨骼的合并组。"
            );

            return false;
        }

        // 普通模式不允许跨父级。
        if (!strong &&
            roots.Any(root => root.parent != groupParent))
        {
            Debug.LogWarning(
                "[PhysBone] 跳过不同父级的普通合并组。"
            );

            return false;
        }

        // 防止 Group 包含相互嵌套的实际根骨骼。
        for (int i = 0; i < roots.Count; i++)
        {
            for (int j = i + 1; j < roots.Count; j++)
            {
                if (IsWithin(roots[i], roots[j]) ||
                    IsWithin(roots[j], roots[i]))
                {
                    Debug.LogWarning(
                        "[PhysBone] 跳过存在父子嵌套骨骼的组。"
                    );

                    return false;
                }
            }
        }

        // 保留所有原始骨骼链内部的忽略列表。
        var ignoredTransforms =
            new HashSet<Transform>();

        foreach (var pb in group)
        {
            Transform root = GetRoot(pb);

            foreach (var ignored in GetIgnored(pb))
            {
                if (ignored != null &&
                    IsWithin(ignored, root))
                {
                    ignoredTransforms.Add(ignored);
                }
            }
        }

        GameObject groupObject = CreateObject(
            groupName,
            groupParent
        );

        Transform groupTransform =
            groupObject.transform;

        GameObject holder = CreateObject(
            holderName,
            folder
        );

        // 先复制代表组件的完整参数。
        VRCPhysBone newPB = CopyPhysBone(
            source,
            holder
        );

        foreach (Transform boneRoot in roots)
        {
            Transform oldParent = boneRoot.parent;

            Vector3 localPosition =
                boneRoot.localPosition;

            Quaternion localRotation =
                boneRoot.localRotation;

            Vector3 localScale =
                boneRoot.localScale;

            Vector3 worldPosition =
                boneRoot.position;

            Quaternion worldRotation =
                boneRoot.rotation;

            Undo.SetTransformParent(
                boneRoot,
                groupTransform,
                "整理附属骨骼"
            );

            Undo.RecordObject(
                boneRoot,
                "调整骨骼变换"
            );

            if (oldParent == groupParent)
            {
                // 同父级整理时，由于 Group 为单位变换，
                // 可以保留原始局部变换。
                boneRoot.localPosition = localPosition;
                boneRoot.localRotation = localRotation;
                boneRoot.localScale = localScale;
            }
            else
            {
                // 强劲模式跨父级时，
                // 使用 Undo.SetTransformParent 保留世界变换，
                // 再恢复世界位置和旋转。
                boneRoot.SetPositionAndRotation(
                    worldPosition,
                    worldRotation
                );
            }
        }

        Undo.RecordObject(
            newPB,
            "设置合并动骨"
        );

        // 永远使用新建的 Group。
        // 不直接使用 Head 等身体骨骼。
        newPB.rootTransform = groupTransform;

        ConfigureMergedPhysBone(
            newPB,
            ignoredTransforms
        );

        foreach (var oldPB in group)
        {
            if (oldPB != null)
            {
                Undo.DestroyObjectImmediate(oldPB);
            }
        }

        EditorUtility.SetDirty(newPB);

        Debug.Log(
            $"[PhysBone] 合并成功：{holder.name}，" +
            $"{group.Count} → 1",
            holder
        );

        return true;
    }

    // ========================================
    // 配置合并后的 PhysBone
    // ========================================

    private static void ConfigureMergedPhysBone(
        VRCPhysBone pb,
        HashSet<Transform> ignoredTransforms)
    {
        using (var so = new SerializedObject(pb))
        {
            var multiChild = so.FindProperty(
                "multiChildType"
            );

            var ignored = so.FindProperty(
                "ignoreTransforms"
            );

            if (multiChild == null || ignored == null)
            {
                throw new InvalidOperationException(
                    "无法读取 PhysBone 的计算链设置。"
                );
            }

            int ignoreIndex = Array.FindIndex(
                multiChild.enumNames,
                name => string.Equals(
                    name,
                    "Ignore",
                    StringComparison.OrdinalIgnoreCase
                )
            );

            if (ignoreIndex < 0)
            {
                throw new InvalidOperationException(
                    "未找到 Multi-Child Type 的 Ignore 模式。"
                );
            }

            multiChild.enumValueIndex = ignoreIndex;

            ignored.ClearArray();

            foreach (Transform target in ignoredTransforms)
            {
                if (target == null)
                    continue;

                int index = ignored.arraySize;

                ignored.InsertArrayElementAtIndex(index);

                ignored
                    .GetArrayElementAtIndex(index)
                    .objectReferenceValue = target;
            }

            so.ApplyModifiedProperties();
        }
    }

    // ========================================
    // 根据参数自动分组
    // ========================================

    private static List<List<VRCPhysBone>> GroupByConfig(
        IEnumerable<VRCPhysBone> bones,
        CompareMode mode)
    {
        var result =
            new List<List<VRCPhysBone>>();

        foreach (var pb in bones)
        {
            if (pb == null)
                continue;

            var matching = result.FirstOrDefault(
                group =>
                    IsSameConfig(
                        group[0],
                        pb,
                        mode
                    )
            );

            if (matching != null)
            {
                matching.Add(pb);
            }
            else
            {
                result.Add(
                    new List<VRCPhysBone> { pb }
                );
            }
        }

        return result;
    }

    // ========================================
    // 参数比较
    // ========================================

    private static bool IsSameConfig(
        VRCPhysBone a,
        VRCPhysBone b,
        CompareMode mode)
    {
        if (a == null || b == null)
            return false;

        using (var sa = new SerializedObject(a))
        using (var sb = new SerializedObject(b))
        {
            if (mode == CompareMode.CollisionOnly)
            {
                if (sa.FindProperty("radius") == null ||
                    sa.FindProperty("allowCollision") == null ||
                    sa.FindProperty("colliders") == null)
                {
                    throw new InvalidOperationException(
                        "无法识别 Collision 参数。"
                    );
                }
            }
            else
            {
                if (sa.FindProperty("pull") == null ||
                    sa.FindProperty("integrationType") == null)
                {
                    throw new InvalidOperationException(
                        "无法识别 SDK 的 Forces 参数。"
                    );
                }
            }

            string integration = GetEnumName(
                sa.FindProperty("integrationType")
            );

            string limit = GetEnumName(
                sa.FindProperty("limitType")
            );

            var property = sa.GetIterator();

            bool enterChildren = true;

            while (property.Next(enterChildren))
            {
                enterChildren = false;

                string name = property.name;

                switch (name)
                {
                    case "m_ObjectHideFlags":
                    case "m_CorrespondingSourceObject":
                    case "m_PrefabInstance":
                    case "m_PrefabAsset":
                    case "m_GameObject":
                    case "m_Script":
                    case "m_Name":
                    case "m_EditorClassIdentifier":
                    case "rootTransform":
                    case "ignoreTransforms":
                        continue;
                }

                bool shouldCompare = false;

                switch (mode)
                {
                    case CompareMode.Strict:
                        shouldCompare = true;
                        break;

                    case CompareMode.ForcesOnly:
                        shouldCompare = IsForceProperty(
                            name,
                            integration
                        );
                        break;

                    case CompareMode.ForcesAndLimits:
                        shouldCompare =
                            IsForceProperty(name, integration) ||
                            IsLimitProperty(name, limit) ||
                            IsStructuralProperty(name);
                        break;

                    case CompareMode.CollisionOnly:
                        shouldCompare =
                            IsCollisionProperty(name);
                        break;
                }

                if (!shouldCompare)
                    continue;

                SerializedProperty other =
                    sb.FindProperty(property.propertyPath);

                if (other == null)
                    return false;

                // Collider 引用相同时，
                // 不因为列表顺序不同而拆成两组。
                if (name == "colliders")
                {
                    if (!SameColliderList(property, other))
                        return false;

                    continue;
                }

                if (!CompareProperty(property, other))
                    return false;
            }

            return true;
        }
    }

    // ========================================
    // Forces 字段
    // ========================================

    private static bool IsForceProperty(
        string name,
        string integration)
    {
        if (name == "integrationType")
            return true;

        if (StartsWith(name, "pull") ||
            StartsWith(name, "spring") ||
            StartsWith(name, "momentum") ||
            StartsWith(name, "gravity") ||
            StartsWith(name, "immobile"))
        {
            return true;
        }

        if (StartsWith(name, "stiffness"))
        {
            return !string.Equals(
                integration,
                "Simplified",
                StringComparison.OrdinalIgnoreCase
            );
        }

        return false;
    }

    // ========================================
    // Limits 字段
    // ========================================

    private static bool IsLimitProperty(
        string name,
        string limit)
    {
        if (name == "limitType")
            return true;

        if (string.Equals(
            limit,
            "None",
            StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // 非 Polar 模式不比较未使用的 Yaw 参数。
        if (StartsWith(name, "maxAngleZ"))
        {
            return string.Equals(
                limit,
                "Polar",
                StringComparison.OrdinalIgnoreCase
            );
        }

        return StartsWith(name, "limit") ||
               StartsWith(name, "maxAngle");
    }

    // ========================================
    // Collision 字段
    // ========================================

    private static bool IsCollisionProperty(string name)
    {
        return StartsWith(name, "radius") ||
               StartsWith(name, "collision") ||
               StartsWith(name, "collider") ||
               StartsWith(name, "allowCollision");
    }

    // ========================================
    // 普通模式必要的结构参数
    // ========================================

    private static bool IsStructuralProperty(string name)
    {
        switch (name)
        {
            case "m_Enabled":
            case "version":
            case "endpointPosition":
            case "multiChildType":
            case "ignoreOtherPhysBones":
            case "isAnimated":
            case "resetWhenDisabled":
            case "parameter":
                return true;

            default:
                return false;
        }
    }

    private static bool StartsWith(
        string value,
        string prefix)
    {
        return value.StartsWith(
            prefix,
            StringComparison.OrdinalIgnoreCase
        );
    }

    // ========================================
    // Collider 列表比较
    // ========================================

    private static bool SameColliderList(
        SerializedProperty a,
        SerializedProperty b)
    {
        if (!a.isArray || !b.isArray)
            return SerializedProperty.DataEquals(a, b);

        var listA = new HashSet<Object>();
        var listB = new HashSet<Object>();

        for (int i = 0; i < a.arraySize; i++)
        {
            Object item = a
                .GetArrayElementAtIndex(i)
                .objectReferenceValue;

            if (item != null)
                listA.Add(item);
        }

        for (int i = 0; i < b.arraySize; i++)
        {
            Object item = b
                .GetArrayElementAtIndex(i)
                .objectReferenceValue;

            if (item != null)
                listB.Add(item);
        }

        return listA.SetEquals(listB);
    }

    // ========================================
    // 序列化参数及曲线比较
    // ========================================

    private static bool CompareProperty(
        SerializedProperty a,
        SerializedProperty b)
    {
        if (a.propertyType != b.propertyType)
            return false;

        if (a.propertyType ==
            SerializedPropertyType.Float)
        {
            return SameFloat(
                a.floatValue,
                b.floatValue
            );
        }

        if (a.propertyType ==
            SerializedPropertyType.AnimationCurve)
        {
            return SameCurve(
                a.animationCurveValue,
                b.animationCurveValue
            );
        }

        return SerializedProperty.DataEquals(a, b);
    }

    private static bool SameCurve(
        AnimationCurve a,
        AnimationCurve b)
    {
        int countA = a == null ? 0 : a.length;
        int countB = b == null ? 0 : b.length;

        if (countA != countB)
            return false;

        if (countA == 0)
            return true;

        if (a.preWrapMode != b.preWrapMode ||
            a.postWrapMode != b.postWrapMode)
        {
            return false;
        }

        Keyframe[] keysA = a.keys;
        Keyframe[] keysB = b.keys;

        for (int i = 0; i < countA; i++)
        {
            Keyframe ka = keysA[i];
            Keyframe kb = keysB[i];

            if (!SameFloat(ka.time, kb.time) ||
                !SameFloat(ka.value, kb.value) ||
                !SameFloat(ka.inTangent, kb.inTangent) ||
                !SameFloat(ka.outTangent, kb.outTangent) ||
                !SameFloat(ka.inWeight, kb.inWeight) ||
                !SameFloat(ka.outWeight, kb.outWeight) ||
                ka.weightedMode != kb.weightedMode)
            {
                return false;
            }
        }

        return true;
    }

    private static bool SameFloat(float a, float b)
    {
        return a.Equals(b) ||
               Mathf.Approximately(a, b);
    }

    private static string GetEnumName(
        SerializedProperty property)
    {
        if (property == null ||
            property.propertyType !=
                SerializedPropertyType.Enum)
        {
            return "";
        }

        int index = property.enumValueIndex;

        if (index < 0 ||
            index >= property.enumNames.Length)
        {
            return "";
        }

        return property.enumNames[index];
    }

    // ========================================
    // 安全检查
    // ========================================

    private string GetRejectReason(
        VRCPhysBone pb,
        Transform avatarRoot,
        List<VRCPhysBone> allBones,
        ProtectionData protection,
        bool forMerge,
        bool strong)
    {
        if (pb == null)
            return "组件不存在";

        Transform boneRoot = GetRoot(pb);

        if (boneRoot == null)
            return "没有实际 Root Transform";

        if (!IsWithin(boneRoot, avatarRoot) ||
            !IsWithin(pb.transform, avatarRoot))
        {
            return "组件或实际骨骼不属于当前 Avatar";
        }

        if (boneRoot == avatarRoot ||
            boneRoot.parent == null)
        {
            return "不能处理 Avatar 根节点";
        }

        if (protection.bodyBones.Contains(boneRoot))
        {
            return "属于身体骨架，已保护";
        }

        if (protection.protectedComponents.Contains(pb))
        {
            return "存在 PhysBone 动画绑定或组件引用";
        }

        if (!IsActiveBranch(boneRoot, avatarRoot) ||
            !IsActiveBranch(pb.transform, avatarRoot))
        {
            return "骨骼或组件处于隐藏状态";
        }

        if (protection.activationTransforms.Any(t =>
            t != avatarRoot &&
            (
                IsWithin(pb.transform, t) ||
                IsWithin(boneRoot, t)
            )))
        {
            return "存在原有部件开关动画";
        }

        // 提取不涉及骨骼重组，
        // 因此无需检查其他合并条件。
        if (!forMerge)
            return null;

        if (!pb.enabled)
            return "组件处于禁用状态";

        if (protectAnimationPaths &&
            protection.animatedTransforms.Any(t =>
                IsWithin(t, boneRoot)))
        {
            return "骨骼或子骨骼存在动画绑定";
        }

        if (strong && protectAnimationPaths)
        {
            // 强劲合并会跨父级，
            // 防止脱离具有动画的原始中间父节点。
            Transform current = boneRoot.parent;

            while (current != null &&
                   current != protection.head)
            {
                if (protection.animatedTransforms.Contains(
                    current))
                {
                    return "原始中间父节点存在动画";
                }

                current = current.parent;
            }
        }

        using (var so = new SerializedObject(pb))
        {
            var parameter = so.FindProperty("parameter");

            if (parameter != null &&
                !string.IsNullOrEmpty(parameter.stringValue))
            {
                return "存在独立 PhysBone Parameter";
            }

            if (!strong)
            {
                string multiChild = GetEnumName(
                    so.FindProperty("multiChildType")
                );

                if (multiChild != "Ignore" &&
                    boneRoot
                        .GetComponentsInChildren<Transform>(true)
                        .Any(t => t.childCount > 1))
                {
                    return "存在特殊多分支计算方式";
                }
            }
        }

        if (GetIgnored(pb).Any(t => t == boneRoot))
            return "Ignore 列表包含实际根骨骼";

        if (CountTransforms(boneRoot) > 127)
            return "骨骼链数量超过当前分组上限";

        // 保护相互嵌套的 PhysBone，
        // 避免将原始父子骨骼拆成同级骨骼。
        foreach (var other in allBones)
        {
            if (other == null || other == pb)
                continue;

            Transform otherRoot = GetRoot(other);

            if (otherRoot == null)
                continue;

            if (IsWithin(boneRoot, otherRoot) ||
                IsWithin(otherRoot, boneRoot))
            {
                return "与其他 PhysBone 的根骨骼发生嵌套";
            }
        }

        return null;
    }

    // ========================================
    // 身体骨骼及动画保护
    // ========================================

    private static ProtectionData BuildProtectionData(
        GameObject avatar)
    {
        var data = new ProtectionData();

        Transform avatarRoot = avatar.transform;

        data.bodyBones.Add(avatarRoot);

        var animatorRoots =
            new HashSet<Transform> { avatarRoot };

        foreach (Animator animator in avatar
            .GetComponentsInChildren<Animator>(true))
        {
            animatorRoots.Add(animator.transform);

            if (animator.avatar == null ||
                !animator.avatar.isValid ||
                !animator.isHuman)
            {
                continue;
            }

            data.hasHumanoid = true;

            Transform head = animator.GetBoneTransform(
                HumanBodyBones.Head
            );

            if (data.head == null && head != null)
            {
                data.head = head;
            }

            for (int i = 0;
                i < (int)HumanBodyBones.LastBone;
                i++)
            {
                Transform bone = animator.GetBoneTransform(
                    (HumanBodyBones)i
                );

                ProtectAncestors(
                    bone,
                    avatarRoot,
                    data.bodyBones
                );
            }
        }

        foreach (Animation animation in avatar
            .GetComponentsInChildren<Animation>(true))
        {
            animatorRoots.Add(animation.transform);
        }

        // 在缺少 Humanoid 映射时，
        // 使用常见身体骨骼名称作为辅助保护。
        var bodyNames = new HashSet<string>(
            Enum.GetNames(typeof(HumanBodyBones))
                .Select(NormalizeName)
        );

        bodyNames.UnionWith(new[]
        {
            "pelvis",
            "hips",
            "spine",
            "chest",
            "upperchest",
            "neck",
            "head"
        });

        foreach (Transform t in avatar
            .GetComponentsInChildren<Transform>(true))
        {
            string name = NormalizeName(t.name);

            if (name.StartsWith("mixamorig"))
            {
                name = name.Substring(
                    "mixamorig".Length
                );
            }

            if (name == "jbipchead")
                name = "head";

            if (bodyNames.Contains(name))
            {
                ProtectAncestors(
                    t,
                    avatarRoot,
                    data.bodyBones
                );
            }

            if (data.head == null &&
                name == "head")
            {
                data.head = t;
            }
        }

        var clips = EditorUtility.CollectDependencies(
                new Object[] { avatar }
            )
            .OfType<AnimationClip>()
            .Distinct();

        foreach (AnimationClip clip in clips)
        {
            var bindings = AnimationUtility
                .GetCurveBindings(clip)
                .Concat(
                    AnimationUtility
                        .GetObjectReferenceCurveBindings(clip)
                );

            foreach (var binding in bindings)
            {
                foreach (Transform animatorRoot
                    in animatorRoots)
                {
                    Transform animated =
                        string.IsNullOrEmpty(binding.path)
                            ? animatorRoot
                            : animatorRoot.Find(binding.path);

                    if (animated == null)
                        continue;

                    data.animatedTransforms.Add(animated);

                    if (binding.type == typeof(GameObject) &&
                        binding.propertyName == "m_IsActive")
                    {
                        data.activationTransforms.Add(animated);
                    }

                    if (binding.type != null &&
                        binding.type.IsAssignableFrom(
                            typeof(VRCPhysBone)))
                    {
                        foreach (var pb in animated
                            .GetComponents<VRCPhysBone>())
                        {
                            data.protectedComponents.Add(pb);
                        }
                    }
                }
            }
        }

        // 保护被其他组件直接引用的 PhysBone。
        foreach (Component component in avatar
            .GetComponentsInChildren<Component>(true))
        {
            if (component == null)
                continue;

            using (var so = new SerializedObject(component))
            {
                var property = so.GetIterator();

                while (property.Next(true))
                {
                    if (property.propertyType !=
                        SerializedPropertyType.ObjectReference)
                    {
                        continue;
                    }

                    if (property.objectReferenceValue
                        is VRCPhysBone referencedPB &&
                        referencedPB != component)
                    {
                        data.protectedComponents.Add(
                            referencedPB
                        );
                    }
                }
            }
        }

        return data;
    }

    private static void ProtectAncestors(
        Transform bone,
        Transform avatarRoot,
        HashSet<Transform> protectedBones)
    {
        if (!IsWithin(bone, avatarRoot))
            return;

        while (bone != null)
        {
            protectedBones.Add(bone);

            if (bone == avatarRoot)
                break;

            bone = bone.parent;
        }
    }

    private static string NormalizeName(string name)
    {
        return new string(
            name.Where(char.IsLetterOrDigit)
                .ToArray()
        ).ToLowerInvariant();
    }

    // ========================================
    // 批量提取
    // ========================================

    private int ExtractAll(
        Transform avatarRoot,
        Transform scope,
        Transform folder,
        ProtectionData protection,
        Transform headLimit)
    {
        int extracted = 0;

        var allBones = avatarRoot
            .GetComponentsInChildren<VRCPhysBone>(true)
            .ToList();

        foreach (var pb in allBones)
        {
            if (pb == null)
                continue;

            Transform boneRoot = GetRoot(pb);

            // 不再跳过已经设置 Root Transform 的组件。

            // 只跳过本次已经整理好的组件，
            // 避免合并后立即重复提取。
            if (IsWithin(pb.transform, folder))
            {
                LogSkip(pb, "本次操作中已经完成整理");
                continue;
            }

            if (!IsWithin(boneRoot, scope))
            {
                LogSkip(pb, "实际根骨骼不在指定范围内");
                continue;
            }

            if (headLimit != null &&
                !IsWithin(boneRoot, headLimit))
            {
                LogSkip(pb, "不属于头发处理范围");
                continue;
            }

            string reason = GetRejectReason(
                pb,
                avatarRoot,
                allBones,
                protection,
                false,
                false
            );

            if (!string.IsNullOrEmpty(reason))
            {
                LogSkip(pb, reason);
                continue;
            }

            ExtractComponent(pb, folder);

            extracted++;
        }

        return extracted;
    }

    // ========================================
    // 单独提取
    // ========================================

    private void ExtractSelected()
    {
        if (targetRoot == null ||
            selectedPhysBone == null ||
            EditorUtility.IsPersistent(targetRoot))
        {
            return;
        }

        Transform avatarRoot = targetRoot.transform;

        VRCPhysBone source = selectedPhysBone;

        var allBones = targetRoot
            .GetComponentsInChildren<VRCPhysBone>(true)
            .ToList();

        ProtectionData protection =
            BuildProtectionData(targetRoot);

        string reason = GetRejectReason(
            source,
            avatarRoot,
            allBones,
            protection,
            false,
            false
        );

        if (!string.IsNullOrEmpty(reason))
        {
            LogSkip(source, reason);

            EditorUtility.DisplayDialog(
                "无法提取",
                reason,
                "确定"
            );

            return;
        }

        if (allBones.Any(pb =>
            IsWithin(avatarRoot, GetRoot(pb))))
        {
            EditorUtility.DisplayDialog(
                "无法提取",
                "存在覆盖 Avatar 根节点的 PhysBone。",
                "确定"
            );

            return;
        }

        Undo.IncrementCurrentGroup();

        int undoGroup = Undo.GetCurrentGroup();

        Undo.SetCurrentGroupName(
            "单独提取 PhysBone"
        );

        try
        {
            GameObject holder = ExtractComponent(
                source,
                avatarRoot
            );

            Undo.FlushUndoRecordObjects();

            Undo.CollapseUndoOperations(undoGroup);

            EditorSceneManager.MarkSceneDirty(
                targetRoot.scene
            );

            selectedPhysBone = null;

            Selection.activeGameObject = holder;

            EditorUtility.DisplayDialog(
                "提取成功",
                $"已创建：{holder.name}\n" +
                "原始骨骼未被移动。",
                "确定"
            );
        }
        catch (Exception e)
        {
            Undo.RevertAllDownToGroup(undoGroup);

            Debug.LogException(e);

            EditorUtility.DisplayDialog(
                "提取失败",
                e.Message,
                "确定"
            );
        }
    }

    private static GameObject ExtractComponent(
        VRCPhysBone source,
        Transform destination)
    {
        // 已设置 Root Transform 时，
        // 继续使用原来的实际控制骨骼。
        Transform boneRoot = GetRoot(source);

        GameObject holder = CreateObject(
            boneRoot.name + "_PB",
            destination
        );

        VRCPhysBone newPB = CopyPhysBone(
            source,
            holder
        );

        Undo.RecordObject(
            newPB,
            "设置 Root Transform"
        );

        newPB.rootTransform = boneRoot;

        EditorUtility.SetDirty(newPB);

        Undo.DestroyObjectImmediate(source);

        Debug.Log(
            $"[PhysBone] 提取成功：{boneRoot.name}",
            holder
        );

        return holder;
    }

    // ========================================
    // Ignore Transforms
    // ========================================

    private static List<Transform> GetIgnored(
        VRCPhysBone pb)
    {
        var result = new List<Transform>();

        using (var so = new SerializedObject(pb))
        {
            SerializedProperty property =
                so.FindProperty("ignoreTransforms");

            if (property == null || !property.isArray)
                return result;

            for (int i = 0; i < property.arraySize; i++)
            {
                Transform ignored = property
                    .GetArrayElementAtIndex(i)
                    .objectReferenceValue as Transform;

                if (ignored != null)
                    result.Add(ignored);
            }
        }

        return result;
    }

    // ========================================
    // 骨骼数量分批
    // ========================================

    private static int CountTransforms(Transform root)
    {
        return root
            .GetComponentsInChildren<Transform>(true)
            .Length;
    }

    private static List<List<VRCPhysBone>> SplitGroups(
        List<VRCPhysBone> bones)
    {
        var result =
            new List<List<VRCPhysBone>>();

        var current =
            new List<VRCPhysBone>();

        int count = 0;

        foreach (var pb in bones)
        {
            int boneCount = CountTransforms(
                GetRoot(pb)
            );

            if (current.Count > 0 &&
                count + boneCount > 127)
            {
                result.Add(current);

                current = new List<VRCPhysBone>();

                count = 0;
            }

            current.Add(pb);

            count += boneCount;
        }

        if (current.Count > 0)
        {
            result.Add(current);
        }

        return result;
    }

    // ========================================
    // 通用方法
    // ========================================

    private static Transform GetRoot(VRCPhysBone pb)
    {
        if (pb == null)
            return null;

        return pb.rootTransform != null
            ? pb.rootTransform
            : pb.transform;
    }

    private static bool IsWithin(
        Transform target,
        Transform parent)
    {
        return target != null &&
               parent != null &&
               (
                   target == parent ||
                   target.IsChildOf(parent)
               );
    }

    private static bool IsActiveBranch(
        Transform target,
        Transform avatarRoot)
    {
        Transform current = target;

        while (current != null &&
               current != avatarRoot)
        {
            if (!current.gameObject.activeSelf ||
                current.CompareTag("EditorOnly"))
            {
                return false;
            }

            current = current.parent;
        }

        return current == avatarRoot;
    }

    private static void LogSkip(
        VRCPhysBone pb,
        string reason)
    {
        if (pb == null)
            return;

        Transform root = GetRoot(pb);

        Debug.Log(
            $"[PhysBone] 跳过：" +
            $"{(root != null ? root.name : pb.name)} | " +
            reason,
            pb
        );
    }

    private static GameObject CreateObject(
        string baseName,
        Transform parent)
    {
        string name = baseName;

        int index = 1;

        while (parent.Cast<Transform>().Any(
            child => child.name == name))
        {
            name = $"{baseName}_{index++}";
        }

        GameObject go = new GameObject(name);

        go.transform.SetParent(parent, false);

        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;

        Undo.RegisterCreatedObjectUndo(
            go,
            "创建 PhysBone 容器"
        );

        return go;
    }

    private static VRCPhysBone CopyPhysBone(
        VRCPhysBone source,
        GameObject destination)
    {
        if (!ComponentUtility.CopyComponent(source) ||
            !ComponentUtility.PasteComponentAsNew(destination))
        {
            throw new InvalidOperationException(
                $"复制 PhysBone 失败：{source.name}"
            );
        }

        VRCPhysBone result =
            destination.GetComponent<VRCPhysBone>();

        if (result == null)
        {
            throw new InvalidOperationException(
                "复制组件后未找到 PhysBone。"
            );
        }

        return result;
    }

    private static List<int> GetHierarchyPath(
        Transform root,
        Transform target)
    {
        var path = new List<int>();

        Transform current = target;

        while (current != null && current != root)
        {
            path.Add(current.GetSiblingIndex());

            current = current.parent;
        }

        path.Reverse();

        return path;
    }

    private static Transform ResolveHierarchyPath(
        Transform root,
        List<int> path)
    {
        Transform current = root;

        foreach (int index in path)
        {
            current = current.GetChild(index);
        }

        return current;
    }
}

public sealed class PhysBoneMerger : BeiJiangToolWindow
{
    protected override BeiJiangToolModule CreateModule() => new PhysBoneMergerModule();
    protected override Vector2 MinimumWindowSize => new Vector2(440, 550);
    [MenuItem("北酱工具/自动合并 PhysBone")]
    public static void ShowWindow()
    {
        GetWindow<PhysBoneMerger>("PhysBone 优化工具");
    }
}
#endif
