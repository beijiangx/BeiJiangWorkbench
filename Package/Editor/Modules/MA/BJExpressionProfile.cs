#if UNITY_EDITOR
// 北酱工具 · 菜单表情管理器 v0.8.0
// 北酱工作台内置模块，依赖 VRChat SDK3 和 Modular Avatar。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using BeiJiangTools.Workbench;
using nadena.dev.modular_avatar.core;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using Object = UnityEngine.Object;

namespace BeiJiangTools.Expressions
{
    internal static class BJFaceUI
    {
        private static readonly Dictionary<int,Texture2D> shades = new Dictionary<int,Texture2D>();
        private static readonly Color[] palette = {
            new Color(.33f,.68f,1f), new Color(.32f,.83f,.68f), new Color(.7f,.53f,.98f),
            new Color(1f,.65f,.39f),new Color(.95f,.48f,.68f) };
        static BJFaceUI()
        {
            AssemblyReloadEvents.beforeAssemblyReload += Dispose;
            EditorApplication.quitting += Dispose;
        }
        private static void Dispose()
        {
            foreach (var tex in shades.Values) if (tex) Object.DestroyImmediate(tex);
            shades.Clear();
        }
        internal static EditorGUILayout.VerticalScope Panel(int index)
        {
            if (!shades.TryGetValue(index,out var tex) || !tex)
            {
                tex = new Texture2D(32,32,TextureFormat.RGBA32,false)
                    { hideFlags=HideFlags.HideAndDontSave, wrapMode=TextureWrapMode.Clamp };
                for (int y=0;y<32;y++)
                for (int x=0;x<32;x++)
                {
                    float dx=Mathf.Max(0,Mathf.Abs(x-15.5f)-7.5f);
                    float dy=Mathf.Max(0,Mathf.Abs(y-15.5f)-7.5f);
                    float dist=Mathf.Sqrt(dx*dx+dy*dy);
                    Color c=palette[index];
                    c.a = Mathf.Clamp01(8.5f-dist) * (Mathf.Lerp(.045f,.145f,y/31f)
                        + .18f*Mathf.Clamp01(dist-6.6f));
                    tex.SetPixel(x,y,c);
                }
                tex.Apply(false,true); shades[index]=tex;
            }
            var style = new GUIStyle { border=new RectOffset(9,9,9,9), padding = new RectOffset(12,12,11,11), margin=new RectOffset(4,4,6,6) };
            style.normal.background = tex;
            return new EditorGUILayout.VerticalScope(style);
        }
        internal static bool ActionButton(string title,int index, int height=28)
        {
            Color before = GUI.backgroundColor;
            GUI.backgroundColor = Color.Lerp(Color.white,palette[index],.55f);
            try { return GUILayout.Button(title,new GUIStyle(GUI.skin.button){fontStyle=FontStyle.Bold, alignment=TextAnchor.MiddleCenter, fontSize=12},GUILayout.Height(height+2)); }
            finally { GUI.backgroundColor=before; }
        }
    }

    [Serializable]
    public sealed class BJMenuExpression
    {
        public string id;
        public string displayName;
        public float[] values;
        public Texture2D icon;
        public AnimationClip source;
        public bool animated;
        public float sampleTime;
    }

    // Editor-only asset; no custom scripts are attached to the uploaded avatar.
    public sealed class BJExpressionProfile : ScriptableObject
    {
        public string profileId;
        public string avatarLabel;
        public string avatarKey;
        public int menuNumber;
        public string previousBuildFolder;
        public string facePath;
        public string[] shapeNames;
        public float[] neutral;
        public string neutralRecorded;
        public List<BJMenuExpression> expressions = new List<BJMenuExpression>();
        public string menuName = "表情";
        public string parameter;
        public bool saved;
        public bool synced = true;
        public bool autoShoot = true;
        public bool transparent = true;
        public Color background = new Color(.32f, .37f, .46f, 1f);
        public float zoom = 1.15f, panX, panY, yaw, pitch;
        public int priority = 100;
        public bool allShapes, includeDefault = true, speechLayer;
        public float voiceThreshold = .025f;
        public List<string> mouth = new List<string>();
    }

    [Serializable]
    [BeiJiangTool("ma.expression.menu", "表情管理器", "材质与功能", 35,
        "额外菜单表情 · 自动动画、菜单及表情图标", "北酱工具/表情管理器")]
    public sealed class BJExpressionModule : BeiJiangToolModule
    {
        [SerializeField] private GameObject avatar;
        [SerializeField] private SkinnedMeshRenderer newFace;
        [SerializeField] private BJExpressionProfile profile;
        [SerializeField] private int selected = -1;
        [SerializeField] private string filter = "";
        [SerializeField] private bool changedOnly;
        [SerializeField] private bool showShapes;
        [SerializeField] private Vector2 shapeScroll;
        private const string Output = global::BeiJiangTools.Workbench.BJOutputPaths.Expressions;
        [SerializeField] private bool showLens = false;
        [NonSerialized] private Texture2D preview;
        [NonSerialized] private bool pendingPreview = true;
        [NonSerialized] private double nextPreview;
        [SerializeField] private bool settingsOpen = true;
        [NonSerialized] private string status;
        public override bool SupportsAvatarTarget => true;
        public override GameObject CurrentAvatarTarget => avatar;

        public override void SetAvatarTarget(GameObject value)
        {
            if (value && EditorUtility.IsPersistent(value)) return;
            var root = value ? value.GetComponentInParent<VRCAvatarDescriptor>(true) : null;
            if (root && root.gameObject == avatar) return;
            avatar = root ? root.gameObject : null;
            dirtyCatalog = true;
            newFace = GuessFace();
            ClearPreview();
            Repaint();
        }

        protected override void OnEnable()
        {
            dirtyCatalog = true;
            Undo.undoRedoPerformed += AfterUndo;
            if (!avatar && Selection.activeGameObject) SetAvatarTarget(Selection.activeGameObject);
            if (profile)
            {
                QueueProfile(profile);
            }
        }

        private void InvalidatePreview() { pendingPreview = true; Repaint(); }
        private void AfterUndo()
        {
            rows = null;
            dirtyCatalog=true;
            if (profile) selected = profile.expressions.Count == 0 ? -1 : Mathf.Clamp(selected,0,profile.expressions.Count-1);
            status = null; DropNeutral(); InvalidatePreview();
        }
        protected override void OnDisable()
        {
            EditorApplication.delayCall -= ResolveRequestedProfile;
            switching = false;
            Undo.undoRedoPerformed -= AfterUndo; ClearPreview(); DropNeutral();
            if (profile && AssetDatabase.Contains(profile) && EditorUtility.IsDirty(profile) && !EditorApplication.isCompiling && !EditorApplication.isUpdating)
                AssetDatabase.SaveAssetIfDirty(profile);
        }

        private SkinnedMeshRenderer GuessFace()
        {
            if (!avatar) return null;
            var list = avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Where(x => x.sharedMesh && x.sharedMesh.blendShapeCount > 0).ToArray();
            return list.OrderByDescending(x => x.sharedMesh.blendShapeCount).FirstOrDefault();
        }

        private void ClearPreview()
        {
            if (preview) Object.DestroyImmediate(preview);
            preview = null; pendingPreview = true;
        }

        private void Run(Action a)
        {
            try { a(); Repaint(); }
            catch (ExitGUIException) { throw; }
            catch (Exception e)
            {
                status = "失败：" + e.Message;
                Debug.LogException(e);
                EditorUtility.DisplayDialog("表情管理器", e.Message, "确定");
            }
        }

        private void Change(string label, Action action)
        {
            Undo.RecordObject(profile, label);
            int countBefore = profile.expressions.Count;
            action();
            if (countBefore != profile.expressions.Count) dirtyCatalog=true;
            EditorUtility.SetDirty(profile);
            pendingPreview = true; Repaint();
        }

        private void SaveProfile() { EditorUtility.SetDirty(profile); AssetDatabase.SaveAssets(); }
        private SkinnedMeshRenderer Face()
        {
            if (!avatar || !profile) return null;
            Transform t = string.IsNullOrEmpty(profile.facePath) ? avatar.transform : avatar.transform.Find(profile.facePath);
            return t ? t.GetComponent<SkinnedMeshRenderer>() : null;
        }

        private bool FaceValid(SkinnedMeshRenderer f)
        {
            if (!f || !f.sharedMesh || profile.shapeNames == null || profile.neutral == null ||
                f.sharedMesh.blendShapeCount != profile.shapeNames.Length ||
                profile.neutral.Length != profile.shapeNames.Length) return false;
            for (int i = 0; i < profile.shapeNames.Length; i++)
                if (f.sharedMesh.GetBlendShapeName(i) != profile.shapeNames[i]) return false;
            return true;
        }

        private static float[] Capture(SkinnedMeshRenderer face)
        {
            return Enumerable.Range(0, face.sharedMesh.blendShapeCount).Select(face.GetBlendShapeWeight).ToArray();
        }

        private int NextNumber()
        {
            int max = 0;
            if (AssetDatabase.IsValidFolder(Output))
                foreach (var guid in AssetDatabase.FindAssets("t:BJExpressionProfile", new[] { Output }))
                {
                    var other = AssetDatabase.LoadAssetAtPath<BJExpressionProfile>(AssetDatabase.GUIDToAssetPath(guid));
                    if (other) max = Math.Max(max, other.menuNumber);
                }
            foreach (var t in avatar.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("BJ_Expression_", StringComparison.Ordinal) &&
                    int.TryParse(t.name.Substring("BJ_Expression_".Length), out int n)) max = Math.Max(max, n);
            return checked(max + 1);
        }

        private static string CheckScriptBinding()
        {
            var probe = ScriptableObject.CreateInstance<BJExpressionProfile>();
            try
            {
                MonoScript script = MonoScript.FromScriptableObject(probe);
                string path = script ? AssetDatabase.GetAssetPath(script) : "";
                if (!script || script.GetClass() != typeof(BJExpressionProfile) ||
                    Path.GetFileName(path) != "BJExpressionProfile.cs")
                    throw new InvalidOperationException("配置脚本没有正确绑定。请在 Unity 的 Project 窗口把 BJExpressionProfile7.cs 等带数字的脚本改名为 BJExpressionProfile.cs，保留原 .meta，等待编译后重试。请勿同时保留两份脚本。");
                string guid = AssetDatabase.AssetPathToGUID(path);
                if (guid.Length != 32) throw new InvalidOperationException("无法取得配置脚本 GUID，请检查脚本导入状态。");
                return guid;
            }
            finally { Object.DestroyImmediate(probe); }
        }

        private void NewProfile()
        {
            CheckScriptBinding();
            if (!avatar || EditorUtility.IsPersistent(avatar) || !newFace || !newFace.sharedMesh || newFace.sharedMesh.blendShapeCount == 0 ||
                !(newFace.transform == avatar.transform || newFace.transform.IsChildOf(avatar.transform)))
                throw new InvalidOperationException("请选择当前 Avatar 内含 BlendShape 的脸部网格。");
            string path = AnimationUtility.CalculateTransformPath(newFace.transform, avatar.transform);
            if ((path.Length == 0 ? avatar.transform : avatar.transform.Find(path)) != newFace.transform ||
                newFace.GetComponents<SkinnedMeshRenderer>().Length != 1)
                throw new InvalidOperationException("脸部路径不唯一，请先整理重名物体。");
            string id = Guid.NewGuid().ToString("N").Substring(0, 10);
            string folder = NextFolder(Output, Safe(avatar.name) + "_");
            EnsureFolder(folder);
            var p = ScriptableObject.CreateInstance<BJExpressionProfile>();
            p.profileId = id;
            p.avatarLabel = avatar.name;
            p.avatarKey = ModelKey();
            p.facePath = path;
            p.shapeNames = Enumerable.Range(0, newFace.sharedMesh.blendShapeCount)
                .Select(newFace.sharedMesh.GetBlendShapeName).ToArray();
            if (p.shapeNames.Distinct().Count() != p.shapeNames.Length)
            { Object.DestroyImmediate(p); throw new InvalidOperationException("脸部网格存在重名 BlendShape。"); }
            p.neutral = Capture(newFace);
            p.neutralRecorded = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            p.menuNumber = NextNumber();
            p.parameter = "BJ_Expression_" + p.menuNumber;
            string assetPath = folder + "/ExpressionProfile.asset";
            AssetDatabase.CreateAsset(p, assetPath);
            AssetDatabase.SaveAssetIfDirty(p);
            if (!AssetDatabase.Contains(p) || !File.Exists(assetPath))
                throw new IOException("配置未成功写入 " + assetPath);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            p = AssetDatabase.LoadAssetAtPath<BJExpressionProfile>(assetPath);
            if (!p || p.profileId != id || p.neutral == null || p.shapeNames == null ||
                p.neutral.Length != p.shapeNames.Length)
                throw new InvalidOperationException("新配置写入后无法重新读取。已保留文件，请检查脚本名称及 .meta。");
            QueueProfile(p);
            dirtyCatalog = true;
            selected = -1;
            ClearPreview();
            status = "已建立配置并记录当前脸部为关闭表情时的基准。";
        }

        private void UseProfile(BJExpressionProfile value)
        {
            // Only swap the validated data at the start of a new IMGUI layout.
            // Importing, saving and dialogs must never run in this step.
            pendingPreview = true; nextPreview = 0;
            filter = ""; showShapes = false; shapeScroll = Vector2.zero;
            DropNeutral();
            profile = value;
            selected = value && value.expressions != null && value.expressions.Count > 0 ? 0 : -1;
            rows = null; status = null;
            newFace = GuessFace();
            ClearPreview();
            dirtyCatalog = true;
            loadError = null;
            loadedPath = value ? AssetDatabase.GetAssetPath(value) : null;
            Repaint();
        }

        private BJExpressionProfile OpenProfile(string path)
        {
            if (string.IsNullOrEmpty(path)) throw new InvalidOperationException("没有取得配置路径。");
            path = path.Replace((char)92,'/');
            if (Path.IsPathRooted(path))
            {
                var assets = Application.dataPath.Replace((char)92,'/');
                if (path.StartsWith(assets+"/",StringComparison.OrdinalIgnoreCase))
                    path = "Assets" + path.Substring(assets.Length);
            }
            if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/",StringComparison.Ordinal))
                throw new InvalidOperationException("请先将配置和依赖资源导入本工程 Assets，再选择配置。");
            if (AssetDatabase.IsValidFolder(path))
            {
                if (File.Exists(path + "/ExpressionProfile.asset")) path += "/ExpressionProfile.asset";
                else
                {
                    var found = AssetDatabase.FindAssets("t:BJExpressionProfile",new[]{path});
                    if (found.Length != 1) throw new InvalidOperationException("请拖入单个配置目录或 ExpressionProfile.asset。");
                    path = AssetDatabase.GUIDToAssetPath(found[0]);
                }
            }
            if (!path.EndsWith(".asset",StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
                throw new InvalidOperationException("请选择可用的 ExpressionProfile.asset，当前路径为 " + path);
            string scriptGuid = CheckScriptBinding();
            var p = AssetDatabase.LoadAssetAtPath<BJExpressionProfile>(path);
            if (!p)
            {
                AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                p = AssetDatabase.LoadAssetAtPath<BJExpressionProfile>(path);
            }
            if (!p)
            {
                string yaml = File.ReadAllText(path);
                if (!yaml.StartsWith("%YAML",StringComparison.Ordinal))
                    throw new InvalidOperationException("无法读取此资产。它不是可修复的文本配置，请保留原文件及 .meta。");
                var required = new[] { "profileId", "facePath", "shapeNames", "neutral", "expressions", "parameter" };
                if (!required.All(k=>yaml.Contains("  "+k+":")) ||
                    System.Text.RegularExpressions.Regex.Matches(yaml,@"(?m)^--- !u!").Count != 1)
                    throw new InvalidOperationException("此文件缺少表情配置字段，或包含多个对象。请拖入 ExpressionProfile.asset，而非 Menu_*.asset。");
                var binding = new System.Text.RegularExpressions.Regex(@"(?m)^  m_Script:[ \t]*\{[^}\r\n]*\}[ \t]*(?=\r?$)");
                if (binding.Matches(yaml).Count != 1)
                    throw new InvalidOperationException("未找到唯一的 m_Script 引用，未修改文件。");
                string fixedText = binding.Replace(yaml,"  m_Script: {fileID: 11500000, guid: "+scriptGuid+", type: 3}",1);
                if (fixedText == yaml)
                    throw new InvalidOperationException("脚本 GUID 匹配但 Unity 无法解析该配置，请检查 Console 中更早的导入错误。");
                if (!EditorUtility.DisplayDialog("恢复表情配置","发现表情数据，但脚本绑定无效。是否在原目录创建修复副本？原文件不会被修改。","创建修复副本","取消"))
                    throw new OperationCanceledException("已取消创建副本，原配置未改动。");
                string copy = AssetDatabase.GenerateUniqueAssetPath(path.Substring(0,path.Length-6)+"_Recovered.asset");
                File.WriteAllText(copy,fixedText,new System.Text.UTF8Encoding(false));
                AssetDatabase.ImportAsset(copy,ImportAssetOptions.ForceSynchronousImport);
                p = AssetDatabase.LoadAssetAtPath<BJExpressionProfile>(copy);
                if (!p) throw new InvalidOperationException("修复副本仍无法加载，请保留原始配置文件。");
            }
            if (string.IsNullOrEmpty(p.profileId) || p.neutral == null || p.shapeNames == null || p.expressions == null)
                throw new InvalidOperationException("已识别配置类型，但内部数据不完整。");
            return p;
        }

        [NonSerialized] private string loadedPath, loadError, requestedPath, requestedGuid;
        [NonSerialized] private bool clearRequested, thumbnailsPaused;
        [NonSerialized] private BJExpressionProfile pending;
        [NonSerialized] private bool switching, dirtyCatalog = true, showAll;
        [NonSerialized] private List<BJExpressionProfile> catalog;
        [NonSerialized] private string[] labels;
        [NonSerialized] private string catalogAvatar;
        [NonSerialized] private Texture2D neutralImage;
        [NonSerialized] private SkinnedMeshRenderer neutralFace;
        [NonSerialized] private string neutralError;
        private void DropNeutral()
        {
            if (neutralImage) Object.DestroyImmediate(neutralImage);
            neutralImage = null; neutralFace = null; neutralError = null;
        }
        private void DrawNeutralCard(SkinnedMeshRenderer face)
        {
            string previousError = neutralError;
            using (new EditorGUILayout.HorizontalScope())
            {
                Rect tile = GUILayoutUtility.GetRect(86,86,GUILayout.Width(86),GUILayout.Height(86));
                if (Event.current.type == EventType.Repaint)
                {
                    if (neutralFace != face) DropNeutral();
                    if (!thumbnailsPaused && !neutralImage && neutralError == null && !EditorApplication.isPlayingOrWillChangePlaymode)
                    {
                        neutralFace = face;
                        try
                        {
                            neutralImage = Render(face,new BJMenuExpression { values = profile.neutral },true);
                        }
                        catch (ExitGUIException) { throw; }
                        catch (Exception ex) { neutralError = ex.Message; Repaint(); }
                    }
                    if (neutralImage) EditorGUI.DrawTextureTransparent(tile,neutralImage,ScaleMode.ScaleToFit);
                    else EditorGUI.LabelField(tile,"暂无预览");
                }
                using (new EditorGUILayout.VerticalScope())
                {
                    EditorGUILayout.LabelField("默认脸",EditorStyles.boldLabel);
                    EditorGUILayout.LabelField(string.IsNullOrEmpty(profile.neutralRecorded) ?
                        "已载入旧配置的默认脸" : "记录时间  " + profile.neutralRecorded,EditorStyles.miniLabel);
                    EditorGUILayout.LabelField(EditorUtility.IsDirty(profile) ? "配置有未保存的修改" : "配置已保存",EditorStyles.miniLabel);
                    if (GUILayout.Button("刷新缩略图",GUILayout.Height(22))) { DropNeutral(); Repaint(); }
                }
            }
            if (!string.IsNullOrEmpty(previousError))
                EditorGUILayout.HelpBox("默认脸预览失败，配置已加载。"+previousError,MessageType.Warning);
        }
        protected override void OnProjectChange() { dirtyCatalog=true; Repaint(); }
        private string ModelKey()
        {
            if (!avatar || string.IsNullOrEmpty(avatar.scene.path)) return "";
            return GlobalObjectId.GetGlobalObjectIdSlow(avatar).ToString();
        }
        private void QueueProfile(BJExpressionProfile next)
        {
            if (!next) { RequestLoad(null,true); return; }
            RequestLoad(AssetDatabase.GetAssetPath(next));
        }

        private void RequestLoad(string path, bool clear = false)
        {
            requestedPath = path;
            clearRequested = clear;
            requestedGuid = !string.IsNullOrEmpty(path) && path.StartsWith("Assets/",StringComparison.Ordinal)
                ? AssetDatabase.AssetPathToGUID(path) : "";
            switching = false;
            pending = null;
            EditorApplication.delayCall -= ResolveRequestedProfile;
            EditorApplication.delayCall += ResolveRequestedProfile;
        }

        private void ResolveRequestedProfile()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += ResolveRequestedProfile;
                return;
            }
            string stage = "定位资源";
            try
            {
                string path = string.IsNullOrEmpty(requestedGuid) ? requestedPath : AssetDatabase.GUIDToAssetPath(requestedGuid);
                if (string.IsNullOrEmpty(path)) path = requestedPath;
                stage = "读取配置";
                var candidate = clearRequested ? null : OpenProfile(path);
                if (!clearRequested)
                {
                    stage = "校验配置";
                    if (!candidate || candidate.neutral == null || candidate.shapeNames == null ||
                        candidate.neutral.Length == 0 || candidate.neutral.Length != candidate.shapeNames.Length)
                        throw new InvalidOperationException("默认脸与形态键数据不完整。");
                    if (candidate.expressions == null || candidate.expressions.Any(e=>e==null))
                        throw new InvalidOperationException("表情列表中有损坏的条目。");
                }
                stage = "保存原配置";
                if (profile && profile != candidate && AssetDatabase.Contains(profile) && EditorUtility.IsDirty(profile))
                    AssetDatabase.SaveAssetIfDirty(profile);
                pending = candidate;
                switching = true;
            }
            catch (OperationCanceledException ex) { loadError = ex.Message; }
            catch (Exception ex)
            {
                loadError = stage + "失败（原配置未切换）  " + ex.Message;
                Debug.LogWarning("[北酱表情 0.8.0] " + stage + "  " + requestedPath + "\n" + ex);
            }
            Repaint();
        }

        private static long ConfigNumber(string path)
        {
            string folder = Path.GetFileName(Path.GetDirectoryName(path));
            var match = System.Text.RegularExpressions.Regex.Match(folder, @"[0-9]+$");
            if (!match.Success) match = System.Text.RegularExpressions.Regex.Match(Path.GetFileNameWithoutExtension(path), @"[0-9]+$");
            return long.TryParse(match.Value,out long n) ? n : long.MaxValue;
        }
        private void RefreshCatalog()
        {
            catalog = new List<BJExpressionProfile>();
            var names = new List<string> { "选择配置…" };
            string identity = ModelKey();
            catalogAvatar = avatar ? avatar.name : "";
            var paths = AssetDatabase.FindAssets("t:BJExpressionProfile",new[]{"Assets"})
                .Select(AssetDatabase.GUIDToAssetPath).Distinct().OrderBy(ConfigNumber).ThenBy(x=>x,StringComparer.OrdinalIgnoreCase);
            foreach (string path in paths)
            {
                var p = AssetDatabase.LoadAssetAtPath<BJExpressionProfile>(path);
                if (!p || p.shapeNames == null || p.neutral == null || p.expressions == null) continue;
                string folder = Path.GetFileName(Path.GetDirectoryName(path));
                bool exact = identity.Length > 0 && identity == p.avatarKey;
                bool named = avatar && (p.avatarLabel == avatar.name || folder.StartsWith(Safe(avatar.name)+"_",StringComparison.OrdinalIgnoreCase));
                if (!showAll && avatar && !exact && !named) continue;
                catalog.Add(p);
                names.Add(folder + " · " + p.menuName + " · " + p.expressions.Count + " 项" +
                    (exact ? "  [当前模型]" : named ? "  [同名]" : ""));
            }
            labels=names.ToArray(); dirtyCatalog=false;
        }
        private void DrawCatalog()
        {
            if (catalog == null || labels == null || (Event.current.type == EventType.Layout &&
                (dirtyCatalog || catalogAvatar != (avatar ? avatar.name : "")))) RefreshCatalog();
            using (new EditorGUILayout.HorizontalScope())
            {
                int index = profile ? catalog.IndexOf(profile)+1 : 0;
                int choice = EditorGUILayout.Popup(index,labels,GUILayout.Height(23));
                if (choice != index && choice >= 0 && choice <= catalog.Count) QueueProfile(choice == 0 ? null : catalog[choice-1]);
                bool all = GUILayout.Toggle(showAll,"全部配置","Button",GUILayout.Width(74),GUILayout.Height(23));
                if (showAll != all) { showAll = all; dirtyCatalog=true; Repaint(); }
                if (GUILayout.Button("刷新",GUILayout.Width(50),GUILayout.Height(23))) {dirtyCatalog=true;Repaint();}
            }
            if (profile && !showAll && !catalog.Contains(profile))
                EditorGUILayout.HelpBox("当前打开的是其他模型的配置。请核对模型和脸部再保存。",MessageType.Warning);
            if (catalog.Count == 0) EditorGUILayout.LabelField("未匹配到配置，可查看全部配置或新建。",EditorStyles.miniLabel);
        }

        private void DrawProfileLoader()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var rect = GUILayoutUtility.GetRect(0f,32f,GUILayout.ExpandWidth(true));
                string caption = profile ? Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(profile)) +
                    "  ·  拖入配置切换" : "拖入 ExpressionProfile.asset 或配置文件夹";
                GUI.Box(rect,new GUIContent(caption,loadedPath ?? ""));
                var ev = Event.current;
                if ((ev.type == EventType.DragUpdated || ev.type == EventType.DragPerform) &&
                    rect.Contains(ev.mousePosition))
                {
                    DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                    if (ev.type == EventType.DragPerform)
                    {
                        // Copy only the path before AcceptDrag clears Unity's drag context.
                        var refs = DragAndDrop.objectReferences;
                        Object asset = refs == null ? null : refs.FirstOrDefault(o=>o is BJExpressionProfile);
                        if (!asset && refs != null) asset = refs.FirstOrDefault(o=>o && EditorUtility.IsPersistent(o));
                        string path = asset ? AssetDatabase.GetAssetPath(asset) : null;
                        if (string.IsNullOrEmpty(path)) path = DragAndDrop.paths?.FirstOrDefault();
                        DragAndDrop.AcceptDrag();
                        RequestLoad(path);
                    }
                    ev.Use();
                }
                if (GUILayout.Button("打开配置",GUILayout.Width(76),GUILayout.Height(32)))
                {
                    var file = EditorUtility.OpenFilePanel("打开表情配置",Application.dataPath,"asset");
                    if (!string.IsNullOrEmpty(file)) RequestLoad(file);
                }
            }
            if (!string.IsNullOrEmpty(loadError)) EditorGUILayout.HelpBox(loadError,MessageType.Error);
            if (profile && !string.IsNullOrEmpty(loadedPath))
            {
                EditorGUILayout.LabelField("已读取  ·  " + profile.expressions.Count + " 个表情  ·  " +
                    profile.neutral.Length + " 个形态键",EditorStyles.miniBoldLabel);
                EditorGUILayout.SelectableLabel(loadedPath, EditorStyles.miniLabel,GUILayout.Height(17));
            }
            bool pause = EditorGUILayout.ToggleLeft("暂停缩略图渲染（排查配置加载问题）",thumbnailsPaused);
            if (pause != thumbnailsPaused)
            {
                thumbnailsPaused = pause;
                DropNeutral(); ClearPreview(); Repaint();
            }
        }

        private bool mmdExpanded;
        public override void DrawGUI()
        {
            if (Event.current.type == EventType.Layout && switching)
            {
                switching=false;
                GUIUtility.keyboardControl = 0;
                UseProfile(pending); pending=null;
            }
            using (BJFaceUI.Panel(0))
            {
            EditorGUILayout.LabelField("模型与配置",EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                var next = (GameObject)EditorGUILayout.ObjectField("Avatar", avatar, typeof(GameObject), true);
                if (next != avatar) SetAvatarTarget(next);
                if (GUILayout.Button("使用选中", GUILayout.Width(78))) SetAvatarTarget(Selection.activeGameObject);
            }
            DrawCatalog();
            DrawProfileLoader();
            }
            if (!avatar || EditorUtility.IsPersistent(avatar)) { EditorGUILayout.HelpBox("先在 Hierarchy 中选择带 VRC Avatar Descriptor 的场景模型。", MessageType.Warning); return; }

            mmdExpanded = EditorGUILayout.Foldout(mmdExpanded, "MMD 表情兼容", true);
            if (mmdExpanded) BJMmdUI.Draw(avatar, profile ? Face() : newFace);

            if (BJFaceUI.ActionButton("打开独立捏脸窗口",1)) BJFaceWindow.OpenFor(profile ? Face() : newFace, profile);
            if (!profile)
            {
                newFace = (SkinnedMeshRenderer)EditorGUILayout.ObjectField("脸部网格", newFace, typeof(SkinnedMeshRenderer), true);
                if (BJFaceUI.ActionButton("新建配置 · 记录当前默认表情",0,32)) Run(NewProfile);
                EditorGUILayout.HelpBox("先在 Inspector 中恢复默认脸部，再新建配置。配置保存在 Assets/BeiJiangTools/Expressions。", MessageType.None);
                return;
            }
            if (GUILayout.Button("新建另一套配置 / 切换模型"))
            { QueueProfile(null); return; }
            var face = Face();
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.ObjectField("已绑定脸部", face, typeof(SkinnedMeshRenderer), true);
            if (!FaceValid(face))
            {
                EditorGUILayout.HelpBox("配置已加载。请重新绑定形态键名称与顺序一致的脸部网格。", MessageType.Warning);
                newFace = (SkinnedMeshRenderer)EditorGUILayout.ObjectField("重新绑定",newFace,typeof(SkinnedMeshRenderer),true);
                if (FaceValid(newFace) && newFace.transform.IsChildOf(avatar.transform) && GUILayout.Button("使用这个脸部网格"))
                {
                    Change("重新绑定脸部", () => profile.facePath = AnimationUtility.CalculateTransformPath(newFace.transform,avatar.transform));
                    SaveProfile();
                }
                return;
            }

            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                var old = GUI.backgroundColor;
                GUI.backgroundColor = new Color(.68f, .88f, 1f);
                if (GUILayout.Button("一键生成 / 更新 MA 表情系统", GUILayout.Height(36)))
                    Run(() => Install(face));
                GUI.backgroundColor = old;
                if (!string.IsNullOrEmpty(status))
                    EditorGUILayout.HelpBox(status, status.StartsWith("失败") ? MessageType.Error : MessageType.Info);
                using (BJFaceUI.Panel(1))
                {
                    DrawNeutralCard(face);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (BJFaceUI.ActionButton("全部归零",3)) Run(() => ApplyToScene(face,new float[profile.neutral.Length]));
                        if (BJFaceUI.ActionButton("恢复默认脸",1)) Run(() => ApplyToScene(face,profile.neutral));
                        if (GUILayout.Button("更新默认脸",GUILayout.Height(28)) &&
                            EditorUtility.DisplayDialog("覆盖默认脸？","将以场景当前形态键替换已保存的默认脸，并同步静态表情中未调整的键。","确认覆盖","取消"))
                            Run(() => RecordNeutral(face));
                    }
                }
                using (BJFaceUI.Panel(2))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField("设置", EditorStyles.boldLabel);
                        if (GUILayout.Button(settingsOpen ? "收起  ▴" : "展开  ▾",EditorStyles.miniButton,GUILayout.Width(74),GUILayout.Height(22)))
                            settingsOpen = !settingsOpen;
                    }
                    if (settingsOpen) { DrawSettings(); DrawGenerationOptions(); }
                }
                using (BJFaceUI.Panel(3))
                {
                EditorGUILayout.LabelField("表情列表", EditorStyles.boldLabel);
                EditorGUILayout.LabelField(profile.expressions.Count + " 个 · " + MenuSummary(profile.expressions.Count), EditorStyles.miniLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (BJFaceUI.ActionButton("＋ 捕获当前表情",3))
                        Run(() => AddExpression(Capture(face)));
                    if (BJFaceUI.ActionButton("＋ 新建空白",0))
                        Run(() => AddExpression((float[])profile.neutral.Clone()));
                }
                if (selected >= 0 && selected < profile.expressions.Count)
                    using (BJFaceUI.Panel(4)) DrawExpression(face, profile.expressions[selected]);
                EditorGUILayout.LabelField("导入当前脸部匹配的 BlendShape 动画曲线，保留时间与循环。", EditorStyles.miniLabel);
                if (GUILayout.Button("批量加入 Project 中选中的动画", GUILayout.Height(27)))
                    Run(ImportSelected);
                DrawList();
                }
                using (BJFaceUI.Panel(0)) DrawCamera(face);
                EditorGUILayout.Space(8);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (BJFaceUI.ActionButton("保存配置",1)) Run(SaveProfile);
                    if (GUILayout.Button("定位配置", GUILayout.Height(28))) EditorGUIUtility.PingObject(profile);
                }
            }
        }

        private void DrawSettings()
        {
            EditorGUI.BeginChangeCheck();
            string menu = EditorGUILayout.TextField("菜单名称", profile.menuName);
            string parameter = EditorGUILayout.TextField("Int 参数", profile.parameter);
            int priority = EditorGUILayout.IntField("FX 层优先级", profile.priority);
            bool synced = EditorGUILayout.Toggle("同步给其他玩家", profile.synced);
            bool saved = EditorGUILayout.Toggle("保存表情选中状态", profile.saved);
            if (EditorGUI.EndChangeCheck()) Change("修改表情设置", () =>
            { profile.menuName = menu; profile.parameter = parameter; profile.priority = priority; profile.synced = synced; profile.saved = saved; });
            if (profile.synced) EditorGUILayout.LabelField("使用 1 个同步 Int 参数（8 bits）；默认 0。", EditorStyles.miniLabel);
        }

        private HashSet<string> ProtectedKeys()
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var d = avatar.GetComponent<VRCAvatarDescriptor>();
            if (d && d.VisemeSkinnedMesh == Face() && d.VisemeBlendShapes != null)
                foreach (string name in d.VisemeBlendShapes)
                    if (!string.IsNullOrEmpty(name)) keys.Add(name);
            foreach (var name in profile.shapeNames)
                if (name.StartsWith("vrc.v_", StringComparison.OrdinalIgnoreCase)) keys.Add(name);
            return keys;
        }

        private int[] MouthIndices()
        {
            var skip = ProtectedKeys();
            return Enumerable.Range(0, profile.shapeNames.Length)
                .Where(i => !skip.Contains(profile.shapeNames[i]) && profile.mouth != null &&
                    profile.mouth.Contains(profile.shapeNames[i])).ToArray();
        }

        private void DrawGenerationOptions()
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("动画写入范围", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            bool all = EditorGUILayout.ToggleLeft("写入全部形态键（排除 VRC 口型）", profile.allShapes);
            bool defaults = EditorGUILayout.ToggleLeft("加入默认脸数据（当前表情优先）", profile.includeDefault);
            bool talk = EditorGUILayout.ToggleLeft("说话时恢复选中的嘴部形态键", profile.speechLayer);
            float threshold = Mathf.Clamp(profile.voiceThreshold, .001f, .5f);
            if (talk) threshold = EditorGUILayout.Slider("Voice 触发阈值", threshold, .001f, .5f);
            if (EditorGUI.EndChangeCheck()) Change("修改动画写入范围", () =>
            {
                profile.allShapes = all; profile.includeDefault = defaults;
                profile.speechLayer = talk; profile.voiceThreshold = threshold;
            });
            var skip = ProtectedKeys();
            int count = profile.shapeNames.Count(n => skip.Contains(n));
            string hint = all ? (defaults ? "未编辑项使用默认脸。" : "未编辑项写入 0，可能改变捏脸。")
                : (defaults ? "写入表情用到的键及默认脸非零项。" : "仅写入各表情用到的键，切换时用基准值清除残留。");
            EditorGUILayout.HelpBox(hint + " 已排除 " + count + " 个口型键。", MessageType.None);
            if (!talk) return;
            if (BJFaceUI.ActionButton("选择口型形态键  ·  已选 " + MouthIndices().Length + " 项",2))
                BJMouthWindow.Open(profile,skip,Repaint);
        }

        private void AddExpression(float[] values)
        {
            if (profile.expressions.Count >= 255) throw new InvalidOperationException("Int 参数最多容纳 255 个额外表情。");
            Change("新增菜单表情", () =>
            {
                profile.expressions.Add(new BJMenuExpression
                {
                    id = Guid.NewGuid().ToString("N").Substring(0, 10),
                    displayName = "表情 " + (profile.expressions.Count + 1), values = values
                });
                selected = profile.expressions.Count - 1;
            });
        }

        [NonSerialized] private UnityEditorInternal.ReorderableList rows;
        private void DrawList()
        {
            var items = profile.expressions;
            if (items.Count == 0) return;
            if (rows == null || !ReferenceEquals(rows.list, items))
            {
                rows = new UnityEditorInternal.ReorderableList(items, typeof(BJMenuExpression), true, false, false, false);
                rows.elementHeight = 68;
                rows.onSelectCallback = list => { selected = list.index; InvalidatePreview(); };
                rows.onReorderCallbackWithDetails = (list, from, to) =>
                {
                    var moved = items[to];
                    items.RemoveAt(to); items.Insert(from, moved);
                    Change("拖动调整表情顺序", () =>
                    {
                        items.RemoveAt(from); items.Insert(to, moved); selected = to;
                    });
                    GUI.FocusControl(null);
                    list.index = to;
                };
                rows.drawElementCallback = (rect, i, active, focused) =>
                {
                    if (i < 0 || i >= items.Count) return;
                    var entry = items[i];
                    if (i % 8 == 0)
                        EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, 1.5f), new Color(.38f,.67f,.88f,.85f));
                    float y = rect.y + 24;
                    GUI.Label(new Rect(rect.x,y,59,20), i % 8 == 0 ? "组" + (i / 8 + 1) + " · " + (i+1) : (i+1).ToString(), EditorStyles.miniBoldLabel);
                    var thumb = new Rect(rect.x+59,rect.y+6,56,56);
                    EditorGUI.DrawRect(thumb,new Color(0,0,0,.12f));
                    if (entry.icon) GUI.DrawTexture(thumb,entry.icon,ScaleMode.ScaleToFit);
                    else GUI.Label(thumb,"＋",EditorStyles.centeredGreyMiniLabel);
                    EditorGUIUtility.AddCursorRect(thumb,MouseCursor.Link);
                    if (GUI.Button(thumb,new GUIContent("", "点击定位图标，拖入贴图可替换"),GUIStyle.none))
                    {
                        selected=i; rows.index=i; InvalidatePreview();
                        if (entry.icon)
                        {
                            var icon=entry.icon;
                            EditorApplication.delayCall += () =>
                            {
                                if (!icon) return;
                                EditorUtility.FocusProjectWindow();
                                Selection.activeObject=icon;
                                EditorGUIUtility.PingObject(icon);
                            };
                        }
                    }
                    var evt=Event.current;
                    if (thumb.Contains(evt.mousePosition) && (evt.type==EventType.DragUpdated || evt.type==EventType.DragPerform))
                    {
                        var tex=DragAndDrop.objectReferences.OfType<Texture2D>().FirstOrDefault(t=>t && EditorUtility.IsPersistent(t));
                        if (tex)
                        {
                            DragAndDrop.visualMode=DragAndDropVisualMode.Copy;
                            if (evt.type==EventType.DragPerform)
                            {
                                DragAndDrop.AcceptDrag();
                                Change("替换图标",()=>entry.icon=tex);
                            }
                            evt.Use();
                        }
                    }
                    var field = new Rect(rect.x + 124,y,Mathf.Max(30,rect.width - 154),20);
                    if (Event.current.type == EventType.MouseDown && field.Contains(Event.current.mousePosition))
                    { selected = i; rows.index = i; InvalidatePreview(); }
                    string name = EditorGUI.TextField(field, entry.displayName);
                    if (name != entry.displayName) Change("表情改名", () => entry.displayName = name);
                    if (GUI.Button(new Rect(rect.xMax-26,y,24,20),"×"))
                    {
                        GUI.FocusControl(null);
                        Undo.IncrementCurrentGroup();
                        Undo.RegisterCompleteObjectUndo(profile,"删除表情");
                        items.RemoveAt(i); dirtyCatalog=true;
                        selected = Math.Min(i,items.Count-1);
                        EditorUtility.SetDirty(profile);
                        rows = null; ClearPreview(); Repaint();
                        status = "已删除表情，按 Ctrl+Z 可撤销。";
                        GUIUtility.ExitGUI();
                    }
                };
            }
            EditorGUILayout.LabelField("拖动左侧手柄排序 · 点击名称直接编辑 · 每组 8 项", EditorStyles.miniLabel);
            rows.index = selected;
            rows.DoLayoutList();
        }

        private string FileStem(BJMenuExpression target)
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "000_Neutral", "Speech_Mouth" };
            foreach (var item in profile.expressions)
            {
                string stem = Safe(item.displayName).TrimEnd(' ', '.');
                if (System.Text.RegularExpressions.Regex.IsMatch(stem, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                    stem = "_" + stem;
                string unique = stem;
                for (int n = 2; !used.Add(unique); n++) unique = stem + "_" + n;
                if (ReferenceEquals(item,target)) return unique;
            }
            throw new InvalidOperationException("表情不在当前配置内。");
        }

        private void OverwriteFromScene(SkinnedMeshRenderer face, BJMenuExpression entry)
        {
            if (entry.animated || !FaceValid(face)) return;
            float[] values = Capture(face);
            GUI.FocusControl(null);
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("从场景模型覆盖表情");
            Undo.RegisterCompleteObjectUndo(profile,"从场景模型覆盖表情");
            entry.values = values;
            EditorUtility.SetDirty(profile);
            Undo.CollapseUndoOperations(group);
            Undo.IncrementCurrentGroup();
            InvalidatePreview();
            status = "已从场景覆盖「" + entry.displayName + "」，按 Ctrl+Z 可撤销。";
        }

        private void DrawExpression(SkinnedMeshRenderer face, BJMenuExpression e)
        {
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("编辑选中表情", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (BJFaceUI.ActionButton("将此表情复制到场景模型",0))
                    Run(() => ApplyToScene(face, Snapshot(e)));
                using (new EditorGUI.DisabledScope(e.animated))
                    if (BJFaceUI.ActionButton("从场景模型覆盖表情",4))
                        Run(() => OverwriteFromScene(face,e));
            }
            if (e.animated) EditorGUILayout.LabelField("源动画受保护，可另存当前帧后再覆盖。",EditorStyles.miniLabel);
            if (e.animated)
            {
                using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.ObjectField("源动画", e.source, typeof(AnimationClip), false);
                if (!e.source) EditorGUILayout.HelpBox("源动画已丢失，请删除此项后重新导入。", MessageType.Error);
                else
                {
                    EditorGUI.BeginChangeCheck();
                    float time = EditorGUILayout.Slider("拍摄 / 复制时间（秒）", e.sampleTime, 0, e.source.length);
                    if (EditorGUI.EndChangeCheck()) Change("调整采样时间", () => e.sampleTime = time);
                    if (GUILayout.Button("另存当前帧为可编辑表情"))
                    {
                        Run(() => AddExpression(Snapshot(e)));
                        return;
                    }
                }
            }
            if (e.animated) return;
            if (e.values == null || e.values.Length != profile.neutral.Length)
            { EditorGUILayout.HelpBox("该表情数据不完整，请重新捕获。", MessageType.Error); }
            if (e.values == null || e.values.Length != profile.neutral.Length) return;
            showShapes = EditorGUILayout.Foldout(showShapes, "BlendShape 列表", true);
            if (!showShapes) return;
            filter = EditorGUILayout.TextField("搜索 BlendShape", filter);
            changedOnly = EditorGUILayout.Toggle("仅显示已修改", changedOnly);
            using (var area = new EditorGUILayout.ScrollViewScope(shapeScroll, GUILayout.Height(245)))
            {
                shapeScroll = area.scrollPosition;
                int shown = 0;
                for (int i = 0; i < profile.shapeNames.Length; i++)
                {
                    string shape = profile.shapeNames[i];
                    if (!string.IsNullOrEmpty(filter) && shape.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (changedOnly && Mathf.Abs(e.values[i] - profile.neutral[i]) < .001f) continue;
                    int j = i;
                    shown++;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUI.BeginChangeCheck();
                        float value = EditorGUILayout.Slider(shape, e.values[i], Mathf.Min(0, e.values[i], profile.neutral[i]), Mathf.Max(100, e.values[i], profile.neutral[i]));
                        if (EditorGUI.EndChangeCheck()) Change("修改 BlendShape", () => e.values[j] = value);
                        if (GUILayout.Button("↺", GUILayout.Width(24))) Change("还原 BlendShape", () => e.values[j] = profile.neutral[j]);
                    }
                }
                if (shown == 0) EditorGUILayout.LabelField("没有符合筛选条件的 BlendShape。", EditorStyles.miniLabel);
            }
        }

        internal static void ApplyToScene(SkinnedMeshRenderer face, float[] values)
        {
            if (values == null || values.Length != face.sharedMesh.blendShapeCount)
                throw new InvalidOperationException("表情数据长度与脸部不匹配。");
            GUI.FocusControl(null);
            Undo.IncrementCurrentGroup();
            Undo.RegisterCompleteObjectUndo(face, "更新场景模型形态键");
            SetWeights(face, values);
            Undo.IncrementCurrentGroup();
            PrefabUtility.RecordPrefabInstancePropertyModifications(face);
            EditorUtility.SetDirty(face);
            SceneView.RepaintAll();
        }

        private static void SetWeights(SkinnedMeshRenderer face, float[] values)
        {
            for (int i = 0; i < values.Length; i++) face.SetBlendShapeWeight(i, values[i]);
        }

        private void DrawCamera(SkinnedMeshRenderer face)
        {
            EditorGUILayout.Space(7);
            showLens = EditorGUILayout.Foldout(showLens, "表情图标拍摄", true);
            if (!showLens) return;
            if (selected >= 0 && selected < profile.expressions.Count)
            {
                Rect r = GUILayoutUtility.GetRect(192,192,GUILayout.Width(192),GUILayout.Height(192));
                if (Event.current.type == EventType.Repaint)
                {
                    if (!thumbnailsPaused && pendingPreview && !EditorApplication.isPlayingOrWillChangePlaymode)
                    {
                        if (EditorApplication.timeSinceStartup >= nextPreview)
                        {
                            pendingPreview = false;
                            nextPreview = EditorApplication.timeSinceStartup + .075;
                            try
                            {
                                var fresh = Render(face, profile.expressions[selected]);
                                var oldTexture = preview;
                                preview = fresh;
                                if (oldTexture) Object.DestroyImmediate(oldTexture);
                            }
                            catch (ExitGUIException) { throw; }
                            catch (Exception ex) { status = "失败：预览未更新，" + ex.Message; Repaint(); }
                        }
                        else Repaint();
                    }
                    if (preview) EditorGUI.DrawTextureTransparent(r, preview, ScaleMode.ScaleToFit);
                }
            }
            EditorGUI.BeginChangeCheck();
            bool auto = EditorGUILayout.Toggle("安装时自动拍摄全部", profile.autoShoot);
            bool transparent = EditorGUILayout.Toggle("透明背景", profile.transparent);
            Color color = EditorGUILayout.ColorField("背景颜色", profile.background);
            float zoom = EditorGUILayout.Slider("缩放", profile.zoom, .35f, 4f);
            float x = EditorGUILayout.Slider("水平偏移", profile.panX, -1f, 1f);
            float y = EditorGUILayout.Slider("垂直偏移", profile.panY, -1f, 1f);
            float yaw = EditorGUILayout.Slider("左右角度", profile.yaw, -180, 180);
            float pitch = EditorGUILayout.Slider("上下角度", profile.pitch, -60, 60);
            if (EditorGUI.EndChangeCheck()) Change("调整拍摄设置", () =>
            { profile.autoShoot = auto; profile.transparent = transparent; profile.background = color; profile.zoom = zoom; profile.panX = x; profile.panY = y; profile.yaw = yaw; profile.pitch = pitch; });
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(selected < 0 || selected >= profile.expressions.Count))
                {
                    if (GUILayout.Button("刷新预览")) InvalidatePreview();
                    if (GUILayout.Button("拍摄选中")) Run(() => { Shoot(face, new[] { profile.expressions[selected] }); status = "已生成并绑定选中表情图标。"; });
                }
                using (new EditorGUI.DisabledScope(profile.expressions.Count == 0))
                    if (GUILayout.Button("批量拍摄全部")) Run(() => { Shoot(face, profile.expressions); status = "已生成并绑定全部表情图标。"; });
            }
            EditorGUILayout.LabelField("256 × 256 PNG · 独立预览相机 · 不改动场景灯光", EditorStyles.miniLabel);
        }

        private static string MenuSummary(int n)
        {
            if (n <= 8) return "直接菜单";
            return ((n + 7) / 8) + " 组，每组最多 8 个";
        }

        private static string Safe(string name)
        {
            var bad = new HashSet<char>(Path.GetInvalidFileNameChars().Concat("<>:\"/\\|?*"));
            string clean = new string((name ?? "").Select(c => bad.Contains(c) || char.IsControl(c) ? '_' : c).ToArray()).Trim(' ', '.').Replace("..", "__");
            if (clean.Length > 48) clean = clean.Substring(0, char.IsHighSurrogate(clean[47]) ? 47 : 48);
            return string.IsNullOrEmpty(clean) ? "Avatar" : clean;
        }

        private static void EnsureFolder(string path)
        {
            if (!path.StartsWith("Assets/", StringComparison.Ordinal) || path.Contains(".."))
                throw new InvalidOperationException("输出路径必须在 Assets 内。");
            string current = "Assets";
            foreach (var part in path.Split('/').Skip(1))
            {
                if (string.IsNullOrEmpty(part)) continue;
                if (!AssetDatabase.IsValidFolder(current + "/" + part))
                    if (string.IsNullOrEmpty(AssetDatabase.CreateFolder(current, part)))
                        throw new IOException("无法创建文件夹：" + current + "/" + part);
                current += "/" + part;
            }
        }

        private static string NextFolder(string parent, string prefix)
        {
            EnsureFolder(parent);
            int max = 0;
            foreach (string dir in AssetDatabase.GetSubFolders(parent))
            {
                string name = Path.GetFileName(dir);
                if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(name.Substring(prefix.Length), out int n)) max = Math.Max(n, max);
            }
            string result;
            do { result = parent + "/" + prefix + checked(++max); }
            while (Directory.Exists(result) || File.Exists(result));
            return result;
        }

        private string ProfileFolder()
        {
            string path = AssetDatabase.GetAssetPath(profile);
            if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/"))
                throw new InvalidOperationException("配置必须保存在 Assets 中。");
            string folder = Path.GetDirectoryName(path).Replace((char)92, '/');
            if (folder.StartsWith(Output + "/", StringComparison.Ordinal)) return folder;
            if (!EditorUtility.DisplayDialog("整理旧配置", "将当前配置移至 " + Output +
                " 下的数字编号文件夹？旧图标和历史构建保留原位，已有引用保持不变。", "移动配置", "取消"))
                throw new InvalidOperationException("已取消整理，未生成新资源。");
            string dest = NextFolder(Output, Safe(avatar.name) + "_");
            EnsureFolder(dest);
            string error = AssetDatabase.MoveAsset(path, dest + "/ExpressionProfile.asset");
            if (!string.IsNullOrEmpty(error)) throw new IOException(error);
            profile.previousBuildFolder = folder + "/Builds_" + profile.profileId;
            SaveProfile();
            return dest;
        }

        private void ValidateValues()
        {
            if (profile.expressions == null || profile.expressions.Count < 1 || profile.expressions.Count > 255)
                throw new InvalidOperationException("请添加 1 到 255 个表情。");
            if (profile.neutral == null || profile.neutral.Any(v => float.IsNaN(v) || float.IsInfinity(v)))
                throw new InvalidOperationException("默认表情包含非法数值。");
            if (profile.expressions.Any(e => e == null || string.IsNullOrWhiteSpace(e.displayName) ||
                e.values == null || e.values.Length != profile.neutral.Length ||
                e.values.Any(v => float.IsNaN(v) || float.IsInfinity(v)) ||
                string.IsNullOrEmpty(e.id) || e.id.Any(c => !char.IsLetterOrDigit(c))))
                throw new InvalidOperationException("有表情名称为空或数值不完整，请检查表情列表。");
            if (profile.expressions.Select(e => e.id).Distinct().Count() != profile.expressions.Count)
                throw new InvalidOperationException("表情内部 ID 重复。");
        }

        private void Shoot(SkinnedMeshRenderer face, IEnumerable<BJMenuExpression> entries)
        {
            if (!FaceValid(face)) throw new InvalidOperationException("脸部网格无效。");
            ValidateValues();
            string folder = ProfileFolder() + "/Icons/Current";
            EnsureFolder(folder);
            var batch = entries.ToArray();
            Undo.RecordObject(profile, "批量生成表情图标");
            try
            {
                for (int i = 0; i < batch.Length; i++)
                {
                    var e = batch[i];
                    EditorUtility.DisplayProgressBar("表情图标拍摄", e.displayName, (float)i / batch.Length);
                    Texture2D tex = Render(face, e);
                    string path = folder + "/" + FileStem(e) + ".png";
                    try { File.WriteAllBytes(Path.GetFullPath(path), tex.EncodeToPNG()); }
                    finally { Object.DestroyImmediate(tex); }
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                    if (AssetImporter.GetAtPath(path) is TextureImporter imp)
                    {
                        imp.textureType = TextureImporterType.Default;
                        imp.mipmapEnabled = false;
                        imp.alphaIsTransparency = true;
                        imp.maxTextureSize = 256;
                        imp.wrapMode = TextureWrapMode.Clamp;
                        imp.textureCompression = TextureImporterCompression.Uncompressed;
                        imp.SaveAndReimport();
                    }
                    e.icon = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    if (!e.icon) throw new IOException("图标导入失败：" + path);
                    EditorUtility.SetDirty(profile);
                }
            }
            finally { EditorUtility.ClearProgressBar(); AssetDatabase.SaveAssets(); }
        }

        private sealed class Part
        {
            public Mesh mesh; public Matrix4x4 matrix; public Material material; public int sub;
        }

        // Bakes enabled avatar renderers in their current pose. PreviewRenderUtility
        // draws only these meshes, so scene lights and other avatars cannot leak into icons.
        internal static Texture2D HoverImage(SkinnedMeshRenderer face, int index)
        {
            var desc = face.GetComponentInParent<VRCAvatarDescriptor>(true);
            var temp = ScriptableObject.CreateInstance<BJExpressionProfile>();
            try
            {
                temp.hideFlags = HideFlags.HideAndDontSave;
                temp.transparent = false;
                var renderer = new BJExpressionModule { avatar = desc ? desc.gameObject : face.transform.root.gameObject, profile = temp };
                var weights = Capture(face);
                weights[index] = 100;
                return renderer.Render(face, new BJMenuExpression { values = weights }, true);
            }
            finally { Object.DestroyImmediate(temp); }
        }

        private Texture2D Render(SkinnedMeshRenderer face, BJMenuExpression e, bool exact = false)
        {
            if (e.values == null || e.values.Length != face.sharedMesh.blendShapeCount)
                throw new InvalidOperationException("选中表情数据不完整。");
            float[] original = Capture(face);
            var baked = new List<Mesh>();
            var parts = new List<Part>();
            PreviewRenderUtility util = null;
            bool opened = false;
            try
            {
                SetWeights(face, exact ? e.values : PreviewValues(e));
                Quaternion rot = avatar.transform.rotation * Quaternion.Euler(0, profile.yaw, 0)
                    * Quaternion.Euler(profile.pitch, 180, 0);
                Quaternion inverse = Quaternion.Inverse(rot);
                Bounds frame = default;
                bool frameSet = false;
                foreach (var renderer in avatar.GetComponentsInChildren<Renderer>(false))
                {
                    if (!renderer.enabled || renderer.forceRenderingOff) continue;
                    Mesh mesh;
                    if (renderer is SkinnedMeshRenderer sk)
                    {
                        if (!sk.sharedMesh) continue;
                        mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                        baked.Add(mesh);
                        sk.BakeMesh(mesh, false);
                        mesh.RecalculateBounds();
                    }
                    else if (renderer is MeshRenderer)
                    {
                        var mf = renderer.GetComponent<MeshFilter>();
                        if (!mf || !mf.sharedMesh) continue;
                        mesh = mf.sharedMesh;
                    }
                    else continue;
                    if (mesh.vertexCount == 0 || mesh.subMeshCount == 0) continue;
                    Matrix4x4 matrix = renderer.transform.localToWorldMatrix;
                    var mats = renderer.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                        if (mats[i]) parts.Add(new Part { mesh = mesh, matrix = matrix, material = mats[i], sub = Math.Min(i, mesh.subMeshCount - 1) });
                    if (renderer != face) continue;
                    // Frame the actual posed face mesh, not the entire avatar.
                    var box = mesh.bounds;
                    for (int n = 0; n < 8; n++)
                    {
                        Vector3 v = new Vector3((n & 1) == 0 ? box.min.x : box.max.x,
                            (n & 2) == 0 ? box.min.y : box.max.y, (n & 4) == 0 ? box.min.z : box.max.z);
                        Vector3 p = inverse * matrix.MultiplyPoint3x4(v);
                        if (!frameSet) { frame = new Bounds(p, Vector3.zero); frameSet = true; }
                        else frame.Encapsulate(p);
                    }
                }
                if (!frameSet || parts.Count == 0)
                    throw new InvalidOperationException("脸部必须处于启用且可见状态才能拍摄。");
                var anim = avatar.GetComponent<Animator>();
                var head = anim && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
                float scale = Mathf.Max(.001f, Mathf.Abs(avatar.transform.lossyScale.y));
                if (head && frame.size.y > .65f * scale)
                {
                    // Some models place the face shapes on a combined whole-body mesh.
                    frame.center = inverse * (head.position + avatar.transform.up * (.08f * scale));
                    frame.size = Vector3.one * (.36f * scale);
                }
                float half = Mathf.Max(.008f * scale, frame.extents.x, frame.extents.y) * 1.18f / Mathf.Max(.35f, profile.zoom);
                float dist = frame.extents.z + Mathf.Max(.3f * scale, half * 4);
                Vector3 offset = new Vector3(profile.panX * half, profile.panY * half, 0);
                util = new PreviewRenderUtility();
                util.BeginPreview(new Rect(0, 0, 256, 256), GUIStyle.none);
                opened = true;
                var camera = util.camera;
                camera.orthographic = true;
                camera.orthographicSize = half;
                camera.aspect = 1;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.nearClipPlane = .001f;
                camera.farClipPlane = dist + Mathf.Max(2 * scale, frame.size.z);
                camera.transform.SetPositionAndRotation(rot * (frame.center + offset - Vector3.forward * dist), rot);
                util.ambientColor = new Color(.58f, .58f, .58f);
                util.lights[0].intensity = 1.1f;
                util.lights[0].transform.rotation = rot * Quaternion.Euler(25, -32, 0);
                util.lights[1].intensity = .5f;
                util.lights[1].transform.rotation = rot * Quaternion.Euler(-15, 45, 0);

                Color[] Pass(Color bg)
                {
                    RenderTexture previous = camera.targetTexture, active = RenderTexture.active;
                    RenderTexture rt = RenderTexture.GetTemporary(256, 256, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    var cpu = new Texture2D(256, 256, TextureFormat.RGBA32, false);
                    try
                    {
                        camera.targetTexture = rt;
                        camera.backgroundColor = new Color(bg.r, bg.g, bg.b, 1);
                        foreach (var part in parts) util.DrawMesh(part.mesh, part.matrix, part.material, part.sub);
                        util.Render();
                        RenderTexture.active = rt;
                        cpu.ReadPixels(new Rect(0, 0, 256, 256), 0, 0);
                        cpu.Apply();
                        return cpu.GetPixels();
                    }
                    finally
                    {
                        camera.targetTexture = previous;
                        RenderTexture.active = active;
                        RenderTexture.ReleaseTemporary(rt);
                        Object.DestroyImmediate(cpu);
                    }
                }

                var pixels = Pass(profile.transparent ? Color.black : profile.background);
                if (profile.transparent)
                {
                    var white = Pass(Color.white);
                    bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        Color b = linear ? pixels[i].linear : pixels[i], w = linear ? white[i].linear : white[i];
                        float a = Mathf.Clamp01(1f - ((w.r - b.r) + (w.g - b.g) + (w.b - b.b)) / 3f);
                        if (a < .005f) { pixels[i] = Color.clear; continue; }
                        Color rgb = b / a;
                        pixels[i] = linear ? rgb.gamma : rgb;
                        pixels[i].a = a;
                    }
                }
                else for (int i = 0; i < pixels.Length; i++) pixels[i].a = 1;
                var result = new Texture2D(256, 256, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                result.SetPixels(pixels);
                result.Apply();
                return result;
            }
            finally
            {
                SetWeights(face, original);
                try { if (opened) util.EndPreview(); }
                finally
                {
                    try { if (util != null) util.Cleanup(); }
                    finally { foreach (var m in baked) Object.DestroyImmediate(m); }
                }
            }
        }

        private void RecordNeutral(SkinnedMeshRenderer face)
        {
            float[] next = Capture(face);
            Change("记录场景默认脸", () =>
            {
                foreach (var e in profile.expressions)
                {
                    if (e.animated || e.values == null || e.values.Length != next.Length) continue;
                    for (int i = 0; i < next.Length; i++)
                        if (Mathf.Abs(e.values[i] - profile.neutral[i]) <= .001f)
                            e.values[i] = next[i];
                }
                profile.neutral = next;
                profile.neutralRecorded = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            });
            DropNeutral();
            SaveProfile();
            status = "已记录场景默认脸。静态表情中未改动的形态键已同步，已编辑的值保留。";
        }

        private Dictionary<int, AnimationCurve> Curves(AnimationClip clip)
        {
            if (!clip) throw new InvalidOperationException("源动画已丢失。");
            var result = new Dictionary<int, AnimationCurve>();
            const string prefix = "blendShape.";
            var bindings = AnimationUtility.GetCurveBindings(clip);
            var paths = bindings.Where(b => b.type == typeof(SkinnedMeshRenderer) &&
                b.propertyName.StartsWith(prefix, StringComparison.Ordinal)).Select(b => b.path).Distinct().ToArray();
            if (paths.Length == 0) throw new InvalidOperationException("没有脸部形态键曲线");
            string path = paths.Contains(profile.facePath) ? profile.facePath :
                paths.Length == 1 ? paths[0] : throw new InvalidOperationException("多个网格路径，无法确定脸部");
            foreach (var b in bindings)
            {
                if (b.path != path || b.type != typeof(SkinnedMeshRenderer) ||
                    !b.propertyName.StartsWith(prefix, StringComparison.Ordinal)) continue;
                int index = Array.IndexOf(profile.shapeNames, b.propertyName.Substring(prefix.Length));
                if (index < 0) continue;
                var curve = AnimationUtility.GetEditorCurve(clip, b);
                if (curve != null && curve.length > 0) result[index] = curve;
            }
            if (result.Count == 0) throw new InvalidOperationException("没有同名脸部形态键");
            return result;
        }

        private float[] OutputValues(BJMenuExpression e)
        {
            var result = (float[])profile.neutral.Clone();
            if (profile.allShapes && !profile.includeDefault) Array.Clear(result, 0, result.Length);
            if (!e.animated)
                for (int i = 0; i < result.Length; i++)
                    if (Mathf.Abs(e.values[i] - profile.neutral[i]) > .001f) result[i] = e.values[i];
            return result;
        }

        private float[] PreviewValues(BJMenuExpression e)
        {
            var result = OutputValues(e);
            if (e.animated)
                foreach (var pair in Curves(e.source)) result[pair.Key] = pair.Value.Evaluate(e.sampleTime);
            var skip = ProtectedKeys();
            for (int i = 0; i < result.Length; i++)
                if (skip.Contains(profile.shapeNames[i])) result[i] = profile.neutral[i];
            return result;
        }

        private float[] Snapshot(BJMenuExpression e)
        {
            if (!e.animated) return e.values;
            var values = (float[])profile.neutral.Clone();
            foreach (var pair in Curves(e.source))
                values[pair.Key] = pair.Value.Evaluate(e.sampleTime);
            return values;
        }

        private void ImportSelected()
        {
            var clips = Selection.objects.OfType<AnimationClip>().Where(c => c && EditorUtility.IsPersistent(c))
                .Distinct().OrderBy(c => c.name, StringComparer.OrdinalIgnoreCase).ToArray();
            if (clips.Length == 0) throw new InvalidOperationException("请在 Project 窗口多选 AnimationClip 资源，再点击批量加入。");
            var added = new List<BJMenuExpression>();
            var notes = new List<string>();
            foreach (var clip in clips)
            {
                if (profile.expressions.Any(e => e.animated && e.source == clip))
                { notes.Add(clip.name + " 已存在，跳过"); continue; }
                if (profile.expressions.Count + added.Count >= 255)
                { notes.Add(clip.name + " 已达上限，跳过"); continue; }
                try
                {
                    var curves = Curves(clip);
                    var bindings = AnimationUtility.GetCurveBindings(clip);
                    if (bindings.Length > curves.Count || AnimationUtility.GetObjectReferenceCurveBindings(clip).Length > 0 ||
                        AnimationUtility.GetAnimationEvents(clip).Length > 0)
                        notes.Add(clip.name + " 仅导入匹配的脸部曲线，其余轨道或事件已忽略");
                    if (!bindings.Any(b => b.path == profile.facePath && b.type == typeof(SkinnedMeshRenderer)
                        && b.propertyName.StartsWith("blendShape.", StringComparison.Ordinal)))
                        notes.Add(clip.name + " 已按同名形态键重定向到当前脸部，请预览确认");
                    var e = new BJMenuExpression { id = Guid.NewGuid().ToString("N").Substring(0, 10),
                        displayName = clip.name, animated = true, source = clip, sampleTime = 0 };
                    e.values = Snapshot(e);
                    added.Add(e);
                }
                catch (Exception ex) { notes.Add(clip.name + " 跳过，" + ex.Message); }
            }
            if (added.Count > 0)
            {
                Change("批量加入动画", () => { selected = profile.expressions.Count; profile.expressions.AddRange(added); });
                SaveProfile();
            }
            status = "已加入 " + added.Count + " / " + clips.Length + " 个动画。";
            if (notes.Count > 0)
            {
                Debug.LogWarning("[北酱表情] " + string.Join("\n", notes));
                status += " 部分轨道已忽略、重定向或跳过，详见 Console。";
                EditorUtility.DisplayDialog("批量导入结果", status + "\n" + string.Join("\n", notes.Take(6)), "确定");
            }
        }

        private int[] ControlledShapes()
        {
            var indices = new HashSet<int>();
            foreach (var e in profile.expressions)
            {
                if (e.animated) indices.UnionWith(Curves(e.source).Keys);
                else for (int i = 0; i < profile.neutral.Length; i++)
                    if (Mathf.Abs(e.values[i] - profile.neutral[i]) > .001f) indices.Add(i);
            }
            var skip = ProtectedKeys();
            for (int i = 0; i < profile.neutral.Length; i++)
            {
                if (profile.allShapes || (profile.includeDefault && Mathf.Abs(profile.neutral[i]) > .001f))
                    indices.Add(i);
                if (skip.Contains(profile.shapeNames[i])) indices.Remove(i);
            }
            return indices.OrderBy(i => i).ToArray();
        }

        private void ValidateParameter(VRCAvatarDescriptor desc, Transform oldRoot)
        {
            if (string.IsNullOrWhiteSpace(profile.parameter) || profile.parameter.Length > 64 ||
                profile.parameter.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
                throw new InvalidOperationException("参数名称必须非空、无空格且不超过 64 字符。");
            if (string.IsNullOrWhiteSpace(profile.menuName)) throw new InvalidOperationException("菜单名称不能为空。");
            if (string.IsNullOrEmpty(profile.profileId) || profile.profileId.Any(c => !char.IsLetterOrDigit(c)))
                throw new InvalidOperationException("配置内部 ID 无效，请新建配置。");
            // A private, profile-specific name is the default. Reject obvious collisions
            // instead of silently modifying an existing expression parameter.
            string p = profile.parameter;
            var reserved = new[] { "GestureLeft", "GestureRight", "GestureLeftWeight", "GestureRightWeight",
                "VRCEmote", "Viseme", "Voice", "IsLocal", "AFK", "TrackingType", "VRMode", "VelocityX",
                "VelocityY", "VelocityZ", "AngularY", "Grounded", "Upright", "Seated", "MuteSelf",
                "InStation", "AvatarVersion", "ScaleModified", "ScaleFactor", "ScaleFactorInverse",
                "EyeHeightAsMeters", "EyeHeightAsPercent", "IsOnFriendsList" };
            if (reserved.Contains(p)) throw new InvalidOperationException("请勿使用 VRChat 内置参数：" + p);
            if (desc.expressionParameters && desc.expressionParameters.parameters != null &&
                desc.expressionParameters.parameters.Any(x => x.name == p))
                throw new InvalidOperationException("原模型已有同名 Expression Parameter：" + p);
            bool IsOld(Transform t) => oldRoot && (t == oldRoot || t.IsChildOf(oldRoot));
            foreach (var mp in avatar.GetComponentsInChildren<ModularAvatarParameters>(true))
                if (!IsOld(mp.transform) && mp.parameters != null && mp.parameters.Any(x => x.nameOrPrefix == p))
                    throw new InvalidOperationException("其他 MA Parameters 已使用同名参数：" + p);
            bool HasParameter(RuntimeAnimatorController controller)
            {
                while (controller is AnimatorOverrideController over) controller = over.runtimeAnimatorController;
                return controller is AnimatorController ac && ac.parameters.Any(x => x.name == p);
            }
            foreach (var layer in desc.baseAnimationLayers ?? Array.Empty<VRCAvatarDescriptor.CustomAnimLayer>())
                if (HasParameter(layer.animatorController)) throw new InvalidOperationException("原 Animator 已有同名参数：" + p);
            foreach (var layer in desc.specialAnimationLayers ?? Array.Empty<VRCAvatarDescriptor.CustomAnimLayer>())
                if (HasParameter(layer.animatorController)) throw new InvalidOperationException("原 Animator 已有同名参数：" + p);
            foreach (var ma in avatar.GetComponentsInChildren<ModularAvatarMergeAnimator>(true))
                if (!IsOld(ma.transform) && HasParameter(ma.animator))
                    throw new InvalidOperationException("其他 MA Animator 已有同名参数：" + p);
        }

        private void Install(SkinnedMeshRenderer face)
        {
            if (!FaceValid(face)) throw new InvalidOperationException("脸部配置无效。");
            ValidateValues();
            var desc = avatar.GetComponent<VRCAvatarDescriptor>();
            if (!desc) throw new InvalidOperationException("Avatar Descriptor 不存在。");
            if (profile.speechLayer && MouthIndices().Length == 0)
                throw new InvalidOperationException("请先勾选说话时需要恢复的嘴部形态键，或关闭嘴部控制。");
            var controlled = ControlledShapes();
            if (controlled.Length == 0)
                Debug.LogWarning("[北酱表情] 没有可写入的非口型形态键，菜单仍会生成。");
            string folder = ProfileFolder();
            if (profile.menuNumber <= 0)
            {
                profile.menuNumber = NextNumber();
                SaveProfile();
            }
            string rootName = "BJ_Expression_" + profile.menuNumber;
            string legacyName = "BJ_Expression_" + profile.profileId;
            string builds = folder + "/Builds";
            var matches = avatar.GetComponentsInChildren<Transform>(true)
                .Where(t => t != avatar.transform && (t.name == rootName || t.name == legacyName)).ToArray();
            if (matches.Length > 1) throw new InvalidOperationException("发现多个同名安装物体，请保留一个后重试。");
            Transform root = matches.FirstOrDefault();
            if (root)
            {
                var ma = root.GetComponent<ModularAvatarMergeAnimator>();
                // Never take over an unrelated object merely because it has the same name.
                if (!ma || !ma.animator || !(AssetDatabase.GetAssetPath(ma.animator).StartsWith(builds + "/", StringComparison.Ordinal) ||
                    (!string.IsNullOrEmpty(profile.previousBuildFolder) && AssetDatabase.GetAssetPath(ma.animator).StartsWith(profile.previousBuildFolder + "/", StringComparison.Ordinal))) ||
                    !root.GetComponent<ModularAvatarParameters>() || !root.GetComponent<ModularAvatarMenuInstaller>())
                    throw new InvalidOperationException("同名物体不是此配置生成的完整安装结构，请先检查：" + rootName);
            }
            ValidateParameter(desc, root);


            EnsureFolder(builds);
            string current = builds + "/Current";
            string previous = root ? Path.GetDirectoryName(AssetDatabase.GetAssetPath(
                root.GetComponent<ModularAvatarMergeAnimator>().animator)).Replace((char)92,'/') : "";
            if (previous.StartsWith(builds+"/Current ",StringComparison.Ordinal)) current = previous;
            if (AssetDatabase.IsValidFolder(current) && previous != current)
            {
                var controllerAtPath = AssetDatabase.LoadAssetAtPath<AnimatorController>(current + "/MenuExpressions.controller");
                if (!controllerAtPath || !controllerAtPath.parameters.Any(p=>p.name==profile.parameter))
                    throw new InvalidOperationException("Current 文件夹已有其他配置，请检查生成目录。");
                previous = current;
            }
            if (previous == current && SharedBuild(previous,root))
            {
                previous = "";
                current = AssetDatabase.GenerateUniqueAssetPath(builds + "/Current");
                Debug.LogWarning("检测到共享文件，保留正在使用的旧输出。");
            }
            string build = AssetDatabase.GenerateUniqueAssetPath(builds + "/Pending");
            string backup = AssetDatabase.GenerateUniqueAssetPath(builds + "/Replacing");
            bool backedUp = false, promoted = false;
            EnsureFolder(build);
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("安装北酱菜单表情");
            bool success = false;
            try
            {
                if (profile.autoShoot) Shoot(face, profile.expressions);
                var controller = BuildController(build, controlled);
                var wrapper = BuildMenus(build);
                AssetDatabase.SaveAssets();

                if (!controller || !wrapper || controller.layers.Length < 2)
                    throw new InvalidOperationException("生成验证失败，旧动画保持原样。");
                if (previous == current)
                {
                    MoveFolder(current,backup);
                    backedUp = true;
                }
                MoveFolder(build,current);
                promoted = true;
                controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(current + "/MenuExpressions.controller");
                if (!controller || !wrapper) throw new InvalidOperationException("新资源加载失败。");
                if (!root)
                {
                    var go = new GameObject(rootName);
                    Undo.RegisterCreatedObjectUndo(go, "创建表情系统");
                    Undo.SetTransformParent(go.transform, avatar.transform, "放置表情系统");
                    go.transform.localPosition = Vector3.zero;
                    go.transform.localRotation = Quaternion.identity;
                    go.transform.localScale = Vector3.one;
                    root = go.transform;
                }
                if (root.name == legacyName)
                {
                    Undo.RecordObject(root.gameObject, "更新表情物体编号");
                    root.gameObject.name = rootName;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(root.gameObject);
                }
                var merge = root.GetComponent<ModularAvatarMergeAnimator>() ?? Undo.AddComponent<ModularAvatarMergeAnimator>(root.gameObject);
                var parameters = root.GetComponent<ModularAvatarParameters>() ?? Undo.AddComponent<ModularAvatarParameters>(root.gameObject);
                var menu = root.GetComponent<ModularAvatarMenuInstaller>() ?? Undo.AddComponent<ModularAvatarMenuInstaller>(root.gameObject);

                Undo.RecordObjects(new Object[] { merge, parameters, menu }, "更新表情系统");
                merge.animator = controller;
                merge.layerType = VRCAvatarDescriptor.AnimLayerType.FX;
                merge.pathMode = MergeAnimatorPathMode.Absolute;
                merge.layerPriority = profile.priority;
                merge.matchAvatarWriteDefaults = false;
                merge.deleteAttachedAnimator = false;
                parameters.parameters = new List<ParameterConfig>
                {
                    new ParameterConfig
                    {
                        nameOrPrefix = profile.parameter, syncType = ParameterSyncType.Int,
                        defaultValue = 0, hasExplicitDefaultValue = true,
                        saved = profile.saved, localOnly = !profile.synced,
                        internalParameter = false, isPrefix = false
                    }
                };
                // Preserve the user-selected installTargetMenu when regenerating.
                menu.menuToAppend = wrapper;
                foreach (var component in new Component[] { merge, parameters, menu })
                {
                    EditorUtility.SetDirty(component);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(component);
                }
                EditorUtility.SetDirty(root.gameObject);
                if (root.gameObject.scene.IsValid())
                    UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
                SaveProfile();
                Undo.CollapseUndoOperations(group);
                success = true;
                if (backedUp) RemoveOutput(backup);
                else if (!string.IsNullOrEmpty(previous) && previous.StartsWith(builds+"/",StringComparison.Ordinal)
                    && int.TryParse(Path.GetFileName(previous),out _))
                {
                    if (!SharedBuild(previous,root)) RemoveOutput(previous);
                    else Debug.LogWarning("旧构建仍被引用，已保留 " + previous);
                }
                Selection.activeGameObject = root.gameObject;
                status = "安装完成：" + profile.expressions.Count + " 个表情，" + controlled.Length +
                    " 个 BlendShape，1 个 Int 参数。请在 MA/NDMF 模拟器测试。已更新当前配置输出，请保存场景。";
                Debug.Log("[北酱表情管理器] " + status + "\n生成位置：" + current, root);
            }
            finally
            {
                if (!success)
                {
                    Undo.RevertAllDownToGroup(group);
                    if (promoted) MoveFolder(current,build);
                    if (backedUp) MoveFolder(backup,current);
                    AssetDatabase.DeleteAsset(build);
                    AssetDatabase.SaveAssets();
                }
            }
        }

        private static void MoveFolder(string from, string to)
        {
            string error = AssetDatabase.MoveAsset(from,to);
            if (!string.IsNullOrEmpty(error)) throw new IOException(error);
        }

        private bool SharedBuild(string folder, Transform owner)
        {
            bool Inside(Object obj) => obj && AssetDatabase.GetAssetPath(obj).StartsWith(folder+"/",StringComparison.Ordinal);
            if (AssetDatabase.FindAssets("t:BJExpressionProfile",new[]{Output})
                .Select(g=>AssetDatabase.LoadAssetAtPath<BJExpressionProfile>(AssetDatabase.GUIDToAssetPath(g)))
                .Any(p=>p && p.expressions!=null && p.expressions.Any(e=>e!=null && Inside(e.source)))) return true;
            return profile.expressions.Any(e=>Inside(e.source)) ||
                Resources.FindObjectsOfTypeAll<ModularAvatarMergeAnimator>().Any(m=>m && m.transform!=owner && Inside(m.animator)) ||
                Resources.FindObjectsOfTypeAll<ModularAvatarMenuInstaller>().Any(m=>m && m.transform!=owner && Inside(m.menuToAppend)) ||
                Resources.FindObjectsOfTypeAll<Animator>().Any(a=>a && Inside(a.runtimeAnimatorController));
        }

        private static void RemoveOutput(string folder)
        {
            string controller = folder+"/MenuExpressions.controller";
            var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(controller);
            if (!ac || !ac.layers.Any(l=>l.name=="BJ 菜单表情 · 播放")) return;
            var files = new HashSet<string>(ac.animationClips.Where(c=>c).Select(c=>AssetDatabase.GetAssetPath(c)));
            files.Add(controller);
            foreach (var file in Directory.GetFiles(folder,"Menu_*.asset"))
            {
                string path = file.Replace((char)92,'/');
                if (AssetDatabase.LoadAssetAtPath<VRCExpressionsMenu>(path) &&
                    int.TryParse(Path.GetFileNameWithoutExtension(path).Substring(5),out _)) files.Add(path);
            }
            foreach (string file in files)
                if (file.StartsWith(folder+"/",StringComparison.Ordinal) && !AssetDatabase.DeleteAsset(file))
                    Debug.LogWarning("未能移除旧输出 " + file);
            if (!Directory.EnumerateFileSystemEntries(folder).Any()) AssetDatabase.DeleteAsset(folder);
            else Debug.LogWarning("保留了未识别的文件 " + folder);
        }

        private AnimationClip MakeClip(string build, string filename, float[] values, int[] shapes, AnimationClip source = null)
        {
            var clip = new AnimationClip { name = filename, frameRate = 60 };
            var curves = source ? Curves(source) : null;
            float length = source ? Mathf.Max(source.length, 1f / 60) : 1f / 60;
            if (source) clip.frameRate = source.frameRate;
            foreach (int i in shapes)
            {
                var binding = EditorCurveBinding.FloatCurve(profile.facePath, typeof(SkinnedMeshRenderer), "blendShape." + profile.shapeNames[i]);
                AnimationCurve curve;
                if (curves == null || !curves.TryGetValue(i, out curve))
                    curve = AnimationCurve.Constant(0, length, values[i]);
                AnimationUtility.SetEditorCurve(clip, binding, curve);
            }
            if (source)
            {
                var settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = AnimationUtility.GetAnimationClipSettings(source).loopTime;
                settings.startTime = 0;
                settings.stopTime = length;
                AnimationUtility.SetAnimationClipSettings(clip, settings);
            }
            AssetDatabase.CreateAsset(clip, build + "/" + filename + ".anim");
            return clip;
        }

        private AnimatorController BuildController(string build, int[] shapes)
        {
            var controller = AnimatorController.CreateAnimatorControllerAtPath(build + "/MenuExpressions.controller");
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = profile.parameter, type = AnimatorControllerParameterType.Int, defaultInt = 0
            });
            controller.AddLayer("BJ 菜单表情 · 播放");
            var layers = controller.layers;
            layers[0].name = "BJ 菜单表情 · 权重控制";
            layers[0].defaultWeight = 1;
            layers[0].blendingMode = AnimatorLayerBlendingMode.Override;
            layers[1].defaultWeight = 0;
            layers[1].blendingMode = AnimatorLayerBlendingMode.Override;
            controller.layers = layers;
            var gate = controller.layers[0].stateMachine;
            var face = controller.layers[1].stateMachine;
            AnimatorState off = gate.AddState("关闭 · 不占用表情层", new Vector3(240, 40));
            AnimatorState on = gate.AddState("启用 · 菜单表情", new Vector3(240, 125));
            off.writeDefaultValues = on.writeDefaultValues = false;
            gate.defaultState = off;
            // This is the index within OUR controller. MA remaps it to the merged FX
            // layer index. The first (always-weighted) layer controls the second.
            LayerWeight(off, 0, .10f);
            LayerWeight(on, 1, 0);
            if (profile.speechLayer) AddSpeechLayer(controller, gate, off, on, build);
            var enable = Transition(off.AddTransition(on));
            enable.AddCondition(AnimatorConditionMode.Greater, 0, profile.parameter);
            enable.AddCondition(AnimatorConditionMode.Less, profile.expressions.Count + 1, profile.parameter);
            var disable = Transition(on.AddTransition(off));
            disable.AddCondition(AnimatorConditionMode.Less, 1, profile.parameter);
            var bad = Transition(on.AddTransition(off));
            bad.AddCondition(AnimatorConditionMode.Greater, profile.expressions.Count, profile.parameter);

            AnimatorState neutral = face.AddState("0 · 恢复基准", new Vector3(250, 30));
            neutral.writeDefaultValues = false;
            neutral.motion = MakeClip(build, "000_Neutral", profile.neutral, shapes);
            face.defaultState = neutral;

            for (int i = 0; i < profile.expressions.Count; i++)
            {
                var e = profile.expressions[i];
                var state = face.AddState((i + 1) + " · " + e.displayName,
                    new Vector3(250 + (i / 12) * 280, 95 + 53 * (i % 12)));
                state.writeDefaultValues = false;
                // Every expression keys exactly the same union of changed shapes
                // to prevent any of the preceding menu expression's values leaking.
                state.motion = MakeClip(build, FileStem(e), OutputValues(e), shapes, e.animated ? e.source : null);
                var t = Transition(face.AddAnyStateTransition(state));
                t.AddCondition(AnimatorConditionMode.Equals, i + 1, profile.parameter);
            }
            var reset = Transition(face.AddAnyStateTransition(neutral));
            reset.AddCondition(AnimatorConditionMode.Less, 1, profile.parameter);
            var invalid = Transition(face.AddAnyStateTransition(neutral));
            invalid.AddCondition(AnimatorConditionMode.Greater, profile.expressions.Count, profile.parameter);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            return controller;
        }

        private void AddSpeechLayer(AnimatorController controller, AnimatorStateMachine gate,
            AnimatorState off, AnimatorState on, string build)
        {
            controller.AddParameter("Voice", AnimatorControllerParameterType.Float);
            controller.AddLayer("BJ 说话 · 嘴部恢复");
            var layers = controller.layers;
            layers[2].defaultWeight = 0;
            layers[2].blendingMode = AnimatorLayerBlendingMode.Override;
            controller.layers = layers;
            var mouth = layers[2].stateMachine;
            var reset = mouth.AddState("选中嘴部恢复默认脸", new Vector3(260, 40));
            reset.writeDefaultValues = false;
            reset.motion = MakeClip(build, "Speech_Mouth", profile.neutral, MouthIndices());
            mouth.defaultState = reset;

            var talking = gate.AddState("说话 · 暂时恢复嘴部", new Vector3(530, 125));
            talking.writeDefaultValues = false;
            LayerWeight(off, 0, 0, 2);
            LayerWeight(on, 0, .075f, 2);
            LayerWeight(talking, 1, 0, 2);
            LayerWeight(talking, 1, 0);
            float high = Mathf.Clamp(profile.voiceThreshold, .001f, .5f);
            // Handle a menu selection made while the user is already speaking.
            var direct = Transition(off.AddTransition(talking));
            direct.AddCondition(AnimatorConditionMode.Greater, 0, profile.parameter);
            direct.AddCondition(AnimatorConditionMode.Less, profile.expressions.Count + 1, profile.parameter);
            direct.AddCondition(AnimatorConditionMode.Greater, high, "Voice");
            var start = Transition(on.AddTransition(talking));
            start.AddCondition(AnimatorConditionMode.Greater, high, "Voice");
            start.AddCondition(AnimatorConditionMode.Greater, 0, profile.parameter);
            start.AddCondition(AnimatorConditionMode.Less, profile.expressions.Count + 1, profile.parameter);
            Transition(talking.AddTransition(off)).AddCondition(AnimatorConditionMode.Less, 1, profile.parameter);
            Transition(talking.AddTransition(off)).AddCondition(AnimatorConditionMode.Greater, profile.expressions.Count, profile.parameter);
            var end = Transition(talking.AddTransition(on));
            end.AddCondition(AnimatorConditionMode.Less, high * .55f, "Voice");
            end.AddCondition(AnimatorConditionMode.Greater, 0, profile.parameter);
            end.AddCondition(AnimatorConditionMode.Less, profile.expressions.Count + 1, profile.parameter);
        }

        private static void LayerWeight(AnimatorState state, float weight, float duration, int layerIndex = 1)
        {
            var behavior = state.AddStateMachineBehaviour<VRCAnimatorLayerControl>();
            behavior.playable = VRCAnimatorLayerControl.BlendableLayer.FX;
            behavior.layer = layerIndex;
            behavior.goalWeight = weight;
            behavior.blendDuration = duration;
        }

        private static AnimatorStateTransition Transition(AnimatorStateTransition t)
        {
            t.hasExitTime = false;
            t.hasFixedDuration = true;
            t.duration = 0;
            t.offset = 0;
            t.canTransitionToSelf = false;
            return t;
        }

        private VRCExpressionsMenu BuildMenus(string build)
        {
            int sequence = 0;
            VRCExpressionsMenu MakeMenu(IEnumerable<VRCExpressionsMenu.Control> controls)
            {
                var asset = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
                asset.controls = controls.ToList();
                if (asset.controls.Count > 8)
                {
                    Object.DestroyImmediate(asset);
                    throw new InvalidOperationException("内部错误：单一菜单不能超过 8 个控件。");
                }
                AssetDatabase.CreateAsset(asset, build + "/Menu_" + (++sequence).ToString() + ".asset");
                return asset;
            }
            VRCExpressionsMenu.Control Sub(string name, VRCExpressionsMenu submenu)
            {
                return new VRCExpressionsMenu.Control
                { name = name, type = VRCExpressionsMenu.Control.ControlType.SubMenu, subMenu = submenu };
            }
            var controlsList = profile.expressions.Select((e, i) => new VRCExpressionsMenu.Control
            {
                name = e.displayName, icon = e.icon,
                type = VRCExpressionsMenu.Control.ControlType.Toggle,
                parameter = new VRCExpressionsMenu.Control.Parameter { name = profile.parameter },
                value = i + 1
            }).ToList();

            VRCExpressionsMenu expressionMenu;
            if (controlsList.Count <= 8) expressionMenu = MakeMenu(controlsList);
            else
            {
                var groups = new List<VRCExpressionsMenu.Control>();
                for (int start = 0; start < controlsList.Count; start += 8)
                {
                    int group = start / 8 + 1;
                    groups.Add(Sub("表情组" + group, MakeMenu(controlsList.Skip(start).Take(8))));
                }
                // More than 64 expressions require another menu level. Each group
                // continues to have eight selectable expressions (except the last).
                if (groups.Count <= 8) expressionMenu = MakeMenu(groups);
                else
                {
                    var pages = new List<VRCExpressionsMenu.Control>();
                    for (int start = 0; start < groups.Count; start += 8)
                    {
                        int end = Math.Min(start + 8, groups.Count);
                        pages.Add(Sub("表情组 " + (start + 1) + "–" + end, MakeMenu(groups.Skip(start).Take(8))));
                    }
                    expressionMenu = MakeMenu(pages);
                }
            }
            return MakeMenu(new[] { Sub(profile.menuName, expressionMenu) });
        }
    }

    public sealed class BJMouthWindow : EditorWindow
    {
        [SerializeField] private BJExpressionProfile profile;
        [SerializeField] private string[] excluded;
        [SerializeField] private string mouthFilter = "";
        private Vector2 mouthScroll;
        private int anchor = -1;
        private Action refresh;
        internal static void Open(BJExpressionProfile p, HashSet<string> skip, Action repaint)
        {
            var w = GetWindow<BJMouthWindow>("口型形态键");
            w.minSize = new Vector2(390,360);
            w.profile = p; w.excluded = skip.ToArray(); w.refresh = repaint;
            w.anchor = -1; w.mouthScroll = Vector2.zero; w.mouthFilter = "";
            w.Show(); w.Focus(); w.Repaint();
        }
        private void OnEnable() { Undo.undoRedoPerformed += Notify; }
        private void OnDisable() { Undo.undoRedoPerformed -= Notify; refresh=null; }
        private void Notify() { Repaint(); refresh?.Invoke(); }
        private void Change(string label,Action edit)
        {
            Undo.RegisterCompleteObjectUndo(profile,label);
            edit(); EditorUtility.SetDirty(profile); Notify();
        }
        private void OnGUI()
        {
            if (!profile || excluded == null) { EditorGUILayout.HelpBox("请从表情管理器重新打开口型选择。",MessageType.Info); return; }
            var skip = new HashSet<string>(excluded,StringComparer.OrdinalIgnoreCase);
            using (BJFaceUI.Panel(2))
            {
                string folder=Path.GetFileName(Path.GetDirectoryName(AssetDatabase.GetAssetPath(profile)));
                int n=profile.mouth == null ? 0 : profile.mouth.Count(k=>!skip.Contains(k));
                EditorGUILayout.LabelField(folder+"  ·  已选 "+n+" 项",EditorStyles.boldLabel);
                if (BJFaceUI.ActionButton("保存并关闭",1))
                {
                    AssetDatabase.SaveAssetIfDirty(profile);
                    Close(); GUIUtility.ExitGUI();
                }
            }
            EditorGUILayout.LabelField("勾选表情里的嘴型，如微笑、张嘴。Shift 连选当前筛选范围。", EditorStyles.miniLabel);
            string query = EditorGUILayout.TextField("筛选嘴部形态键", mouthFilter);
            if (query != mouthFilter) { mouthFilter = query; anchor = -1; mouthScroll = Vector2.zero; }
            var visible = Enumerable.Range(0, profile.shapeNames.Length).Where(i =>
                !skip.Contains(profile.shapeNames[i]) && profile.shapeNames[i].IndexOf(mouthFilter,
                    StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            var chosen = new HashSet<string>(profile.mouth ?? new List<string>());
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("全选筛选结果"))
                {
                    foreach (int i in visible) chosen.Add(profile.shapeNames[i]);
                    Change("全选嘴部", () => profile.mouth = chosen.ToList()); anchor = -1;
                }
                if (GUILayout.Button("清空全部选择"))
                {
                    chosen.Clear(); Change("清空嘴部", () => profile.mouth = new List<string>()); anchor = -1;
                }
            }
            using (var area = new EditorGUILayout.ScrollViewScope(mouthScroll, GUILayout.ExpandHeight(true)))
            {
                mouthScroll = area.scrollPosition;
                for (int row = 0; row < visible.Length; row++)
                {
                    string key = profile.shapeNames[visible[row]];
                    bool before = chosen.Contains(key);
                    bool shift = Event.current.shift;
                    bool after = EditorGUILayout.ToggleLeft(key, before,GUILayout.Height(23));
                    if (after == before) continue;
                    int start = shift && anchor >= 0 && anchor < visible.Length ? anchor : row;
                    for (int n = Math.Min(start,row); n <= Math.Max(start,row); n++)
                    {
                        string entry = profile.shapeNames[visible[n]];
                        if (after) chosen.Add(entry); else chosen.Remove(entry);
                    }
                    anchor = row;
                    Change("选择嘴部形态键", () => profile.mouth = chosen.ToList());
                }
            }
        }

    }

    public sealed class BJFaceWindow : EditorWindow
    {
        [SerializeField] private SkinnedMeshRenderer face;
        [SerializeField] private Vector2 scroll;
        [SerializeField] private string search = "";
        [SerializeField] private bool hover = true;
        [SerializeField] private string tab = "全部";
        [SerializeField] private BJExpressionProfile defaults;
        private Mesh cached;
        [SerializeField] private bool kanjiMmd = true;
        private string[] keys;
        private List<IGrouping<string,int>> groups;
        private Texture2D image;
        private int over = -1;
        private readonly Dictionary<int,Texture2D> thumbs = new Dictionary<int,Texture2D>();
        private readonly Queue<int> order = new Queue<int>();
        private int lastPose;
        private string error;
        private Vector2 pointer;

        [MenuItem("北酱工具/捏脸窗口")]
        public static void Open() => OpenFor(null);
        internal static void OpenFor(SkinnedMeshRenderer target, BJExpressionProfile source = null)
        {
            var w = GetWindow<BJFaceWindow>("北酱 · 捏脸");
            w.minSize = new Vector2(380,300);
            w.defaults = source;
            if (target) w.Bind(target);
            else if (Selection.activeGameObject) w.Pick();
            w.Show();
        }
        private void Pick()
        {
            var obj = Selection.activeGameObject;
            if (!obj) return;
            var desc = obj.GetComponentInParent<VRCAvatarDescriptor>(true);
            var own = obj.GetComponent<SkinnedMeshRenderer>();
            Bind(own && own.sharedMesh && own.sharedMesh.blendShapeCount > 0 ? own :
                (desc ? desc.gameObject : obj).GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Where(x => x.sharedMesh && x.sharedMesh.blendShapeCount > 0)
                .OrderByDescending(x => x.sharedMesh.blendShapeCount).FirstOrDefault());
        }
        private void Bind(SkinnedMeshRenderer value)
        {
            face = value; cached = null; scroll = Vector2.zero;
            tab = "全部"; DropCache(); Repaint();
        }
        private void OnEnable()
        {
            wantsMouseMove = true;
            wantsMouseEnterLeaveWindow = true;
            Undo.undoRedoPerformed += Refresh;
        }
        private void OnDisable() { Undo.undoRedoPerformed -= Refresh; DropCache(); }
        private void Refresh() { DropCache(); Repaint(); }
        private void ResetHover() { over = -1; error = null; image = null; }
        private void DropCache()
        {
            ResetHover();
            foreach (var texture in thumbs.Values) if (texture) DestroyImmediate(texture);
            thumbs.Clear(); order.Clear();
        }
        private void ShowThumb(int hit)
        {
            int pose = face.GetInstanceID();
            unchecked
            {
                for (int i=0;i<keys.Length;i++) pose = pose*31 + face.GetBlendShapeWeight(i).GetHashCode();
            }
            if (lastPose != pose) { DropCache(); lastPose=pose; }
            over=hit;
            if (thumbs.TryGetValue(hit,out image) && image) return;
            image=BJExpressionModule.HoverImage(face,hit);
            while (order.Count>=24)
            {
                int stale=order.Dequeue();
                if (thumbs.TryGetValue(stale,out var tex) && tex) DestroyImmediate(tex);
                thumbs.Remove(stale);
            }
            thumbs[hit]=image; order.Enqueue(hit);
        }
        private string Category(string key)
        {
            if (System.Text.RegularExpressions.Regex.IsMatch(key, @"[ωΩ▲△▼▽∇∀Д〇○◇□∩∪︿﹀ᴗᵕ꒳]")) return "Mouth";
            if (System.Text.RegularExpressions.Regex.IsMatch(key, @"[ぁ-ゟ゠-ヿｦ-ﾟ々]") ||
                (kanjiMmd && System.Text.RegularExpressions.Regex.IsMatch(key, @"[㐀-鿿]"))) return "MMD";
            var parts = System.Text.RegularExpressions.Regex.Split(key.Trim().TrimStart('_','-','.'), @"[\s_./\\:|+\-‐–—＿：・]+");
            if (string.Equals(parts[0],"mouth",StringComparison.OrdinalIgnoreCase)) return "Mouth";
            return parts.Length > 1 && parts[0].Length > 0 ? parts[0] : "单独前缀";
        }
        private void Set(int index, float value)
        {
            Undo.RecordObject(face,"北酱捏脸");
            face.SetBlendShapeWeight(index,value);
            PrefabUtility.RecordPrefabInstancePropertyModifications(face);
            EditorUtility.SetDirty(face);
            SceneView.RepaintAll();
            ResetHover();
        }
        private void OnGUI()
        {
            var ev = Event.current;
            if (ev.type == EventType.MouseLeaveWindow || ev.type == EventType.ScrollWheel ||
                ev.type == EventType.MouseDown) ResetHover();
            if (ev.type == EventType.MouseMove && hover) Repaint();
            pointer = ev.mousePosition;
            using (BJFaceUI.Panel(0))
            using (new EditorGUILayout.HorizontalScope())
            {
                var next = (SkinnedMeshRenderer)EditorGUILayout.ObjectField(face,typeof(SkinnedMeshRenderer),true);
                if (next != face) Bind(next);
                if (GUILayout.Button("使用选中",GUILayout.Width(80))) Pick();
            }
            if (!face || !face.sharedMesh || EditorUtility.IsPersistent(face) || !face.gameObject.scene.IsValid())
            {
                EditorGUILayout.HelpBox("请选择场景模型或拖入脸部网格。",MessageType.Info); return;
            }
            bool includeKanji = EditorGUILayout.ToggleLeft("含汉字的名称也归入 MMD（含假名的始终归入）",kanjiMmd);
            if (kanjiMmd != includeKanji) { kanjiMmd = includeKanji; cached = null; }
            var mesh = face.sharedMesh;
            if (mesh != cached || keys == null || keys.Length != mesh.blendShapeCount)
            {
                DropCache(); cached = mesh;
                keys = Enumerable.Range(0,mesh.blendShapeCount).Select(mesh.GetBlendShapeName).ToArray();
                var names = keys.Select(Category).ToArray();
                var counts = names.GroupBy(x=>x,StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g=>g.Key,g=>g.Count(),StringComparer.OrdinalIgnoreCase);
                groups = Enumerable.Range(0,keys.Length).GroupBy(i =>
                    counts[names[i]] == 1 && names[i] != "MMD" && names[i] != "Mouth" ? "单独前缀" : names[i],
                    StringComparer.OrdinalIgnoreCase).ToList();
                if (!groups.Any(g=>g.Key == tab)) tab = "全部";
            }
            using (BJFaceUI.Panel(1))
            {
            defaults = (BJExpressionProfile)EditorGUILayout.ObjectField("默认脸配置",defaults,typeof(BJExpressionProfile),false);
            using (new EditorGUILayout.HorizontalScope())
            {
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                if (BJFaceUI.ActionButton("全部形态键归零",3))
                { BJExpressionModule.ApplyToScene(face,new float[keys.Length]); Refresh(); }
            using (new EditorGUI.DisabledScope(!defaults || defaults.neutral == null || defaults.shapeNames == null ||
                defaults.neutral.Length != keys.Length || !keys.SequenceEqual(defaults.shapeNames) || EditorApplication.isPlayingOrWillChangePlaymode))
                if (BJFaceUI.ActionButton("恢复默认脸",1))
                { BJExpressionModule.ApplyToScene(face,defaults.neutral); Refresh(); }
            }
            }
            using (BJFaceUI.Panel(2))
            {
            search = EditorGUILayout.TextField("搜索形态键", search);
            using (new EditorGUILayout.HorizontalScope())
            {
                bool enabled = EditorGUILayout.ToggleLeft("显示悬停缩略图 · 形态键 100",hover);
                if (enabled != hover) { hover=enabled; DropCache(); }
                if (GUILayout.Button("刷新缩略图",GUILayout.Width(100))) Refresh();
            }
            var tabs = new[]{"全部"}.Concat(groups.Select(g=>g.Key)).ToArray();
            int cols = Mathf.Max(1,Mathf.FloorToInt((position.width-12)/100));
            int active = Mathf.Max(0,Array.IndexOf(tabs,tab));
            int choice = GUILayout.SelectionGrid(active,tabs,Math.Min(cols,tabs.Length),GUILayout.Height(25*Mathf.CeilToInt((float)tabs.Length/cols)));
            if (choice >= 0 && choice < tabs.Length && choice != active)
            { tab = tabs[choice]; scroll = Vector2.zero; ResetHover(); GUI.FocusControl(null); }
            }
            EditorGUILayout.LabelField(groups.Count+" 类 · "+keys.Length+" 个形态键 · 拖动滑块直接修改场景，Ctrl+Z 撤销",EditorStyles.miniLabel);
            if (error != null) EditorGUILayout.LabelField(error,EditorStyles.miniLabel);
            int hit = -1;
            Rect viewport = GUILayoutUtility.GetLastRect();
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            using (var area = new EditorGUILayout.ScrollViewScope(scroll))
            {
                scroll = area.scrollPosition;
                foreach (var group in groups)
                {
                    if (tab != "全部" && tab != group.Key) continue;
                    var visible = group.Where(i => string.IsNullOrEmpty(search) ||
                        keys[i].IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0 ||
                        group.Key.IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
                    if (visible.Length == 0) continue;
                    if (tab == "全部") EditorGUILayout.LabelField(group.Key+"  ("+visible.Length+")",EditorStyles.boldLabel);
                    foreach (int i in visible)
                    {
                        var rect = EditorGUILayout.GetControlRect(false,22);
                        float split = rect.width * .48f;
                        var label = new Rect(rect.x,rect.y,split,20);
                        GUI.Label(label,keys[i]);
                        float value = face.GetBlendShapeWeight(i);
                        EditorGUI.BeginChangeCheck();
                        float next = EditorGUI.Slider(new Rect(rect.x+split,rect.y,rect.width-split,20),
                            value,Mathf.Min(0,value),Mathf.Max(100,value));
                        if (EditorGUI.EndChangeCheck()) Set(i,next);
                        if (rect.Contains(ev.mousePosition) && pointer.y > viewport.yMax) hit = i;
                    }
                }
            }
            if (ev.type != EventType.Repaint) return;
            if (!hover || GUIUtility.hotControl != 0 || mouseOverWindow != this ||
                EditorApplication.isPlayingOrWillChangePlaymode || hit < 0)
            { ResetHover(); return; }
            if (over != hit)
            {
                ResetHover();
                try { ShowThumb(hit); }
                catch (Exception ex) { error = "预览失败 · "+ex.Message; Repaint(); }
            }
            if (!image) return;
            float size = Mathf.Min(195,position.width*.44f,position.height-45);
            float x = pointer.x + size + 24 < position.width ? pointer.x + 16 : pointer.x-size-16;
            var box = new Rect(Mathf.Clamp(x,2,position.width-size-10),
                Mathf.Clamp(pointer.y-size*.5f,2,position.height-size-32),size+8,size+29);
            EditorGUI.DrawRect(box,new Color(.11f,.12f,.15f,.99f));
            GUI.DrawTexture(new Rect(box.x+4,box.y+4,size,size),image,ScaleMode.ScaleToFit);
            GUI.Label(new Rect(box.x+5,box.y+size+5,size,20),"100 · "+keys[hit],EditorStyles.whiteMiniLabel);
        }
    }

    public sealed class BJExpressionWindow : BeiJiangToolWindow
    {
        protected override BeiJiangToolModule CreateModule() => new BJExpressionModule();
        protected override Vector2 MinimumWindowSize => new Vector2(460, 500);

        [MenuItem("北酱工具/表情管理器")]
        public static void Open() => GetWindow<BJExpressionWindow>("表情管理器");
    }
}
#endif
