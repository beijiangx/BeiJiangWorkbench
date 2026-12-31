#if UNITY_EDITOR
using System;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using BeiJiangTools.Workbench;
using nadena.dev.modular_avatar.core;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

[InitializeOnLoad]
internal static class BJSingleToggle
{
    static BJSingleToggle() { BeiJiangWorkbench.SingleToggleAction = Run; }

    private static ModularAvatarMenuItem FindExisting(VRCAvatarDescriptor avatar, GameObject part)
    {
        ModularAvatarMenuItem found = null;
        foreach (var toggle in avatar.GetComponentsInChildren<ModularAvatarObjectToggle>(true))
        {
            if (toggle.Objects == null) continue;
            foreach (var entry in toggle.Objects)
            {
                if (entry.Object == null || entry.Object.Get(toggle) != part) continue;
                var menu = toggle.GetComponent<ModularAvatarMenuItem>();
                if (found || toggle.Objects.Count != 1 || !menu || menu.Control == null ||
                    menu.Control.type != VRCExpressionsMenu.Control.ControlType.Toggle ||
                    !toggle.GetComponent<ModularAvatarMenuInstaller>())
                    throw new InvalidOperationException("已有其他 MA 开关控制该物品，已保留原设置");
                found = menu;
            }
        }
        return found;
    }

    private static ModularAvatarMenuItem Create(VRCAvatarDescriptor root, GameObject part)
    {
        var holder = new GameObject(GameObjectUtility.GetUniqueNameForSibling(root.transform, part.name+" 开关"));
        Undo.RegisterCreatedObjectUndo(holder,"创建单独开关");
        holder.transform.SetParent(root.transform,false);
        var menu = Undo.AddComponent<ModularAvatarMenuItem>(holder);
        var toggle = Undo.AddComponent<ModularAvatarObjectToggle>(holder);
        Undo.AddComponent<ModularAvatarMenuInstaller>(holder);
        Undo.RecordObjects(new UnityEngine.Object[]{menu,toggle},"配置单独开关");
        menu.Control = new VRCExpressionsMenu.Control
        {
            name=part.name,
            type=VRCExpressionsMenu.Control.ControlType.Toggle,
            parameter=new VRCExpressionsMenu.Control.Parameter { name="BJ_"+Guid.NewGuid().ToString("N") },
            value=1f
        };
        menu.automaticValue=true;
        menu.isDefault=false;
        menu.isSaved=true;
        menu.isSynced=true;
        toggle.Objects = new List<ToggledObject>
        {
            new ToggledObject { Object=new AvatarObjectReference(part), Active=!part.activeSelf }
        };
        if (toggle.Objects[0].Object.Get(toggle)!=part)
            throw new InvalidOperationException("无法唯一定位目标，请检查层级路径");
        EditorUtility.SetDirty(menu);
        EditorUtility.SetDirty(toggle);
        return menu;
    }

    private static string Run(BJIconStudioModule studio)
    {
        var selection = Selection.gameObjects.ToArray();
        var pairs = new Dictionary<GameObject,Component>();
        int created=0, reused=0, skipped=0;
        Undo.IncrementCurrentGroup();
        int batch=Undo.GetCurrentGroup();
        try
        {
            foreach (var part in selection)
            {
                Undo.IncrementCurrentGroup();
                int step=Undo.GetCurrentGroup();
                try
                {
                    if (!part || EditorUtility.IsPersistent(part) || !part.scene.IsValid())
                        throw new InvalidOperationException("请选场景部件");
                    var root=part.GetComponentInParent<VRCAvatarDescriptor>(true);
                    if (!root || root.gameObject==part || part.GetComponent<ModularAvatarMenuItem>())
                        throw new InvalidOperationException("请选择 Avatar 内的物品");
                    var animator=root.GetComponent<Animator>();
                    if (animator && animator.avatar && animator.avatar.isValid && animator.isHuman)
                        for(int i=0;i<(int)HumanBodyBones.LastBone;i++)
                        {
                            var bone=animator.GetBoneTransform((HumanBodyBones)i);
                            if (bone && bone.IsChildOf(part.transform))
                                throw new InvalidOperationException("已跳过身体骨骼及其上级");
                        }
                    var menu=FindExisting(root,part);
                    if (menu) reused++;
                    else { menu=Create(root,part); created++; }
                    pairs[part]=menu;
                }
                catch(Exception ex)
                {
                    Undo.RevertAllDownToGroup(step);
                    skipped++;
                    Debug.LogWarning("[北酱单独开关] "+(part ? part.name : "对象")+" · "+ex.Message,part);
                }
            }
        }
        finally
        {
            Undo.FlushUndoRecordObjects();
            Undo.CollapseUndoOperations(batch);
            Undo.SetCurrentGroupName("生成 MA 单独开关");
        }
        string message=$"新建 {created}，复用 {reused}，跳过 {skipped}"+(skipped>0?"（见 Console）":"");
        studio.QueueSwitches(pairs,message);
        return message;
    }
}
#endif
