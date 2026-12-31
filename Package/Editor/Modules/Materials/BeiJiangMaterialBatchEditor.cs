#if UNITY_EDITOR
using BeiJiangTools.Workbench;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BeiJiangTools
{
    // Unity 2022.3 / Built-in RP. Does not require either shader package at compile time.
    [System.Serializable]
    [BeiJiangTool("materials", "材质批量编辑器", "材质与功能", 20, "lilToon / Poiyomi 属性同步、差异筛选", "北酱工具/材质批量编辑器")]
    public sealed class BeiJiangMaterialBatchModule : BeiJiangToolModule
    {
        public override bool OwnsScroll => true;

        public override bool SupportsAvatarTarget => true;
        public override GameObject CurrentAvatarTarget => avatar;
        public override void SetAvatarTarget(GameObject value)
        {
            if (avatar == value) return;
            avatar = value;
            if (avatar != null) CollectAvatar(); else materials.Clear();
            Repaint();
        }

        private enum Family { Other, LilToon, Poiyomi }
        private enum ValueKind { Number, Color, Texture, Vector }
        private enum Mode { Reference, Manual }

        private sealed class Rule
        {
            public string Label;
            public ValueKind Kind;
            public string[] Lil, Poi;
            public Rule(string label, ValueKind kind, string[] lil, string[] poi)
            { Label = label; Kind = kind; Lil = lil; Poi = poi; }
        }
        private static readonly Rule[] Rules =
        {
            new Rule("最低光照", ValueKind.Number,
                new[]{"_LightMinLimit"}, new[]{"_LightingMinLightBrightness", "_LightingMinBrightness"}),
            new Rule("最高光照", ValueKind.Number,
                new[]{"_LightMaxLimit"}, new[]{"_LightingCap", "_LightingMaxLightBrightness", "_LightingMaxBrightness"}),
            new Rule("单色化光照", ValueKind.Number,
                new[]{"_MonochromeLighting"}, new[]{"_LightingMonochromatic", "_LightingGrayscale", "_LightingGrayscaleLighting"}),
            new Rule("第一层阴影颜色", ValueKind.Color,
                new[]{"_ShadowColor"}, new[]{"_LightingShadowColor", "_ShadowColor"}),
            new Rule("第二层阴影颜色", ValueKind.Color,
                new[]{"_Shadow2ndColor"}, new string[0]),
            new Rule("第三层阴影颜色", ValueKind.Color,
                new[]{"_Shadow3rdColor"}, new string[0]),
            new Rule("主贴图", ValueKind.Texture,
                new[]{"_MainTex"}, new[]{"_MainTex"}),
            new Rule("描边颜色", ValueKind.Color,
                new[]{"_OutlineColor"}, new[]{"_LineColor", "_OutlineColor"})
        };
        private const int MainTextureRuleIndex = 6;
        // Each layer has independent enable, HDR color, intensity, map and mask.
        // Poiyomi traditionally uses an unsuffixed slot 0 and a suffix 1 for slot 1.
        // Prefix/suffix alternatives are only used when their declared type matches.
        private static readonly Rule[] EmissionRules =
        {
            new Rule("第一层发光开关", ValueKind.Number,
                new[]{"_UseEmission"}, new[]{"_EnableEmission", "_EnableEmission0", "_Emission0Enabled", "_EmissionEnabled"}),
            new Rule("第一层发光颜色", ValueKind.Color,
                new[]{"_EmissionColor"}, new[]{"_EmissionColor", "_EmissionColor0", "_Emission0Color"}),
            new Rule("第一层发光强度 / 混合", ValueKind.Number,
                new[]{"_EmissionBlend", "_EmissionStrength"}, new[]{"_EmissionStrength", "_EmissionStrength0", "_Emission0Strength"}),
            new Rule("第一层发光贴图", ValueKind.Texture,
                new[]{"_EmissionMap"}, new[]{"_EmissionMap", "_EmissionMap0", "_Emission0Map"}),
            new Rule("第一层发光遮罩", ValueKind.Texture,
                new[]{"_EmissionBlendMask"}, new[]{"_EmissionMask", "_EmissionMask0", "_Emission0Mask"}),
            new Rule("第二层发光开关", ValueKind.Number,
                new[]{"_UseEmission2nd"}, new[]{"_EnableEmission1", "_Emission1Enabled", "_EmissionEnabled1"}),
            new Rule("第二层发光颜色", ValueKind.Color,
                new[]{"_Emission2ndColor"}, new[]{"_EmissionColor1", "_Emission1Color"}),
            new Rule("第二层发光强度 / 混合", ValueKind.Number,
                new[]{"_Emission2ndBlend", "_Emission2ndStrength"}, new[]{"_EmissionStrength1", "_Emission1Strength"}),
            new Rule("第二层发光贴图", ValueKind.Texture,
                new[]{"_Emission2ndMap"}, new[]{"_EmissionMap1", "_Emission1Map"}),
            new Rule("第二层发光遮罩", ValueKind.Texture,
                new[]{"_Emission2ndBlendMask"}, new[]{"_EmissionMask1", "_Emission1Mask"})
        };

        private sealed class Value
        {
            public ValueKind Kind;
            public float Number;
            public Color Color;
            public Vector4 Vector;
            public Texture Texture;
            public Vector2 Scale, Offset;
        }
        private sealed class Entry
        {
            public Material Mat;
            public bool Selected = true;
        }
        private sealed class EmissionField
        {
            public string Name, Description;
            public ValueKind Kind;
            public bool Enabled;
            public Value ManualValue;
            public int MappingIndex = -1;
        }
        private sealed class Change
        {
            public Material Mat;
            public string Property, Label;
            public Value Value;
            public bool CopyST;
        }
        private sealed class Plan
        {
            public List<Change> Changes = new List<Change>();
            public List<string> Skips = new List<string>();
            public int Supported;
        }

        [SerializeField] private GameObject avatar;
        [SerializeField] private Material reference;
        [SerializeField] private Material extraMaterial;
        [SerializeField] private Mode mode;
        [SerializeField] private bool includeParticles;
        [SerializeField] private bool copyMainST;
        [SerializeField] private bool copyEmissionST;
        [SerializeField] private bool emission;
        [SerializeField] private bool crossShaderEmission = true;
        [SerializeField] private bool capToggle;
        [SerializeField] private bool onlyDifferences;
        [SerializeField] private int familyFilter;
        [SerializeField] private string search = "";
        [SerializeField] private bool[] selected = { true, true, true, false, false, false, false, false };
        private readonly List<Entry> materials = new List<Entry>();
        private readonly List<EmissionField> emissionFields = new List<EmissionField>();
        private readonly List<string> report = new List<string>();
        private Value[] manual = new Value[Rules.Length];
        private Vector2 scroll;
        private bool emissionExpanded = true;
        private bool showReport = true;
        private bool manualReady;
        private Shader inspectedShader;
        private string result = "";


        protected override void OnEnable()
        {
            // Migrate the V1.0 selection without implicitly enabling new shadow layers.
            if (selected != null && selected.Length == 6)
                selected = new[] { selected[0], selected[1], selected[2], selected[3], false, false, selected[4], selected[5] };
            else if (selected == null || selected.Length != Rules.Length)
                selected = new[] { true, true, true, false, false, false, false, false };
            if (avatar != null) CollectAvatar();
            LoadReference();
            Undo.undoRedoPerformed += Repaint;
        }
        protected override void OnDisable() { Undo.undoRedoPerformed -= Repaint; }

        private static Family GetFamily(Material m)
        {
            if (m == null || m.shader == null) return Family.Other;
            string name = m.shader.name;
            string original = m.GetTag("OriginalShader", false, "");
            if (name.IndexOf("poiyomi", StringComparison.OrdinalIgnoreCase) >= 0 ||
                original.IndexOf("poiyomi", StringComparison.OrdinalIgnoreCase) >= 0)
                return Family.Poiyomi;
            if (name.IndexOf("liltoon", StringComparison.OrdinalIgnoreCase) >= 0)
                return Family.LilToon;
            return Family.Other;
        }
        private static bool Locked(Material m)
        {
            if (GetFamily(m) != Family.Poiyomi) return false;
            string name = m.shader.name;
            string original = m.GetTag("OriginalShader", false, "");
            return name.StartsWith("Hidden/", StringComparison.OrdinalIgnoreCase) ||
                name.IndexOf("locked", StringComparison.OrdinalIgnoreCase) >= 0 ||
                (!string.IsNullOrEmpty(original) && !string.Equals(original, name, StringComparison.Ordinal));
        }
        private static bool Writable(Material m)
        {
            if (m == null || Locked(m)) return false;
            if (!EditorUtility.IsPersistent(m)) return true;
            return AssetDatabase.IsMainAsset(m) && AssetDatabase.IsOpenForEdit(m);
        }
        private static bool TryKind(Material m, string prop, out ValueKind kind)
        {
            kind = ValueKind.Number;
            if (m == null || m.shader == null || string.IsNullOrEmpty(prop) || !m.HasProperty(prop)) return false;
            int i = m.shader.FindPropertyIndex(prop);
            if (i < 0) return false;
            switch (m.shader.GetPropertyType(i))
            {
                case ShaderPropertyType.Float:
                case ShaderPropertyType.Range:
                case ShaderPropertyType.Int: kind = ValueKind.Number; return true;
                case ShaderPropertyType.Color: kind = ValueKind.Color; return true;
                case ShaderPropertyType.Texture: kind = ValueKind.Texture; return true;
                case ShaderPropertyType.Vector: kind = ValueKind.Vector; return true;
                default: return false;
            }
        }
        private static bool HasKind(Material m, string prop, ValueKind kind)
        {
            ValueKind actual;
            return TryKind(m, prop, out actual) && actual == kind;
        }
        private static string Resolve(Material m, Rule rule)
        {
            var family = GetFamily(m);
            if (family == Family.Other) return null;
            foreach (var prop in family == Family.LilToon ? rule.Lil : rule.Poi)
                if (HasKind(m, prop, rule.Kind)) return prop;
            return null;
        }
        private static Value Read(Material m, string p, ValueKind kind)
        {
            var v = new Value { Kind = kind };
            switch (kind)
            {
                case ValueKind.Number:
                    int i = m.shader.FindPropertyIndex(p);
                    v.Number = m.shader.GetPropertyType(i) == ShaderPropertyType.Int ? m.GetInteger(p) : m.GetFloat(p);
                    break;
                case ValueKind.Color: v.Color = m.GetColor(p); break;
                case ValueKind.Vector: v.Vector = m.GetVector(p); break;
                case ValueKind.Texture:
                    v.Texture = m.GetTexture(p);
                    v.Scale = m.GetTextureScale(p);
                    v.Offset = m.GetTextureOffset(p);
                    break;
            }
            return v;
        }
        private static bool Equal(Material m, string p, Value v, bool st)
        {
            var old = Read(m, p, v.Kind);
            switch (v.Kind)
            {
                case ValueKind.Number: return Mathf.Approximately(old.Number, v.Number);
                case ValueKind.Color: return old.Color.Equals(v.Color);
                case ValueKind.Vector: return old.Vector.Equals(v.Vector);
                case ValueKind.Texture:
                    return old.Texture == v.Texture && (!st || (old.Scale == v.Scale && old.Offset == v.Offset));
                default: return false;
            }
        }
        private static bool CanWriteValue(Material m, string p, Value v, out string why)
        {
            why = "";
            if (!HasKind(m, p, v.Kind)) { why = "没有对应属性或属性类型不一致"; return false; }
            int index = m.shader.FindPropertyIndex(p);
            if (v.Kind == ValueKind.Number)
            {
                if (float.IsNaN(v.Number) || float.IsInfinity(v.Number)) { why = "无效数值"; return false; }
                var type = m.shader.GetPropertyType(index);
                if (type == ShaderPropertyType.Range)
                {
                    Vector2 limits = m.shader.GetPropertyRangeLimits(index);
                    if (v.Number < limits.x - 0.00001f || v.Number > limits.y + 0.00001f)
                    { why = "超出目标 Shader 数值范围"; return false; }
                }
                if (type == ShaderPropertyType.Int && !Mathf.Approximately(v.Number, Mathf.Round(v.Number)))
                { why = "目标属性要求整数"; return false; }
            }
            if (v.Kind == ValueKind.Texture && v.Texture != null)
            {
                var dim = m.shader.GetPropertyTextureDimension(index);
                if (dim != TextureDimension.Any && dim != v.Texture.dimension)
                { why = "纹理维度不一致"; return false; }
            }
            return true;
        }
        private static void Write(Change c)
        {
            var m = c.Mat; string p = c.Property; var v = c.Value;
            switch (v.Kind)
            {
                case ValueKind.Number:
                    if (m.shader.GetPropertyType(m.shader.FindPropertyIndex(p)) == ShaderPropertyType.Int)
                        m.SetInteger(p, Mathf.RoundToInt(v.Number));
                    else m.SetFloat(p, v.Number);
                    // Only update a keyword explicitly declared by this exact property.
                    UpdateDeclaredToggleKeyword(m, p, v.Number);
                    break;
                case ValueKind.Color: m.SetColor(p, v.Color); break;
                case ValueKind.Vector: m.SetVector(p, v.Vector); break;
                case ValueKind.Texture:
                    m.SetTexture(p, v.Texture);
                    if (c.CopyST) { m.SetTextureScale(p, v.Scale); m.SetTextureOffset(p, v.Offset); }
                    break;
            }
        }
        private static void UpdateDeclaredToggleKeyword(Material m, string p, float value)
        {
            int i = m.shader.FindPropertyIndex(p);
            foreach (string attribute in m.shader.GetPropertyAttributes(i))
            {
                // Do not copy the entire keyword set or invoke a third-party ShaderGUI.
                string a = attribute.Trim();
                bool inverse = a == "ToggleOff" || a.StartsWith("ToggleOff(", StringComparison.Ordinal);
                string kw;
                if (a == "Toggle" || a == "ToggleOff")
                    kw = p.ToUpperInvariant() + (inverse ? "_OFF" : "_ON");
                else if ((inverse || a.StartsWith("Toggle(", StringComparison.Ordinal) ||
                    a.StartsWith("ThryToggle(", StringComparison.Ordinal) ||
                    a.StartsWith("MaterialToggle(", StringComparison.Ordinal)) && a.EndsWith(")"))
                    kw = a.Substring(a.IndexOf('(') + 1).TrimEnd(')').Trim();
                else continue;
                if (kw.Length == 0 || kw.Any(ch => !char.IsLetterOrDigit(ch) && ch != '_')) continue;
                var local = m.shader.keywordSpace.FindKeyword(kw);
                if (!local.isValid) continue;
                m.SetKeyword(local, inverse ? Mathf.Approximately(value, 0) : !Mathf.Approximately(value, 0));
            }
        }

        private void Add(Material m)
        {
            if (m == null || materials.Any(e => e.Mat == m)) return;
            materials.Add(new Entry { Mat = m });
        }
        private void CollectAvatar()
        {
            if (avatar == null) return;
            var remembered = materials.Where(e => e.Mat != null).ToDictionary(e => e.Mat, e => e.Selected);
            materials.Clear();
            foreach (Renderer renderer in avatar.GetComponentsInChildren<Renderer>(true))
            {
                if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer) &&
                    !(includeParticles && renderer is ParticleSystemRenderer)) continue;
                foreach (Material m in renderer.sharedMaterials) Add(m);
                if (includeParticles && renderer is ParticleSystemRenderer ps) Add(ps.trailMaterial);
            }
            materials.Sort((a,b) => string.Compare(a.Mat.name, b.Mat.name, StringComparison.OrdinalIgnoreCase));
            foreach (var e in materials) if (remembered.TryGetValue(e.Mat, out bool was)) e.Selected = was;
        }
        private void AddProjectSelection()
        {
            foreach (Material m in Selection.objects.OfType<Material>()) Add(m);
        }
        private static bool IsEmission(string prop)
        {
            return prop.StartsWith("_Emission", StringComparison.OrdinalIgnoreCase) ||
                prop.StartsWith("_UseEmission", StringComparison.OrdinalIgnoreCase) ||
                prop.StartsWith("_EnableEmission", StringComparison.OrdinalIgnoreCase) ||
                prop.StartsWith("_Emissive", StringComparison.OrdinalIgnoreCase);
        }
        private static int FindEmissionMapping(Material source, string property, ValueKind kind)
        {
            Family family = GetFamily(source);
            if (family == Family.Other) return -1;
            for (int i = 0; i < EmissionRules.Length; i++)
            {
                Rule r = EmissionRules[i];
                string[] candidates = family == Family.LilToon ? r.Lil : r.Poi;
                if (r.Kind == kind && candidates.Contains(property) && Resolve(source, r) == property)
                    return i;
            }
            return -1;
        }
        private static bool SourceLayerEnabled(Material source, int mapping)
        {
            int switchIndex = (mapping / 5) * 5;
            string p = Resolve(source, EmissionRules[switchIndex]);
            return p == null || Read(source, p, ValueKind.Number).Number > 0.5f;
        }
        private void LoadReference()
        {
            bool valid = reference != null && GetFamily(reference) != Family.Other && !Locked(reference);
            manualReady = mode == Mode.Manual || valid;
            inspectedShader = reference != null ? reference.shader : null;
            emissionFields.Clear();
            manual = new[] {
                new Value { Kind = ValueKind.Number, Number = 0.05f },
                new Value { Kind = ValueKind.Number, Number = 1f },
                new Value { Kind = ValueKind.Number, Number = 0f },
                new Value { Kind = ValueKind.Color, Color = Color.white },
                new Value { Kind = ValueKind.Color, Color = Color.white },
                new Value { Kind = ValueKind.Color, Color = Color.white },
                new Value { Kind = ValueKind.Texture, Scale = Vector2.one, Offset = Vector2.zero },
                new Value { Kind = ValueKind.Color, Color = Color.black }
            };
            if (!valid) return;
            for (int i = 0; i < Rules.Length; i++)
            {
                string p = Resolve(reference, Rules[i]);
                if (p != null) manual[i] = Read(reference, p, Rules[i].Kind);
            }
            Shader s = reference.shader;
            for (int i = 0; i < s.GetPropertyCount(); i++)
            {
                string p = s.GetPropertyName(i);
                if (!IsEmission(p) || !TryKind(reference, p, out ValueKind kind)) continue;
                // Poiyomi's custom inspector can expose HideInInspector properties.
                // Keep them selectable, but exclude per-renderer and optimizer bookkeeping.
                if ((s.GetPropertyFlags(i) & ShaderPropertyFlags.PerRendererData) != 0 ||
                    p.EndsWith("Animated", StringComparison.OrdinalIgnoreCase) ||
                    p.EndsWith("_ST", StringComparison.OrdinalIgnoreCase) ||
                    p.IndexOf("ThemeIndex", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                int mapping = FindEmissionMapping(reference, p, kind);
                // Enable, color and intensity of already-active source layers are selected.
                // Textures/masks, disabled layers, and advanced effects remain opt-in.
                bool basic = mapping >= 0 && mapping % 5 <= 2 && SourceLayerEnabled(reference, mapping);
                if (mapping < 0 && kind == ValueKind.Color)
                    basic = p == "_EmissionColor2" || p == "_EmissionColor3" ||
                        p == "_Emission2Color" || p == "_Emission3Color";
                if (mapping < 0 && kind == ValueKind.Number)
                    basic = p == "_EmissionStrength2" || p == "_EmissionStrength3" ||
                        p == "_Emission2Strength" || p == "_Emission3Strength";
                emissionFields.Add(new EmissionField { Name = p, Description = s.GetPropertyDescription(i),
                    Kind = kind, Enabled = basic, ManualValue = Read(reference, p, kind), MappingIndex = mapping });
            }
            // Show the mapped primary settings before shader-specific settings.
            emissionFields.Sort((a,b) =>
            {
                int ai = a.MappingIndex < 0 ? int.MaxValue : a.MappingIndex;
                int bi = b.MappingIndex < 0 ? int.MaxValue : b.MappingIndex;
                return ai == bi ? string.CompareOrdinal(a.Name, b.Name) : ai.CompareTo(bi);
            });
        }
        private static string CapProperty(Material m)
        {
            if (GetFamily(m) != Family.Poiyomi) return null;
            return new[] { "_LightingCapEnabled", "_LightingLimitBrightness" }
                .FirstOrDefault(p => HasKind(m, p, ValueKind.Number));
        }
        private void AddChange(Plan plan, Material m, string p, string label, Value value, bool st)
        {
            if (value == null || string.IsNullOrEmpty(p))
            { plan.Skips.Add(label + "：无对应属性"); return; }
            if (!CanWriteValue(m, p, value, out string why))
            { plan.Skips.Add(label + "：" + why); return; }
            plan.Supported++;
            if (!Equal(m, p, value, st))
                plan.Changes.Add(new Change { Mat = m, Property = p, Label = label, Value = value, CopyST = st });
        }
        private Plan BuildPlan(Material target)
        {
            var plan = new Plan();
            if (!manualReady || target == null || (mode == Mode.Reference && reference == null)) return plan;
            if (mode == Mode.Reference && target == reference) return plan;
            if (GetFamily(target) == Family.Other) { plan.Skips.Add("非 lilToon / Poiyomi"); return plan; }
            if (Locked(target)) { plan.Skips.Add("Poiyomi 已锁定，请先解锁"); return plan; }
            if (!Writable(target)) { plan.Skips.Add("只读或内嵌材质，请先提取为 .mat"); return plan; }
            for (int i = 0; i < Rules.Length; i++)
            {
                if (!selected[i]) continue;
                Rule r = Rules[i];
                string sourceProp = Resolve(reference, r);
                Value v = mode == Mode.Manual ? manual[i] :
                    sourceProp != null ? Read(reference, sourceProp, r.Kind) : null;
                AddChange(plan, target, Resolve(target, r), r.Label, v, i == MainTextureRuleIndex && copyMainST);
                if (i == 1 && capToggle && v != null && GetFamily(target) == Family.Poiyomi)
                {
                    string cp = CapProperty(target);
                    if (cp != null) AddChange(plan, target, cp, "启用最高光照限制", new Value { Kind = ValueKind.Number, Number = 1 }, false);
                    else plan.Skips.Add("最高光照开关：当前版本无已知对应属性");
                }
            }
            if (emission)
            {
                if (emissionFields.Count == 0) plan.Skips.Add("发光：请选择含发光属性的模板");
                foreach (var f in emissionFields.Where(f => f.Enabled))
                {
                    bool sameFamily = GetFamily(reference) == GetFamily(target);
                    string targetProp = null;
                    if (sameFamily && HasKind(target, f.Name, f.Kind))
                        targetProp = f.Name;
                    else if ((sameFamily || crossShaderEmission) && f.MappingIndex >= 0)
                        targetProp = Resolve(target, EmissionRules[f.MappingIndex]);
                    if (targetProp == null)
                    {
                        plan.Skips.Add(f.Name + (sameFamily ? "：目标没有同名或可映射属性" :
                            crossShaderEmission ? "：目标没有安全的跨 Shader 对应属性" : "：跨 Shader 发光同步已关闭"));
                        continue;
                    }
                    Value v = mode == Mode.Manual ? f.ManualValue :
                        HasKind(reference, f.Name, f.Kind) ? Read(reference, f.Name, f.Kind) : null;
                    // Strength/Blend is an approximation between shaders. Preserve HDR color
                    // and do not silently clamp an out-of-range Poiyomi intensity on lilToon.
                    string label = f.MappingIndex >= 0 ? EmissionRules[f.MappingIndex].Label : f.Description;
                    AddChange(plan, target, targetProp, label + " (" + f.Name + " → " + targetProp + ")",
                        v, f.Kind == ValueKind.Texture && copyEmissionST);
                }
            }
            return plan;
        }
        private bool IsTarget(Entry e)
        { return e.Mat != null && (mode != Mode.Reference || e.Mat != reference); }
        private IEnumerable<Entry> Visible()
        {
            foreach (var e in materials)
            {
                if (e.Mat == null) continue;
                if (!string.IsNullOrEmpty(search) && e.Mat.name.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if ((familyFilter == 1 && GetFamily(e.Mat) != Family.LilToon) ||
                    (familyFilter == 2 && GetFamily(e.Mat) != Family.Poiyomi)) continue;
                if (onlyDifferences && BuildPlan(e.Mat).Changes.Count == 0) continue;
                yield return e;
            }
        }
        private void DrawValue(Value v, bool st)
        {
            if (v == null) { EditorGUILayout.LabelField("参考材质没有此属性", EditorStyles.miniLabel); return; }
            using (new EditorGUI.DisabledScope(mode == Mode.Reference))
            {
                switch (v.Kind)
                {
                    case ValueKind.Number: v.Number = EditorGUILayout.FloatField(v.Number); break;
                    case ValueKind.Color:
                        v.Color = EditorGUILayout.ColorField(GUIContent.none, v.Color, true, true, true); break;
                    case ValueKind.Vector:
                        v.Vector = EditorGUILayout.Vector4Field("", v.Vector); break;
                    case ValueKind.Texture:
                        v.Texture = (Texture)EditorGUILayout.ObjectField(v.Texture, typeof(Texture), false);
                        break;
                }
            }
            if (v.Kind == ValueKind.Texture && st)
            {
                using (new EditorGUI.DisabledScope(mode == Mode.Reference))
                {
                    v.Scale = EditorGUILayout.Vector2Field("Tiling", v.Scale);
                    v.Offset = EditorGUILayout.Vector2Field("Offset", v.Offset);
                }
            }
        }
        public override void DrawGUI()
        {
            if (inspectedShader != (reference != null ? reference.shader : null)) LoadReference();
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("北酱 · 材质批量编辑器", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("lilToon / Poiyomi   v1.1", EditorStyles.miniLabel);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField("1. 收集材质", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            avatar = (GameObject)EditorGUILayout.ObjectField("目标 Avatar", avatar, typeof(GameObject), true);
            includeParticles = EditorGUILayout.ToggleLeft("同时收集粒子材质及拖尾材质", includeParticles);
            if (EditorGUI.EndChangeCheck()) { if (avatar != null) CollectAvatar(); else materials.Clear(); }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("使用当前层级选择"))
                { if (Selection.activeGameObject != null) { avatar = Selection.activeGameObject; CollectAvatar(); } }
                if (GUILayout.Button("重新收集") && avatar != null) CollectAvatar();
                if (GUILayout.Button("清空列表")) materials.Clear();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                extraMaterial = (Material)EditorGUILayout.ObjectField("添加材质", extraMaterial, typeof(Material), false);
                if (GUILayout.Button("添加", GUILayout.Width(55))) Add(extraMaterial);
            }
            if (GUILayout.Button("添加 Project 中多选的材质")) AddProjectSelection();

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("2. 设置批量属性", EditorStyles.boldLabel);
            Mode next = (Mode)GUILayout.Toolbar((int)mode, new[] { "参考材质同步", "手动批量编辑" });
            if (next != mode) { mode = next; LoadReference(); }
            EditorGUI.BeginChangeCheck();
            reference = (Material)EditorGUILayout.ObjectField(mode == Mode.Manual ? "属性模板" : "参考材质", reference, typeof(Material), false);
            if (EditorGUI.EndChangeCheck()) LoadReference();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("使用 Project 当前材质") && Selection.activeObject is Material active)
                { reference = active; LoadReference(); }
                if (GUILayout.Button("重新读取材质")) LoadReference();
            }
            if (!manualReady)
                EditorGUILayout.HelpBox("请选择未锁定的 lilToon 或 Poiyomi 参考材质。", MessageType.Info);
            else
            {
                EditorGUILayout.LabelField(reference != null && GetFamily(reference) != Family.Other && !Locked(reference) ?
                    reference.shader.name : "手动模式：可不选模板，输入数值后匹配目标 Shader", EditorStyles.miniLabel);
                for (int i = 0; i < Rules.Length; i++)
                {
                    var r = Rules[i]; string prop = Resolve(reference, r);
                    using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                    {
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            using (new EditorGUI.DisabledScope(prop == null && mode == Mode.Reference))
                                selected[i] = EditorGUILayout.ToggleLeft(r.Label, selected[i], GUILayout.MinWidth(110), GUILayout.MaxWidth(150));
                            Value v = mode == Mode.Manual ? manual[i] : prop != null ? Read(reference, prop, r.Kind) : null;
                            DrawValue(v, false);
                        }
                        EditorGUILayout.LabelField(prop ?? (mode == Mode.Manual ? "应用时自动匹配目标属性" : "此版本没有已识别的属性"), EditorStyles.miniLabel);
                        if (i == 1 && selected[i])
                        {
                            capToggle = EditorGUILayout.ToggleLeft("同时开启 Poiyomi 的最高光照限制（可选）", capToggle);
                            if (!capToggle) EditorGUILayout.LabelField("限制开关保持原样。", EditorStyles.miniLabel);
                        }
                        if (i == MainTextureRuleIndex && selected[i])
                        {
                            copyMainST = EditorGUILayout.ToggleLeft("同时复制主贴图 Tiling / Offset", copyMainST);
                            if (copyMainST && (prop != null || mode == Mode.Manual))
                            {
                                var v = mode == Mode.Manual ? manual[i] : Read(reference, prop, r.Kind);
                                using (new EditorGUI.DisabledScope(mode == Mode.Reference))
                                { v.Scale = EditorGUILayout.Vector2Field("Tiling", v.Scale); v.Offset = EditorGUILayout.Vector2Field("Offset", v.Offset); }
                            }
                        }
                    }
                }
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        emission = EditorGUILayout.ToggleLeft("发光设置", emission, GUILayout.Width(100));
                        emissionExpanded = EditorGUILayout.Foldout(emissionExpanded, "选择具体发光属性 (" + emissionFields.Count + ")", true);
                    }
                    if (emissionExpanded)
                    {
                        EditorGUILayout.HelpBox("lilToon 发光 1 / 2 对应 Poiyomi Emission 0 / 1。支持开关、HDR 颜色、强度（近似）、贴图和遮罩。高级效果仅同步同系列的同名属性；手动编辑发光前请先选择属性模板。", MessageType.Info);
                        using (new EditorGUI.DisabledScope(!emission))
                        {
                            crossShaderEmission = EditorGUILayout.ToggleLeft("允许 lilToon / Poiyomi 跨 Shader 发光同步", crossShaderEmission);
                            using (new EditorGUILayout.HorizontalScope())
                            {
                                if (GUILayout.Button("选中两层基础发光参数"))
                                    foreach (var f in emissionFields) f.Enabled = f.MappingIndex >= 0 && f.MappingIndex % 5 <= 2;
                                if (GUILayout.Button("取消所有发光子项"))
                                    foreach (var f in emissionFields) f.Enabled = false;
                            }
                            EditorGUILayout.LabelField("贴图、遮罩默认不复制；源材质已开启的发光层默认选中开关、颜色和强度。", EditorStyles.wordWrappedMiniLabel);
                            copyEmissionST = EditorGUILayout.ToggleLeft("同步发光贴图 Tiling / Offset", copyEmissionST);
                            foreach (var f in emissionFields)
                            {
                                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                                {
                                    string caption = f.MappingIndex >= 0 ? EmissionRules[f.MappingIndex].Label : f.Description;
                                    f.Enabled = EditorGUILayout.ToggleLeft(caption + " (" + f.Name + ")", f.Enabled);
                                    if (f.Enabled)
                                        DrawValue(mode == Mode.Manual ? f.ManualValue : Read(reference, f.Name, f.Kind),
                                            f.Kind == ValueKind.Texture && copyEmissionST);
                                }
                            }
                        }
                    }
                }
            }

            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("3. 选择目标材质", EditorStyles.boldLabel);
            search = EditorGUILayout.TextField("搜索名称", search);
            familyFilter = EditorGUILayout.Popup("Shader 筛选", familyFilter, new[] { "全部", "lilToon", "Poiyomi" });
            onlyDifferences = EditorGUILayout.ToggleLeft("仅显示会发生变更的材质", onlyDifferences);
            var visible = Visible().ToList();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("全选当前可见"))
                    foreach (var e in visible.Where(IsTarget)) e.Selected = true;
                if (GUILayout.Button("全部取消"))
                    foreach (var e in materials) e.Selected = false;
                if (GUILayout.Button("仅选差异"))
                    foreach (var e in materials) e.Selected = visible.Contains(e) && IsTarget(e) && BuildPlan(e.Mat).Changes.Count > 0;
            }
            foreach (var e in visible)
            {
                var p = BuildPlan(e.Mat);
                bool isRef = mode == Mode.Reference && e.Mat == reference;
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        using (new EditorGUI.DisabledScope(isRef))
                            e.Selected = GUILayout.Toggle(e.Selected, "", GUILayout.Width(18));
                        EditorGUILayout.ObjectField(e.Mat, typeof(Material), false);
                        if (GUILayout.Button("作为参考", GUILayout.Width(72))) { reference = e.Mat; LoadReference(); }
                        if (GUILayout.Button("定位", GUILayout.Width(42))) EditorGUIUtility.PingObject(e.Mat);
                    }
                    string status = isRef ? "参考材质，不修改" :
                        Locked(e.Mat) ? "Poiyomi 已锁定" :
                        p.Changes.Count > 0 ? p.Changes.Count + " 项存在差异" :
                        p.Supported > 0 ? "可同步属性已一致" : "无可同步属性";
                    EditorGUILayout.LabelField(GetFamily(e.Mat) + " · " + status + (p.Skips.Count > 0 ? " · 跳过 " + p.Skips.Count + " 项" : ""), EditorStyles.miniLabel);
                }
            }
            int count = materials.Count(e => e.Selected && IsTarget(e));
            int outsideFilter = materials.Count(e => e.Selected && IsTarget(e) && !visible.Contains(e));
            EditorGUILayout.LabelField("已选择 " + count + " 个目标 / 共收集 " + materials.Count + " 个材质");
            if (outsideFilter > 0) EditorGUILayout.HelpBox(outsideFilter + " 个已选材质被筛选隐藏，仍会参与应用。", MessageType.Warning);

            if (!string.IsNullOrEmpty(result))
            {
                EditorGUILayout.Space(8);
                EditorGUILayout.HelpBox(result, MessageType.Info);
                showReport = EditorGUILayout.Foldout(showReport, "最近一次操作详情", true);
                if (showReport)
                {
                    if (GUILayout.Button("复制操作报告")) EditorGUIUtility.systemCopyBuffer = result + "\n" + string.Join("\n", report);
                    foreach (string line in report.Take(100)) EditorGUILayout.LabelField(line, EditorStyles.wordWrappedMiniLabel);
                    if (report.Count > 100) EditorGUILayout.LabelField("其余记录可通过复制报告查看。", EditorStyles.miniLabel);
                }
            }
            EditorGUILayout.EndScrollView();
            EditorGUILayout.HelpBox("直接修改材质资源，同一材质被其他模型引用时也会一起变化。建议先复制要单独编辑的材质；不修改骨架或 Renderer 的引用。", MessageType.Warning);
            using (new EditorGUI.DisabledScope(!manualReady || count == 0 || (!selected.Any(v => v) && !emission) || EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("应用所选属性（支持 Ctrl+Z）", GUILayout.Height(34))) Apply();
            }
        }
        private void Apply()
        {
            var plans = materials.Where(e => e.Selected && IsTarget(e))
                .Select(e => new { e.Mat, Plan = BuildPlan(e.Mat) }).ToList();
            var changes = plans.SelectMany(x => x.Plan.Changes).ToList();
            report.Clear();
            foreach (var p in plans)
                foreach (string skip in p.Plan.Skips) report.Add("[跳过] " + p.Mat.name + " / " + skip);
            if (changes.Count == 0) { result = "没有需要修改的属性；已一致或已跳过。"; return; }
            var targets = changes.Select(c => c.Mat).Distinct().ToArray();
            if (!EditorUtility.DisplayDialog("确认批量修改",
                "将修改 " + targets.Length + " 个材质的 " + changes.Count + " 项属性。\n" +
                "只改勾选项；共用材质会影响其他引用。可以 Ctrl+Z 撤销。" +
                (changes.Any(c => c.Value.Kind == ValueKind.Texture && c.Value.Texture == null) ?
                    "\n注意：部分选中的贴图是空值，将清除对应贴图引用。" : ""), "应用", "取消")) return;
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("北酱材质批量编辑");
            Undo.RecordObjects(targets, "北酱材质批量编辑");
            var modified = new HashSet<Material>();
            int applied = 0, errors = 0;
            foreach (var c in changes)
            {
                try
                {
                    Write(c);
                    modified.Add(c.Mat);
                    applied++;
                    report.Add("[成功] " + c.Mat.name + " / " + c.Label + " / " + c.Property);
                }
                catch (Exception ex)
                {
                    modified.Add(c.Mat);
                    errors++;
                    report.Add("[失败] " + c.Mat.name + " / " + c.Property + "：" + ex.Message);
                }
            }
            foreach (Material m in modified) EditorUtility.SetDirty(m);
            Undo.CollapseUndoOperations(undoGroup);
            // No automatic SaveAssets: normal Unity save workflow, with Undo preserved.
            result = "处理完成：修改 " + modified.Count + " 个材质，成功 " + applied + " 项，异常 " + errors +
                " 项，跳过 " + plans.Sum(p => p.Plan.Skips.Count) + " 项。请检查效果后保存工程。";
            Debug.Log("[北酱材质批量编辑器] " + result);
            Repaint();
        }
    }
    public sealed class BeiJiangMaterialBatchEditor : BeiJiangToolWindow
    {
        protected override BeiJiangToolModule CreateModule() => new BeiJiangMaterialBatchModule();
        protected override Vector2 MinimumWindowSize => new Vector2(480, 540);
        [MenuItem("北酱工具/材质批量编辑器")]
        public static void Open()
        {
            GetWindow<BeiJiangMaterialBatchEditor>("材质批量编辑器");
        }
    }

}
#endif
