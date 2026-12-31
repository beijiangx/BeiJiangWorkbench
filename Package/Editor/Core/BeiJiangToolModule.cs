#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BeiJiangTools.Workbench
{
    internal static class BJOutputPaths
    {
        internal const string Root = "Assets/BeiJiangTools";
        internal const string Icons = Root + "/Icons";
        internal const string Expressions = Root + "/Expressions";
        internal const string SceneBackups = Root + "/SceneBackups";
        internal const string Locks = Root + "/Locks";

        internal static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int split = path.LastIndexOf('/');
            if (split < 1) throw new System.IO.IOException("无法访问目录 " + path);
            string parent = path.Substring(0, split);
            EnsureFolder(parent);
            if (string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, path.Substring(split + 1))) ||
                !AssetDatabase.IsValidFolder(path))
                throw new System.IO.IOException("无法创建目录 " + path);
        }
    }

    // New tools only need a public serializable module and this metadata attribute.
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
    public sealed class BeiJiangToolAttribute : Attribute
    {
        public readonly string Id, Title, Category, Description, MenuPath;
        public readonly int Order;
        public BeiJiangToolAttribute(string id, string title, string category, int order, string description, string menuPath)
        {
            Id = id; Title = title; Category = category; Order = order;
            Description = description; MenuPath = menuPath;
        }
    }

    [Serializable]
    public abstract class BeiJiangToolModule
    {
        // A module is not an EditorWindow. Only its real host owns GUI and repaint.
        [NonSerialized] private EditorWindow host;
        [NonSerialized] private bool connected;
        protected bool IsAttached => connected && host != null;
        public virtual bool OwnsScroll => false;
        public virtual bool SupportsAvatarTarget => false;
        public virtual GameObject CurrentAvatarTarget => null;
        public virtual void SetAvatarTarget(GameObject value) { }

        protected virtual void OnEnable() { }
        protected virtual void OnDisable() { }
        protected virtual void OnSelectionChange() { }
        protected virtual void OnProjectChange() { }
        public abstract void DrawGUI();

        internal void Attach(EditorWindow owner)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            if (connected && host == owner) return;
            if (connected) Detach();
            host = owner;
            connected = true;
            Selection.selectionChanged += OnSelectionChange;
            EditorApplication.projectChanged += OnProjectChange;
            try { OnEnable(); }
            catch { Detach(); throw; }
        }

        internal void Detach()
        {
            Selection.selectionChanged -= OnSelectionChange;
            EditorApplication.projectChanged -= OnProjectChange;
            if (!connected) { host = null; return; }
            connected = false;
            try { OnDisable(); }
            catch (Exception ex) { Debug.LogException(ex); }
            finally { host = null; }
        }

        protected void Repaint()
        {
            if (host != null) host.Repaint();
        }
    }

    // Shared shell for the previous menu entries. Each standalone window has
    // independent module state and never opens an invisible child EditorWindow.
    public abstract class BeiJiangToolWindow : EditorWindow
    {
        [SerializeReference] private BeiJiangToolModule module;
        [SerializeField] private Vector2 scroll;
        protected abstract BeiJiangToolModule CreateModule();
        protected virtual Vector2 MinimumWindowSize => new Vector2(420, 360);

        protected virtual void OnEnable()
        {
            minSize = MinimumWindowSize;
            EnsureModule();
        }

        protected virtual void OnDisable()
        {
            module?.Detach();
        }

        private void EnsureModule()
        {
            if (module == null) module = CreateModule();
            module.Attach(this);
        }

        protected virtual void OnGUI()
        {
            EnsureModule();
            BeiJiangToolGUI.Draw(module, ref scroll);
        }
    }

    internal static class BeiJiangToolGUI
    {
        // Legacy IMGUI tools may alter GUI globals; isolate them so they cannot
        // affect workbench navigation, header controls, or other tools.
        internal static void Draw(BeiJiangToolModule module, ref Vector2 scroll)
        {
            bool enabled = GUI.enabled;
            Color color = GUI.color, background = GUI.backgroundColor, content = GUI.contentColor;
            int indent = EditorGUI.indentLevel;
            float label = EditorGUIUtility.labelWidth, field = EditorGUIUtility.fieldWidth;
            bool wide = EditorGUIUtility.wideMode;
            bool mixed = EditorGUI.showMixedValue;
            try
            {
                if (module.OwnsScroll) module.DrawGUI();
                else
                {
                    using (var area = new EditorGUILayout.ScrollViewScope(scroll))
                    {
                        scroll = area.scrollPosition;
                        module.DrawGUI();
                    }
                }
            }
            finally
            {
                GUI.enabled = enabled;
                GUI.color = color; GUI.backgroundColor = background; GUI.contentColor = content;
                EditorGUI.indentLevel = indent;
                EditorGUIUtility.labelWidth = label; EditorGUIUtility.fieldWidth = field;
                EditorGUIUtility.wideMode = wide;
                EditorGUI.showMixedValue = mixed;
            }
        }
    }

    internal sealed class BeiJiangToolInfo
    {
        internal readonly Type Type;
        internal readonly BeiJiangToolAttribute Info;
        internal BeiJiangToolInfo(Type type, BeiJiangToolAttribute info) { Type = type; Info = info; }
    }

    internal static class BeiJiangToolRegistry
    {
        private static List<BeiJiangToolInfo> cache;
        internal static IReadOnlyList<BeiJiangToolInfo> Tools
        {
            get
            {
                if (cache == null)
                {
                    cache = new List<BeiJiangToolInfo>();
                    var ids = new HashSet<string>(StringComparer.Ordinal);
                    foreach (Type type in TypeCache.GetTypesDerivedFrom<BeiJiangToolModule>().OrderBy(t => t.FullName, StringComparer.Ordinal))
                    {
                        if (type.IsAbstract || type.ContainsGenericParameters || type.GetConstructor(Type.EmptyTypes) == null)
                            continue;
                        var attribute = (BeiJiangToolAttribute)Attribute.GetCustomAttribute(type, typeof(BeiJiangToolAttribute));
                        if (attribute == null || string.IsNullOrWhiteSpace(attribute.Id)) continue;
                        if (!ids.Add(attribute.Id))
                        {
                            Debug.LogWarning("[北酱工作台] 重复模块 ID，已忽略：" + attribute.Id + " / " + type.FullName);
                            continue;
                        }
                        cache.Add(new BeiJiangToolInfo(type, attribute));
                    }
                    cache = cache.OrderBy(t => t.Info.Order).ThenBy(t => t.Info.Title, StringComparer.Ordinal).ToList();
                }
                return cache;
            }
        }
    }
}
#endif
