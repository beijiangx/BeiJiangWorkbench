#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEditor;
using UnityEngine;
using nadena.dev.modular_avatar.core;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

public partial class MAMutualSwitchModule
{
    [SerializeField] private GameObject iconRoot;
    [SerializeField] private Color iconBackground = new Color(.82f,.86f,.97f,1);
    [SerializeField] private float iconYaw, iconElevation;
    [SerializeField] private bool includeHidden;
    private enum WriteMode { Overwrite, KeepOld, MissingOnly }
    [SerializeField] private WriteMode iconMode = WriteMode.Overwrite;
    [SerializeField] private float panX, panY;
    private const string GeneratedTag = "BeiJiang.MenuIcon.v1";
    [SerializeField] private bool transparent = true, showPreview = true, orthographic;
    [SerializeField] private float focal = 50f, zoom = 1f;
    [NonSerialized] private Texture2D shot;
    [NonSerialized] private int previewIndex, lastItem;
    [NonSerialized] private bool dirtyShot = true;
    [NonSerialized] private string previewError;
    private string iconReport;
    protected override void OnDisable()
    {
        ReleaseShot();
    }
    private void ReleaseShot()
    {
        if (shot) UnityEngine.Object.DestroyImmediate(shot);
        shot = null;
    }

    private ModularAvatarMenuItem[] MenuItems()
    {
        if (!iconRoot) return Array.Empty<ModularAvatarMenuItem>();
        return iconRoot.GetComponentsInChildren<ModularAvatarMenuItem>(true)
            .Where(m => m.transform.parent && (m.transform.parent.parent == iconRoot.transform || (m.transform.parent.parent && m.transform.parent.parent.parent == iconRoot.transform && (m.transform.parent.parent.name == "__BJ_AccessoryMenus" || m.transform.parent.name == "__BJ_配件子菜单"))) &&
                m.Control != null && m.Control.type == VRCExpressionsMenu.Control.ControlType.Toggle &&
                m.GetComponent<ModularAvatarObjectToggle>()).ToArray();
    }

    private GameObject[] GetTargets(ModularAvatarMenuItem item)
    {
        var toggle=item.GetComponent<ModularAvatarObjectToggle>();
        var targets=toggle.Objects.Where(o=>o.Active).Select(o=>o.Object.Get(toggle)).Distinct().ToArray();
        if(targets.Length==0) targets=toggle.Objects.Select(o=>o.Object.Get(toggle)).Distinct().ToArray();
        if(targets.Length==0 || targets.Any(g=>!g || g==iconRoot || !g.transform.IsChildOf(iconRoot.transform)))
            throw new InvalidOperationException("开启目标无效或不在当前互斥组内");
        return targets.Where(g=>!targets.Any(p=>p!=g && g.transform.IsChildOf(p.transform))).ToArray();
    }

    private void DrawCameraPreview()
    {
        showPreview = EditorGUILayout.Foldout(showPreview, "摄像机预览", true);
        if (!showPreview) return;
        var choices = MenuItems();
        if (choices.Length == 0)
        {
            ReleaseShot();
            dirtyShot = true;
            EditorGUILayout.HelpBox("选择互斥组总父级后即可预览。", MessageType.Info);
            return;
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            previewIndex = Mathf.Clamp(previewIndex,0,choices.Length-1);
            previewIndex = EditorGUILayout.Popup(previewIndex,
                choices.Select((m,i) => (i+1) + "  " + m.name).ToArray());
            using (new EditorGUI.DisabledScope(previewIndex==0))
                if (GUILayout.Button("◀",GUILayout.Width(30))) { previewIndex--; dirtyShot=true; }
            using (new EditorGUI.DisabledScope(previewIndex>=choices.Length-1))
                if (GUILayout.Button("▶",GUILayout.Width(30))) { previewIndex++; dirtyShot=true; }
            if (GUILayout.Button("刷新预览",GUILayout.Width(84))) dirtyShot = true;
            if (GUILayout.Button("重置镜头",GUILayout.Width(84)))
            {
                panX=panY=0f; focal=50f; zoom=1f; iconYaw=iconElevation=0; orthographic=false;
                dirtyShot=true;
            }
        }
        var item=choices[previewIndex];
        if (item.GetInstanceID()!=lastItem) dirtyShot=true;
        if (dirtyShot && Event.current.type==EventType.Repaint && !EditorApplication.isCompiling)
        {
            ReleaseShot();
            lastItem=item.GetInstanceID();
            dirtyShot=false;
            previewError=null;
            try
            {
                shot=RenderIcon(GetTargets(item));
                if (!shot) previewError="该槽位没有可拍摄的网格";
            }
            catch(Exception ex) { previewError=ex.Message; }
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.FlexibleSpace();
            Rect area=GUILayoutUtility.GetRect(256,256,GUILayout.Width(256),GUILayout.Height(256));
            if (shot) EditorGUI.DrawTextureTransparent(area,shot,ScaleMode.ScaleToFit);
            else GUI.Box(area,previewError ?? "等待预览");
            GUILayout.FlexibleSpace();
        }
    }
    private const string IconFolder = global::BeiJiangTools.Workbench.BJOutputPaths.Icons;

    private void DrawIconTools()
    {
        EditorGUILayout.Space(14);
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField("物品截图 · 菜单图标", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("将物品放入各目标空物体，再指定生成器创建的总父级（例如 衣服MA）。每项只拍摄它开启的物品。", MessageType.Info);
            using (new EditorGUILayout.HorizontalScope())
            {
                iconRoot = (GameObject)EditorGUILayout.ObjectField("互斥组总父级", iconRoot, typeof(GameObject), true);
                if (GUILayout.Button("使用选中对象", GUILayout.Width(102))) iconRoot = Selection.activeGameObject;
            }
            EditorGUI.BeginChangeCheck();
            iconYaw = EditorGUILayout.Slider("水平角度",iconYaw,-180,180);
            iconElevation = EditorGUILayout.Slider("俯视角度",iconElevation,-80,80);
            orthographic = EditorGUILayout.Toggle("正交投影",orthographic);
            using (new EditorGUI.DisabledScope(orthographic))
                focal = EditorGUILayout.Slider("焦距（mm）",focal,18f,120f);
            zoom = EditorGUILayout.Slider("画面缩放",zoom,.3f,2.5f);
            panX = EditorGUILayout.Slider("摄像机水平位置 (%)",panX,-100f,100f);
            panY = EditorGUILayout.Slider("摄像机垂直位置 (%)",panY,-100f,100f);
            transparent = EditorGUILayout.Toggle("透明背景",transparent);
            if (!transparent) iconBackground = EditorGUILayout.ColorField(new GUIContent("背景颜色"),iconBackground,true,false,false);
            includeHidden = EditorGUILayout.ToggleLeft("包含槽位内部隐藏的物品（槽位自身关闭时也可拍摄）",includeHidden);
            if (EditorGUI.EndChangeCheck()) dirtyShot=true;
            DrawCameraPreview();
            iconMode = (WriteMode)EditorGUILayout.Popup("生成方式", (int)iconMode,
                new[] { "重新生成并覆盖旧图标", "重新生成并保留旧 PNG", "只生成缺失的图标" });
            string folder = ModelFolder();
            EditorGUILayout.LabelField("保存到 " + folder, EditorStyles.wordWrappedMiniLabel);
            if (iconMode == WriteMode.Overwrite)
                EditorGUILayout.HelpBox("仅覆盖当前模型目录内本工具生成、已绑定的图标。旧版目录和外部图片会保留原文件。Ctrl+Z 无法还原 PNG 内容。", MessageType.Info);
            using (new EditorGUI.DisabledScope(!iconRoot || EditorUtility.IsPersistent(iconRoot) ||
                EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling))
                if (GUILayout.Button("一键截图并绑定菜单图标",GUILayout.Height(32)))
                {
                    CaptureIcons();
                    GUIUtility.ExitGUI();
                }
            if (!string.IsNullOrEmpty(iconReport)) EditorGUILayout.HelpBox(iconReport, MessageType.Info);
            if (AssetDatabase.IsValidFolder(folder) && GUILayout.Button("定位图标文件夹"))
                EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<DefaultAsset>(folder));
        }
    }

    private string ModelFolder()
    {
        if (!iconRoot) return IconFolder;
        var descriptor=iconRoot.GetComponentInParent<VRCAvatarDescriptor>(true);
        string name=descriptor ? descriptor.gameObject.name : iconRoot.transform.root.name;
        foreach (char bad in "<>:\"/\\|?*")
            name=name.Replace(bad,'_');
        name=new string(name.Select(ch => char.IsControl(ch) ? '_' : ch).ToArray()).Trim().TrimEnd('.');
        if (string.IsNullOrEmpty(name)) name="Avatar";
        if (name.StartsWith(".") || name.EndsWith("~") ||
            System.Text.RegularExpressions.Regex.IsMatch(name,@"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])($|\.)",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            name="_"+name.TrimEnd('~');
        return IconFolder+"/"+name;
    }

    private static void EnsureIconFolder(string folder)
    {
        global::BeiJiangTools.Workbench.BJOutputPaths.EnsureFolder(IconFolder);
        if (!AssetDatabase.IsValidFolder(folder))
            AssetDatabase.CreateFolder(IconFolder,Path.GetFileName(folder));
        if (!AssetDatabase.IsValidFolder(folder)) throw new IOException("无法创建目录 "+folder);
    }

    private static bool CanOverwrite(string path,string folder)
    {
        if (string.IsNullOrEmpty(path) || !path.EndsWith(".png",StringComparison.OrdinalIgnoreCase) ||
            Path.GetDirectoryName(path).Replace('\\','/')!=folder || !File.Exists(path)) return false;
        var ti=AssetImporter.GetAtPath(path) as TextureImporter;
        return ti && ti.userData==GeneratedTag;
    }

    private void CaptureIcons(ModularAvatarMenuItem[] only = null)
    {
        iconReport = "";
        var items = only ?? MenuItems();
        if (items.Length == 0) { iconReport = "未找到生成器的菜单项，请拖入总父级，不要选择菜单子物体或 Avatar 根节点。"; return; }
        int count = 0, existing = 0, skipped = 0, overwritten = 0;
        string folder=ModelFolder();
        var shared = new HashSet<Texture2D>(Resources.FindObjectsOfTypeAll<ModularAvatarMenuItem>()
            .Where(m => m && m.Control != null && m.Control.icon)
            .GroupBy(m => m.Control.icon).Where(g => g.Count()>1).Select(g => g.Key));
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("生成 MA 菜单图标");
        try
        {
            foreach (var item in items)
            {
                if (iconMode == WriteMode.MissingOnly && item.Control.icon) { existing++; continue; }
                try
                {
                    var targets = GetTargets(item);
                    var tex = RenderIcon(targets);
                    if (!tex) throw new InvalidOperationException("没有可截图的网格或材质");
                    string path;
                    try
                    {
                        EnsureIconFolder(folder);
                        string name = System.Text.RegularExpressions.Regex.Replace(targets[0].name, @"[^\p{L}\p{N}_-]", "_");
                        if (name.Length > 60) name = name.Substring(0,60);
                        string oldPath=item.Control.icon ? AssetDatabase.GetAssetPath(item.Control.icon) : "";
                        bool reuse=iconMode==WriteMode.Overwrite && !shared.Contains(item.Control.icon) && CanOverwrite(oldPath,folder);
                        path=reuse ? oldPath : AssetDatabase.GenerateUniqueAssetPath(folder + "/BJ_" + name + ".png");
                        byte[] bytes=tex.EncodeToPNG();
                        if (bytes==null || bytes.Length==0) throw new IOException("PNG 编码失败");
                        if (reuse)
                        {
                            byte[] previous=File.ReadAllBytes(path);
                            try { File.WriteAllBytes(path,bytes); }
                            catch { File.WriteAllBytes(path,previous); throw; }
                            overwritten++;
                        }
                        else
                        {
                            using (var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write))
                                output.Write(bytes,0,bytes.Length);
                        }
                    }
                    finally { UnityEngine.Object.DestroyImmediate(tex); }
                    AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
                    var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (!importer) throw new IOException("图标导入失败");
                    importer.userData=GeneratedTag;
                    importer.alphaSource = TextureImporterAlphaSource.FromInput;
                    importer.alphaIsTransparency = transparent;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.mipmapEnabled = false;
                    importer.maxTextureSize = 256;
                    importer.wrapMode = TextureWrapMode.Clamp;
                    importer.SaveAndReimport();
                    var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    if (!icon) throw new IOException("无法读取图标");
                    Undo.RegisterCompleteObjectUndo(item,"绑定 MA 图标");
                    item.Control.icon = icon;
                    EditorUtility.SetDirty(item);
                    if (PrefabUtility.IsPartOfPrefabInstance(item))
                        PrefabUtility.RecordPrefabInstancePropertyModifications(item);
                    count++;
                }
                catch (Exception ex)
                {
                    skipped++;
                    Debug.LogWarning("[北酱菜单图标] "+item.name+" 跳过 · "+ex.Message,item);
                }
            }
        }
        finally { Undo.CollapseUndoOperations(group); }
        iconReport = $"已绑定 {count} 项，覆盖 {overwritten} 张，保留已有图标 {existing} 项，空槽或异常 {skipped} 项。"+
            (skipped>0 ? "详情见 Console。" : "")+" Ctrl+Z 仅撤销绑定，不恢复 PNG。";
    }

    private Texture2D RenderIcon(GameObject[] slots)
    {
        var baked = new List<Mesh>();
        var parts = new List<(Mesh mesh, Matrix4x4 matrix, Material material, int index)>();
        var avatar = slots[0].GetComponentInParent<VRCAvatarDescriptor>(true);
        Quaternion orbit = (avatar ? avatar.transform.rotation : iconRoot.transform.rotation) *
            Quaternion.Euler(0,iconYaw,0) * Quaternion.Euler(iconElevation,180,0);
        Quaternion inverse = Quaternion.Inverse(orbit);
        Bounds box = default;
        bool first = true;
        try
        {
            foreach (var slot in slots)
            foreach (var renderer in slot.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled || renderer.forceRenderingOff) continue;
                bool hidden = false;
                for (var t=renderer.transform; t && t!=slot.transform; t=t.parent)
                    if (!t.gameObject.activeSelf) { hidden=true; break; }
                if (hidden && !includeHidden) continue;
                Mesh mesh;
                if (renderer is SkinnedMeshRenderer sk)
                {
                    if (!sk.sharedMesh) continue;
                    mesh = new Mesh {hideFlags=HideFlags.HideAndDontSave};
                    baked.Add(mesh);
                    sk.BakeMesh(mesh,false);
                    mesh.RecalculateBounds();
                }
                else if (renderer is MeshRenderer)
                {
                    var filter = renderer.GetComponent<MeshFilter>();
                    if (!filter || !filter.sharedMesh) continue;
                    mesh = filter.sharedMesh;
                }
                else continue;
                if (mesh.vertexCount==0 || mesh.subMeshCount==0) continue;
                Matrix4x4 matrix = renderer.transform.localToWorldMatrix;
                var mats = renderer.sharedMaterials;
                int before = parts.Count;
                for (int k=0;k<mats.Length;k++)
                    if (mats[k]) parts.Add((mesh,matrix,mats[k],Math.Min(k,mesh.subMeshCount-1)));
                if (before==parts.Count) continue;
                Bounds b=mesh.bounds;
                for(int n=0;n<8;n++)
                {
                    var point = new Vector3((n&1)==0?b.min.x:b.max.x,(n&2)==0?b.min.y:b.max.y,(n&4)==0?b.min.z:b.max.z);
                    point = inverse * matrix.MultiplyPoint3x4(point);
                    if(first) { box=new Bounds(point,Vector3.zero); first=false; }
                    else box.Encapsulate(point);
                }
            }
            if(first) return null;
            var preview = new PreviewRenderUtility();
            bool opened=false;
            try
            {

                preview.BeginPreview(new Rect(0,0,256,256),GUIStyle.none);
                opened=true;
                var cam=preview.camera;
                float span = Mathf.Max(.0001f,box.extents.x,box.extents.y)*1.14f;
                cam.orthographic=orthographic;
                cam.aspect=1f;
                cam.orthographicSize=span/zoom;
                cam.fieldOfView=2f*Mathf.Atan(12f/(focal*zoom))*Mathf.Rad2Deg;
                cam.clearFlags=CameraClearFlags.SolidColor;
                cam.backgroundColor=new Color(iconBackground.r,iconBackground.g,iconBackground.b,1f);
                float distance=box.extents.z + Mathf.Max(.003f,span*50f/12f);
                float halfFrame=orthographic ? cam.orthographicSize : distance*12f/(focal*zoom);
                Vector3 offset=new Vector3(panX,panY,0f)*(halfFrame/50f);
                cam.transform.SetPositionAndRotation(orbit*(box.center+offset-Vector3.forward*distance),orbit);
                cam.nearClipPlane=.001f;
                cam.farClipPlane=distance*3f;
                preview.ambientColor=new Color(.55f,.55f,.55f);
                preview.lights[0].intensity=1f;
                preview.lights[0].transform.rotation=orbit*Quaternion.Euler(28,-32,0);
                preview.lights[1].intensity=.45f;
                preview.lights[1].transform.rotation=orbit*Quaternion.Euler(-15,45,0);
                Color[] Pass(Color bg)
                {
                    var old = RenderTexture.active;
                    var rt = RenderTexture.GetTemporary(256,256,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
                    var cpu = new Texture2D(256,256,TextureFormat.RGBA32,false);
                    var previous = cam.targetTexture;
                    try
                    {
                        cam.targetTexture=rt;
                        cam.backgroundColor=bg;
                        foreach(var part in parts) preview.DrawMesh(part.mesh,part.matrix,part.material,part.index);
                        preview.Render();
                        RenderTexture.active=rt;
                        cpu.ReadPixels(new Rect(0,0,256,256),0,0,false);
                        return cpu.GetPixels();
                    }
                    finally
                    {
                        cam.targetTexture=previous;
                        RenderTexture.active=old;
                        RenderTexture.ReleaseTemporary(rt);
                        UnityEngine.Object.DestroyImmediate(cpu);
                    }
                }
                // Reconstruct coverage from two backgrounds even for shaders that mask alpha writes.
                var pixels=Pass(transparent ? Color.black : iconBackground);
                var white=transparent ? Pass(Color.white) : null;
                bool linear=QualitySettings.activeColorSpace==ColorSpace.Linear;
                for(int n=0;n<pixels.Length;n++)
                {
                    if (!transparent) { pixels[n].a=1; continue; }
                    Color b=linear ? pixels[n].linear : pixels[n];
                    Color w=linear ? white[n].linear : white[n];
                    float a=Mathf.Clamp01(1f-((w.r-b.r)+(w.g-b.g)+(w.b-b.b))/3f);
                    if(a<.005f) { pixels[n]=Color.clear; continue; }
                    Color rgb=b/a;
                    pixels[n]=linear ? rgb.gamma : rgb;
                    pixels[n].a=a;
                }
                var result=new Texture2D(256,256,TextureFormat.RGBA32,false) { hideFlags=HideFlags.HideAndDontSave };
                result.SetPixels(pixels);
                result.Apply(false,false);
                return result;
            }
            finally { try { if (opened) preview.EndPreview(); } finally { preview.Cleanup(); } }
        }
        finally { foreach(var mesh in baked) UnityEngine.Object.DestroyImmediate(mesh); }
    }
}
#endif
