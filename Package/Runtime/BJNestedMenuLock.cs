using UnityEngine;

[AddComponentMenu("北酱工具/嵌套菜单密码锁")]
[DisallowMultipleComponent]
public sealed class BJNestedMenuLock : MonoBehaviour, VRC.SDKBase.IEditorOnly
{
    public string password = "";
    public string path = "密码锁";
    public bool createMissingFolders;
    public Texture2D menuIcon;
    public string unlockName = "解锁";
    public Texture2D unlockIcon;
    public string parameter = "VRCEmote";
    [Range(1,255)] public int value = 100;
    public bool createIfMissing;
    public bool saveNew;
    public bool syncNew = true;
    public bool useFxFallback;
    public GameObject[] unlockObjects = new GameObject[0];
    public GameObject[] lockedObjects = new GameObject[0];
}
