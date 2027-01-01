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
                menu.automaticValue = false; menu.isSaved = tool.saved; menu.isSynced = tool.synced;
                var parameters = tool.gameObject.AddComponent<ModularAvatarParameters>();
                parameters.parameters.Add(new ParameterConfig { nameOrPrefix = p, syncType = ParameterSyncType.Bool, defaultValue = 0,
                    hasExplicitDefaultValue = true, saved = tool.saved, localOnly = !tool.synced, internalParameter = false });
            });
            InPhase(BuildPhase.Optimizing).AfterPlugin("nadena.dev.modular-avatar").Run("生成最终 FX 层控制", ctx =>
            {
                var avatar = ctx.AvatarRootObject;
                var tool = Find(avatar);
                if (!tool) return;
                var descriptor = avatar.GetComponent<VRCAvatarDescriptor>();
                var original = BJMmdUI.FX(avatar);
                if (!original) throw new Exception("MMD 兼容需要有效的 FX AnimatorController");
                var layers = original.layers;
                var selected = new HashSet<int>();
                foreach (var name in tool.layers)
                {
                    var matches = Enumerable.Range(0, layers.Length).Where(i => layers[i].name == name).ToArray();
                    if (matches.Length != 1) throw new Exception("MMD 无法唯一定位 FX 层：" + name);
                    selected.Add(matches[0]);
                }
                if (tool.autoExpressions)
                    for (int i = 0; i < layers.Length; i++) if (BJMmdUI.IsExpression(layers[i].name)) selected.Add(i);
                Debug.Log("北酱 MMD：参数 " + tool.parameter + "，屏蔽层：" + string.Join(", ", selected.Select(i => i + ": " + layers[i].name)));
                if (selected.Count == 0) Debug.LogWarning("北酱 MMD：没有匹配到任何表情层");
                if (selected.Contains(0)) throw new Exception("MMD 无法屏蔽 FX 基础层（第 0 层），请取消选择");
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
                var empty = new AnimationClip { name = "BJ MMD Empty" };
                ctx.AssetSaver.SaveAsset(empty);
                normal.motion = empty; mmd.motion = empty;
                foreach (int i in selected)
                {
                    var targetLayer = fx.layers[i];
                    if (targetLayer.syncedLayerIndex >= 0 || !targetLayer.stateMachine)
                        throw new Exception("MMD 暂不支持同步动画层：" + targetLayer.name);
                    var root = Object.Instantiate(targetLayer.stateMachine);
                    ctx.AssetSaver.SaveAsset(root);
                    var previous = root.defaultState;
                    if (!previous) throw new Exception("MMD 动画层缺少默认状态：" + targetLayer.name);
                    var muted = root.AddState("BJ MMD 暂停");
                    ctx.AssetSaver.SaveAsset(muted);
                    muted.motion = empty;
                    muted.writeDefaultValues = false;
                    var existing = root.anyStateTransitions;
                    var guarded = new List<AnimatorStateTransition>();
                    foreach (var oldTransition in existing)
                    {
                        var copy = Object.Instantiate(oldTransition);
                        ctx.AssetSaver.SaveAsset(copy);
                        copy.AddCondition(AnimatorConditionMode.IfNot, 0, tool.parameter);
                        guarded.Add(copy);
                    }
                    root.anyStateTransitions = guarded.ToArray();
                    var pause = root.AddAnyStateTransition(muted);
                    pause.hasExitTime = false; pause.duration = 0; pause.canTransitionToSelf = false;
                    pause.AddCondition(AnimatorConditionMode.If, 0, tool.parameter);
                    ctx.AssetSaver.SaveAsset(pause);
                    var resume = muted.AddTransition(previous);
                    resume.hasExitTime = false; resume.duration = 0;
                    resume.AddCondition(AnimatorConditionMode.IfNot, 0, tool.parameter);
                    ctx.AssetSaver.SaveAsset(resume);
                    targetLayer.stateMachine = root;
                    var updated = fx.layers;
                    updated[i] = targetLayer;
                    fx.layers = updated;
                    var off = mmd.AddStateMachineBehaviour<VRCAnimatorLayerControl>();
                    off.playable = VRCAnimatorLayerControl.BlendableLayer.FX;
                    off.layer = i; off.goalWeight = 0; off.blendDuration = 0;
                    ctx.AssetSaver.SaveAsset(off);
                    var on = normal.AddStateMachineBehaviour<VRCAnimatorLayerControl>();
                    on.playable = VRCAnimatorLayerControl.BlendableLayer.FX;
                    on.layer = i; on.goalWeight = layers[i].defaultWeight; on.blendDuration = 0;
                    ctx.AssetSaver.SaveAsset(on);
                }
                var enter = normal.AddTransition(mmd); enter.hasExitTime = false; enter.duration = 0;
                enter.AddCondition(AnimatorConditionMode.If, 0, tool.parameter); ctx.AssetSaver.SaveAsset(enter);
                var exit = mmd.AddTransition(normal); exit.hasExitTime = false; exit.duration = 0;
                exit.AddCondition(AnimatorConditionMode.IfNot, 0, tool.parameter); ctx.AssetSaver.SaveAsset(exit);
                fx.AddLayer(new AnimatorControllerLayer { name = "BJ MMD 控制", stateMachine = machine, defaultWeight = 1 });
                var playable = descriptor.baseAnimationLayers;
                for (int i = 0; i < playable.Length; i++) if (playable[i].type == VRCAvatarDescriptor.AnimLayerType.FX)
                { playable[i].animatorController = fx; playable[i].isDefault = false; }
                descriptor.baseAnimationLayers = playable;
                Object.DestroyImmediate(tool);
            });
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
