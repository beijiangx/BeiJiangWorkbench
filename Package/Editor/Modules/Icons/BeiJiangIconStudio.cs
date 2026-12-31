#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using BeiJiangTools.Workbench;

public sealed class BeiJiangIconStudio : BeiJiangToolWindow
{
    protected override BeiJiangToolModule CreateModule() => new BJIconStudioModule();
    protected override Vector2 MinimumWindowSize => new Vector2(490,550);
    [MenuItem("北酱工具/图标拍摄")]
    public static void Open() => GetWindow<BeiJiangIconStudio>("图标拍摄");
}

[Serializable]
[BeiJiangTool("studio","图标拍摄","材质与功能",31,"层级多选、独立取景、批量输出 PNG 与 MA 菜单绑定","北酱工具/图标拍摄")]
public sealed class BJIconStudioModule : BeiJiangToolModule
{
    public static Type MenuType;
    public static Func<GameObject,Component> Match;
    public static Action<Component,Texture2D> Assign;
    [Serializable] private sealed class Lens
    {
        public float yaw, elevation, x, y, focal=50f, zoom=1f;
        public bool ortho;
        public Lens Copy() => (Lens)MemberwiseClone();
    }
    [Serializable] private sealed class Entry
    {
        public GameObject obj;
        public Component menu;
        public bool enabled=true;
        public Lens lens=new Lens();
        public Texture2D output;
        public string note;
    }
    [SerializeField] private List<Entry> rows=new List<Entry>();
    [SerializeField] private int index;
    [SerializeField] private bool transparent=true, includeHidden, overwrite=true;
    [SerializeField] private Color iconBackground=new Color(.82f,.86f,.97f,1f);
    private const string IconFolder="Assets/BeiJiangMenuIcons";
    private const string GeneratedTag="BeiJiang.Studio.v1";
    [NonSerialized] private Texture2D shot;
    [NonSerialized] private bool refresh=true;
    [NonSerialized] private string warning, report;
    private Vector2 scroll;
    protected override void OnDisable() { ClearPreview(); }
    private void ClearPreview()
    {
        if(shot) UnityEngine.Object.DestroyImmediate(shot);
        shot=null;
        refresh=true;
    }
    private void SelectRow(int n)
    {
        index=Mathf.Clamp(n,0,Mathf.Max(0,rows.Count-1));
        ClearPreview();
        GUI.FocusControl(null);
        Repaint();
        GUIUtility.ExitGUI();
    }
    public bool HasQueuedSwitches { get; private set; }
    public void QueueSwitches(Dictionary<GameObject,Component> pairs,string message)
    {
        HasQueuedSwitches=pairs.Count>0;
        if (!HasQueuedSwitches) return;
        foreach (var row in rows) row.enabled=false;
        int first=-1;
        foreach (var pair in pairs)
        {
            var row=rows.FirstOrDefault(x=>x.obj==pair.Key);
            if (row==null)
            {
                row=new Entry {obj=pair.Key};
                rows.Add(row);
            }
            row.menu=pair.Value;
            row.enabled=true;
            row.note="待拍摄 · "+pair.Value.name;
            if (first<0) first=rows.IndexOf(row);
        }
        index=first;
        scroll=new Vector2(0,Mathf.Max(0,first-1)*35);
        report=message+"。已勾选本次部件，拍摄后自动填写菜单图标。";
        ClearPreview();
        Repaint();
    }

    private void AddSelection()
    {
        int start=rows.Count;
        foreach(var go in Selection.gameObjects)
        {
            if(!go || !go.scene.IsValid() || EditorUtility.IsPersistent(go) || rows.Any(r=>r.obj==go)) continue;
            rows.Add(new Entry{obj=go});
        }
        report=start==rows.Count ? "请在 Hierarchy 选择尚未加入的物品" : $"已添加 {rows.Count-start} 件物品";
        SelectRow(start==rows.Count ? index : start);
    }

    public override void DrawGUI()
    {
        EditorGUILayout.LabelField("图标拍摄",EditorStyles.boldLabel);
        using(new EditorGUILayout.HorizontalScope())
        {
            if(GUILayout.Button("添加层级选中物品",GUILayout.Height(28))) AddSelection();
            if(GUILayout.Button("全选")) foreach(var row in rows) row.enabled=true;
            if(GUILayout.Button("全不选")) foreach(var row in rows) row.enabled=false;
            if(GUILayout.Button("清空列表") && rows.Count>0 &&
                EditorUtility.DisplayDialog("清空拍摄列表","将清除本次构图设置，已导出的图片会保留。","清空","取消"))
            { rows.Clear(); report=""; SelectRow(0); }
        }
        if(!string.IsNullOrEmpty(report)) EditorGUILayout.HelpBox(report,MessageType.Info);
        if(rows.Count==0)
        {
            EditorGUILayout.HelpBox("在 Hierarchy 多选衣服、头发或饰品后点添加。每行单独拍摄该对象及其子物体，可选填 MA 菜单项。",MessageType.Info);
            return;
        }
        index=Mathf.Clamp(index,0,rows.Count-1);
        if(MenuType!=null)
        {
            if(GUILayout.Button("匹配未指定的 MA 菜单项（按开关目标）"))
            {
                int found=0;
                foreach(var row in rows.Where(r=>r.obj && !r.menu))
                {
                    try { row.menu=Match(row.obj); if(row.menu) found++; }
                    catch(Exception ex) { Debug.LogWarning(ex.Message); }
                }
                report="匹配到 "+found+" 项，请核对列表。未匹配的物品可手动指定或只导出 PNG。";
            }
        }
        using(var list=new EditorGUILayout.ScrollViewScope(scroll,GUILayout.Height(Mathf.Clamp(rows.Count*35+8,50,190))))
        {
            scroll=list.scrollPosition;
            for(int i=0;i<rows.Count;i++)
            {
                var row=rows[i];
                using(new EditorGUILayout.HorizontalScope(GUILayout.Height(32)))
                {
                    row.enabled=GUILayout.Toggle(row.enabled,"",GUILayout.Width(18));
                    if(row.output)
                    {
                        if(GUILayout.Button(row.output,GUIStyle.none,GUILayout.Width(30),GUILayout.Height(30)))
                            EditorGUIUtility.PingObject(row.output);
                    }
                    var caption=new GUIContent((i==index?"▶ ":"")+(row.obj?row.obj.name:"已丢失"),row.note??"选择预览");
                    if(GUILayout.Button(caption, i==index?EditorStyles.miniButtonMid:EditorStyles.miniButton,
                        GUILayout.MinWidth(85),GUILayout.ExpandWidth(true),GUILayout.Height(27))) SelectRow(i);
                    if(MenuType!=null)
                        row.menu=(Component)EditorGUILayout.ObjectField(row.menu,MenuType,true,GUILayout.Width(166));
                    if(GUILayout.Button("×",GUILayout.Width(23)))
                    {
                        rows.RemoveAt(i);
                        SelectRow(i<index?index-1:index);
                    }
                }
            }
        }
        var current=rows[index];
        using(new EditorGUILayout.HorizontalScope())
        {
            if(GUILayout.Button("上一件")) SelectRow((index+rows.Count-1)%rows.Count);
            GUILayout.Label($"{index+1} / {rows.Count}",GUILayout.Width(64));
            if(GUILayout.Button("下一件")) SelectRow((index+1)%rows.Count);
            if(GUILayout.Button("刷新预览")) refresh=true;
            if(GUILayout.Button("重置当前镜头")) { current.lens=new Lens();refresh=true; }
        }
        if(current.obj) EditorGUILayout.ObjectField("当前物品",current.obj,typeof(GameObject),true);
        var l=current.lens;
        EditorGUI.BeginChangeCheck();
        using(new EditorGUILayout.HorizontalScope())
        {
            using(new EditorGUILayout.VerticalScope(GUILayout.Width(196)))
            {
                var area=GUILayoutUtility.GetRect(192,192,GUILayout.Width(192),GUILayout.Height(192));
                if(refresh && Event.current.type==EventType.Repaint)
                {
                    ClearPreview();refresh=false;warning=null;
                    try { if(current.obj) shot=RenderIcon(current.obj,l); }
                    catch(Exception ex) { warning=ex.Message; }
                }
                if(shot && current.obj) EditorGUI.DrawTextureTransparent(area,shot,ScaleMode.ScaleToFit);
                else GUI.Box(area,warning??"没有可用网格");
            }
            using(new EditorGUILayout.VerticalScope())
            {
                float old=EditorGUIUtility.labelWidth;
                try
                {
                    EditorGUIUtility.labelWidth=76;
                    l.yaw=EditorGUILayout.Slider("水平角度",l.yaw,-180,180);
                    l.elevation=EditorGUILayout.Slider("俯视角度",l.elevation,-89,89);
                    l.x=EditorGUILayout.Slider("水平位置",l.x,-100,100);
                    l.y=EditorGUILayout.Slider("垂直位置",l.y,-100,100);
                    l.zoom=EditorGUILayout.Slider("缩放",l.zoom,.3f,3f);
                    using(new EditorGUI.DisabledScope(l.ortho))
                        l.focal=EditorGUILayout.Slider("焦距 mm",l.focal,18,120);
                    l.ortho=EditorGUILayout.ToggleLeft("正交投影",l.ortho);
                    if(GUILayout.Button("复制镜头到勾选项") &&
                        EditorUtility.DisplayDialog("复制镜头","将覆盖勾选物品的单独构图。","复制","取消"))
                        foreach(var row in rows.Where(r=>r.enabled)) row.lens=l.Copy();
                }
                finally { EditorGUIUtility.labelWidth=old; }
            }
        }
        transparent=EditorGUILayout.ToggleLeft("统一使用透明背景",transparent);
        if(!transparent) iconBackground=EditorGUILayout.ColorField("背景颜色",iconBackground);
        includeHidden=EditorGUILayout.ToggleLeft("包含隐藏的子物体",includeHidden);
        if(EditorGUI.EndChangeCheck()) { refresh=true; Repaint(); }
        overwrite=EditorGUILayout.ToggleLeft("重拍时覆盖本列表已生成的 PNG（文件内容不可撤销）",overwrite);
        if(!string.IsNullOrEmpty(current.note)) EditorGUILayout.HelpBox(current.note,MessageType.Info);
        using(new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling))
        using(new EditorGUILayout.HorizontalScope())
        {
            if(GUILayout.Button("只拍当前物品",GUILayout.Height(32))) Shoot(new[]{current});
            if(GUILayout.Button($"批量拍摄勾选项（{rows.Count(x=>x.enabled)}）",GUILayout.Height(32)))
                Shoot(rows.Where(x=>x.enabled).ToArray());
        }
        if(AssetDatabase.IsValidFolder(IconFolder) && GUILayout.Button("定位图标目录"))
            EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<DefaultAsset>(IconFolder));
    }

    private void Shoot(Entry[] batch)
    {
        if(batch.Length==0) { report="请先勾选物品";return; }
        int saved=0, bound=0, failed=0;
        bool canceled=false;
        Undo.IncrementCurrentGroup();
        int group=Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("批量绑定菜单图标");
        try
        {
            for(int i=0;i<batch.Length;i++)
            {
                var row=batch[i];
                if(EditorUtility.DisplayCancelableProgressBar("图标拍摄",row.obj?row.obj.name:"失效对象",(float)i/batch.Length))
                { canceled=true;break; }
                try
                {
                    if(!row.obj || !row.obj.scene.IsValid()) throw new InvalidOperationException("场景物品已丢失");
                    var texture=RenderIcon(row.obj,row.lens);
                    if(!texture) throw new InvalidOperationException("没有可用网格");
                    string path;
                    try
                    {
                        string folder=ModelFolder(row.obj);
                        EnsureIconFolder(folder);
                        string name=System.Text.RegularExpressions.Regex.Replace(row.obj.name,@"[^\p{L}\p{N}_-]","_");
                        if(name.Length>60) name=name.Substring(0,60);
                        path=row.output?AssetDatabase.GetAssetPath(row.output):"";
                        bool reuse=overwrite && CanOverwrite(path,folder);
                        if(!reuse) path=AssetDatabase.GenerateUniqueAssetPath(folder+"/Shot_"+name+".png");
                        byte[] bytes=texture.EncodeToPNG();
                        if(bytes==null || bytes.Length==0) throw new IOException("PNG 编码失败");
                        if(reuse)
                        {
                            byte[] before=File.ReadAllBytes(path);
                            try { File.WriteAllBytes(path,bytes); }
                            catch { File.WriteAllBytes(path,before);throw; }
                        }
                        else using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write))
                            stream.Write(bytes,0,bytes.Length);
                    }
                    finally { UnityEngine.Object.DestroyImmediate(texture); }
                    AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
                    var importer=AssetImporter.GetAtPath(path) as TextureImporter;
                    if(!importer) throw new IOException("无法导入 PNG");
                    importer.userData=GeneratedTag;
                    importer.alphaSource=TextureImporterAlphaSource.FromInput;
                    importer.alphaIsTransparency=transparent;
                    importer.mipmapEnabled=false;
                    importer.textureCompression=TextureImporterCompression.Uncompressed;
                    importer.wrapMode=TextureWrapMode.Clamp;
                    importer.SaveAndReimport();
                    row.output=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    if(!row.output) throw new IOException("无法加载 PNG");
                    saved++;
                    row.note=path;
                    if(row.menu)
                    {
                        if(rows.Count(x=>x.menu==row.menu)>1) { row.note+=" · 重复指定菜单，已跳过绑定";continue; }
                        if(Assign==null || EditorUtility.IsPersistent(row.menu)) {row.note+=" · 无法绑定该菜单";continue;}
                        Assign(row.menu,row.output);
                        row.note+=" · 已绑定 "+row.menu.name;
                        bound++;
                    }
                }
                catch(Exception ex)
                {
                    failed++; row.note=ex.Message;
                    Debug.LogWarning("[图标拍摄] "+ex.Message,row.obj);
                }
            }
        }
        finally { EditorUtility.ClearProgressBar();Undo.CollapseUndoOperations(group); }
        report=(canceled?"已取消。":"")+$"导出 {saved} 张，绑定 {bound} 项，异常 {failed} 项。点击缩略图定位文件。";
        refresh=true;
        Repaint();
        GUIUtility.ExitGUI();
    }

    private static Transform AvatarRoot(GameObject obj)
    {
        for(var t=obj.transform;t;t=t.parent)
            foreach(var c in t.GetComponents<Component>())
                if(c && c.GetType().Name=="VRCAvatarDescriptor") return t;
        return obj.transform.root;
    }
    private string ModelFolder(GameObject obj)
    {
        string name=AvatarRoot(obj).name;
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
        if (!AssetDatabase.IsValidFolder(IconFolder))
            AssetDatabase.CreateFolder("Assets","BeiJiangMenuIcons");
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

    private Texture2D RenderIcon(GameObject slot, Lens lens)
    {
        var baked = new List<Mesh>();
        var parts = new List<(Mesh mesh, Matrix4x4 matrix, Material material, int index)>();
        float iconYaw=lens.yaw, iconElevation=lens.elevation, panX=lens.x, panY=lens.y;
        float zoom=lens.zoom, focal=lens.focal;
        bool orthographic=lens.ortho;
        Quaternion orbit = AvatarRoot(slot).rotation *
            Quaternion.Euler(0,iconYaw,0) * Quaternion.Euler(iconElevation,180,0);
        Quaternion inverse = Quaternion.Inverse(orbit);
        Bounds box = default;
        bool first = true;
        try
        {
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
