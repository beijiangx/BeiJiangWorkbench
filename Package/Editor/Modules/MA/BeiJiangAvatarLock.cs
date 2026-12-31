using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using BeiJiangTools.Workbench;
using nadena.dev.modular_avatar.core;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using Driver = VRC.SDKBase.VRC_AvatarParameterDriver;
using Control = VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu.Control;

[Serializable, BeiJiangTool("lock.legacy","旧版连续输入锁","材质与功能",32,"数字键盘与混合解锁效果","北酱工具/旧版连续输入锁")]
public sealed class BJLockModule : BeiJiangToolModule
{
    const string Holder = "BJ_菜单密码锁";
    [SerializeField] GameObject root;
    [SerializeField] string input="VRCEmote", output="BJ_Unlocked";
    [NonSerialized] string pin="";
    [SerializeField] bool reuse=true, saved, sync=true, a=true,b,c,d;
    [SerializeField] AnimationClip locked, unlocked;
    [Serializable] class Row
    {
        public GameObject target;
        public Renderer renderer;
        public string key="";
        public float off, on=1;
    }
    [SerializeField] List<Row> objects=new List<Row>(), shapes=new List<Row>(), materials=new List<Row>();
    public override bool SupportsAvatarTarget=>true;
    public override GameObject CurrentAvatarTarget=>root;
    public override void SetAvatarTarget(GameObject value)
    {
        if(root==value)return;
        root=value; pin=""; objects.Clear(); shapes.Clear(); materials.Clear(); locked=unlocked=null;
    }
    public override void DrawGUI()
    {
        SetAvatarTarget((GameObject)EditorGUILayout.ObjectField("模型根目录",root,typeof(GameObject),true));
        pin=EditorGUILayout.PasswordField("密码 · 4 至 12 位",pin??"");
        EditorGUILayout.LabelField("仅用 1–8，允许重复。每次按下后松开，输错从头开始。",EditorStyles.wordWrappedMiniLabel);
        input=EditorGUILayout.TextField("按键参数 · Int",input);
        reuse=EditorGUILayout.Toggle("复用已声明的 Int",reuse);
        EditorGUILayout.HelpBox(reuse?"请确认已有同名 Int，默认 0，建议本地且不保存。1–8 为数字，9 为重新上锁。":"由 MA 新建本地 Int。请避免与已有参数重名。",MessageType.Info);
        output=EditorGUILayout.TextField("解锁结果 · Bool",output);
        sync=EditorGUILayout.Toggle("向其他人同步结果",sync);
        saved=EditorGUILayout.Toggle("保存解锁状态",saved);
        if(!sync) EditorGUILayout.HelpBox("关闭同步后，其他人会一直看到锁定效果。",MessageType.Warning);
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("混合效果  /  可多选",EditorStyles.boldLabel);
        Group(ref a,"A   隐藏物件",objects,0);
        Group(ref b,"B   BlendShape",shapes,1);
        Group(ref c,"C   Shader 浮点属性",materials,2);
        d=EditorGUILayout.ToggleLeft("D   自定义联动 / 动画",d,EditorStyles.boldLabel);
        if(d){
            EditorGUILayout.HelpBox("可留空，仅使用上面的 Bool 驱动已有逻辑。动画路径相对模型根，两个片段请使用相同属性。",MessageType.Info);
            locked=(AnimationClip)EditorGUILayout.ObjectField("锁定动画",locked,typeof(AnimationClip),false);
            unlocked=(AnimationClip)EditorGUILayout.ObjectField("解锁动画",unlocked,typeof(AnimationClip),false);
        }
        using(new EditorGUI.DisabledScope(!root || EditorApplication.isPlayingOrWillChangePlaymode)){
            if(GUILayout.Button("生成 / 更新密码锁",GUILayout.Height(34))){
                try{ Build(); pin=""; }
                catch(Exception ex){ Debug.LogException(ex); EditorUtility.DisplayDialog("生成失败",ex.Message,"知道了"); }
            }
        }
    }
    void Group(ref bool enabled,string title,List<Row> rows,int mode)
    {
        enabled=EditorGUILayout.ToggleLeft(title,enabled,EditorStyles.boldLabel);
        if(!enabled)return;
        if(mode==0)EditorGUILayout.LabelField("锁定时隐藏，解锁时启用。请选择常驻物件，避免与换装开关冲突。",EditorStyles.wordWrappedMiniLabel);
        if(mode==2)EditorGUILayout.LabelField("使用首个材质的属性列表。动画作用于 Renderer，不能指定单一材质槽。",EditorStyles.wordWrappedMiniLabel);
        for(int i=0;i<rows.Count;i++){
            var r=rows[i];
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            if(mode==0)r.target=(GameObject)EditorGUILayout.ObjectField(r.target,typeof(GameObject),true);
            else r.renderer=(Renderer)EditorGUILayout.ObjectField(r.renderer,mode==1?typeof(SkinnedMeshRenderer):typeof(Renderer),true);
            bool remove=GUILayout.Button("移除",GUILayout.Width(48));
            EditorGUILayout.EndHorizontal();
            if(mode!=0){
                var keys=Keys(r.renderer,mode);
                if(keys.Count>0){
                    int ix=keys.IndexOf(r.key);
                    keys.Insert(0,"请选择属性");
                    int n=EditorGUILayout.Popup("属性",ix+1,keys.ToArray());
                    r.key=n==0?"":keys[n];
                }else EditorGUILayout.LabelField("未找到可用属性");
                r.off=EditorGUILayout.FloatField("锁定值",r.off);
                r.on=EditorGUILayout.FloatField("解锁值",r.on);
            }
            EditorGUILayout.EndVertical();
            if(remove)rows.RemoveAt(i--);
        }
        if(GUILayout.Button("+ 添加目标"))rows.Add(new Row{off=mode==1?100:0,on=mode==1?0:1});
    }
    static List<string> Keys(Renderer renderer,int mode){
        var keys=new List<string>();
        if(!renderer)return keys;
        if(mode==1){
            var skin=renderer as SkinnedMeshRenderer;
            if(skin && skin.sharedMesh)for(int i=0;i<skin.sharedMesh.blendShapeCount;i++)keys.Add(skin.sharedMesh.GetBlendShapeName(i));
        }else if(renderer.sharedMaterial && renderer.sharedMaterial.shader){
            var shader=renderer.sharedMaterial.shader;
            for(int i=0;i<shader.GetPropertyCount();i++){
                var t=shader.GetPropertyType(i);
                if(t==UnityEngine.Rendering.ShaderPropertyType.Float || t==UnityEngine.Rendering.ShaderPropertyType.Range)keys.Add(shader.GetPropertyName(i));
            }
        }
        return keys;
    }
    static void Check(bool ok,string msg){if(!ok)throw new InvalidOperationException(msg);}
    void Build(){
        Check(root.scene.IsValid() && root.GetComponent<VRCAvatarDescriptor>(),"请选择场景里的 Avatar 根物体。");
        Check(System.Text.RegularExpressions.Regex.IsMatch(pin??"", @"\A[1-8]{4,12}\z"),"密码请填写 4–12 位，数字范围 1–8。");
        Check(!string.IsNullOrWhiteSpace(input)&&!string.IsNullOrWhiteSpace(output)&&input!=output&&input!="IsLocal"&&output!="IsLocal"&&input.Trim()==input&&output.Trim()==output,"请检查两个参数名。");
        Check(a||b||c||d,"请至少选一项效果。");
        Check(!d || (locked!=null)==(unlocked!=null),"自定义动画请成对填写。");
        var old=root.transform.Find(Holder);
        if(old){
            Check(old.GetComponent<ModularAvatarMergeAnimator>() && old.GetComponent<ModularAvatarMenuInstaller>(),"存在同名物件，请先检查。");
            if(!EditorUtility.DisplayDialog("更新密码锁","将替换整个 BJ_菜单密码锁 子树，手动添加的子物体也会被移除。旧动画资产保留。","更新","取消"))return;
        }
        var desc=root.GetComponent<VRCAvatarDescriptor>();
        if(desc.expressionParameters && desc.expressionParameters.parameters!=null)
            foreach(var p in desc.expressionParameters.parameters){
                if(p==null)continue;
                if(p.name==input)Check(reuse && p.valueType==VRCExpressionParameters.ValueType.Int,"输入参数已存在，请复用并确认类型为 Int。");
                Check(p.name!=output,"结果参数已存在，请使用新的 Bool 名称。");
            }
        var off=d&&locked?UnityEngine.Object.Instantiate(locked):new AnimationClip();
        var on=d&&unlocked?UnityEngine.Object.Instantiate(unlocked):new AnimationClip();
        var used=new HashSet<string>();
        HashSet<string> Bindings(AnimationClip clip){
            var set=new HashSet<string>();
            foreach(var x in AnimationUtility.GetCurveBindings(clip))set.Add(x.path+"|"+x.type+"|"+x.propertyName);
            foreach(var x in AnimationUtility.GetObjectReferenceCurveBindings(clip))set.Add(x.path+"|"+x.type+"|"+x.propertyName);
            return set;
        }
        used=Bindings(off);
        Check(used.SetEquals(Bindings(on)),"两段动画的属性或路径不一致，请补齐。");
        void Apply(List<Row> rows,int mode){
            Check(rows.Count>0,"已勾选的效果缺少目标。");
            foreach(var r in rows){
                GameObject go=mode==0?r.target:r.renderer?r.renderer.gameObject:null;
                Check(go && go.transform.IsChildOf(root.transform) && (!old || !go.transform.IsChildOf(old)) && (mode!=0 || go!=root),"目标必须在当前模型内，不能隐藏根物体或选择锁本身。");
                if(mode!=0)Check(Keys(r.renderer,mode).Contains(r.key),"请为 "+go.name+" 选择有效属性。");
                string path=AnimationUtility.CalculateTransformPath(go.transform,root.transform);
                Check(path=="" || root.transform.Find(path)==go.transform,"路径有歧义，请检查重名或斜杠。");
                var type=mode==0?typeof(GameObject):r.renderer.GetType();
                string key=mode==0?"m_IsActive":(mode==1?"blendShape.":"material.")+r.key;
                Check(used.Add(path+"|"+type+"|"+key),"重复控制属性 "+path+" / "+key);
                off.SetCurve(path,type,key,AnimationCurve.Constant(0,1f/60,r.off));
                on.SetCurve(path,type,key,AnimationCurve.Constant(0,1f/60,r.on));
            }
        }
        if(a)Apply(objects,0); if(b)Apply(shapes,1); if(c)Apply(materials,2);
        global::BeiJiangTools.Workbench.BJOutputPaths.EnsureFolder(global::BeiJiangTools.Workbench.BJOutputPaths.Locks);
        string folder=AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder(global::BeiJiangTools.Workbench.BJOutputPaths.Locks,"BJLock_"+Guid.NewGuid().ToString("N").Substring(0,10)));
        Check(!string.IsNullOrEmpty(folder),"资产目录创建失败。");
        Undo.IncrementCurrentGroup();
        int group=Undo.GetCurrentGroup();
        try{
            AssetDatabase.CreateAsset(off,folder+"/Locked.anim");
            AssetDatabase.CreateAsset(on,folder+"/Unlocked.anim");
            var fx=Graph(folder,off,on,used.Count>0);
            AssetDatabase.SaveAssets();
            if(old)Undo.DestroyObjectImmediate(old.gameObject);
            var holder=Menu(root,Holder,0);
            holder.GetComponent<ModularAvatarMenuItem>().Control.name="密码锁";
            Undo.AddComponent<ModularAvatarMenuInstaller>(holder);
            var pad=Menu(holder,"输入密码",0);
            for(int i=1;i<=8;i++)Menu(pad,i.ToString(),i);
            Menu(holder,"重新上锁",9);
            var pars=Undo.AddComponent<ModularAvatarParameters>(holder);
            pars.parameters=new List<ParameterConfig>();
            if(!reuse)pars.parameters.Add(new ParameterConfig{nameOrPrefix=input,syncType=ParameterSyncType.Int,localOnly=true,saved=false});
            pars.parameters.Add(new ParameterConfig{nameOrPrefix=output,syncType=ParameterSyncType.Bool,localOnly=!sync,saved=saved});
            var merge=Undo.AddComponent<ModularAvatarMergeAnimator>(holder);
            merge.animator=fx;
            merge.layerType=VRCAvatarDescriptor.AnimLayerType.FX;
            merge.pathMode=MergeAnimatorPathMode.Absolute;
            EditorUtility.SetDirty(merge); EditorUtility.SetDirty(pars);
            Undo.CollapseUndoOperations(group);
            EditorGUIUtility.PingObject(holder);
            Debug.Log("已生成密码锁 "+folder,holder);
        }catch{Undo.RevertAllDownToGroup(group);AssetDatabase.DeleteAsset(folder);throw;}
    }
    GameObject Menu(GameObject parent,string label,int value){
        var go=new GameObject(label);
        go.transform.SetParent(parent.transform,false);
        Undo.RegisterCreatedObjectUndo(go,"生成密码锁");
        var item=Undo.AddComponent<ModularAvatarMenuItem>(go);
        item.Control=new Control{name=label,type=value==0?Control.ControlType.SubMenu:Control.ControlType.Button};
        if(value==0)item.MenuSource=SubmenuSource.Children;
        else{
            item.automaticValue=false;
            item.Control.parameter=new Control.Parameter{name=input};
            item.Control.value=value;
        }
        EditorUtility.SetDirty(item);
        return go;
    }
    AnimatorController Graph(string folder,AnimationClip off,AnimationClip on,bool display){
        var fx=AnimatorController.CreateAnimatorControllerAtPath(folder+"/Lock.controller");
        fx.AddParameter(input,AnimatorControllerParameterType.Int);
        fx.AddParameter(output,AnimatorControllerParameterType.Bool);
        fx.AddParameter("IsLocal",AnimatorControllerParameterType.Bool);
        var layers=fx.layers;
        layers[0].name="BJ Lock Input"; layers[0].defaultWeight=1; fx.layers=layers;
        var sm=layers[0].stateMachine;
        var empty=new AnimationClip();
        AssetDatabase.CreateAsset(empty,folder+"/Idle.anim");
        AnimatorState State(string label,int x,int y,AnimationClip clip){
            var s=sm.AddState(label,new Vector3(x,y,0));
            s.motion=clip; s.writeDefaultValues=false;
            return s;
        }
        AnimatorStateTransition Edge(AnimatorState from,AnimatorState to,AnimatorConditionMode mode,int value,string param){
            var t=from.AddTransition(to);
            t.hasExitTime=false; t.duration=0;
            t.AddCondition(mode,value,param);
            return t;
        }
        void SetFlag(AnimatorState s,float v){
            var driver=s.AddStateMachineBehaviour<VRCAvatarParameterDriver>();
            driver.localOnly=true;
            driver.parameters=new List<Driver.Parameter>{new Driver.Parameter{name=output,type=Driver.ChangeType.Set,value=v}};
            EditorUtility.SetDirty(driver);
        }
        var ready=new AnimatorState[pin.Length];
        for(int i=0;i<pin.Length;i++)ready[i]=State("Digit "+(i+1),300,100+i*100,empty);
        sm.defaultState=ready[0];
        var reset=State("Reset",0,300,empty);
        var relock=State("Relock",0,100,empty);
        SetFlag(relock,0);
        Edge(reset,ready[0],AnimatorConditionMode.Equals,0,input);
        Edge(relock,ready[0],AnimatorConditionMode.Equals,0,input);
        for(int i=0;i<pin.Length;i++){
            bool final=i==pin.Length-1;
            var wait=State(final?"Unlock":"Release "+(i+1),600,100+i*100,empty);
            if(final)SetFlag(wait,1);
            Edge(wait,final?ready[0]:ready[i+1],AnimatorConditionMode.Equals,0,input);
            int digit=pin[i]-'0';
            void Key(int n,AnimatorState dest){
                Edge(ready[i],dest,AnimatorConditionMode.Equals,n,input).AddCondition(AnimatorConditionMode.If,0,"IsLocal");
            }
            Key(9,relock); Key(digit,wait);
            var wrong=Edge(ready[i],reset,AnimatorConditionMode.Greater,0,input);
            wrong.AddCondition(AnimatorConditionMode.NotEqual,digit,input);
            wrong.AddCondition(AnimatorConditionMode.NotEqual,9,input);
            wrong.AddCondition(AnimatorConditionMode.If,0,"IsLocal");
        }
        EditorUtility.SetDirty(sm);
        if(display){
            fx.AddLayer("BJ Lock Effects");
            layers=fx.layers; layers[1].defaultWeight=1; fx.layers=layers;
            sm=layers[1].stateMachine;
            var first=State("Locked",300,100,off);
            var second=State("Unlocked",600,100,on);
            sm.defaultState=first;
            Edge(first,second,AnimatorConditionMode.If,0,output);
            Edge(second,first,AnimatorConditionMode.IfNot,0,output);
            EditorUtility.SetDirty(sm);
        }
        EditorUtility.SetDirty(fx);
        return fx;
    }
}
public sealed class BeiJiangAvatarLock : BeiJiangToolWindow
{
    protected override BeiJiangToolModule CreateModule()=>new BJLockModule();
    [MenuItem("北酱工具/旧版连续输入锁")]
    public static void Open()=>GetWindow<BeiJiangAvatarLock>("旧版连续输入锁");
}
