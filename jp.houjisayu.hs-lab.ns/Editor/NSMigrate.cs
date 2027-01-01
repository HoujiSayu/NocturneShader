// アバターをまるごと NocturneShader に移行する: lilToon・NonToon のマテリアルを複製して変換し、顔・髪・体に合う設定を入れ、影用ライトとメニューも付ける。
// 元のマテリアルは変えない。差し替えた組は ShadowLight に覚えておき、設定画面のボタンで元に戻せる
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace HoujiSayu.HSLab.NS
{
    public enum NSRole { Other, Face, Hair, Body }

    public static class NSMigrate
    {
        const string MenuPath = "HS-Lab/アバターを NocturneShader に移行する";
        const string Folder = "Assets/NocturneShader";

        [MenuItem("Tools/" + MenuPath, false, 0)]
        [MenuItem("GameObject/" + MenuPath, false, 19)]
        static void Menu(MenuCommand cmd)
        {
            var any = cmd.context as GameObject ?? Selection.activeGameObject;
            var desc = any == null ? null : any.GetComponentInParent<VRCAvatarDescriptor>(true);
            if (desc == null) { EditorUtility.DisplayDialog("NocturneShader", "ヒエラルキーでアバターを選んでから実行してください。", "OK"); return; }
            NSMigrateWindow.Open(desc.gameObject);
        }

        public static IEnumerable<Renderer> Targets(GameObject avatar)
        {
            return avatar.GetComponentsInChildren<Renderer>(true).Where(x => x is SkinnedMeshRenderer || x is MeshRenderer);
        }

        // 変換できないマテリアルなら、短い理由を返す
        public static string Reason(Material m)
        {
            if (NSLilToon.Is(m)) { var kind = NSLilToon.Unsupported(m); return kind == null ? null : kind + "は未対応"; }
            return m.HasProperty("_SharedGradients") || ShadowLightTool.Is(m) ? null : m.shader == null || m.shader.name == "Hidden/InternalErrorShader" ? "シェーダーがない" : m.shader.name.Substring(m.shader.name.LastIndexOf('/') + 1) + " は未対応";
        }

        // 移行する。できないときは null と理由を返す。pick = 変換する場所（メッシュとマテリアルの番号）と種類。null なら全部を自動で
        public static ShadowLight Run(GameObject avatar, out string report, Dictionary<(Renderer, int), NSRole> pick = null)
        {
            Undo.IncrementCurrentGroup();
            var old = avatar.GetComponentInChildren<ShadowLight>(true);
            bool newMenu = old == null || old.menu == null;
            var s = ShadowLightTool.Attach(avatar, out report);     // 先に付けて、差し替えた組を覚える場所を作る
            if (s == null) return null;
            Undo.RecordObject(s, "NocturneShader に移行");

            var notes = new SortedSet<string>();
            var kept = new SortedSet<string>();
            var made = new Dictionary<(Material, NSRole), Material>();
            var roles = new NSRoles(avatar);
            var folder = Folder + "/" + Regex.Replace(avatar.name, "[\\\\/:*?\"<>|]", "_").Trim(' ', '.');
            var created = new HashSet<Material>();
            var tuned = new HashSet<Material>();       // 変換済みで、種類の設定だけ入れた物
            int faces = 0;
            try
            {
                System.Func<Material, NSRole, Material> convert = (m, role) =>
                {
                    if (m == null) return null;
                    if (ShadowLightTool.Is(m)) { if (CanApply(m, role)) tuned.Add(m); ApplyRole(m, role); return m; }
                    Material n;
                    if (made.TryGetValue((m, role), out n)) return n;
                    n = Known(s, m, role);
                    if (n == null)
                    {
                        EditorUtility.DisplayProgressBar("NocturneShader に移行", m.name, 0.5f);
                        var reason = Reason(m);
                        if (reason != null) { kept.Add(m.name + "（" + reason + "）"); return m; }
                        n = NSLilToon.Is(m) ? NSLilToon.Convert(m, folder, notes) : NocturneShaderConverter.Convert(m);
                        SetRole(n, role);
                        NSLilToon.Save(n, folder, n.name + ".mat");
                        s.originals.Add(m); s.converted.Add(n); created.Add(n);
                    }
                    made[(m, role)] = n;
                    return n;
                };

                var left = new HashSet<Material>();        // 選ばなかった場所のマテリアル
                foreach (var r in Targets(avatar))
                {
                    var from = r.sharedMaterials;
                    var to = from.Select((m, i) => { var role = roles.Of(r, i); if (pick != null && !pick.TryGetValue((r, i), out role)) { left.Add(m); return m; } if (role == NSRole.Face) faces++; return convert(m, role); }).ToArray();
                    if (from.SequenceEqual(to)) continue;
                    Undo.RecordObject(r, "NocturneShader に移行");
                    r.sharedMaterials = to;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(r);
                }

                // アニメーションや Modular Avatar の部品で差し替えるマテリアルも、先に変換しておく（差し替えはアップロード時）
                var related = EditorUtility.CollectDependencies(new Object[] { avatar });
                foreach (var m in related.OfType<Material>().Where(m => !s.converted.Contains(m) && !ShadowLightTool.Is(m) && (NSLilToon.Is(m) || m.HasProperty("_SharedGradients"))).ToList())
                {
                    if (s.originals.Contains(m) || left.Contains(m)) continue;
                    convert(m, NSRoles.ByName(m.name));
                }
                var lost = related.OfType<AnimationClip>().Distinct().SelectMany(AnimationUtility.GetCurveBindings).Where(b => b.propertyName.StartsWith("material."))
                    .Select(b => b.propertyName.Split('.')[1]).Distinct().Where(p => !Has("HS-Lab/NocturneShader (Outline)", p) && Has("lilToon", p)).ToList();
                if (lost.Count > 0) notes.Add("アニメーションで動かしている次の項目は、NocturneShader に無いので効かなくなります: " + string.Join(", ", lost.Take(8)) + (lost.Count > 8 ? " ほか" : ""));
            }
            finally { EditorUtility.ClearProgressBar(); }

            System.Func<NSRole, List<Material>> skin = role => made.Where(x => x.Key.Item2 == role && NSLilToon.Is(x.Key.Item1) && created.Contains(x.Value)).Select(x => x.Value).ToList();
            NSLilToon.MatchSkin(skin(NSRole.Face), skin(NSRole.Body));

            EditorUtility.SetDirty(s);
            AssetDatabase.SaveAssets();
            if (newMenu && s.menu != null) { Undo.DestroyObjectImmediate(s.menu); s.menu = null; }      // ダイヤルの初期値を、変換後のマテリアルから決め直す
            ShadowLightTool.Attach(avatar, out report);             // 変換後のマテリアルの番号に合わせ直す
            Undo.SetCurrentGroupName("NocturneShader に移行");
            Undo.CollapseUndoOperations(Undo.GetCurrentGroup());

            if (faces == 0 && !ShadowLightTool.Materials(avatar).Any(m => m.GetFloat("_SelfShadowFace") > 0.5f)) notes.Add(pick != null ? "「顔」の欄が空です。顔のメッシュを入れて、もう一度「移行する」を押してください" : "顔のマテリアルを見分けられませんでした。顔のマテリアルで「顔として扱う」をオンにしてください（顔と体が同じマテリアルのときは、オフのままにします）");
            int count = made.Values.Distinct().Count();
            report = count == 0 && tuned.Count > 0 ? "変換済みのマテリアル " + tuned.Count + " 個に、顔・髪・体の設定を入れました" : "移行しました。変換したマテリアル: " + count + " 個（保存先: " + folder + "）";
            if (kept.Count > 0) report += "\n\n変換できないので、そのまま残した物:\n・" + string.Join("\n・", kept.Take(12)) + (kept.Count > 12 ? "\n・ほか " + (kept.Count - 12) + " 個" : "");
            if (notes.Count > 0) report += "\n\n確認してください:\n・" + string.Join("\n・", notes);
            return s;
        }

        // 元のマテリアルに戻す（変換した複製は消さない）
        public static int Restore(ShadowLight s, GameObject avatar)
        {
            int count = 0;
            foreach (var r in avatar.GetComponentsInChildren<Renderer>(true))
            {
                var from = r.sharedMaterials;
                var to = from.Select(m => { int i = m == null ? -1 : s.converted.IndexOf(m); return i >= 0 && s.originals[i] != null ? s.originals[i] : m; }).ToArray();
                if (from.SequenceEqual(to)) continue;
                Undo.RecordObject(r, "元のマテリアルに戻す");
                r.sharedMaterials = to;
                PrefabUtility.RecordPrefabInstancePropertyModifications(r);
                count++;
            }
            return count;
        }

        public static Material Converted(ShadowLight s, Material m)
        {
            int i = s.originals.IndexOf(m);
            return i >= 0 && s.converted[i] != null ? s.converted[i] : m;
        }

        static Material Known(ShadowLight s, Material m, NSRole role)
        {
            for (int i = 0; i < s.originals.Count; i++)
                if (s.originals[i] == m && s.converted[i] != null && (s.converted[i].GetFloat("_SelfShadowFace") > 0.5f) == (role == NSRole.Face)) return s.converted[i];
            return null;
        }

        static bool Has(string shader, string p)
        {
            var s = Shader.Find(shader);
            return s != null && s.FindPropertyIndex(p) >= 0;
        }

        public static bool CanApply(Material m, NSRole role)
        {
            return role != NSRole.Other && m.GetFloat("_SelfShadowFace") <= 0.5f && Mathf.Approximately(m.GetFloat("_SelfShadowSmooth"), 0.0004f) && Mathf.Approximately(m.GetFloat("_SelfShadowOffset"), 0.009f);
        }

        // すでに NocturneShader のマテリアルは、標準の値のままのときだけ直す（自分で調整した値は変えない）
        static void ApplyRole(Material m, NSRole role)
        {
            if (!CanApply(m, role)) return;
            Undo.RecordObject(m, "NocturneShader に移行");
            SetRole(m, role);
            EditorUtility.SetDirty(m);
        }

        public static void SetRole(Material m, NSRole role)
        {
            // 顔: 鼻や口の影を自分に落とさない。髪の毛 1 本分の影は消す
            if (role == NSRole.Face) { m.SetFloat("_SelfShadowFace", 1); m.SetFloat("_SelfShadowSmooth", 0.0015f); m.SetFloat("_SelfShadowThin", 0.3f); }
            // 髪: 影を落とす側なので、ほとんどずらさない
            if (role == NSRole.Hair) { m.SetFloat("_SelfShadowOffset", 0.001f); m.SetFloat("_SelfShadowReach", 0); }
            // 体: 毛先 1 本だけの影が、汚れのような線に見えるのを防ぐ
            if (role == NSRole.Body) { m.SetFloat("_SelfShadowSmooth", 0.0015f); m.SetFloat("_SelfShadowThin", 0.4f); }
        }
    }

    // どのマテリアルが顔・髪・体かを、形と名前から見分ける
    public class NSRoles
    {
        static readonly Regex HairName = new Regex("hair|髪|ahoge|アホ毛|bangs|twintail|ponytail", RegexOptions.IgnoreCase);
        static readonly Regex BodyName = new Regex("body|skin|素体|肌|からだ", RegexOptions.IgnoreCase);
        readonly Dictionary<(Renderer, int), NSRole> known = new Dictionary<(Renderer, int), NSRole>();

        public NSRole Of(Renderer r, int slot)
        {
            NSRole role;
            if (known.TryGetValue((r, slot), out role)) return role;
            var m = r.sharedMaterials[slot];
            return ByName(r.name + "/" + (m == null ? "" : m.name));
        }

        public static NSRole ByName(string name)
        {
            return HairName.IsMatch(name) ? NSRole.Hair : BodyName.IsMatch(name) ? NSRole.Body : NSRole.Other;
        }

        public NSRoles(GameObject avatar)
        {
            var desc = avatar.GetComponent<VRCAvatarDescriptor>();
            var anim = avatar.GetComponent<Animator>();
            var head = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
            if (desc == null || head == null) return;
            // 口の動きか、まばたきに使っているメッシュ = 顔。体と 1 つのメッシュのこともあるので、頭の骨より上にある部分だけを顔とする
            var meshes = new[] { desc.VisemeSkinnedMesh, desc.customEyeLookSettings.eyelidsSkinnedMesh }.Where(x => x != null && x.sharedMesh != null).Distinct();
            var up = avatar.transform.up;
            float line = Vector3.Dot(head.position, up) - 0.03f * avatar.transform.lossyScale.y;
            foreach (var r in meshes)
            {
                var baked = new Mesh();
                r.BakeMesh(baked, true);
                var v = baked.vertices;
                var parts = Enumerable.Range(0, baked.subMeshCount).Select(i => baked.GetTriangles(i)).ToArray();
                for (int i = 0; i < r.sharedMaterials.Length && i < parts.Length; i++)
                {
                    var used = parts[i].Distinct().ToArray();
                    if (used.Length == 0) continue;
                    int above = used.Count(k => Vector3.Dot(r.transform.TransformPoint(v[k]), up) > line);
                    var name = r.sharedMaterials[i] == null ? "" : r.sharedMaterials[i].name;
                    if (above >= used.Length * 0.8f && !HairName.IsMatch(name)) known[(r, i)] = NSRole.Face;
                }
                Object.DestroyImmediate(baked);
            }
        }
    }
}
