// 移行する画面。顔・髪・体・衣装の欄に、メッシュをドラッグして入れる。入れた物だけを変換する。欄はいくつでも増える
using System.Collections.Generic;
using System.Linq;
using nadena.dev.modular_avatar.core;
using nadena.dev.modular_avatar.core.editor;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace HoujiSayu.HSLab.NS
{
    public class NSMigrateWindow : EditorWindow
    {
        // 欄に入れた物。メッシュ 1 つか、衣装のようなまとまり
        [System.Serializable]
        class Entry
        {
            public GameObject target;
            public NSRole role;
            public bool open;
        }

        enum State { Ready, Done, No }

        // マテリアル 1 個ぶん
        [System.Serializable]
        class Row
        {
            public Renderer renderer;
            public int slot;
            public Material material;
            public GameObject entry;
            public NSRole section;
            public bool on = true;
            public NSRole role;
            public string why;      // 変換できない理由
            public State state;
        }

        static readonly NSRole[] Sections = { NSRole.Face, NSRole.Hair, NSRole.Body, NSRole.Other };
        static readonly string[] Roles = { "衣装", "顔", "髪", "体" };       // NSRole と同じ順番

        // 変換できない物の赤字（Unity の画面が暗いときも明るいときも読める色）
        static GUIStyle Red(GUIStyle from)
        {
            var c = EditorGUIUtility.isProSkin ? new Color(1, 0.45f, 0.42f) : new Color(0.72f, 0.05f, 0.05f);
            var x = new GUIStyle(from);
            x.normal.textColor = x.hover.textColor = x.focused.textColor = x.active.textColor = c;
            return x;
        }

        [SerializeField] GameObject avatar;
        [SerializeField] List<Entry> entries = new List<Entry>();
        [SerializeField] List<Row> rows = new List<Row>();
        [SerializeField] string report;
        Vector2 scroll;
        bool dirty = true;

        public static NSMigrateWindow Open(GameObject avatar)
        {
            var w = GetWindow<NSMigrateWindow>("NocturneShader");
            w.minSize = new Vector2(360, 380);
            w.SetAvatar(avatar);
            return w;
        }

        public void SetAvatar(GameObject value)
        {
            if (avatar != value) { entries.Clear(); rows.Clear(); report = null; }
            avatar = value;
            Refresh();
        }

        void OnEnable() { Undo.undoRedoPerformed += MarkDirty; }
        void OnDisable() { Undo.undoRedoPerformed -= MarkDirty; }
        void OnHierarchyChange() { MarkDirty(); }
        void OnFocus() { MarkDirty(); }
        // ほかの所でマテリアルが変わったとき（「元に戻す」など）も、表示を合わせる
        void OnInspectorUpdate()
        {
            if (rows.Any(x => { if (x.renderer == null) return true; var ms = x.renderer.sharedMaterials; return x.slot >= ms.Length || ms[x.slot] != x.material; })) { report = null; MarkDirty(); }
        }

        void MarkDirty() { dirty = true; Repaint(); }

        // 欄に入っている物から、マテリアルの一覧を作り直す。選んだ内容は残す
        public void Refresh()
        {
            dirty = false;
            if (avatar == null) { entries.Clear(); rows.Clear(); return; }
            entries.RemoveAll(x => x.target == null || !x.target.transform.IsChildOf(avatar.transform));
            var old = new Dictionary<(Renderer, int), Row>();
            foreach (var x in rows) if (x.renderer != null) old[(x.renderer, x.slot)] = x;
            var owner = entries.ToDictionary(x => x.target);
            NSRoles roles = null;
            var list = new List<Row>();
            foreach (var r in NSMigrate.Targets(avatar))
            {
                // まとまりの中の 1 つを別の欄に入れたときは、そちらを使う
                Entry e = null;
                for (var t = r.transform; t != null && t != avatar.transform; t = t.parent) if (owner.TryGetValue(t.gameObject, out e)) break;
                if (e == null) continue;
                var ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length; i++)
                {
                    if (ms[i] == null) continue;
                    Row row;
                    if (!old.TryGetValue((r, i), out row) || row.entry != e.target || row.section != e.role)
                    {
                        row = new Row { renderer = r, slot = i, entry = e.target, section = e.role, role = e.role };
                        if (ms.Length > 1 && e.role != NSRole.Other)
                        {
                            // 顔と体が 1 つのメッシュのときは、マテリアルごとに見分ける
                            if (roles == null) roles = new NSRoles(avatar);
                            var each = Enumerable.Range(0, ms.Length).Select(k => roles.Of(r, k)).ToList();
                            if (each.Contains(NSRole.Face) && each[i] != NSRole.Other) row.role = each[i];
                        }
                    }
                    row.material = ms[i];
                    row.why = NSMigrate.Reason(ms[i]);
                    row.state = ShadowLightTool.Is(ms[i]) ? State.Done : row.why != null ? State.No : State.Ready;
                    list.Add(row);
                }
            }
            rows = list;
        }

        void OnGUI()
        {
            if (dirty && Event.current.type == EventType.Layout) Refresh();
            EditorGUI.BeginChangeCheck();
            var desc = (VRCAvatarDescriptor)EditorGUILayout.ObjectField("アバター", avatar == null ? null : avatar.GetComponent<VRCAvatarDescriptor>(), typeof(VRCAvatarDescriptor), true);
            if (EditorGUI.EndChangeCheck()) { SetAvatar(desc == null ? null : desc.gameObject); GUIUtility.ExitGUI(); }
            if (avatar == null) { EditorGUILayout.HelpBox("移行するアバターを、ヒエラルキーからここに入れてください。", MessageType.Info); return; }

            EditorGUILayout.LabelField("変換するメッシュを、ヒエラルキーから下の欄にドラッグしてください。", EditorStyles.wordWrappedMiniLabel);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (var role in Sections) Section(role);
            EditorGUILayout.EndScrollView();

            if (!string.IsNullOrEmpty(report)) EditorGUILayout.HelpBox(report, MessageType.None);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("自動で入れる", "名前と形から見分けて、アバターの全部のメッシュを欄に入れます"))) { Fill(); GUIUtility.ExitGUI(); }
                using (new EditorGUI.DisabledScope(entries.Count == 0)) if (GUILayout.Button("すべて空にする")) { entries.Clear(); report = null; Refresh(); GUIUtility.ExitGUI(); }
            }
            int count = Picked().Where(x => x.state == State.Ready).Select(x => (x.material, x.role)).Distinct().Count();
            using (new EditorGUILayout.HorizontalScope())
            {
                int tune = Picked().Where(x => x.state == State.Done).Select(x => x.material).Distinct().Count();
                EditorGUILayout.LabelField(count == 0 && tune > 0 ? "設定だけ入れるマテリアル: " + tune + " 個" : "変換するマテリアル: " + count + " 個");
                using (new EditorGUI.DisabledScope(!Picked().Any()))
                    if (GUILayout.Button(count == 0 && Picked().Any() ? "設定を入れる" : "移行する", GUILayout.Width(110), GUILayout.Height(24))) { Migrate(); GUIUtility.ExitGUI(); }
            }
            EditorGUILayout.LabelField("入れなかったメッシュと、元のマテリアルは変わりません。後から元に戻せます。", EditorStyles.wordWrappedMiniLabel);
        }

        void Section(NSRole role)
        {
            var area = EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            Drop(area, role);
            EditorGUILayout.LabelField(role == NSRole.Other ? "衣装・その他（何着でも）" : Roles[(int)role], EditorStyles.boldLabel);
            foreach (var e in entries.Where(x => x.role == role && x.target != null).ToList()) Line(e);
            // いつも空の欄が 1 つある。入れると、次の空の欄が出る
            EditorGUI.BeginChangeCheck();
            var rect = EditorGUILayout.GetControlRect();
            var o = (GameObject)EditorGUI.ObjectField(rect, null, typeof(GameObject), true);
            if (Event.current.type == EventType.Repaint) EditorStyles.textField.Draw(new Rect(rect.x, rect.y, rect.width - 20, rect.height), new GUIContent(role == NSRole.Other ? "＋ ここにドラッグ（衣装はまとめて入れられます）" : "＋ ここにドラッグ"), false, false, false, false);
            if (EditorGUI.EndChangeCheck() && o != null) { Later(new List<GameObject> { o }, role); GUIUtility.ExitGUI(); }
            EditorGUILayout.EndVertical();
        }

        // 欄の枠のどこに落としても入る。まとめて落としてもよい
        void Drop(Rect area, NSRole role)
        {
            var e = Event.current;
            if ((e.type != EventType.DragUpdated && e.type != EventType.DragPerform) || !area.Contains(e.mousePosition)) return;
            var list = DragAndDrop.objectReferences.Select(o => o is Component ? ((Component)o).gameObject : o as GameObject).Where(o => o != null).Distinct().ToList();
            DragAndDrop.visualMode = list.Count > 0 ? DragAndDropVisualMode.Link : DragAndDropVisualMode.Rejected;
            if (e.type == EventType.DragPerform && list.Count > 0) { DragAndDrop.AcceptDrag(); Later(list, role); }
            e.Use();
        }

        void Later(List<GameObject> list, NSRole role) { EditorApplication.delayCall += () => { if (this != null) Add(list, role, true); }; }

        void Line(Entry e)
        {
            var list = rows.Where(x => x.entry == e.target).ToList();
            int no = list.Count(x => x.state == State.No), ready = list.Count(x => x.state == State.Ready);
            var rect = EditorGUILayout.GetControlRect();
            if (list.Count > 1) e.open = EditorGUI.Foldout(new Rect(rect.x, rect.y, 14, rect.height), e.open, GUIContent.none);
            EditorGUI.BeginChangeCheck();
            var o = (GameObject)EditorGUI.ObjectField(new Rect(rect.x + 16, rect.y, rect.width - 124, rect.height), e.target, typeof(GameObject), true);
            if (EditorGUI.EndChangeCheck())
            {
                if (o != e.target) { entries.Remove(e); if (o != null) Later(new List<GameObject> { o }, e.role); Refresh(); }
                GUIUtility.ExitGUI();
            }
            var right = new Rect(rect.xMax - 102, rect.y, 78, rect.height);
            if (list.Count == 0) GUI.Label(right, "メッシュなし", EditorStyles.miniLabel);
            else if (no == list.Count) GUI.Label(right, "変換できません", Red(EditorStyles.miniLabel));
            else if (ready == 0) GUI.Label(right, "移行済み", EditorStyles.miniLabel);
            if (GUI.Button(new Rect(rect.xMax - 20, rect.y, 20, rect.height), new GUIContent("×", "欄から外す（アバターからは消えません）"), EditorStyles.miniButton)) { entries.Remove(e); Refresh(); GUIUtility.ExitGUI(); }
            // 変換できない物は、閉じていても理由を出す
            var shown = e.open ? list : list.Where(x => x.state == State.No).GroupBy(x => x.material).Select(x => x.First()).ToList();
            foreach (var x in shown) Line(x, e.open && list.Select(y => y.renderer).Distinct().Count() > 1);
        }

        void Line(Row x, bool withMesh)
        {
            var rect = EditorGUILayout.GetControlRect();
            rect.xMin += 30;
            bool no = x.state == State.No;
            float width = no ? rect.width * 0.58f : 78;
            if (x.state == State.Ready) x.on = EditorGUI.Toggle(new Rect(rect.x, rect.y, 18, rect.height), x.on);
            var name = new GUIContent(withMesh ? x.renderer.name + " / " + x.material.name : x.material.name, x.renderer.name + " / " + x.material.name + "\n押すと、シーンの中で選ばれます");
            if (GUI.Button(new Rect(rect.x + 18, rect.y, rect.width - width - 22, rect.height), name, no ? Red(EditorStyles.miniLabel) : EditorStyles.miniLabel)) { Selection.activeGameObject = x.renderer.gameObject; EditorGUIUtility.PingObject(x.renderer); }
            var right = new Rect(rect.xMax - width, rect.y, width, rect.height);
            if (no) GUI.Label(right, new GUIContent("変換できません: " + x.why, "変換できるのは lilToon と NonToon だけです（一部の種類を除く）。\nこのマテリアルは元のまま残ります。\nシェーダー: " + (x.material.shader == null ? "なし" : x.material.shader.name)), Red(EditorStyles.miniLabel));
            else if (x.state == State.Done) GUI.Label(right, "移行済み", EditorStyles.miniLabel);
            else using (new EditorGUI.DisabledScope(!x.on)) x.role = (NSRole)EditorGUI.Popup(right, (int)x.role, Roles);
        }

        // 変換する物と、変換済みだが顔・髪・体の設定をこれから入れる物
        IEnumerable<Row> Picked() { return rows.Where(x => x.renderer != null && x.material != null && (x.state == State.Ready ? x.on : x.state == State.Done && NSMigrate.CanApply(x.material, x.role))); }

        public void Migrate()
        {
            Refresh();
            var pick = Picked().ToDictionary(x => (x.renderer, x.slot), x => x.role);
            var s = NSMigrate.Run(avatar, out report, pick);
            Debug.Log("[HS-Lab NocturneShader] " + report);
            if (s != null) EditorGUIUtility.PingObject(s);
            Refresh();
        }

        // 欄に入れる。別の欄に入っていた物は移す
        void Put(GameObject o, NSRole role)
        {
            entries.RemoveAll(x => x.target == o);
            entries.Add(new Entry { target = o, role = role });
        }

        // 名前と形から見分けて、全部のメッシュを入れる
        public void Fill()
        {
            var roles = new NSRoles(avatar);
            entries.Clear();
            var anim = avatar.GetComponent<Animator>();
            var hips = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Hips) : null;
            foreach (var r in NSMigrate.Targets(avatar))
            {
                var each = Enumerable.Range(0, r.sharedMaterials.Length).Where(i => r.sharedMaterials[i] != null).Select(i => roles.Of(r, i)).ToList();
                if (each.Count == 0) continue;
                var role = Sections.First(x => x == NSRole.Other || each.Contains(x));
                var o = r.gameObject;
                if (role == NSRole.Other)
                {
                    // 衣装は、アバターのすぐ下のまとまりで入れる。体の骨に付いた小物は 1 つずつ
                    var top = r.transform;
                    while (top.parent != null && top.parent != avatar.transform) top = top.parent;
                    if (hips == null || !hips.IsChildOf(top)) o = top.gameObject;
                }
                if (!entries.Any(x => x.target == o)) Put(o, role);
            }
            report = null;
            Refresh();
        }

        // 腰の骨があるか（ない物は小物なので、体に付ける設定はできない）
        bool HasHips(GameObject outfit)
        {
            var own = outfit.GetComponent<Animator>();
            if (own != null && own.isHuman && own.GetBoneTransform(HumanBodyBones.Hips) != null) return true;
            var body = avatar.GetComponent<Animator>();
            var hips = body != null && body.isHuman ? body.GetBoneTransform(HumanBodyBones.Hips) : null;
            return outfit.GetComponentsInChildren<Transform>(true).Any(t => t.name.IndexOf(hips == null ? "Hips" : hips.name, System.StringComparison.OrdinalIgnoreCase) >= 0 || t.name.IndexOf("Hips", System.StringComparison.OrdinalIgnoreCase) >= 0);
        }

        // 欄に物を入れる。アバターの外の物は中に入れ、体に付ける設定（Modular Avatar の Setup Outfit）も行う
        public void Add(List<GameObject> list, NSRole role, bool ask)
        {
            if (avatar == null) return;
            var skipped = new List<string>();
            var loose = new List<string>();      // 体に付ける設定がない物
            var outside = new List<GameObject>();
            var inside = new List<GameObject>();
            foreach (var o in list.Where(o => o != null).Distinct())
            {
                if (o.transform.IsChildOf(avatar.transform)) { if (o == avatar) skipped.Add(o.name + "（アバター全体です。メッシュを入れてください）"); else if (o.GetComponentsInChildren<Renderer>(true).Length == 0) skipped.Add(o.name + "（メッシュがありません）"); else inside.Add(o); continue; }
                if (o.GetComponentInChildren<VRCAvatarDescriptor>(true) != null) skipped.Add(o.name + "（アバターなので入れられません）");
                else if (o.GetComponentsInChildren<Renderer>(true).Length == 0) skipped.Add(o.name + "（メッシュがありません）");
                else if (PrefabUtility.IsPartOfPrefabInstance(o) && PrefabUtility.GetOutermostPrefabInstanceRoot(o) != o) skipped.Add(o.name + "（プレハブの一部なので、親のオブジェクトを入れてください）");
                else outside.Add(o);
            }
            if (outside.Count > 0 && ask && !EditorUtility.DisplayDialog("NocturneShader", "次の物を「" + avatar.name + "」の中に入れます。\n\n・" + string.Join("\n・", outside.Select(o => o.name)) + "\n\n体に付ける設定（Modular Avatar の Setup Outfit）も行います。", "入れる", "やめる")) return;

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            foreach (var o in outside)
            {
                var x = o;
                if (EditorUtility.IsPersistent(o))
                {
                    x = (GameObject)PrefabUtility.InstantiatePrefab(o, avatar.scene);
                    Undo.RegisterCreatedObjectUndo(x, "衣装を追加");
                    Undo.SetTransformParent(x.transform, avatar.transform, "衣装を追加");
                    Undo.RecordObject(x.transform, "衣装を追加");
                    x.transform.localPosition = Vector3.zero; x.transform.localRotation = Quaternion.identity; x.transform.localScale = o.transform.localScale;
                }
                else Undo.SetTransformParent(x.transform, avatar.transform, "衣装を追加");
                bool attached = x.GetComponentInChildren<ModularAvatarMergeArmature>(true) != null || x.GetComponentInChildren<ModularAvatarBoneProxy>(true) != null;
                if (!attached && HasHips(x)) SetupOutfit.SetupOutfitUI(x);
                if (x.GetComponentInChildren<ModularAvatarMergeArmature>(true) == null && x.GetComponentInChildren<ModularAvatarBoneProxy>(true) == null) loose.Add(x.name);
                inside.Add(x);
            }
            Undo.SetCurrentGroupName("衣装を追加");
            Undo.CollapseUndoOperations(group);
            foreach (var o in inside) Put(o, role);
            Refresh();
            report = skipped.Count > 0 ? "入れられなかった物:\n・" + string.Join("\n・", skipped) : "";
            if (loose.Count > 0) report += (report == "" ? "" : "\n") + "体の骨がないので、置いただけです。付ける場所は自分で決めてください:\n・" + string.Join("\n・", loose);
            report = report.Trim();
            Repaint();
        }
    }
}
