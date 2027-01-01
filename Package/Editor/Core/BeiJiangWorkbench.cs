#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BeiJiangTools.Workbench
{
    public sealed class BeiJiangWorkbench : EditorWindow
    {
        private const string Home = "";
        [SerializeField] private string activeId = Home;
        [SerializeField] private GameObject sharedAvatar;
        [SerializeField] private string search = "";
        [SerializeField] private Vector2 sidebarScroll, pageScroll;
        [SerializeReference] private List<BeiJiangToolModule> modules = new List<BeiJiangToolModule>();
        [NonSerialized] private HashSet<BeiJiangToolModule> attached;
        [NonSerialized] private Dictionary<string, Vector2> scrollByTool;
        [NonSerialized] private string launchError;
        [NonSerialized] private GUIStyle navStyle, cardTitle, cardBody, sectionStyle, headingStyle;
        [NonSerialized] private bool skin;

        [MenuItem("北酱工具/北酱工作台", false, -100)]
        public static void Open()
        {
            var window = GetWindow<BeiJiangWorkbench>("北酱工作台");
            if (window.compact) window.ToggleCompact();
            window.minSize = new Vector2(810, 590);
            window.Show();
        }

        private static List<BeiJiangToolModule> retainedModules;
        private static GameObject retainedAvatar;
        private static string retainedActiveId;
        private static string retainedSearch;
        private static Vector2 retainedSidebar, retainedPage;
        private static Dictionary<string, Vector2> retainedScroll;
        [NonSerialized] private bool compact;
        [NonSerialized] private Rect expandedPosition;
        private void ToggleCompact()
        {
            if (!compact)
            {
                expandedPosition = position;
                compact = true;
                minSize = new Vector2(96, 96);
                maxSize = new Vector2(80, 80);
                position = new Rect(expandedPosition.x, expandedPosition.y, 96, 96);
            }
            else
            {
                var anchor = position.position;
                compact = false;
                maxSize = new Vector2(10000, 10000);
                minSize = new Vector2(810, 590);
                position = new Rect(anchor, new Vector2(Mathf.Max(810, expandedPosition.width), Mathf.Max(590, expandedPosition.height)));
            }
            Repaint();
        }
        private const string WindowStateKey = "BeiJiang.Workbench.WindowState.v1";
        [NonSerialized] private GameObject[] sceneAvatars;
        private void InvalidateAvatars() { sceneAvatars = null; Repaint(); }
        private void OnEnable()
        {
            minSize = new Vector2(810, 590);
            string saved = SessionState.GetString(WindowStateKey, "");
            if (!string.IsNullOrEmpty(saved))
            {
                try { EditorJsonUtility.FromJsonOverwrite(saved, this); }
                catch (Exception ex) { Debug.LogWarning("北酱工作台：恢复窗口设置失败：" + ex.Message); }
            }
            if (retainedModules != null)
            {
                modules = retainedModules;
                sharedAvatar = retainedAvatar;
                activeId = retainedActiveId;
                search = retainedSearch;
                sidebarScroll = retainedSidebar;
                pageScroll = retainedPage;
            }
            wantsMouseMove = true;
            if (modules == null) modules = new List<BeiJiangToolModule>();
            modules.RemoveAll(x => x == null);
            attached = new HashSet<BeiJiangToolModule>();
            scrollByTool = retainedScroll ?? new Dictionary<string, Vector2>(StringComparer.Ordinal);
            Selection.selectionChanged += Repaint;
            EditorApplication.hierarchyChanged += InvalidateAvatars;
            EditorApplication.projectChanged += Repaint;
            Undo.undoRedoPerformed += Repaint;
        }

        private void OnDisable()
        {
            if (ownedImages != null)
            {
                foreach (var image in ownedImages)
                    if (image != null) DestroyImmediate(image);
                ownedImages.Clear();
            }
            icons?.Clear();
            portrait = null;
            if (rowGradients != null)
            {
                foreach (var texture in rowGradients.Values)
                    if (texture != null) DestroyImmediate(texture);
                rowGradients.Clear();
            }
            Selection.selectionChanged -= Repaint;
            EditorApplication.hierarchyChanged -= InvalidateAvatars;
            EditorApplication.projectChanged -= Repaint;
            Undo.undoRedoPerformed -= Repaint;
            if (attached != null)
            {
                foreach (var tool in attached.ToArray()) tool.Detach();
                attached.Clear();
            }
            retainedModules = modules;
            retainedAvatar = sharedAvatar;
            retainedActiveId = activeId;
            retainedSearch = search;
            retainedSidebar = sidebarScroll;
            retainedPage = pageScroll;
            retainedScroll = scrollByTool;
            try { SessionState.SetString(WindowStateKey, EditorJsonUtility.ToJson(this)); }
            catch (Exception ex) { Debug.LogWarning("北酱工作台：保存窗口设置失败：" + ex.Message); }
        }

        private void EnsureStyles()
        {
            if (navStyle != null && skin == EditorGUIUtility.isProSkin) return;
            skin = EditorGUIUtility.isProSkin;
            if (icons != null)
            {
                foreach (var image in icons.Values)
                {
                    if (image == null) continue;
                    ownedImages?.Remove(image);
                    DestroyImmediate(image);
                }
                icons.Clear();
            }
            navStyle = new GUIStyle(EditorStyles.miniButton) {
                alignment = TextAnchor.MiddleLeft, padding = new RectOffset(12, 8, 5, 5),
                fixedHeight = 32, fontSize = 12
            };
            headingStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 18, fixedHeight = 28 };
            sectionStyle = new GUIStyle(EditorStyles.miniBoldLabel) { fixedHeight = 24 };
            sectionStyle.normal.textColor = skin ? new Color(.66f,.70f,.74f) : new Color(.32f,.37f,.43f);
            cardTitle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 13, wordWrap = true };
            cardBody = new GUIStyle(EditorStyles.miniLabel) { wordWrap = true, richText = false };
        }

        private const string Pref = "BeiJiang.Workbench.Layout.v11.";
        [NonSerialized] private List<string> order;
        [NonSerialized] private HashSet<string> pinned;
        [NonSerialized] private Texture2D portrait;
        [NonSerialized] private bool editing;
        private Color Accent => skin ? new Color(.53f,.81f,1f) : new Color(.09f,.32f,.59f);
        private Color Gold => skin ? new Color(1f,.85f,.43f) : new Color(.55f,.32f,.02f);

        [NonSerialized] private List<Texture2D> ownedImages;

        private Texture2D LoadArtwork(string path)
        {
            Texture2D copy = null;
            try
            {
                string file = path;
                if (path.StartsWith("Packages/", StringComparison.Ordinal))
                {
                    var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(path);
                    if (package != null)
                        file = System.IO.Path.Combine(package.resolvedPath,
                            path.Substring(("Packages/" + package.name + "/").Length));
                }
                if (System.IO.File.Exists(file))
                {
                    var bytes = System.IO.File.ReadAllBytes(file);
                    copy = new Texture2D(2, 2, TextureFormat.RGBA32, false, false)
                    {
                        name = System.IO.Path.GetFileNameWithoutExtension(path),
                        hideFlags = HideFlags.HideAndDontSave,
                        filterMode = FilterMode.Bilinear,
                        wrapMode = TextureWrapMode.Clamp
                    };
                    if (ImageConversion.LoadImage(copy, bytes, true))
                    {
                        if (ownedImages == null) ownedImages = new List<Texture2D>();
                        ownedImages.Add(copy);
                        return copy;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[北酱工作台] 图片读取失败 " + path + " " + e.Message);
            }
            if (copy != null) DestroyImmediate(copy);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private void InitLayout()
        {
            if (order != null && otherTools != null) return;
            var ids = BeiJiangToolRegistry.Tools.Select(x => x.Info.Id).ToList();
            order = EditorPrefs.GetString(Pref + "Order", "").Split('|').Where(ids.Contains)
                .Concat(ids).Distinct().ToList();
            pinned = new HashSet<string>(EditorPrefs.GetString(Pref + "Pins", "").Split('|').Where(ids.Contains));
            otherTools = new HashSet<string>(EditorPrefs.GetString(Pref + "OtherTools", "suffix|rename|lock").Split('|').Where(ids.Contains));
            string path = AssetDatabase.GetAssetPath(MonoScript.FromScriptableObject(this));
            if (!string.IsNullOrEmpty(path))
                portrait = LoadArtwork(path.Substring(0, path.LastIndexOf('/') + 1) + "BeiJiangAvatar.png");
        }

        private void SaveLayout()
        {
            EditorPrefs.SetString(Pref + "Order", string.Join("|", order));
            EditorPrefs.SetString(Pref + "Pins", string.Join("|", order.Where(pinned.Contains)));
            EditorPrefs.SetString(Pref + "OtherTools", string.Join("|", order.Where(otherTools.Contains)));
            Repaint();
            GUIUtility.ExitGUI();
        }

        private void Pin(string id)
        {
            if (!pinned.Remove(id)) pinned.Add(id);
            SaveLayout();
        }

        [NonSerialized] private HashSet<string> otherTools;
        private bool IsOther(string id) => otherTools.Contains(id);
        private int ToolGroup(string id) => pinned.Contains(id) ? 0 : IsOther(id) ? 2 : 1;
        private bool OtherExpanded => EditorPrefs.GetBool(Pref + "OtherExpanded", false);
        private bool ShowOther => OtherExpanded || editing || !string.IsNullOrWhiteSpace(search);
        private const string DragKey = "BeiJiang.Workbench.ToolDrag";
        private void DragTarget(Rect rect, int group, string target = null)
        {
            if (!editing) return;
            var e = Event.current;
            if (!rect.Contains(e.mousePosition)) return;
            if (e.type == EventType.MouseDrag && target != null && e.button == 0)
            {
                DragAndDrop.PrepareStartDrag();
                DragAndDrop.objectReferences = Array.Empty<UnityEngine.Object>();
                DragAndDrop.SetGenericData(DragKey, target);
                DragAndDrop.StartDrag("移动工具");
                e.Use();
                return;
            }
            var id = DragAndDrop.GetGenericData(DragKey) as string;
            if (string.IsNullOrEmpty(id) || !order.Contains(id) || id == target) return;
            bool after = e.mousePosition.y >= rect.center.y;
            if (e.type == EventType.DragUpdated || e.type == EventType.DragPerform)
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Move;
                if (e.type == EventType.DragPerform)
                {
                    DragAndDrop.AcceptDrag();
                    DragAndDrop.SetGenericData(DragKey, null);
                    if (group == 0) pinned.Add(id);
                    else
                    {
                        pinned.Remove(id);
                        if (group == 2) otherTools.Add(id); else otherTools.Remove(id);
                    }
                    order.Remove(id);
                    int index = target != null ? order.IndexOf(target) + (after ? 1 : 0) : order.FindLastIndex(x => ToolGroup(x) == group) + 1;
                    order.Insert(Mathf.Clamp(index, 0, order.Count), id);
                    e.Use();
                    SaveLayout();
                }
                else { e.Use(); Repaint(); }
            }
            if (e.type == EventType.Repaint)
            {
                if (target == null) EditorGUI.DrawRect(rect, new Color(Accent.r, Accent.g, Accent.b, .22f));
                else EditorGUI.DrawRect(new Rect(rect.x, after ? rect.yMax-2 : rect.y, rect.width, 2), Accent);
            }
        }

        private IEnumerable<BeiJiangToolInfo> Filtered()
        {
            return BeiJiangToolRegistry.Tools.Where(t => editing || string.IsNullOrWhiteSpace(search) ||
                (t.Info.Title + " " + t.Info.Category + " " + t.Info.Description + " " + t.Info.Id)
                .IndexOf(search.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(t => ToolGroup(t.Info.Id)).ThenBy(t => order.IndexOf(t.Info.Id));
        }

        private void Stripe(Color tint, float height)
        {
            Rect r = GUILayoutUtility.GetRect(1, height, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(r, tint);
        }

        private BeiJiangToolModule GetModule(BeiJiangToolInfo info)
        {
            var module = modules.FirstOrDefault(x => x != null && x.GetType() == info.Type);
            if (module == null)
            {
                module = (BeiJiangToolModule)Activator.CreateInstance(info.Type);
                modules.Add(module);
            }
            if (!attached.Contains(module))
            {
                module.Attach(this);
                attached.Add(module);
            }
            return module;
        }

        private void SwitchTo(string id)
        {
            if (id == activeId) return;
            activeId = id;
            launchError = null;
            // IMGUI's old Layout cannot safely be used to draw a different page.
            GUI.FocusControl(null);
            Repaint();
            GUIUtility.ExitGUI();
        }

        private void OnGUI()
        {
            if (compact)
            {
                if (Event.current.type == EventType.MouseMove || Event.current.type == EventType.MouseLeaveWindow) Repaint();
                InitLayout();
                var rect = new Rect(4, 4, Mathf.Max(1, position.width-8), Mathf.Max(1, position.height-8));
                DrawPortraitButton(rect, true);
                return;
            }
            if (Event.current.type == EventType.MouseMove || Event.current.type == EventType.MouseLeaveWindow) Repaint();
            EnsureStyles();
            InitLayout();
            if (!checkingUpdate && EditorApplication.timeSinceStartup - lastUpdateCheck > 1800) CheckUpdate(false);
            if (attached == null) attached = new HashSet<BeiJiangToolModule>();
            if (scrollByTool == null) scrollByTool = new Dictionary<string, Vector2>(StringComparer.Ordinal);

            var tools = BeiJiangToolRegistry.Tools;
            var active = tools.FirstOrDefault(t => t.Info.Id == activeId);
            BeiJiangToolModule module = null;
            if (active != null && launchError == null)
            {
                try { module = GetModule(active); }
                catch (Exception ex)
                {
                    launchError = ex.Message;
                    Debug.LogException(ex);
                }
            }

            DrawHeader(module);
            using (new EditorGUILayout.HorizontalScope(GUILayout.ExpandHeight(true)))
            {
                DrawSidebar(active);
                using (new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true)))
                {
                    if (active == null)
                        DrawHome();
                    else
                        DrawTool(active, module);
                }
            }
            DrawStatus(tools.Count);
        }

        public static Func<global::BJIconStudioModule,string> SingleToggleAction;
        public static Func<string> BindHeadAction;
        public static Func<string> EyeSwitchAction;
        private void DrawHeadShortcut()
        {
            bool available = BindHeadAction != null && Selection.activeTransform != null &&
                Selection.gameObjects.Length == 1 && !EditorApplication.isPlayingOrWillChangePlaymode;
            string tip = BindHeadAction == null ? "MA 模块未加载" :
                available ? "MA 绑定 Head · 将所选饰品绑定到头部" : "请在编辑模式下选中一个层级对象";
            if (SquareShortcut("绑定\nHead", tip, available))
            {
                ShowNotification(new GUIContent(BindHeadAction()));
                GUIUtility.ExitGUI();
            }
        }

        // Use this shared style for every new quick action.
        [NonSerialized] private string shortcutHint;
        private bool SquareShortcut(string caption, string tip, bool available = true, bool active = false)
        {
            Rect slot = GUILayoutUtility.GetRect(42, 56, GUILayout.Width(42), GUILayout.Height(56));
            Rect square = new Rect(slot.x, slot.y + 7, 42, 42);
            bool hover = square.Contains(Event.current.mousePosition);
            if (Event.current.type == EventType.Repaint)
            {
                Color rim = !available ? new Color(.5f,.55f,.63f,.45f) : (hover || active) ? Gold : Accent;
                Color fill = skin ? new Color(.19f,.24f,.36f) : new Color(.86f,.91f,1f);
                if (available && hover) fill = skin ? new Color(.29f,.36f,.54f) : new Color(.76f,.86f,1f);
                GUI.DrawTexture(square, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 1f, rim, 0f, 6f);
                var inner = new Rect(square.x+1.5f,square.y+1.5f,39,39);
                GUI.DrawTexture(inner, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 1f, fill, 0f, 4.5f);
                var label = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter,
                    fontSize = 12, fixedHeight = 0, wordWrap = false, padding = new RectOffset(), normal = { textColor = rim } };
                GUI.Label(square, caption, label);
            }
            if (hover) shortcutHint = tip;
            if (hover && available) EditorGUIUtility.AddCursorRect(square, MouseCursor.Link);
            using (new EditorGUI.DisabledScope(!available || (!hover && Event.current.type == EventType.MouseDown)))
            {
                return GUI.Button(square, new GUIContent("", tip), GUIStyle.none) && available && hover;
            }
        }

        private void HeaderLink(Rect rect, string title, string tip, string url, Color tint)
        {
            Color previous = GUI.backgroundColor;
            try
            {
                GUI.backgroundColor = Color.Lerp(Color.white, tint, .48f);
                if (GUI.Button(rect, new GUIContent(title, tip), EditorStyles.miniButton))
                    Application.OpenURL(url);
            }
            finally { GUI.backgroundColor = previous; }
        }

        // Updates are staged outside Assets and Packages before replacing the embedded VPM package.
        private const string UpdateId = "com.beijiangx.workbench";
        private const string UpdateRoot = "https://raw.githubusercontent.com/beijiangx/BeiJiangWorkbench/main/";
        [NonSerialized] private string latestVersion;
        [NonSerialized] private string updateHash;
        [NonSerialized] private bool checkingUpdate;
        [NonSerialized] private double lastUpdateCheck = -10000;
        private string InstalledVersion => UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(BeiJiangWorkbench).Assembly)?.version ?? "";
        private async void CheckUpdate(bool manual)
        {
            if (checkingUpdate) return;
            bool install = false;
            checkingUpdate = true;
            lastUpdateCheck = EditorApplication.timeSinceStartup;
            try
            {
                Version best = null;
                string hash = null;
                string source = "";
                var errors = new List<string>();
                foreach (string endpoint in new[] {
                    UpdateRoot + "index.json",
                    "https://beijiangx.github.io/BeiJiangWorkbench/index.json",
                    "https://api.github.com/repos/beijiangx/BeiJiangWorkbench/contents/index.json?ref=main" })
                {
                    try
                    {
                        string json = await DownloadUpdateText(endpoint + (endpoint.Contains("?") ? "&" : "?") + "refresh=" + DateTime.UtcNow.Ticks);
                        if (endpoint.Contains("api.github.com"))
                        {
                            var response = JsonUtility.FromJson<UpdateApiResponse>(json);
                            json = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(response.content));
                        }
                        var matches = System.Text.RegularExpressions.Regex.Matches(json, @"""version""\s*:\s*""(\d+\.\d+\.\d+)""");
                        foreach (System.Text.RegularExpressions.Match m in matches)
                        {
                            string v = m.Groups[1].Value;
                            var url = UpdateRoot + "dist/" + UpdateId + "-" + v + ".zip";
                            int at = json.IndexOf(url, m.Index, StringComparison.Ordinal);
                            if (at < 0) continue;
                            var h = System.Text.RegularExpressions.Regex.Match(json.Substring(at + url.Length), @"""zipSHA256""\s*:\s*""([a-fA-F0-9]{64})""");
                            if (!h.Success || h.Index > 200) continue;
                            if (Version.TryParse(v, out var ver) && (best == null || ver > best))
                            { best = ver; hash = h.Groups[1].Value; source = endpoint; }
                        }
                    }
                    catch (Exception ex) { errors.Add(endpoint + ": " + ex.Message); }
                }
                if (best == null) throw new Exception("无法读取更新索引\n" + string.Join("\n", errors));
                latestVersion = best.ToString(); updateHash = hash;
                if (manual)
                {
                    if (!Version.TryParse(InstalledVersion, out var current)) throw new Exception("无法识别已安装版本");
                    if (best > current)
                        install = EditorUtility.DisplayDialog("发现新版本", "当前版本：" + current + "\n最新版本：" + best + "\n是否立即更新？", "是", "否");
                    else
                        EditorUtility.DisplayDialog("检查更新", "当前版本：" + current + "\n已是最新版本。", "确定");
                }
            }
            catch (Exception ex) { if (manual) EditorUtility.DisplayDialog("检查更新失败", ex.Message, "确定"); }
            finally { checkingUpdate = false; Repaint(); }
            if (install) InstallUpdate();
        }
        [Serializable] private class UpdateApiResponse { public string content; }
        private static async System.Threading.Tasks.Task<string> DownloadUpdateText(string url)
        {
            using (var request = UnityEngine.Networking.UnityWebRequest.Get(url))
            {
                request.timeout = 30;
                request.SetRequestHeader("Cache-Control", "no-cache");
                if (url.Contains("api.github.com")) request.SetRequestHeader("User-Agent", "BeiJiangWorkbench");
                var operation = request.SendWebRequest();
                while (!operation.isDone) await System.Threading.Tasks.Task.Delay(100);
                if (request.result != UnityEngine.Networking.UnityWebRequest.Result.Success) throw new Exception(request.error);
                return request.downloadHandler.text;
            }
        }
        private bool HasUpdate => Version.TryParse(latestVersion, out var latest) && Version.TryParse(InstalledVersion, out var current) && latest > current;
        private static string UpdateBackupRoot => System.IO.Path.GetFullPath("Library/BeiJiangWorkbenchUpdates");
        private static string EmbeddedPackage => System.IO.Path.GetFullPath("Packages/" + UpdateId);
        private async void InstallUpdate()
        {
            if (checkingUpdate || !HasUpdate) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) { EditorUtility.DisplayDialog("暂时无法更新", "请退出播放模式并等待编译完成后重试。", "确定"); return; }
            string version = latestVersion, hash = updateHash;
            checkingUpdate = true;
            string stage = System.IO.Path.Combine(UpdateBackupRoot, "stage-" + Guid.NewGuid().ToString("N"));
            try
            {
                if (!System.IO.Directory.Exists(EmbeddedPackage)) throw new Exception("当前不是 VPM 嵌入式安装，请使用 ALCOM 更新。");
                System.IO.Directory.CreateDirectory(stage);
                byte[] bytes;
                using (var request = UnityEngine.Networking.UnityWebRequest.Get(UpdateRoot + "dist/" + UpdateId + "-" + version + ".zip"))
                {
                    request.timeout = 120;
                    var op = request.SendWebRequest();
                    while (!op.isDone) await System.Threading.Tasks.Task.Delay(100);
                    if (request.result != UnityEngine.Networking.UnityWebRequest.Result.Success) throw new Exception(request.error);
                    bytes = request.downloadHandler.data;
                }
                using (var sha = System.Security.Cryptography.SHA256.Create())
                    if (!string.Equals(BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", ""), hash, StringComparison.OrdinalIgnoreCase))
                        throw new Exception("安装包 SHA256 校验失败");
                using (var stream = new System.IO.MemoryStream(bytes))
                using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Read))
                {
                    foreach (var entry in zip.Entries)
                    {
                        string dest = System.IO.Path.GetFullPath(System.IO.Path.Combine(stage, entry.FullName));
                        if (!dest.StartsWith(stage + System.IO.Path.DirectorySeparatorChar, StringComparison.Ordinal)) throw new Exception("安装包路径无效");
                        if (string.IsNullOrEmpty(entry.Name)) { System.IO.Directory.CreateDirectory(dest); continue; }
                        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(dest));
                        using (var input = entry.Open())
                        using (var output = System.IO.File.Create(dest)) input.CopyTo(output);
                    }
                }
                var manifest = System.IO.Path.Combine(stage, "package.json");
                if (!System.IO.File.Exists(manifest)) throw new Exception("安装包缺少 package.json");
                var meta = JsonUtility.FromJson<UpdatePackageMeta>(System.IO.File.ReadAllText(manifest));
                if (meta.name != UpdateId || meta.version != version) throw new Exception("安装包版本或名称不匹配");
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) throw new Exception("Unity 正忙，请稍后重试");
                ReplaceEmbedded(stage, version);
            }
            catch (Exception ex) { EditorUtility.DisplayDialog("更新失败", ex.Message, "确定"); }
            finally { checkingUpdate = false; if (System.IO.Directory.Exists(stage)) System.IO.Directory.Delete(stage,true); Repaint(); }
        }
        [Serializable] private class UpdatePackageMeta { public string name; public string version; }
        private static void ReplaceEmbedded(string stage, string version)
        {
            string vpm = System.IO.Path.GetFullPath("Packages/vpm-manifest.json");
            if (!System.IO.File.Exists(vpm)) throw new Exception("找不到 VPM 版本记录，已取消安装");
            string oldManifest = System.IO.File.ReadAllText(vpm);
            string pattern = @"(""" + System.Text.RegularExpressions.Regex.Escape(UpdateId) + @"""\s*:\s*\{\s*""version""\s*:\s*"")[^""]+("")";
            string next = System.Text.RegularExpressions.Regex.Replace(oldManifest, pattern, m => m.Groups[1].Value + version + m.Groups[2].Value);
            if (next == oldManifest) throw new Exception("无法安全更新 VPM 版本记录，已取消安装");
            string backup = System.IO.Path.Combine(UpdateBackupRoot, "backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
            System.IO.Directory.CreateDirectory(backup);
            System.IO.File.WriteAllText(System.IO.Path.Combine(backup,"vpm-manifest.json"), oldManifest);
            string old = System.IO.Path.Combine(backup, UpdateId);
            AssetDatabase.DisallowAutoRefresh();
            try
            {
                System.IO.Directory.Move(EmbeddedPackage, old);
                try
                {
                    System.IO.Directory.Move(stage, EmbeddedPackage);
                    System.IO.File.WriteAllText(vpm, next);
                    System.IO.File.WriteAllText(System.IO.Path.Combine(UpdateBackupRoot, "pending-cleanup.json"), JsonUtility.ToJson(new UpdateCleanup { version = version, folder = System.IO.Path.GetFileName(backup) }));
                }
                catch
                {
                    if (System.IO.Directory.Exists(EmbeddedPackage)) System.IO.Directory.Delete(EmbeddedPackage,true);
                    System.IO.Directory.Move(old, EmbeddedPackage);
                    System.IO.File.WriteAllText(vpm, oldManifest);
                    throw;
                }
            }
            finally { AssetDatabase.AllowAutoRefresh(); }
            UnityEditor.PackageManager.Client.Resolve();
            AssetDatabase.Refresh();
        }
        [InitializeOnLoadMethod]
        private static void ScheduleUpdateCleanup()
        {
            EditorApplication.delayCall += CheckUpdateCleanup;
        }
        private static void CheckUpdateCleanup()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            { EditorApplication.delayCall += CheckUpdateCleanup; return; }
            string marker = System.IO.Path.Combine(UpdateBackupRoot, "pending-cleanup.json");
            if (!System.IO.File.Exists(marker)) return;
            try
            {
                var pending = JsonUtility.FromJson<UpdateCleanup>(System.IO.File.ReadAllText(marker));
                var installed = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(BeiJiangWorkbench).Assembly);
                if (installed == null || installed.version != pending.version || HasCompilationFailure()) return;
                string backup = System.IO.Path.GetFullPath(System.IO.Path.Combine(UpdateBackupRoot, pending.folder));
                if (!backup.StartsWith(UpdateBackupRoot + System.IO.Path.DirectorySeparatorChar, StringComparison.Ordinal) || !System.IO.Path.GetFileName(backup).StartsWith("backup-", StringComparison.Ordinal)) return;
                if (System.IO.Directory.Exists(backup)) System.IO.Directory.Delete(backup, true);
                System.IO.File.Delete(marker);
            }
            catch (Exception ex) { Debug.LogWarning("北酱工作台：更新备份暂未清理：" + ex.Message); }
        }
        private static bool HasCompilationFailure()
        {
            var property = typeof(EditorUtility).GetProperty("scriptCompilationFailed", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            return property == null || !(property.GetValue(null) is bool failed) || failed;
        }
        [Serializable] private class UpdateCleanup { public string version; public string folder; }

        [NonSerialized] private bool portraitDragging, portraitMoved;
        [NonSerialized] private Vector2 portraitDownScreen, portraitWindowStart;
        private void DrawPortraitButton(Rect rect, bool minimized)
        {
            var ev = Event.current;
            bool hover = rect.Contains(ev.mousePosition);
            int control = GUIUtility.GetControlID("BJPortrait".GetHashCode(), FocusType.Passive, rect);
            if (minimized)
            {
                if (ev.type == EventType.MouseDown && ev.button == 0 && hover)
                {
                    GUIUtility.hotControl = control;
                    portraitDragging = true; portraitMoved = false;
                    portraitDownScreen = GUIUtility.GUIToScreenPoint(ev.mousePosition);
                    portraitWindowStart = position.position;
                    ev.Use();
                }
                else if (ev.type == EventType.MouseDrag && portraitDragging && GUIUtility.hotControl == control)
                {
                    var delta = GUIUtility.GUIToScreenPoint(ev.mousePosition) - portraitDownScreen;
                    if (delta.sqrMagnitude >= 16f) portraitMoved = true;
                    if (portraitMoved) position = new Rect(portraitWindowStart + delta, position.size);
                    ev.Use(); Repaint();
                }
                else if (ev.type == EventType.MouseUp && ev.button == 0 && portraitDragging && GUIUtility.hotControl == control)
                {
                    GUIUtility.hotControl = 0;
                    portraitDragging = false;
                    bool expand = !portraitMoved && hover;
                    ev.Use();
                    if (expand) { ToggleCompact(); GUIUtility.ExitGUI(); }
                }
            }
            if (portrait)
            {
                float alpha = minimized ? (hover ? 1f : .68f) : (hover ? .95f : 1f);
                float scale = hover && !portraitDragging ? 1.08f : 1f;
                var draw = new Rect(rect.center - rect.size * scale * .5f, rect.size * scale);
                GUI.DrawTexture(draw, portrait, ScaleMode.ScaleToFit, true, 1f,
                    new Color(1f,1f,1f,alpha), 0f, Mathf.Min(draw.width,draw.height)*.5f);
            }
            else GUI.Label(rect, minimized ? "展开" : "收起", EditorStyles.centeredGreyMiniLabel);
            EditorGUIUtility.AddCursorRect(rect, portraitDragging ? MouseCursor.Pan : MouseCursor.Link);
            if (minimized)
                GUI.Label(rect, new GUIContent("", "点击展开 · 拖动移动"), GUIStyle.none);
            else if (GUI.Button(rect, new GUIContent("", "最小化工作台"), GUIStyle.none))
            {
                ToggleCompact();
                GUIUtility.ExitGUI();
            }
        }

        private void DrawHeader(BeiJiangToolModule module)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    Rect faceSlot = GUILayoutUtility.GetRect(56,66,GUILayout.Width(56),GUILayout.Height(66));
                    Rect face = new Rect(faceSlot.x, faceSlot.y + (faceSlot.height-56f)*.5f,56,56);
                    DrawPortraitButton(face, false);
                    GUILayout.Space(7);
                    Rect header = GUILayoutUtility.GetRect(224, 66, GUILayout.ExpandWidth(true), GUILayout.Height(66));
                    GUI.Label(new Rect(header.x, header.y, header.width, 23), "北酱工作台", new GUIStyle(headingStyle) { fixedHeight = 0, alignment = TextAnchor.MiddleLeft });
                    HeaderLink(new Rect(header.x, header.y+26,66,20), "Bilibili", "访问北酱的 B 站主页", "https://space.bilibili.com/8427847", new Color(.98f,.48f,.68f));
                    HeaderLink(new Rect(header.x+70, header.y+26,66,20), "GitHub", "查看插件发布页面", "https://beijiangx.github.io/BeiJiangWorkbench/", new Color(.53f,.65f,.94f));
                    HeaderLink(new Rect(header.x+140, header.y+26,66,20), "BOOTH", "访问北酱的 BOOTH 商店", "https://akbj.booth.pm", new Color(.98f,.48f,.48f));
                    GUI.Label(new Rect(header.x, header.y+45,header.width,13), "Avatar Workbench   /   " + (UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(BeiJiangWorkbench).Assembly)?.version ?? "开发版"), new GUIStyle(EditorStyles.miniBoldLabel)
                        { fixedHeight = 0, alignment = TextAnchor.UpperLeft, padding = new RectOffset(0,0,0,0), normal = { textColor = Accent } });
                    if (GUI.Button(new Rect(header.x+210,header.y+26,100,20), checkingUpdate ? "检查中…" : HasUpdate ? "更新 " + latestVersion : "检查更新", EditorStyles.miniButton)) CheckUpdate(true);
                    GUILayout.FlexibleSpace();

                }
                Stripe(skin ? new Color(.32f,.48f,.72f) : new Color(.33f,.46f,.72f), 2);
                GUILayout.Space(4);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("全局 Avatar", GUILayout.Width(82));
                    DrawAvatarPicker();
                    using (new EditorGUI.DisabledScope(Selection.activeGameObject == null))
                    {
                        if (GUILayout.Button("从层级获取", GUILayout.Width(90))) SetFromHierarchy();
                    }
                    using (new EditorGUI.DisabledScope(sharedAvatar == null))
                    {
                        if (GUILayout.Button("定位", GUILayout.Width(46))) EditorGUIUtility.PingObject(sharedAvatar);
                        if (GUILayout.Button("清空", GUILayout.Width(46))) sharedAvatar = null;
                    }
                }
                if (module != null && module.SupportsAvatarTarget)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label("当前工具：" + (module.CurrentAvatarTarget != null ? module.CurrentAvatarTarget.name : "未指定"),
                            EditorStyles.miniLabel);
                        GUILayout.FlexibleSpace();
                        using (new EditorGUI.DisabledScope(sharedAvatar == null))
                            if (GUILayout.Button("应用全局目标到本工具", EditorStyles.miniButton))
                            {
                                module.SetAvatarTarget(sharedAvatar);
                                Repaint();
                                GUIUtility.ExitGUI();
                            }
                        using (new EditorGUI.DisabledScope(module.CurrentAvatarTarget == null))
                            if (GUILayout.Button("将本工具目标设为全局", EditorStyles.miniButton))
                                sharedAvatar = module.CurrentAvatarTarget;
                    }
                }
                else
                {
                    GUILayout.Label("全局目标不会改变层级选择。资源管理、批量重命名、MA 仍使用各自原有选择规则。",
                        EditorStyles.wordWrappedMiniLabel);
                }
            }
        }

        private void DrawAvatarPicker()
        {
            if (sceneAvatars == null || Event.current.type == EventType.Layout)
            {
                if (sceneAvatars == null)
                {
                    var found = new List<GameObject>();
                    for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
                    {
                        var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                        if (!scene.isLoaded || !scene.IsValid() || EditorSceneManagerPreview(scene)) continue;
                        foreach (var root in scene.GetRootGameObjects())
                            foreach (var component in root.GetComponentsInChildren<MonoBehaviour>(false))
                                if (component && component.GetType().FullName == "VRC.SDK3.Avatars.Components.VRCAvatarDescriptor" && component.gameObject.activeInHierarchy)
                                    found.Add(component.gameObject);
                    }
                    sceneAvatars = found.Distinct().OrderBy(x => x.name, StringComparer.OrdinalIgnoreCase).ToArray();
                }
            }
            var avatars = sceneAvatars.Where(x => x && x.activeInHierarchy).ToArray();
            if (sharedAvatar && !sharedAvatar.activeInHierarchy) sharedAvatar = null;
            int index = Array.IndexOf(avatars, sharedAvatar) + 1;
            var labels = new List<string> { "请选择 Avatar（" + avatars.Length + " 个）" };
            labels.AddRange(avatars.Select(x => x.name + (avatars.Count(a => a.name == x.name) > 1 ? " · " + x.scene.name + "/" + x.GetInstanceID() : "")));
            int next = EditorGUILayout.Popup(index, labels.ToArray());
            if (next != index) sharedAvatar = next == 0 ? null : avatars[next - 1];
            if (GUILayout.Button("↻", GUILayout.Width(25))) { sceneAvatars = null; Repaint(); }
        }
        private static bool EditorSceneManagerPreview(UnityEngine.SceneManagement.Scene scene)
            => UnityEditor.SceneManagement.EditorSceneManager.IsPreviewScene(scene);

        private void SetFromHierarchy()
        {
            GameObject selected = Selection.activeGameObject;
            if (selected == null) return;
            for (Transform t = selected.transform; t != null; t = t.parent)
            {
                // No hard dependency on VRC SDK in the core assembly.
                foreach (Component component in t.GetComponents<Component>())
                {
                    if (component == null) continue;
                    if (component.GetType().FullName == "VRC.SDK3.Avatars.Components.VRCAvatarDescriptor")
                    {
                        sharedAvatar = t.gameObject;
                        return;
                    }
                }
            }
            if (EditorUtility.DisplayDialog("未检测到 Avatar Descriptor",
                "没有找到 VRChat Avatar 根节点。是否将当前选中对象设为全局目标？", "使用选中对象", "取消"))
                sharedAvatar = selected;
        }

        [NonSerialized] private Dictionary<string, Texture2D> icons;
        private static void ToolColors(string id, out Color left, out Color right)
        {
            switch (id)
                {
                    case "physbone": left = new Color(.18f,.68f,.98f); right = new Color(.48f,.39f,.94f); break;
                    case "materials": left = new Color(.69f,.43f,.98f); right = new Color(.99f,.48f,.72f); break;
                    case "ma.switch": left = new Color(.10f,.76f,.71f); right = new Color(.20f,.53f,.99f); break;
                    case "suffix": left = new Color(.95f,.48f,.63f); right = new Color(.60f,.44f,.94f); break;
                    case "rename": left = new Color(.96f,.60f,.24f); right = new Color(.98f,.43f,.52f); break;
                    case "studio": left = new Color(.40f,.63f,.99f); right = new Color(.90f,.48f,.87f); break;
                    case "lock": left = new Color(.52f,.32f,.88f); right = new Color(.25f,.65f,.86f); break;
                    case "autosave": left = new Color(.23f,.78f,.87f); right = new Color(.38f,.43f,.95f); break;
                    case "assets": left = new Color(.97f,.75f,.24f); right = new Color(.96f,.49f,.27f); break;
                    default: left = new Color(.34f,.62f,.99f); right = new Color(.59f,.42f,.91f); break;
                }
        }

        private static float[][] IconLines(string id)
        {
            switch (id)
            {
                case "physbone": return new float[][] { new float[] { 5, 19, 19, 5 }, new float[] { 3, 17, 5, 15, 9, 19, 7, 21, 3, 21, 3, 17 }, new float[] { 15, 5, 17, 3, 21, 3, 21, 7, 19, 9, 15, 5 } };
                case "suffix": return new float[][] { new float[] { 4, 5, 4, 19 }, new float[] { 4, 12, 10, 12 }, new float[] { 10, 5, 10, 19 }, new float[] { 14, 12, 21, 12 }, new float[] { 17.5f, 8.5f, 17.5f, 15.5f } };
                case "rename": return new float[][] { new float[] { 3, 5, 13, 5 }, new float[] { 8, 5, 8, 19 }, new float[] { 4, 19, 12, 19 }, new float[] { 14, 15, 20, 9, 22, 11, 16, 17, 13, 18, 14, 15 } };
                case "materials": return new float[][] { new float[] { 4, 5, 20, 5 }, new float[] { 4, 12, 20, 12 }, new float[] { 4, 19, 20, 19 }, new float[] { 8, 3, 8, 7 }, new float[] { 16, 10, 16, 14 }, new float[] { 10, 17, 10, 21 } };
                case "ma.switch": return new float[][] { new float[] { 7, 7, 17, 7, 20, 8, 21, 10, 21, 14, 20, 16, 17, 17, 7, 17, 4, 16, 3, 14, 3, 10, 4, 8, 7, 7 }, new float[] { 15, 10, 17, 9, 19, 10, 19, 14, 17, 15, 15, 14, 15, 10 } };
                case "studio": return new float[][] { new float[] { 3, 7, 7, 7, 9, 4, 15, 4, 17, 7, 21, 7, 21, 20, 3, 20, 3, 7 }, new float[] { 12, 9, 15, 10, 16, 13, 15, 16, 12, 17, 9, 16, 8, 13, 9, 10, 12, 9 } };
                case "ma.expression.menu": return new float[][] { new float[] { 12, 3, 17, 4, 20, 7, 21, 12, 20, 17, 17, 20, 12, 21, 7, 20, 4, 17, 3, 12, 4, 7, 7, 4, 12, 3 }, new float[] { 8, 9, 8, 10 }, new float[] { 16, 9, 16, 10 }, new float[] { 7, 14, 9, 16, 12, 17, 15, 16, 17, 14 } };
                case "assets": return new float[][] { new float[] { 3, 6, 10, 6, 12, 9, 21, 9, 21, 20, 3, 20, 3, 6 }, new float[] { 3, 12, 21, 12 } };
                case "autosave": return new float[][] { new float[] { 4, 3, 17, 3, 21, 7, 21, 21, 3, 21, 3, 3, 4, 3 }, new float[] { 7, 3, 7, 9, 16, 9, 16, 3 }, new float[] { 7, 21, 7, 14, 17, 14, 17, 21 } };
                case "lock": return new float[][] { new float[] { 5, 10, 19, 10, 19, 21, 5, 21, 5, 10 }, new float[] { 8, 10, 8, 6, 10, 3, 14, 3, 16, 6, 16, 10 }, new float[] { 12, 14, 12, 17 } };
                default: return new float[][] { new float[] { 12,3,21,12,12,21,3,12,12,3 } };
            }
        }

        private Texture2D MakeLineIcon(string id)
        {
            const int size = 96;
            ToolColors(id, out Color left, out Color right);
            var lines = IconLines(id);
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2((x + .5f) * 24f / size, 24f - (y + .5f) * 24f / size);
                float distance = 100f;
                foreach (var line in lines)
                    for (int i = 0; i + 3 < line.Length; i += 2)
                    {
                        var a = new Vector2(line[i], line[i+1]);
                        var b = new Vector2(line[i+2], line[i+3]);
                        var d = b - a;
                        float t = Mathf.Clamp01(Vector2.Dot(p-a,d) / Mathf.Max(.001f,d.sqrMagnitude));
                        distance = Mathf.Min(distance, Vector2.Distance(p,a+t*d));
                    }
                Color tint = Color.Lerp(left,right,x/(float)(size-1));
                tint = Color.Lerp(tint, skin ? Color.white : new Color(.12f,.17f,.29f), skin ? .30f : .34f);
                tint.a = Mathf.Clamp01((1.15f-distance)*4f);
                pixels[y*size+x] = tint;
            }
            var tex = new Texture2D(size,size,TextureFormat.RGBA32,false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels(pixels);
            tex.Apply(false,true);
            if (ownedImages == null) ownedImages = new List<Texture2D>();
            ownedImages.Add(tex);
            return tex;
        }

        private void ToolIcon(string id, float size, float height)
        {
            if (icons == null) icons = new Dictionary<string, Texture2D>();
            if (!icons.TryGetValue(id, out var icon))
            {
                icon = MakeLineIcon(id);
                icons[id] = icon;
            }
            if (icon == null) return;
            Rect r = GUILayoutUtility.GetRect(size, height, GUILayout.Width(size), GUILayout.Height(height));
            r.y += (height - size) * 0.5f;
            r.height = size;
            GUI.DrawTexture(r, icon, ScaleMode.ScaleToFit, true);
            if (!editing && Event.current.type == EventType.MouseDown && Event.current.button == 0 && r.Contains(Event.current.mousePosition))
                SwitchTo(id);
        }

        private void DrawQuickActions()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                GUILayout.Label("快捷功能", new GUIStyle(sectionStyle) { normal = { textColor = Accent } });
                shortcutHint = null;
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.FlexibleSpace();
                    DrawHeadShortcut();
                    GUILayout.Space(4);
                    if (SquareShortcut("生成\n开关", "为选中部件创建 MA 独立开关，并加入图标拍摄",
                        SingleToggleAction != null && Selection.gameObjects.Length>0 &&
                        !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling))
                    {
                        var info = BeiJiangToolRegistry.Tools.First(t=>t.Info.Id=="studio");
                        var studio = (global::BJIconStudioModule)GetModule(info);
                        string message = SingleToggleAction(studio);
                        ShowNotification(new GUIContent(message));
                        if (studio.HasQueuedSwitches)
                        {
                            scrollByTool["studio"]=Vector2.zero;
                            SwitchTo("studio");
                        }
                        Repaint();
                        GUIUtility.ExitGUI();
                    }
                    GUILayout.Space(4);
                    var eyeTarget = Selection.activeGameObject;
                    bool canAttach = EyeSwitchAction != null && eyeTarget && Selection.gameObjects.Length == 1 &&
                        !EditorUtility.IsPersistent(eyeTarget) && eyeTarget.scene.IsValid() &&
                        !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling;
                    if (SquareShortcut("眼睛\n材质", "眼睛材质切换器 · 挂载到层级中选中的单个物体", canAttach))
                    {
                        ShowNotification(new GUIContent(EyeSwitchAction()));
                        Repaint();
                        GUIUtility.ExitGUI();
                    }
                    GUILayout.Space(4);
                    if (SquareShortcut(editing ? "完成\n排序" : "工具\n排序", editing ? "完成排序" : "拖动工具调整顺序和分类", active: editing))
                    {
                        editing = !editing;
                        sidebarScroll = Vector2.zero;
                        GUI.FocusControl(null);
                        GUIUtility.ExitGUI();
                    }
                    GUILayout.FlexibleSpace();
                }
            var hintStyle = new GUIStyle(EditorStyles.wordWrappedMiniLabel) { alignment = TextAnchor.MiddleCenter };
                GUILayout.Label(shortcutHint ?? "鼠标悬停查看功能说明", hintStyle, GUILayout.Height(32));
            }
            GUILayout.Space(5);
        }

        private void DrawSidebar(BeiJiangToolInfo active)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(editing ? 268 : 225), GUILayout.ExpandHeight(true)))
            {
                DrawQuickActions();
                if (NavButton("工作台首页", active == null)) SwitchTo(Home);
                if (editing)
                {
                    if (GUILayout.Button("恢复默认顺序及置顶") &&
                        EditorUtility.DisplayDialog("恢复默认布局", "清空置顶并恢复工具默认顺序？", "恢复", "取消"))
                    {
                        order = BeiJiangToolRegistry.Tools.Select(t => t.Info.Id).ToList();
                        pinned.Clear();
                        otherTools = new HashSet<string>(new[] { "suffix", "rename", "lock" });
                        SaveLayout();
                    }
                }
                else search = EditorGUILayout.TextField(search ?? "", EditorStyles.toolbarSearchField);
                using (var sc = new EditorGUILayout.ScrollViewScope(sidebarScroll))
                {
                    sidebarScroll = sc.scrollPosition;
                    foreach (int group in new[] { 0, 1, 2 })
                    {
                        var items = Filtered().Where(t => ToolGroup(t.Info.Id) == group).ToList();
                        if (items.Count == 0 && !editing && group != 2) continue;
                        GUILayout.Space(5);
                        if (group == 2)
                        {
                            bool expanded = EditorGUILayout.Foldout(ShowOther, "其他工具", true, EditorStyles.foldoutHeader);
                            if (expanded != ShowOther && !editing && string.IsNullOrWhiteSpace(search))
                            {
                                EditorPrefs.SetBool(Pref + "OtherExpanded", expanded);
                                Repaint();
                                GUIUtility.ExitGUI();
                            }
                            if (!ShowOther) continue;
                        }
                        else
                            GUILayout.Label(group == 0 ? "已置顶" : "工具列表", new GUIStyle(sectionStyle)
                                { normal = { textColor = group == 0 ? Gold : Accent } });
                        if (editing) DragTarget(GUILayoutUtility.GetLastRect(), group);
                        for (int i = 0; i < items.Count; i++)
                        {
                            string id = items[i].Info.Id;
                            GUILayout.Space(3);
                            using (var row = new EditorGUILayout.HorizontalScope(GUILayout.Height(34)))
                            {
                                DrawGradient(row.rect, id, id == activeId);
                                GUILayout.Space(5);
                                ToolIcon(id, 21, 32);
                                if (editing)
                                {
                                    GUILayout.Label("≡  " + items[i].Info.Title, navStyle, GUILayout.Height(32), GUILayout.ExpandWidth(true));
                                }
                                else if (NavButton(items[i].Info.Title, id == activeId, true)) SwitchTo(id);
                                DrawPin(id);
                            }
                            if (editing) DragTarget(GUILayoutUtility.GetLastRect(), group, id);
                        }
                        if (editing && items.Count == 0)
                        {
                            GUILayout.Label("拖到这里", EditorStyles.centeredGreyMiniLabel, GUILayout.Height(28));
                            DragTarget(GUILayoutUtility.GetLastRect(), group);
                        }
                    }
                    if (!Filtered().Any()) GUILayout.Label("无匹配工具", EditorStyles.miniLabel);
                }
            }
        }

        private void DrawPin(string id)
        {
            bool on = pinned.Contains(id);
            var style = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleCenter, fontSize = 17 };
            style.normal.textColor = on ? Gold : sectionStyle.normal.textColor;
            style.hover.textColor = Gold;
            if (GUILayout.Button(new GUIContent(on ? "★" : "☆", on ? "取消置顶" : "置顶"), style,
                GUILayout.Width(24), GUILayout.Height(30))) Pin(id);
        }

        [NonSerialized] private Dictionary<string, Texture2D> rowGradients;

        private void DrawGradient(Rect rect, string id, bool selected)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (rowGradients == null) rowGradients = new Dictionary<string, Texture2D>();
            if (!rowGradients.TryGetValue(id, out var texture) || texture == null)
            {
                Color left, right;
                ToolColors(id, out left, out right);
                texture = new Texture2D(128, 1, TextureFormat.RGBA32, false)
                {
                    hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                for (int x = 0; x < 128; x++)
                {
                    float t = x / 127f;
                    Color c = Color.Lerp(left, right, Mathf.SmoothStep(0, 1, t));
                    c.a = Mathf.Lerp(1f, .46f, t);
                    texture.SetPixel(x, 0, c);
                }
                texture.Apply(false, true);
                rowGradients[id] = texture;
            }
            bool hover = rect.Contains(Event.current.mousePosition);
            float alpha = selected ? (hover ? .48f : .40f) : hover ? .29f : .16f;
            if (!skin) alpha *= .82f;
            GUI.DrawTexture(rect, texture, ScaleMode.StretchToFill, true, 1f,
                new Color(1, 1, 1, alpha), 0f, 7f);
            if (selected)
                GUI.DrawTexture(new Rect(rect.x+1, rect.y+6, 3, rect.height-12),
                    Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 1f, Accent, 0f, 1.5f);
        }

        private bool NavButton(string label, bool selected, bool customRow = false)
        {
            Rect rect = GUILayoutUtility.GetRect(40f, 400f, 32f, 32f, GUILayout.ExpandWidth(true));
            bool hover = rect.Contains(Event.current.mousePosition);
            if (!customRow && (selected || hover))
            {
                EditorGUI.DrawRect(rect, selected ? new Color(.31f,.54f,.88f,.26f) : new Color(.5f,.6f,.8f,.13f));
                if (selected) EditorGUI.DrawRect(new Rect(rect.x,rect.y,3,rect.height), Accent);
            }
            var style = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(customRow ? 3 : 9,1,0,0), fontStyle = selected ? FontStyle.Bold : FontStyle.Normal };
            if (selected) style.normal.textColor = skin ? Color.white : new Color(.09f,.14f,.24f);
            return GUI.Button(rect, label, style);
        }

        private void DrawHome()
        {
            using (var area = new EditorGUILayout.ScrollViewScope(pageScroll))
            {
                pageScroll = area.scrollPosition;
                GUILayout.Space(6);
                GUILayout.Label(editing ? "拖动左侧工具调整顺序或分类，星标可切换置顶。" : "点击星标置顶常用工具", sectionStyle);
                foreach (var tool in Filtered().Where(t => ToolGroup(t.Info.Id) != 2 || ShowOther))
                {
                    string id = tool.Info.Id;
                    using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox, GUILayout.Height(58)))
                    {
                        Rect line = GUILayoutUtility.GetRect(4,47,GUILayout.Width(4));
                        EditorGUI.DrawRect(line, pinned.Contains(id) ? Gold :
                            tool.Info.Category == "材质与功能" ? new Color(.58f,.53f,.88f) : Accent);
                        GUILayout.Space(5);
                        ToolIcon(id, 32, 47);
                        using (new EditorGUILayout.VerticalScope())
                        {
                            GUILayout.Space(2);
                            using (new EditorGUILayout.HorizontalScope())
                            {
                                GUILayout.Label(tool.Info.Title, cardTitle);
                                GUILayout.FlexibleSpace();
                                GUILayout.Label(tool.Info.Category, EditorStyles.miniLabel);
                            }
                            GUILayout.Label(tool.Info.Description, cardBody);
                        }
                        DrawPin(id);
                        if (GUILayout.Button("打开", GUILayout.Width(54), GUILayout.Height(30))) SwitchTo(id);
                    }
                    GUILayout.Space(3);
                }
                if (!Filtered().Any()) EditorGUILayout.HelpBox("没有匹配的模块。", MessageType.Info);
                var all = BeiJiangToolRegistry.Tools;
                if (!all.Any(t => t.Info.Id == "physbone"))
                    EditorGUILayout.HelpBox("PhysBone 模块未加载，请检查 VRChat SDK Avatars。", MessageType.Info);
                if (!all.Any(t => t.Info.Id == "ma.switch"))
                    EditorGUILayout.HelpBox("MA 模块未加载，请检查 Modular Avatar、NDMF 和 VRChat SDK。", MessageType.Info);
            }
        }

        private void DrawTool(BeiJiangToolInfo info, BeiJiangToolModule module)
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                ToolIcon(info.Info.Id, 16, 18);
                GUILayout.Label(info.Info.Title, EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(info.Info.MenuPath)))
                    if (GUILayout.Button("独立窗口", EditorStyles.toolbarButton, GUILayout.Width(84)))
                        EditorApplication.ExecuteMenuItem(info.Info.MenuPath);
            }
            if (!string.IsNullOrEmpty(launchError))
            {
                EditorGUILayout.HelpBox("模块初始化失败：" + launchError, MessageType.Error);
                if (GUILayout.Button("重试"))
                {
                    launchError = null;
                    GUIUtility.ExitGUI();
                }
                return;
            }
            if (module == null) return;
            if (!scrollByTool.TryGetValue(info.Info.Id, out Vector2 scroll)) scroll = Vector2.zero;
            try
            {
                BeiJiangToolGUI.Draw(module, ref scroll);
            }
            finally { scrollByTool[info.Info.Id] = scroll; }
        }

        private void DrawStatus(int count)
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label("已加载 " + count + " 个工具模块", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                GUILayout.Label(Selection.gameObjects.Length + " 个层级对象已选中", EditorStyles.miniLabel);
            }
        }
    }
}
#endif
