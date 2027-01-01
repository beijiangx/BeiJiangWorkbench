#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using nadena.dev.modular_avatar.core;
using nadena.dev.ndmf;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using Object = UnityEngine.Object;

[assembly: ExportsPlugin(typeof(BeiJiangTools.Expressions.BJMmdPlugin))]
namespace BeiJiangTools.Expressions
{
    internal static class BJMmdUI
    {
        private static Texture2D previewIcon;
        
        static BJMmdUI()
        {
            AssemblyReloadEvents.beforeAssemblyReload += ReleaseIcon;
            EditorApplication.quitting += ReleaseIcon;
        }
        private static void ReleaseIcon()
        {
            if (previewIcon) Object.DestroyImmediate(previewIcon);
            previewIcon = null;
        }
        internal static Texture2D MakeIcon(Color color)
        {
            var mask = GetPreviewIcon();
            var pixels = mask.GetPixels32();
            Color32 tint = color;
            for (int i=0;i<pixels.Length;i++)
                pixels[i] = new Color32(tint.r,tint.g,tint.b,(byte)((pixels[i].a*tint.a+127)/255));
            var tex = new Texture2D(256,256,TextureFormat.RGBA32,false) { name = "BJ MMD Wink Icon", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tex.SetPixels32(pixels); tex.Apply(false,false);
            return tex;
        }
        private static Texture2D GetPreviewIcon()
        {
            if (!previewIcon)
            {
                previewIcon = MakeMask();
                previewIcon.hideFlags = HideFlags.HideAndDontSave;
            }
            return previewIcon;
        }
        private static Texture2D MakeMask()
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = "BJ MMD Wink Icon";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var lines = new List<Vector4>();
            void Curve(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
            {
                var prev = a;
                for (int i=1;i<=24;i++)
                {
                    float t=i/24f, u=1-t;
                    var p=u*u*u*a+3*u*u*t*b+3*u*t*t*c+t*t*t*d;
                    lines.Add(new Vector4(prev.x,256-prev.y,p.x,256-p.y)); prev=p;
                }
            }
            void C(float ax,float ay,float bx,float by,float cx,float cy,float dx,float dy)
                => Curve(new Vector2(ax,ay),new Vector2(bx,by),new Vector2(cx,cy),new Vector2(dx,dy));
            C(171,84,160,88,150,94,142,100); C(142,100,150,107,162,113,171,116);
            C(104,139,108,158,125,158,128,140); C(128,140,131,158,148,158,152,139);
            void Star(float x,float y,float s)
            {
                C(x,y-s,x,y-s*.3f,x+s*.3f,y,x+s,y);
                C(x+s,y,x+s*.3f,y,x,y+s*.3f,x,y+s);
                C(x,y+s,x,y+s*.3f,x-s*.3f,y,x-s,y);
                C(x-s,y,x-s*.3f,y,x,y-s*.3f,x,y-s);
            }
            Star(203,29,14); Star(30,161,13);
            C(49,235,53,184,65,184,72,235); C(72,235,79,184,91,184,95,235);
            C(108,235,112,184,124,184,131,235); C(131,235,138,184,150,184,154,235);
            C(169,235,169,222,169,210,169,197); C(169,197,215,190,215,241,169,235);
            for(int i=0;i<96;i++)
            {
                float t=i*Mathf.PI*2/96, q=(i+1)*Mathf.PI*2/96;
                lines.Add(new Vector4(96+12*Mathf.Cos(t),161+24*Mathf.Sin(t),96+12*Mathf.Cos(q),161+24*Mathf.Sin(q)));
            }
            float Segment(Vector2 p, Vector4 l)
            {
                var a = new Vector2(l.x,l.y); var b = new Vector2(l.z,l.w);
                var v = b-a;
                return Vector2.Distance(p,a+v*Mathf.Clamp01(Vector2.Dot(p-a,v)/v.sqrMagnitude));
            }
            var coverage = new float[size*size];
            for (int y=0;y<size;y++) for (int x=0;x<size;x++)
            {
                var p = new Vector2(x+.5f,y+.5f);
                coverage[y*size+x] = Mathf.Clamp01(3.5f-Mathf.Abs(Vector2.Distance(p,new Vector2(128,153))-76));
            }
            foreach (var l in lines)
            {
                int x0=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(l.x,l.z)-4)), x1=Mathf.Min(size-1,Mathf.CeilToInt(Mathf.Max(l.x,l.z)+4));
                int y0=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(l.y,l.w)-4)), y1=Mathf.Min(size-1,Mathf.CeilToInt(Mathf.Max(l.y,l.w)+4));
                for(int y=y0;y<=y1;y++) for(int x=x0;x<=x1;x++)
                    coverage[y*size+x]=Mathf.Max(coverage[y*size+x],Mathf.Clamp01(3.5f-Segment(new Vector2(x+.5f,y+.5f),l)));
            }
            var pixels = new Color32[size*size];
            for(int i=0;i<pixels.Length;i++) pixels[i]=new Color32(255,255,255,(byte)Mathf.RoundToInt(coverage[i]*255));
            tex.SetPixels32(pixels); tex.Apply(false,false);
            return tex;
        }
        private static void DrawIconSettings(SerializedObject so)
        {
            var custom = so.FindProperty("useCustomIcon");
            var color = so.FindProperty("iconColor");
            var image = so.FindProperty("customIcon");
            custom.boolValue = EditorGUILayout.Popup("菜单图标",custom.boolValue ? 1 : 0,new[]{"默认线条图标","自定义图片"}) == 1;
            Texture2D display;
            if (custom.boolValue)
            {
                EditorGUILayout.PropertyField(image,new GUIContent("本地图片"));
                display = image.objectReferenceValue as Texture2D;
            }
            else
            {
                EditorGUILayout.PropertyField(color,new GUIContent("图标颜色"));
                display = GetPreviewIcon();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                var rect = GUILayoutUtility.GetRect(80,80,GUILayout.Width(80),GUILayout.Height(80));
                if (display)
                {
                    var oldColor = GUI.color;
                    try
                    {
                        if (!custom.boolValue) GUI.color = color.colorValue;
                        GUI.DrawTexture(rect,display,ScaleMode.ScaleToFit,true);
                    }
                    finally { GUI.color = oldColor; }
                }
                else GUI.Box(rect,"无图标");
                GUILayout.FlexibleSpace();
            }
        }
        internal static AnimatorController FX(GameObject avatar)
        {
            var d = avatar.GetComponent<VRCAvatarDescriptor>();
            if (!d) return null;
            return d.baseAnimationLayers.FirstOrDefault(x => x.type == VRCAvatarDescriptor.AnimLayerType.FX).animatorController as AnimatorController;
        }
        internal static bool IsExpression(string name) =>
            name.StartsWith("BJ 菜单表情 · 播放", StringComparison.Ordinal) ||
            name.StartsWith("BJ 说话 · 嘴部恢复", StringComparison.Ordinal);
        private static IEnumerable<AnimationClip> Clips(Motion motion)
        {
            if (motion is AnimationClip clip) yield return clip;
            else if (motion is BlendTree tree)
                foreach (var child in tree.children)
                    foreach (var c in Clips(child.motion)) yield return c;
        }
        private static IEnumerable<AnimationClip> Clips(AnimatorStateMachine machine)
        {
            if (!machine) yield break;
            foreach (var state in machine.states)
                foreach (var clip in Clips(state.state.motion)) yield return clip;
            foreach (var child in machine.stateMachines)
                foreach (var clip in Clips(child.stateMachine)) yield return clip;
        }
        private static bool FaceLayer(AnimatorControllerLayer layer, GameObject root, SkinnedMeshRenderer face, Transform relative)
        {
            string path = face && face.transform.IsChildOf(relative) ? AnimationUtility.CalculateTransformPath(face.transform, relative) : null;
            if (face && path == null) return false;
            return Clips(layer.stateMachine).Any(c => AnimationUtility.GetCurveBindings(c).Any(b =>
                b.type == typeof(SkinnedMeshRenderer) && b.propertyName.StartsWith("blendShape.", StringComparison.Ordinal) && (path == null || b.path == path)));
        }
        private sealed class LayerRow
        {
            public string name, origin;
            public bool face;
        }
        private static List<LayerRow> Rows(GameObject avatar, SkinnedMeshRenderer face)
        {
            var rows = new List<LayerRow>();
            var fx = FX(avatar);
            if (fx) foreach (var layer in fx.layers)
                rows.Add(new LayerRow { name = layer.name, origin = "原始 FX", face = FaceLayer(layer, avatar, face, avatar.transform) });
            foreach (var merge in avatar.GetComponentsInChildren<ModularAvatarMergeAnimator>(true))
            {
                if (!merge.enabled || !merge.gameObject.activeInHierarchy || merge.layerType != VRCAvatarDescriptor.AnimLayerType.FX || !(merge.animator is AnimatorController ac)) continue;
                foreach (var layer in ac.layers)
                    rows.Add(new LayerRow { name = layer.name, origin = merge.gameObject.name, face = FaceLayer(layer, avatar, face, merge.pathMode == MergeAnimatorPathMode.Absolute ? avatar.transform : merge.transform) });
            }
            return rows;
        }
        internal static void Draw(GameObject avatar, SkinnedMeshRenderer face)
        {
            using (BJFaceUI.Panel(3))
            {
                EditorGUILayout.LabelField("MMD 表情兼容", EditorStyles.boldLabel);
                var tool = avatar.GetComponentInChildren<BJMmdCompatibility>(true);
                if (!tool)
                {
                    EditorGUILayout.HelpBox("开启 MMD 模式时暂停指定 FX 表情层，关闭时恢复原始权重。", MessageType.Info);
                    if (BJFaceUI.ActionButton("创建 MMD 兼容组件", 1))
                    {
                        var go = new GameObject("BJ_MMD");
                        Undo.RegisterCreatedObjectUndo(go, "创建 MMD 兼容组件");
                        Undo.SetTransformParent(go.transform, avatar.transform, "绑定 Avatar");
                        go.transform.localPosition = Vector3.zero;
                        go.transform.localRotation = Quaternion.identity;
                        go.transform.localScale = Vector3.one;
                        tool = Undo.AddComponent<BJMmdCompatibility>(go);
                        tool.face = face;
                        Undo.AddComponent<ModularAvatarMenuInstaller>(go);
                        EditorUtility.SetDirty(tool);
                    }
                    return;
                }
                DrawSettings(tool, avatar);
            }
        }
        internal static void DrawSettings(BJMmdCompatibility tool, GameObject avatar)
        {
            var so = new SerializedObject(tool);
            so.Update();
            foreach (var pair in new[] { ("menuName","菜单名称"), ("parameter","参数名称"), ("saved","保存状态"), ("synced","参数同步"), ("autoExpressions","自动屏蔽生成的菜单表情层"), ("face","脸部网格") })
                EditorGUILayout.PropertyField(so.FindProperty(pair.Item1), new GUIContent(pair.Item2));
            DrawIconSettings(so);
            so.ApplyModifiedProperties();
            var rows = Rows(avatar, tool.face);
            if (BJFaceUI.ActionButton("自动勾选表情相关层", 1))
            {
                Undo.RecordObject(tool, "识别表情层");
                foreach (var row in rows.Where(r => r.face))
                    if (!tool.layers.Contains(row.name)) tool.layers.Add(row.name);
                EditorUtility.SetDirty(tool);
                PrefabUtility.RecordPrefabInstancePropertyModifications(tool);
            }
            foreach (var group in rows.GroupBy(r => r.name))
            {
                bool auto = tool.autoExpressions && IsExpression(group.Key);
                bool selected = tool.layers.Contains(group.Key);
                using (new EditorGUI.DisabledScope(auto))
                {
                    bool next = EditorGUILayout.ToggleLeft(group.Key + "  [" + string.Join(", ", group.Select(r => r.origin)) + "]" + (group.Any(r => r.face) ? " · 表情" : ""), auto || selected);
                    if (!auto && next != selected)
                    {
                        Undo.RecordObject(tool, "选择 MMD 屏蔽层");
                        if (next) tool.layers.Add(group.Key); else tool.layers.RemoveAll(n => n == group.Key);
                        EditorUtility.SetDirty(tool);
                        PrefabUtility.RecordPrefabInstancePropertyModifications(tool);
                    }
                }
                if (group.Count() > 1) EditorGUILayout.HelpBox("同名层无法安全区分，构建时将拒绝手动屏蔽该名称。", MessageType.Warning);
            }
            foreach (var missing in tool.layers.Where(n => !rows.Any(r => r.name == n)).ToArray())
                if (GUILayout.Button("移除失效选择：" + missing))
                { Undo.RecordObject(tool, "移除失效层"); tool.layers.Remove(missing); EditorUtility.SetDirty(tool); }
            if (GUILayout.Button("定位组件 / 设置 MA 菜单安装位置")) Selection.activeGameObject = tool.gameObject;
            EditorGUILayout.HelpBox("菜单位置通过组件上的 MA Menu Installer 设置。未指定脸部时会识别所有 BlendShape 动画，请检查勾选结果。", MessageType.None);
        }
    }
    [CustomEditor(typeof(BJMmdCompatibility))]
    public sealed class BJMmdInspector : Editor
    {
        public override void OnInspectorGUI()
        {
            var tool = (BJMmdCompatibility)target;
            var descriptor = tool.GetComponentInParent<VRCAvatarDescriptor>();
            if (!descriptor) { DrawDefaultInspector(); return; }
            BJMmdUI.DrawSettings(tool, descriptor.gameObject);
        }
    }
    public sealed class BJMmdPlugin : Plugin<BJMmdPlugin>
    {
        public override string QualifiedName => "beijiang.mmd-compatibility";
        public override string DisplayName => "北酱 · MMD 表情兼容";
        protected override void Configure()
        {
            InPhase(BuildPhase.Resolving).BeforePlugin("nadena.dev.modular-avatar").Run("创建 MMD 菜单", ctx =>
            {
                var tool = Find(ctx.AvatarRootObject);
                if (!tool) return;
                string p = tool.parameter;
                if (string.IsNullOrWhiteSpace(p) || p != p.Trim()) throw new Exception("MMD 参数名称无效");
                var avatar = ctx.AvatarRootObject;
                var d = avatar.GetComponent<VRCAvatarDescriptor>();
                if (d.expressionParameters && d.expressionParameters.parameters.Any(x => x.name == p))
                    throw new Exception("MMD 参数已存在：" + p);
                if (avatar.GetComponentsInChildren<ModularAvatarParameters>(true).Any(x => x.parameters.Any(y => y.nameOrPrefix == p)))
                    throw new Exception("MMD 参数与现有 MA 参数冲突：" + p);
                var installer = tool.GetComponent<ModularAvatarMenuInstaller>() ?? tool.gameObject.AddComponent<ModularAvatarMenuInstaller>();
                if (installer.menuToAppend) throw new Exception("MMD 菜单安装器源菜单必须留空");
                var menu = tool.gameObject.AddComponent<ModularAvatarMenuItem>();
                menu.label = tool.menuName;
                menu.Control = new VRCExpressionsMenu.Control { name = tool.menuName, type = VRCExpressionsMenu.Control.ControlType.Toggle,
                    parameter = new VRCExpressionsMenu.Control.Parameter { name = p }, value = 1 };
                if (tool.useCustomIcon) menu.Control.icon = tool.customIcon;
                else
                {
                    var icon = BJMmdUI.MakeIcon(tool.iconColor);
                    ctx.AssetSaver.SaveAsset(icon);
                    menu.Control.icon = icon;
                }
                menu.automaticValue = false; menu.isSaved = tool.saved; menu.isSynced = tool.synced;
                var parameters = tool.gameObject.AddComponent<ModularAvatarParameters>();
                parameters.parameters.Add(new ParameterConfig { nameOrPrefix = p, syncType = ParameterSyncType.Bool, defaultValue = 0,
                    hasExplicitDefaultValue = true, saved = tool.saved, localOnly = !tool.synced, internalParameter = false });
            });
            InPhase(BuildPhase.Resolving).BeforePlugin("nadena.dev.modular-avatar").Run("生成原始 FX 层控制", ctx =>
            {
                var avatar = ctx.AvatarRootObject;
                var tool = Find(avatar);
                if (!tool) return;
                var descriptor = avatar.GetComponent<VRCAvatarDescriptor>();
                var original = BJMmdUI.FX(avatar);
                if (!original) throw new Exception("MMD 兼容需要有效的 FX AnimatorController");
                var sources = new List<(AnimatorController controller, ModularAvatarMergeAnimator merge)> { (original, null) };
                foreach (var merge in avatar.GetComponentsInChildren<ModularAvatarMergeAnimator>(true))
                    if (merge.enabled && merge.gameObject.activeInHierarchy && merge.layerType == VRCAvatarDescriptor.AnimLayerType.FX && merge.animator is AnimatorController ac)
                        sources.Add((ac, merge));
                foreach (var name in tool.layers)
                    if (sources.Sum(s => s.controller.layers.Count(l => l.name == name)) != 1)
                        throw new Exception("MMD 无法唯一定位 FX 层：" + name);
                foreach (var source in sources)
                {
                    var layers = source.controller.layers;
                    var selected = new HashSet<int>(Enumerable.Range(0, layers.Length).Where(i =>
                        tool.layers.Contains(layers[i].name) || (tool.autoExpressions && BJMmdUI.IsExpression(layers[i].name))));
                    if (selected.Count == 0) continue;
                    if (source.merge == null && selected.Contains(0)) throw new Exception("MMD 无法屏蔽原始 FX 第0层");
                    Debug.Log("北酱 MMD：合并前 " + source.controller.name + " / " + string.Join(", ", selected.Select(i => i + ": " + layers[i].name)));
                    var fx = AddControl(ctx, source.controller, tool, selected);
                    if (source.merge != null) source.merge.animator = fx;
                    else
                    {
                        var playable = descriptor.baseAnimationLayers;
                        for (int i = 0; i < playable.Length; i++) if (playable[i].type == VRCAvatarDescriptor.AnimLayerType.FX)
                        { playable[i].animatorController = fx; playable[i].isDefault = false; }
                        descriptor.baseAnimationLayers = playable;
                    }
                }
                Object.DestroyImmediate(tool);
            });
        }
        private static AnimatorController AddControl(BuildContext ctx, AnimatorController original, BJMmdCompatibility tool, HashSet<int> selected)
        {
                if (original.parameters.Any(p => p.name == tool.parameter && p.type != AnimatorControllerParameterType.Bool))
                    throw new Exception("MMD 参数类型冲突：" + tool.parameter);
                var fx = Object.Instantiate(original);
                fx.name = original.name + " · BJ MMD";
                ctx.AssetSaver.SaveAsset(fx);
                if (!fx.parameters.Any(p => p.name == tool.parameter)) fx.AddParameter(tool.parameter, AnimatorControllerParameterType.Bool);
                var machine = new AnimatorStateMachine { name = "BJ MMD 控制" };
                ctx.AssetSaver.SaveAsset(machine);
                var normal = machine.AddState("Normal");
                var mmd = machine.AddState("MMD");
                ctx.AssetSaver.SaveAsset(normal); ctx.AssetSaver.SaveAsset(mmd);
                normal.writeDefaultValues = false; mmd.writeDefaultValues = false;
                machine.defaultState = normal;
                var empty = new AnimationClip { name = "BJ MMD Normal" };
                var emptyMmd = new AnimationClip { name = "BJ MMD On" };
                ctx.AssetSaver.SaveAsset(empty); ctx.AssetSaver.SaveAsset(emptyMmd);
                normal.motion = empty; mmd.motion = emptyMmd;
                foreach (int i in selected)
                {
                    var off = mmd.AddStateMachineBehaviour<VRCAnimatorLayerControl>();
                    off.playable = VRCAnimatorLayerControl.BlendableLayer.FX;
                    off.layer = i; off.goalWeight = 0; off.blendDuration = 0;
                    ctx.AssetSaver.SaveAsset(off);
                    var on = normal.AddStateMachineBehaviour<VRCAnimatorLayerControl>();
                    on.playable = VRCAnimatorLayerControl.BlendableLayer.FX;
                    on.layer = i; on.goalWeight = 1; on.blendDuration = 0;
                    ctx.AssetSaver.SaveAsset(on);
                }
                var enter = normal.AddTransition(mmd); enter.hasExitTime = false; enter.duration = 0;
                enter.AddCondition(AnimatorConditionMode.If, 0, tool.parameter); ctx.AssetSaver.SaveAsset(enter);
                var exit = mmd.AddTransition(normal); exit.hasExitTime = false; exit.duration = 0;
                exit.AddCondition(AnimatorConditionMode.IfNot, 0, tool.parameter); ctx.AssetSaver.SaveAsset(exit);
                fx.AddLayer(new AnimatorControllerLayer { name = "BJ MMD 控制", stateMachine = machine, defaultWeight = 1 });
                return fx;
        }
        private static BJMmdCompatibility Find(GameObject avatar)
        {
            var tools = avatar.GetComponentsInChildren<BJMmdCompatibility>(true).Where(t => t.enabled && t.gameObject.activeInHierarchy).ToArray();
            if (tools.Length > 1) throw new Exception("每个 Avatar 只允许一个 MMD 兼容组件");
            return tools.FirstOrDefault();
        }
    }
}
#endif
