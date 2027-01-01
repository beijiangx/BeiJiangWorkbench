using System;
using System.Collections.Generic;
using UnityEngine;
using VRC.SDKBase;
using nadena.dev.modular_avatar.core;

#if UNITY_EDITOR
using UnityEditor;
#endif

#region 眼睛材质切换器

[AddComponentMenu("北酱工具/眼睛材质切换器")]
[DisallowMultipleComponent]
public class BJMaterialSwitch : MonoBehaviour, IEditorOnly
{
    [Serializable]
    public class MaterialEntry
    {
        public Material material;
        public string menuName;
        public Texture2D icon;
    }

    public string menuName = "眼睛换色";
    public Texture2D menuIcon;
    public bool createSubMenu = true;

    public Renderer targetRenderer;
    public int materialSlot;

    public List<MaterialEntry> materials =
        new List<MaterialEntry>();

    public int defaultIndex;

    public string parameterName = "";

    public bool saved = true;
    public bool synced = true;

    public Camera iconCamera;
    public int iconResolution = 256;
    public Color iconBackground = Color.clear;
    public bool overwriteIcons = false;

    [HideInInspector]
    public string uniqueId;

#if UNITY_EDITOR

    private void Reset()
    {
        uniqueId = Guid.NewGuid()
            .ToString("N")
            .Substring(0, 10);

        // 自动添加菜单安装器，不使用强制依赖
        if (GetComponent<ModularAvatarMenuInstaller>() == null)
        {
            Undo.AddComponent<ModularAvatarMenuInstaller>(
                gameObject
            );
        }
    }

    private void OnValidate()
    {
        if (string.IsNullOrEmpty(uniqueId))
        {
            uniqueId = Guid.NewGuid()
                .ToString("N")
                .Substring(0, 10);
        }

        if (materials == null)
        {
            materials = new List<MaterialEntry>();
        }

        defaultIndex = Mathf.Clamp(
            defaultIndex,
            0,
            Mathf.Max(0, materials.Count - 1)
        );
    }

#endif
}

#endregion

