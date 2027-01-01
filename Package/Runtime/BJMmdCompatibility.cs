using System.Collections.Generic;
using UnityEngine;
using VRC.SDKBase;

[AddComponentMenu("北酱工具/MMD 表情兼容")]
[DisallowMultipleComponent]
public sealed class BJMmdCompatibility : MonoBehaviour, IEditorOnly
{
    public string menuName = "MMD 模式";
    public bool useCustomIcon;
    public Texture2D customIcon;
    public Color iconColor = Color.white;
    public string parameter = "BJ_MMD";
    public bool saved;
    public bool synced = true;
    public bool autoExpressions = true;
    public SkinnedMeshRenderer face;
    public List<string> layers = new List<string>();
}
