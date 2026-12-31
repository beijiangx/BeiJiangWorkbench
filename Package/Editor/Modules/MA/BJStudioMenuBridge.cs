#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;
using nadena.dev.modular_avatar.core;
using VRC.SDK3.Avatars.Components;

[InitializeOnLoad]
internal static class BJStudioMenuBridge
{
    static BJStudioMenuBridge()
    {
        BJIconStudioModule.MenuType=typeof(ModularAvatarMenuItem);
        BJIconStudioModule.Match=Find;
        BJIconStudioModule.Assign=Assign;
    }
    private static Component Find(GameObject obj)
    {
        var root=obj.GetComponentInParent<VRCAvatarDescriptor>(true);
        if(!root) return null;
        ModularAvatarMenuItem found=null;
        foreach(var item in root.GetComponentsInChildren<ModularAvatarMenuItem>(true))
        {
            var toggle=item.GetComponent<ModularAvatarObjectToggle>();
            if(!toggle || toggle.Objects==null || item.Control==null) continue;
            foreach(var entry in toggle.Objects)
            {
                if((!entry.Active && toggle.Objects.Count!=1) || entry.Object==null || entry.Object.Get(toggle)!=obj) continue;
                if(found && found!=item) return null;
                found=item;
            }
        }
        return found;
    }
    private static void Assign(Component component,Texture2D icon)
    {
        var item=component as ModularAvatarMenuItem;
        if(!item || item.Control==null) throw new InvalidOperationException("菜单项未初始化");
        Undo.RegisterCompleteObjectUndo(item,"绑定图标");
        item.Control.icon=icon;
        if(PrefabUtility.IsPartOfPrefabInstance(item))
            PrefabUtility.RecordPrefabInstancePropertyModifications(item);
        EditorUtility.SetDirty(item);
    }
}
#endif
