#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using nadena.dev.modular_avatar.core;
using VRC.SDK3.Avatars.Components;
using BeiJiangTools.Workbench;

[InitializeOnLoad]
internal static class BeiJiangBindHead
{
    static BeiJiangBindHead() => BeiJiangWorkbench.BindHeadAction = Run;

    private static string Run()
    {
        var obj = Selection.activeGameObject;
        if (!obj || EditorUtility.IsPersistent(obj) || !obj.scene.IsValid() || Selection.gameObjects.Length != 1)
            return "请在层级里选中一个饰品";
        var root = obj.GetComponentInParent<VRCAvatarDescriptor>(true);
        if (!root || root.gameObject == obj) return "请选择 Avatar 内的子物体";
        var animator = root.GetComponent<Animator>();
        if (!animator || !animator.avatar || !animator.avatar.isValid || !animator.isHuman)
            return "所属 Avatar 缺少有效的 Humanoid 骨架";
        Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
        if (!head || head.IsChildOf(obj.transform)) return "未找到 Head，或选中了 Head 本身及其上级";
        for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
            if (animator.GetBoneTransform((HumanBodyBones)i) == obj.transform)
                return "已跳过身体骨骼，请选中饰品";

        var proxy = obj.GetComponent<ModularAvatarBoneProxy>();
        var type = typeof(ModularAvatarBoneProxy);
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase;
        var prop = type.GetProperty("target", flags);
        var field = type.GetField("target", flags);
        bool setter = prop != null && prop.CanRead && prop.CanWrite && prop.PropertyType == typeof(Transform);
        if (!setter && (field == null || field.FieldType != typeof(Transform) || field.IsInitOnly))
            return "当前 MA 版本没有可用的 Target 接口";
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("MA 绑定 Head");
        try
        {
            if (!proxy) proxy = Undo.AddComponent<ModularAvatarBoneProxy>(obj);
            if (!proxy) throw new InvalidOperationException("无法添加 MA Bone Proxy");
            Undo.RegisterCompleteObjectUndo(proxy, "MA 绑定 Head");
            if (setter) prop.SetValue(proxy, head);
            else field.SetValue(proxy, head);
            var actual = (Transform)(setter ? prop.GetValue(proxy) : field.GetValue(proxy));
            if (actual != head) throw new InvalidOperationException("MA 未能解析 Head");
            if (PrefabUtility.IsPartOfPrefabInstance(proxy))
                PrefabUtility.RecordPrefabInstancePropertyModifications(proxy);
            EditorUtility.SetDirty(proxy);
            Undo.CollapseUndoOperations(group);
            return obj.name + " 已绑定 Head";
        }
        catch (Exception ex)
        {
            Undo.RevertAllDownToGroup(group);
            Debug.LogException(ex, obj);
            return "绑定失败，已撤销本次修改";
        }
    }
}
#endif
