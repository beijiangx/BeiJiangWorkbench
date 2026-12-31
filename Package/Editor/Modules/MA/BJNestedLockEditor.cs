using System;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using BeiJiangTools.Workbench;
using nadena.dev.ndmf;
using nadena.dev.modular_avatar.core;
using VRC.SDK3.Avatars.Components;
using Menu = VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu;
using Params = VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionParameters;
using Obj = UnityEngine.Object;

[assembly: ExportsPlugin(typeof(BJNestedLockBuild))]

[Serializable, BeiJiangTool("lock","嵌套菜单密码锁","材质与功能",31,"在模型上设置密码、菜单路径和解锁值","北酱工具/嵌套菜单密码锁")]
public sealed class BJNestedLockModule : BeiJiangToolModule
{
    [SerializeField] GameObject root;
    public override bool SupportsAvatarTarget=>true;
    public override GameObject CurrentAvatarTarget=>root;
    public override void SetAvatarTarget(GameObject value)=>root=value;
    public override void DrawGUI(){
        BJNestedLockBuild.PlaySettings();
        root=(GameObject)EditorGUILayout.ObjectField("模型根目录",root,typeof(GameObject),true);
        EditorGUILayout.HelpBox("在模型下创建 BJ_嵌套密码锁 空物体。旧版根组件可迁移，已有子物体则直接定位。",MessageType.Info);
        if(EditorApplication.isPlaying && root){
            var avatar=root.GetComponent<VRCAvatarDescriptor>();
            if(avatar && avatar.expressionsMenu){
                EditorGUILayout.ObjectField("Play 中的实际菜单",avatar.expressionsMenu,typeof(Menu),false);
                EditorGUILayout.HelpBox("根菜单 · "+string.Join(" / ",avatar.expressionsMenu.controls.Where(c=>c!=null).Select(c=>c.name)),MessageType.Info);
            }else EditorGUILayout.HelpBox("该对象没有菜单，请选择模拟器实际使用的 Avatar 根物体。",MessageType.Warning);
        }
        bool migrate=root && root.GetComponent<BJNestedMenuLock>();
        using(new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || !root || !root.GetComponent<VRCAvatarDescriptor>() || !root.scene.IsValid())){
            if(GUILayout.Button(migrate?"迁移根组件到空物体":"创建 / 定位密码锁空物体",GUILayout.Height(34)))Place(root);
        }
    }
    internal static void Place(GameObject avatar){
        var all=avatar.GetComponentsInChildren<BJNestedMenuLock>(true)
            .Where(c=>c.GetComponentInParent<VRCAvatarDescriptor>(true)?.gameObject==avatar).ToArray();
        if(all.Length>1){
            EditorUtility.DisplayDialog("发现多个密码锁","请先检查并保留一个密码锁，未修改模型。","确定");
            return;
        }
        var old=all.FirstOrDefault();
        if(old && old.gameObject!=avatar){
            Selection.activeGameObject=old.gameObject;
            EditorGUIUtility.PingObject(old);
            return;
        }
        Undo.IncrementCurrentGroup();
        int group=Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("创建或迁移嵌套密码锁");
        try{
            var holder=new GameObject(GameObjectUtility.GetUniqueNameForSibling(avatar.transform,"BJ_嵌套密码锁"));
            Undo.RegisterCreatedObjectUndo(holder,"创建密码锁空物体");
            Undo.SetTransformParent(holder.transform,avatar.transform,"设置密码锁父级");
            Undo.RecordObject(holder.transform,"重置局部变换");
            holder.transform.localPosition=Vector3.zero;
            holder.transform.localRotation=Quaternion.identity;
            holder.transform.localScale=Vector3.one;
            var fresh=Undo.AddComponent<BJNestedMenuLock>(holder);
            if(!old)Undo.AddComponent<ModularAvatarMenuInstaller>(holder);
            if(old){
                Undo.RecordObject(fresh,"复制密码锁配置");
                EditorUtility.CopySerialized(old,fresh);
                EditorUtility.SetDirty(fresh);
                if(fresh.password!=old.password || fresh.parameter!=old.parameter || fresh.value!=old.value || fresh.path!=old.path || !(fresh.unlockObjects??new GameObject[0]).SequenceEqual(old.unlockObjects??new GameObject[0]))throw new InvalidOperationException("配置复制失败");
                Undo.DestroyObjectImmediate(old);
                if(old)throw new InvalidOperationException("无法移除旧组件，请检查 Prefab 限制。");
            }
            Undo.CollapseUndoOperations(group);
            Selection.activeGameObject=holder;
            EditorGUIUtility.PingObject(holder);
        }catch(Exception e){
            Undo.RevertAllDownToGroup(group);
            Debug.LogException(e);
            EditorUtility.DisplayDialog("迁移失败",e.Message,"确定");
        }
    }
}
public sealed class BJNestedLockWindow : BeiJiangToolWindow
{
    protected override BeiJiangToolModule CreateModule()=>new BJNestedLockModule();
    [MenuItem("北酱工具/嵌套菜单密码锁")]
    static void Open()=>GetWindow<BJNestedLockWindow>("嵌套菜单密码锁");
}

[CustomEditor(typeof(BJNestedMenuLock))]
public sealed class BJNestedLockEditor : Editor
{
    bool show;
    public override void OnInspectorGUI(){
        var current=(BJNestedMenuLock)target;
        if(current.GetComponent<VRCAvatarDescriptor>() && current.gameObject.scene.IsValid() && !EditorApplication.isPlayingOrWillChangePlaymode){
            if(GUILayout.Button("迁移到模型下的独立空物体")){
                var root=current.gameObject;
                EditorApplication.delayCall+=()=>{if(root && !EditorApplication.isPlayingOrWillChangePlaymode)BJNestedLockModule.Place(root);};
                return;
            }
        }
        serializedObject.Update();
        void Field(string key,string title)=>EditorGUILayout.PropertyField(serializedObject.FindProperty(key),new GUIContent(title));
        var pin=serializedObject.FindProperty("password");
        EditorGUILayout.LabelField("01   嵌套菜单",EditorStyles.boldLabel);
        show=EditorGUILayout.Toggle("显示密码",show);
        if(show)Field("password","密码");
        else pin.stringValue=EditorGUILayout.PasswordField("密码",pin.stringValue);
        var pathProp=serializedObject.FindProperty("path");
        string full=pathProp.stringValue;
        int split=full.LastIndexOf('/');
        string folder=split<0?"":full.Substring(0,split);
        string entryTitle=full.Substring(split+1);
        EditorGUI.BeginChangeCheck();
        bool native=current.GetComponent<ModularAvatarMenuInstaller>()!=null;
        if(!native)folder=EditorGUILayout.DelayedTextField("旧版菜单目录",folder);
        entryTitle=EditorGUILayout.DelayedTextField("密码锁入口名",entryTitle);
        if(EditorGUI.EndChangeCheck()){
            folder=folder.Trim().Trim('/');
            pathProp.stringValue=(folder.Length==0?"":folder+"/")+entryTitle.Trim().Replace('/','／');
        }
        Field("menuIcon","入口图标");
        if(native){
            EditorGUILayout.HelpBox("在同物体下方的 MA Menu Installer 中点 Select Menu 选择安装位置。未指定时安装到根菜单。无需填写 Menu to install，旧路径不参与定位。",MessageType.Info);
        }else{
            using(new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || current.GetComponent<VRCAvatarDescriptor>()!=null)){
                if(GUILayout.Button("添加 MA Menu Installer")){
                    serializedObject.ApplyModifiedProperties();
                    Undo.AddComponent<ModularAvatarMenuInstaller>(current.gameObject);
                    GUIUtility.ExitGUI();
                }
            }
            Field("createMissingFolders","允许新建缺失目录");
            EditorGUILayout.HelpBox("当前沿用旧路径。切换到 Installer 后请重新选目录。根组件请先迁移到独立空物体。",MessageType.Info);
        }
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("02   解锁开关",EditorStyles.boldLabel);
        Field("unlockName","菜单名称"); Field("unlockIcon","解锁图标");
        Field("parameter","结果参数 · Int"); Field("value","解锁值");
        Field("createIfMissing","缺失时新增 Int");
        if(serializedObject.FindProperty("createIfMissing").boolValue){
            Field("saveNew","保存新参数"); Field("syncNew","同步新参数");
        }
        EditorGUILayout.Space();
        Field("useFxFallback","改用 FX 整数判断");
        if(serializedObject.FindProperty("useFxFallback").boolValue)
            EditorGUILayout.HelpBox("构建时由 MA Merge Animator 合并显隐动画，直接判断参数是否等于解锁值。不会同时生成 Object Toggle。",MessageType.Info);
        void DrawItems(string key,string heading){
            var items=serializedObject.FindProperty(key);
            EditorGUILayout.LabelField(heading+"  ·  "+items.arraySize,EditorStyles.boldLabel);
            var area=GUILayoutUtility.GetRect(0,40,GUILayout.ExpandWidth(true));
            GUI.Box(area,"从层级多选物品，拖到这里添加");
            var evt=Event.current;
            if(area.Contains(evt.mousePosition) && (evt.type==EventType.DragUpdated || evt.type==EventType.DragPerform)){
                var parts=DragAndDrop.objectReferences.OfType<GameObject>().Where(o=>o && o.scene.IsValid()).ToArray();
                DragAndDrop.visualMode=parts.Length>0?DragAndDropVisualMode.Copy:DragAndDropVisualMode.Rejected;
                if(evt.type==EventType.DragPerform && parts.Length>0){
                    DragAndDrop.AcceptDrag();
                    foreach(var part in parts){
                        bool exists=false;
                        for(int i=0;i<items.arraySize;i++)if(items.GetArrayElementAtIndex(i).objectReferenceValue==part)exists=true;
                        if(exists)continue;
                        int slot=items.arraySize++;
                        items.GetArrayElementAtIndex(slot).objectReferenceValue=part;
                    }
                }
                evt.Use();
            }
            for(int i=0;i<items.arraySize;i++){
                EditorGUILayout.BeginHorizontal();
                var entry=items.GetArrayElementAtIndex(i);
                EditorGUILayout.PropertyField(entry,GUIContent.none);
                bool remove=GUILayout.Button("移除",GUILayout.Width(50));
                EditorGUILayout.EndHorizontal();
                if(remove){
                    entry.objectReferenceValue=null;
                    items.DeleteArrayElementAtIndex(i--);
                }
            }
            if(GUILayout.Button("+ 添加物品")){
                int slot=items.arraySize++;
                items.GetArrayElementAtIndex(slot).objectReferenceValue=null;
            }
        }
        DrawItems("unlockObjects","03   解锁后显示");
        EditorGUILayout.Space();
        DrawItems("lockedObjects","04   解锁前显示 · 水印");
        EditorGUILayout.HelpBox("水印在锁定时启用，解锁后隐藏。两组均可留空。请避免同一物品或相互依赖的父子物体跨组。",MessageType.Info);
        serializedObject.ApplyModifiedProperties();
        var x=(BJNestedMenuLock)target;
        BJNestedLockBuild.PlaySettings();
        using(new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || !x.gameObject.scene.IsValid())){
            if(GUILayout.Button("在临时副本上检查菜单构建",GUILayout.Height(30))){
                EditorApplication.delayCall+=()=>{if(x && !EditorApplication.isPlayingOrWillChangePlaymode)BJNestedLockBuild.Test(x);};
            }
        }
        string error=BJNestedLockBuild.Validate(x);
        EditorGUILayout.HelpBox(error??("共 "+x.password.Length+" 层，数字键不写参数。打开开关时 "+x.parameter+" = "+x.value+"，关闭时为 0。"),error==null?MessageType.Info:MessageType.Error);
        EditorGUILayout.HelpBox("密码保存在场景或 Prefab 中。编辑时保留物品原有显隐。",MessageType.None);
    }
}

public sealed class BJNestedLockBuild : Plugin<BJNestedLockBuild>
{
    public override string QualifiedName=>"beijiang.tools.nested-lock";
    public override string DisplayName=>"北酱 · 嵌套菜单密码锁";
    protected override void Configure(){
        InPhase(BuildPhase.Resolving).BeforePlugin("nadena.dev.modular-avatar")
            .Run("生成 MA 物品开关",ctx=>Prepare(ctx));
        InPhase(BuildPhase.Transforming).AfterPlugin("nadena.dev.modular-avatar").Run("安装嵌套菜单",ctx=>Install(ctx));
        InPhase(BuildPhase.Optimizing).Run("复核密码菜单",ctx=>{
            var data=ctx.GetState<Snapshot>();
            if(data.password!=null)Verify(ctx.AvatarRootObject.GetComponent<VRCAvatarDescriptor>(),data);
        });
    }
    public static string Validate(BJNestedMenuLock x){
        if(string.IsNullOrEmpty(x.password)||x.password.Length>12||x.password.Any(v=>v<'1'||v>'8'))return "密码为 1–12 位，仅可使用 1–8。";
        if(string.IsNullOrWhiteSpace(x.path)||x.path.Split('/').Any(s=>string.IsNullOrWhiteSpace(s)||s.Trim()!=s))return "请用 / 分隔菜单名称，不留空段或首尾空格。";
        if(string.IsNullOrWhiteSpace(x.parameter)||x.parameter.Trim()!=x.parameter||x.value<1||x.value>255)return "请填写参数名及 1–255 的解锁值。";
        if(string.IsNullOrWhiteSpace(x.unlockName))return "请填写解锁项名称。";
        return null;
    }
    static readonly System.Reflection.PropertyInfo PlayProperty=AppDomain.CurrentDomain.GetAssemblies()
        .Select(a=>a.GetType("nadena.dev.ndmf.config.Config")).FirstOrDefault(t=>t!=null)?.GetProperty("ApplyOnPlay");
    public static void PlaySettings(){
        var property=PlayProperty;
        if(property==null || property.PropertyType!=typeof(bool) || !property.CanRead)return;
        bool enabled=(bool)property.GetValue(null);
        if(enabled)EditorGUILayout.LabelField("NDMF · Play 模式构建已开启",EditorStyles.miniLabel);
        else{
            EditorGUILayout.HelpBox("NDMF 的 Apply On Play 已关闭，模拟器可能无法看到生成菜单。开启后重新进入 Play。",MessageType.Warning);
            if(property.CanWrite && GUILayout.Button("启用 NDMF Apply On Play（全局设置）"))property.SetValue(null,true);
        }
    }
    sealed class Snapshot{
        public Snapshot(){}
        public string password,path,parameter,unlockName;
        public bool native;
        public string marker;
        public Texture2D menuIcon,unlockIcon;
        public readonly Texture2D[] digits=new Texture2D[9];
        public bool createIfMissing,saveNew,syncNew,createMissingFolders;
        public int value;
        public void Read(BJNestedMenuLock x){
            createMissingFolders=x.createMissingFolders;
            password=x.password;path=x.path;parameter=x.parameter;unlockName=x.unlockName;
            string script=AssetDatabase.GetAssetPath(MonoScript.FromMonoBehaviour(x));
            native=x.GetComponent<ModularAvatarMenuInstaller>()!=null;
            if(native)path=path.Substring(path.LastIndexOf('/')+1);
            string folder=script.Substring(0,script.LastIndexOf('/')+1)+"LockDigits/";
            for(int n=1;n<=8;n++){
                digits[n]=AssetDatabase.LoadAssetAtPath<Texture2D>(folder+n+".png");
                if(!digits[n])Debug.LogWarning("[BJ Lock] 缺少数字图标 "+folder+n+".png，保留数字名称。",x);
            }
            menuIcon=x.menuIcon;unlockIcon=x.unlockIcon;value=x.value;
            createIfMissing=x.createIfMissing;saveNew=x.saveNew;syncNew=x.syncNew;
        }
    }
    static bool Included(BJNestedMenuLock x,GameObject root){
        if(!x.enabled)return false;
        for(var t=x.transform;t!=root.transform;t=t.parent)
            if(!t.gameObject.activeSelf)return false;
        return true;
    }
    static string Clean(string label){
        var plain=System.Text.RegularExpressions.Regex.Replace(label??"", @"</?(?:color|size|b|i|u|s|font|alpha|voffset|mark|align|space|cspace|sprite|#)[^>]*>", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return plain.Replace("\u200B","").Replace("\uFEFF","").Trim().Normalize();
    }
    static Menu.Control[] Matches(Menu parent,string label){
        var options=parent.controls.Where(c=>c!=null).ToArray();
        var exact=options.Where(c=>c.name==label).ToArray();
        if(exact.Length>0)return exact;
        var key=Clean(label);
        if(key.Length==0)return new Menu.Control[0];
        return options.Where(c=>string.Equals(Clean(c.name),key,StringComparison.OrdinalIgnoreCase)).ToArray();
    }
    static IEnumerable<Menu> Pages(Menu top){
        var seen=new HashSet<Menu>();
        var todo=new Stack<Menu>();
        todo.Push(top);
        while(todo.Count>0){
            var page=todo.Pop();
            if(!page || !seen.Add(page))continue;
            yield return page;
            foreach(var c in page.controls)
                if(c!=null && c.type==Menu.Control.ControlType.SubMenu && c.subMenu)todo.Push(c.subMenu);
        }
    }
    static bool HasLock(Menu page,Snapshot x){
        foreach(char n in x.password){
            if(!page)return false;
            var digit=page.controls.FirstOrDefault(c=>c!=null && c.name==n.ToString() && c.type==Menu.Control.ControlType.SubMenu);
            if(digit==null)return false;
            page=digit.subMenu;
        }
        return page && page.controls.Any(c=>c!=null && c.type==Menu.Control.ControlType.Toggle && c.name==x.unlockName &&
            c.parameter!=null && c.parameter.name==x.parameter && c.value==x.value);
    }
    static void Verify(VRCAvatarDescriptor desc,Snapshot x){
        Require(desc && desc.customExpressions && desc.expressionsMenu,"构建副本缺少自定义菜单，请检查 NDMF 是否执行和 Console 首条报错。");
        var menu=desc.expressionsMenu;
        if(x.native){
            Require(Pages(menu).Any(p=>Matches(p,x.path).Any(c=>c.type==Menu.Control.ControlType.SubMenu && HasLock(c.subMenu,x))),
                "未找到 MA 安装的密码锁。请检查 Menu Installer 的目标。");
        }else{
            foreach(string label in x.path.Split('/')){
                var item=Matches(menu,label).SingleOrDefault(c=>c.type==Menu.Control.ControlType.SubMenu);
                Require(item!=null && item.subMenu,"构建后未找到密码路径。");
                menu=item.subMenu;
            }
            Require(HasLock(menu,x),"解锁开关或结果值不匹配。");
        }
        Require(desc.expressionParameters && desc.expressionParameters.parameters!=null &&
            desc.expressionParameters.parameters.Any(p=>p!=null && p.name==x.parameter && p.valueType==Params.ValueType.Int),"缺少结果 Int 参数。");
    }
    public static void Test(BJNestedMenuLock source){
        GameObject clone=null;
        try{
            var desc=source.GetComponentInParent<VRCAvatarDescriptor>(true);
            Require(desc!=null,"找不到上级 Avatar Descriptor。");
            Require(Included(source,desc.gameObject),"请启用密码锁组件及其所在子物体。");
            string error=Validate(source);Require(error==null,error);
            var data=new Snapshot();data.Read(source);
            clone=Obj.Instantiate(desc.gameObject);
            clone.name="BJ Menu Check";
            clone.SetActive(true);
            nadena.dev.ndmf.AvatarProcessor.ProcessAvatar(clone);
            Verify(clone.GetComponent<VRCAvatarDescriptor>(),data);
            EditorUtility.DisplayDialog("菜单检查通过","临时副本已找到 "+data.path+"、完整数字路径和 "+data.parameter+" = "+data.value+" 的解锁项。此检查不验证模拟器读取和物品动画。","确定");
        }catch(Exception ex){
            Debug.LogException(ex,source);
            EditorUtility.DisplayDialog("菜单检查失败",ex.GetBaseException().Message+"\n请检查 Console 的第一条错误。","确定");
        }finally{if(clone)Obj.DestroyImmediate(clone);}
    }
    static void Prepare(BuildContext ctx){
        var root=ctx.AvatarRootObject;
        var configs=root.GetComponentsInChildren<BJNestedMenuLock>(true);
        if(configs.Length==0)return;
        var active=configs.Where(c=>Included(c,root)).ToArray();
        Require(active.Length<=1,"每个模型只允许启用一个组件。");
        if(active.Length==0){
            Debug.LogWarning("[BJ Lock] 密码锁组件或子物体未启用，跳过生成。",root);
            foreach(var disabled in configs)Obj.DestroyImmediate(disabled);
            return;
        }
        var x=active[0];
        string error=Validate(x); Require(error==null,error);
        var data=ctx.GetState<Snapshot>();
        data.Read(x);
        if(data.native){
            var installer=x.GetComponent<ModularAvatarMenuInstaller>();
            Require(installer.enabled,"请启用密码锁上的 MA Menu Installer。");
            Require(x.gameObject!=root && !x.GetComponent<ModularAvatarMenuItem>(),"请使用独立的密码锁空物体，不要附加其他 MA Menu Item。");
            data.marker="BJLock_"+Guid.NewGuid().ToString("N");
            var slot=x.gameObject.AddComponent<ModularAvatarMenuItem>();
            slot.Control=new Menu.Control{name=data.marker,type=Menu.Control.ControlType.SubMenu,icon=x.menuIcon};
            // Let MA resolve the destination and paginate a single placeholder. Attach the shared keypad graph afterwards.
            slot.MenuSource=SubmenuSource.Children;
            var dummy=new GameObject(data.marker+"_child");
            dummy.transform.SetParent(x.transform,false);
            var child=dummy.AddComponent<ModularAvatarMenuItem>();
            child.Control=new Menu.Control{name=dummy.name,type=Menu.Control.ControlType.SubMenu};
            child.MenuSource=SubmenuSource.Children;
        }
        Debug.Log("[BJ Lock] 已读取配置 · "+root.name+" · "+x.path,root);
        if(Parts(x).Any())PrepareItems(ctx,root,x);
        foreach(var component in configs)Obj.DestroyImmediate(component);
    }
    static IEnumerable<GameObject> Parts(BJNestedMenuLock x){
        return (x.unlockObjects??Array.Empty<GameObject>()).Concat(x.lockedObjects??Array.Empty<GameObject>());
    }
    static bool ShowAfter(BJNestedMenuLock x,GameObject part)=>x.unlockObjects!=null && x.unlockObjects.Contains(part);
    static void PrepareItems(BuildContext ctx,GameObject root,BJNestedMenuLock x){
        var seen=new HashSet<GameObject>();
        var existing=root.GetComponentsInChildren<ModularAvatarObjectToggle>(true);
        var desc=root.GetComponent<VRCAvatarDescriptor>();
        Require(desc!=null,"找不到模型根的 Avatar Descriptor。");
        foreach(var part in Parts(x)){
            Require(part!=null,"物品列表有空项，请补齐或移除。");
            Require(part!=root && part.transform.IsChildOf(root.transform) &&
                part.GetComponentInParent<VRCAvatarDescriptor>(true)==desc,"物品必须是当前模型的子物体："+part.name);
            Require(!x.transform.IsChildOf(part.transform),"不能隐藏密码锁组件自身或它的父物体。");
            Require(seen.Add(part),"物品重复或同时放入两组："+part.name);
            foreach(var other in seen)
                Require(ShowAfter(x,part)==ShowAfter(x,other) || (!part.transform.IsChildOf(other.transform) && !other.transform.IsChildOf(part.transform)),
                    "两组不能互为父子："+part.name+" / "+other.name);
            foreach(var toggle in existing){
                if(toggle.Objects==null)continue;
                foreach(var entry in toggle.Objects)
                    Require(entry.Object==null || entry.Object.Get(toggle)!=part,
                        part.name+" 已受 "+toggle.name+" 的 MA Object Toggle 控制，请改选专用父物体。");
            }
        }
        var go=x.gameObject;
        if(go==root || go.GetComponent<ModularAvatarMenuItem>() || go.GetComponent<ModularAvatarObjectToggle>() ||
           go.GetComponent<ModularAvatarMenuInstaller>() || go.GetComponent<ModularAvatarMergeAnimator>()){
            go=new GameObject(GameObjectUtility.GetUniqueNameForSibling(root.transform,"BJ Unlock Items"));
            go.transform.SetParent(root.transform,false);
        }
        Debug.Log("[BJ Lock] "+(x.useFxFallback?"FX":"MA Object Toggle")+" · "+x.parameter+" == "+x.value+" · 物品数 "+seen.Count,go);
        if(x.useFxFallback){
            AddFx(ctx,x,go);
            return;
        }
        var item=go.AddComponent<ModularAvatarMenuItem>();
        item.Control=new Menu.Control{
            name=x.unlockName,type=Menu.Control.ControlType.Toggle,
            parameter=new Menu.Control.Parameter{name=x.parameter},value=x.value
        };
        // Internal MA reaction condition only. The nested menu owns the visible control.
        item.automaticValue=false;
        item.isDefault=false;
        var param=desc.expressionParameters ? desc.expressionParameters.parameters?.FirstOrDefault(p=>p!=null && p.name==x.parameter) : null;
        item.isSaved=param!=null ? param.saved : x.saveNew;
        item.isSynced=param!=null ? param.networkSynced : x.syncNew;
        var reaction=go.AddComponent<ModularAvatarObjectToggle>();
        reaction.Objects=new List<ToggledObject>();
        foreach(var part in Parts(x)){
            var reference=new AvatarObjectReference(part);
            Require(reference.Get(reaction)==part,"无法唯一定位 "+part.name+"，请检查重名路径。");
            reaction.Objects.Add(new ToggledObject{Object=reference,Active=ShowAfter(x,part)});
            part.SetActive(!ShowAfter(x,part));
        }
    }
    static void AddFx(BuildContext ctx,BJNestedMenuLock x,GameObject holder){
        var root=ctx.AvatarRootObject.transform;
        var off=new AnimationClip{name="BJ Locked"};
        var on=new AnimationClip{name="BJ Unlocked"};
        foreach(var part in Parts(x)){
            string path=AnimationUtility.CalculateTransformPath(part.transform,root);
            Require(root.Find(path)==part.transform,"无法解析动画路径："+path);
            off.SetCurve(path,typeof(GameObject),"m_IsActive",AnimationCurve.Constant(0,1f/60,ShowAfter(x,part)?0:1));
            on.SetCurve(path,typeof(GameObject),"m_IsActive",AnimationCurve.Constant(0,1f/60,ShowAfter(x,part)?1:0));
            part.SetActive(!ShowAfter(x,part));
        }
        var fx=new AnimatorController{name="BJ Unlock FX"};
        fx.AddParameter(x.parameter,AnimatorControllerParameterType.Int);
        var sm=new AnimatorStateMachine{name="BJ Unlock Items"};
        fx.AddLayer(new AnimatorControllerLayer{name=sm.name,stateMachine=sm,defaultWeight=1});
        var a=sm.AddState("Locked");
        var b=sm.AddState("Unlocked");
        a.motion=off; b.motion=on; sm.defaultState=a;
        a.writeDefaultValues=b.writeDefaultValues=false;
        var enter=a.AddTransition(b);
        var leave=b.AddTransition(a);
        enter.hasExitTime=leave.hasExitTime=false;
        enter.duration=leave.duration=0;
        enter.AddCondition(AnimatorConditionMode.Equals,x.value,x.parameter);
        leave.AddCondition(AnimatorConditionMode.NotEqual,x.value,x.parameter);
        foreach(var obj in new Obj[]{off,on,sm,a,b,enter,leave,fx})ctx.AssetSaver.SaveAsset(obj);
        var merge=holder.AddComponent<ModularAvatarMergeAnimator>();
        merge.animator=fx;
        merge.layerType=VRCAvatarDescriptor.AnimLayerType.FX;
        merge.pathMode=MergeAnimatorPathMode.Absolute;
    }
    static void Require(bool condition,string message){
        if(!condition)throw new InvalidOperationException("北酱密码锁 · "+message);
    }
    static void Install(BuildContext ctx){
        var root=ctx.AvatarRootObject;
        var x=ctx.GetState<Snapshot>();
        if(x.password==null)return;
        {
            var desc=root.GetComponent<VRCAvatarDescriptor>();
            Require(desc!=null,"找不到 Avatar Descriptor。");
            Require(!root.transform.Find("BJ_菜单密码锁"),"检测到旧版密码锁，请先备份并移除旧版生成物。");
            var parameters=desc.expressionParameters;
            var list=(parameters && parameters.parameters!=null?parameters.parameters:new Params.Parameter[0]).ToList();
            var matches=list.Where(p=>p!=null && p.name==x.parameter).ToArray();
            Require(matches.Length<=1,"结果参数重复。");
            if(matches.Length==0){
                Require(x.createIfMissing,"找不到 "+x.parameter+"，请在密码锁组件勾选「缺失时新增 Int」，或先声明该参数。");
                parameters=parameters?Obj.Instantiate(parameters):ScriptableObject.CreateInstance<Params>();
                list.Add(new Params.Parameter{name=x.parameter,valueType=Params.ValueType.Int,defaultValue=0,saved=x.saveNew,networkSynced=x.syncNew});
                parameters.parameters=list.ToArray();
                ctx.AssetSaver.SaveAsset(parameters);
            }else{
                Require(matches[0].valueType==Params.ValueType.Int,"结果参数必须是 Int。");
                Require(matches[0].defaultValue!=x.value,"参数默认值与解锁值相同。");
            }
            Menu Copy(string label,Menu original=null){
                var menu=original?Obj.Instantiate(original):ScriptableObject.CreateInstance<Menu>();
                menu.name=label;
                if(menu.controls==null)menu.controls=new List<Menu.Control>();
                ctx.AssetSaver.SaveAsset(menu);
                return menu;
            }
            void Add(Menu parent,string label,Menu child,Texture2D icon=null){
                Require(parent.controls.Count<8,"菜单 "+parent.name+" 已满，请换路径或预留一个位置。");
                parent.controls.Add(new Menu.Control{name=label,type=Menu.Control.ControlType.SubMenu,subMenu=child,icon=icon});
            }
            var top=Copy("BJ Menu",desc.expressionsMenu);
            var current=top;
            if(x.native){
                var pages=Pages(top).ToArray();
                bool IsSlot(Menu.Control c)=>c!=null && (c.name==x.marker ||
                    (c.subMenu && c.subMenu.controls.Any(k=>k!=null && k.name==x.marker+"_child")));
                var targets=pages.Where(p=>p.controls.Any(IsSlot)).ToArray();
                Require(targets.Length==1,"MA 未安装唯一的密码锁入口，请检查 Installer 目标并清空 Menu to install。");
                // Copy only menus that lead to the selected page, including shared and cyclic links.
                var changed=new HashSet<Menu>(targets);
                bool more;
                do{
                    more=false;
                    foreach(var page in pages)
                        if(!changed.Contains(page) && page.controls.Any(c=>c!=null && c.subMenu && changed.Contains(c.subMenu)))
                            more|=changed.Add(page);
                }while(more);
                var copies=changed.ToDictionary(page=>page,page=>page==top?top:Copy(page.name,page));
                foreach(var page in copies.Values)
                    foreach(var c in page.controls)
                        if(c!=null && c.subMenu && copies.TryGetValue(c.subMenu,out var link))c.subMenu=link;
                var dest=copies[targets[0]];
                Require(!Matches(dest,x.path).Any(c=>!IsSlot(c)),"安装目标中已有同名入口，请修改密码锁入口名。");
                var slot=dest.controls.Single(IsSlot);
                slot.name=x.path;slot.icon=x.menuIcon;slot.type=Menu.Control.ControlType.SubMenu;
                current=Copy(x.path);
                slot.subMenu=current;
            }else{
            var parts=x.path.Split('/');
            for(int i=0;i<parts.Length;i++){
                string label=parts[i];
                bool last=i==parts.Length-1;
                var found=Matches(current,label);
                Require(found.Length<=1 && (!last || found.Length==0),"路径重名或入口已存在："+label);
                if(found.Length==0){
                    Require(last || x.createMissingFolders,"找不到已有菜单「"+label+"」。请添加 MA Menu Installer 选择目标，或勾选允许新建缺失目录。");
                    var child=Copy(label);
                    Add(current,label,child,last?x.menuIcon:null);
                    current=child;
                }else{
                    var item=found[0];
                    Require(item.type==Menu.Control.ControlType.SubMenu && item.subMenu!=null,label+" 不是有效子菜单。");
                    item.subMenu=Copy(item.subMenu.name,item.subMenu);
                    current=item.subMenu;
                }
            }
            }
            var success=Copy("BJ End");
            success.controls.Add(new Menu.Control{name=x.unlockName,icon=x.unlockIcon,type=Menu.Control.ControlType.Toggle,
                parameter=new Menu.Control.Parameter{name=x.parameter},value=x.value});
            var miss=Copy("BJ End");
            for(int i=x.password.Length-1;i>=0;i--){
                var next=i==0?current:Copy("BJ Pad");
                var other=i==0?null:Copy("BJ Pad");
                for(int n=1;n<=8;n++){
                    Add(next,n.ToString(),n==x.password[i]-'0'?success:miss,x.digits[n]);
                    if(other)Add(other,n.ToString(),miss,x.digits[n]);
                }
                success=next; miss=other;
            }
            desc.customExpressions=true;
            desc.expressionsMenu=top;
            Debug.Log("[BJ Lock] 已安装菜单 "+x.path,root);
            desc.expressionParameters=parameters;
            EditorUtility.SetDirty(desc);
        }
        Verify(root.GetComponent<VRCAvatarDescriptor>(),x);
    }
}
