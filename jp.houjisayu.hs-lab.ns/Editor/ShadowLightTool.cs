// 影用ライトをアバターに置く・置き直すボタンと、その設定画面
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Dynamics.Constraint.Components;

namespace HoujiSayu.HSLab.NS
{
    public static class ShadowLightTool
    {
        const string MenuPath = "HS-Lab/NocturneShader の影用ライトを付ける";
        // シェーダー側（NocturneShader.hlsl の HS_RANGE・HS_WARP_COT）と合わせてある。変えると影が出なくなる
        public const float Range = 6, NumberStep = 0.001f, SpotAngle = 39.7f, NearPlane = 0.06f, Distance = 3.2f, Elevation = 38;
        // 頭の向きに、光をどれだけ合わせるか。0 だと、うつむいたとき前髪の影があごまで長く伸びる。1 だと影が顔に貼り付いて見える。
        // 前後の傾きだけを追うと、横向きやかしげが重なったときに光が頭の真上へずれて崩れるので、全部の向きを追う
        public const float HeadFollow = 0.8f;
        const int DefaultLayer = 1 << 0;
        public const int AvatarLayers = (1 << 9) | (1 << 10) | (1 << 18);      // Player, PlayerLocal, MirrorReflection

        [MenuItem("Tools/" + MenuPath)]
        [MenuItem("GameObject/" + MenuPath, false, 20)]
        static void Add(MenuCommand cmd)
        {
            var go = cmd.context as GameObject ?? Selection.activeGameObject;
            string error;
            var s = Attach(go, out error);
            if (s == null) { EditorUtility.DisplayDialog("NocturneShader", error, "OK"); return; }
            Selection.activeGameObject = s.gameObject;
            EditorGUIUtility.PingObject(s);
        }

        // 付ける。すでにあれば、位置と設定だけ直す。付けられないときは null と理由を返す
        public static ShadowLight Attach(GameObject any, out string error)
        {
            error = null;
            var desc = any == null ? null : any.GetComponentInParent<VRCAvatarDescriptor>(true);
            if (desc == null) { error = "ヒエラルキーでアバターを選んでから実行してください。"; return null; }
            var avatar = desc.gameObject;
            var head = Head(avatar);
            if (head == null) { error = "頭の骨が見つかりません。人型（Humanoid）のアバターで使ってください。"; return null; }

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("NocturneShader の影用ライトを付ける");
            var s = avatar.GetComponentInChildren<ShadowLight>(true);
            if (s == null)
            {
                var rig = new GameObject("NocturneShader Shadow Light");
                Undo.RegisterCreatedObjectUndo(rig, "影用ライト");
                rig.transform.SetParent(avatar.transform, false);
                s = Undo.AddComponent<ShadowLight>(rig);
                s.spareNumber = Random.Range(0, 1000);
            }
            Place(s, avatar, head);
            if (s.menu == null) s.menu = NSMenu.Create(s, avatar);
            Undo.CollapseUndoOperations(Undo.GetCurrentGroup());
            return s;
        }

        static void Place(ShadowLight s, GameObject avatar, Transform head)
        {
            var rig = s.transform;
            Undo.RegisterFullObjectHierarchyUndo(s.gameObject, "影用ライト");
            var pc = s.GetComponent<VRCPositionConstraint>();
            if (pc == null) pc = Undo.AddComponent<VRCPositionConstraint>(s.gameObject);
            pc.IsActive = false; pc.Locked = false;
            rig.position = head.position; rig.localRotation = Quaternion.identity;
            pc.Sources.Clear();
            pc.Sources.Add(new VRCConstraintSource(head, 1));
            pc.PositionAtRest = rig.localPosition; pc.PositionOffset = Vector3.zero;
            pc.Locked = true; pc.IsActive = true;

            // 頭の子にはしない。自分の視点では頭の骨が縮められ、ライトの位置も崩れるため
            var rc = s.GetComponent<VRCRotationConstraint>();
            if (rc == null) rc = Undo.AddComponent<VRCRotationConstraint>(s.gameObject);
            rc.IsActive = false; rc.Locked = false;
            rig.localRotation = Quaternion.identity;
            rc.Sources.Clear();
            rc.Sources.Add(new VRCConstraintSource(head, 1));
            rc.GlobalWeight = HeadFollow;
            rc.AffectsRotationX = rc.AffectsRotationY = rc.AffectsRotationZ = true;
            rc.RotationAtRest = Vector3.zero;
            rc.RotationOffset = (Quaternion.Inverse(head.rotation) * rig.rotation).eulerAngles;
            rc.Locked = true; rc.IsActive = true;

            var l = s.target;
            if (l == null)
            {
                var o = new GameObject("Light");
                Undo.RegisterCreatedObjectUndo(o, "影用ライト");
                o.transform.SetParent(rig, false);
                l = s.target = Undo.AddComponent<Light>(o);
            }
            var fwd = avatar.transform.forward;
            var face = head.position + Vector3.up * 0.08f;
            l.transform.position = face + Quaternion.AngleAxis(-Elevation, Vector3.Cross(Vector3.up, fwd)) * fwd * Distance;
            l.transform.LookAt(face - Vector3.up * 0.06f);
            l.type = LightType.Spot;
            l.lightmapBakeType = LightmapBakeType.Realtime;
            l.renderMode = LightRenderMode.ForcePixel;
            l.shadows = LightShadows.Soft;
            l.shadowStrength = 1;
            l.shadowCustomResolution = 4096;
            l.shadowBias = 0.02f; l.shadowNormalBias = 0; l.shadowNearPlane = NearPlane;
            l.spotAngle = SpotAngle;
            l.color = new Color(1, 0.25f, 0.5f).gamma;      // この色の比率で、シェーダーが影用ライトと見分ける
            l.intensity = 0.005f;
            l.cookie = null;
            l.cullingMask = AvatarLayers | DefaultLayer;     // 編集中はアバターが Default の層にいる。アップロード時に外す
            SetNumber(l, EditNumber(avatar));
            EditorUtility.SetDirty(pc); EditorUtility.SetDirty(rc); EditorUtility.SetDirty(l); EditorUtility.SetDirty(s);
        }

        static Transform Head(GameObject avatar)
        {
            var a = avatar.GetComponent<Animator>();
            return a != null && a.isHuman ? a.GetBoneTransform(HumanBodyBones.Head) : null;
        }

        public static void SetNumber(Light l, int number) { l.range = Range + number * NumberStep; }

        public static bool Is(Material m)
        {
            return m != null && m.shader != null && m.shader.name.StartsWith("HS-Lab/NocturneShader") && m.HasProperty("_SelfShadowID");
        }

        public static List<Material> Materials(GameObject avatar)
        {
            return avatar.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(Is).Distinct().ToList();
        }

        // 編集中の番号: マテリアルに入っている値のうち、いちばん多いもの（ふつうは標準の 8）
        static int EditNumber(GameObject avatar)
        {
            var g = Materials(avatar).GroupBy(m => Mathf.RoundToInt(m.GetFloat("_SelfShadowID"))).OrderByDescending(x => x.Count()).FirstOrDefault();
            return g == null ? 8 : g.Key;
        }

        // アップロードするときの番号: アバター ID から決める（同じアバターならいつも同じ）
        public static int BuildNumber(ShadowLight s, GameObject avatar)
        {
            var p = avatar.GetComponent<VRC.Core.PipelineManager>();
            if (p == null || string.IsNullOrEmpty(p.blueprintId)) return s.spareNumber;
            uint h = 2166136261;
            foreach (var c in p.blueprintId) h = unchecked((h ^ c) * 16777619);
            return (int)(h % 1000);
        }
    }

    [CustomEditor(typeof(ShadowLight))]
    class ShadowLightEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            var s = (ShadowLight)target;
            var desc = s.GetComponentInParent<VRCAvatarDescriptor>(true);
            if (desc == null) { EditorGUILayout.HelpBox("アバターの中に置いてください。", MessageType.Error); return; }
            var avatar = desc.gameObject;
            var mats = ShadowLightTool.Materials(avatar);
            EditorGUILayout.HelpBox("NocturneShader の影を作るライトです。このままアップロードすれば、番号の割り当ても自動で行います。", MessageType.Info);
            if (mats.Count == 0) EditorGUILayout.HelpBox("このアバターには、NocturneShader のマテリアルがまだありません。影は出ません。", MessageType.Warning);
            if (avatar.GetComponentsInChildren<ShadowLight>(true).Length > 1) EditorGUILayout.HelpBox("影用ライトが 2 個以上あります。1 個だけにしてください。", MessageType.Error);

            if (s.menu == null)
                EditorGUILayout.HelpBox("メニューのページがありません。下の「元に戻す」を押すと、作り直します。", MessageType.None);
            else
                EditorGUILayout.HelpBox("メニューの「" + s.menu.name + "」ページで、影のオン・オフと調整ができます。いらない項目は、ヒエラルキーで消してかまいません。", MessageType.None);

            EditorGUILayout.LabelField("アップロード時の番号", ShadowLightTool.BuildNumber(s, avatar).ToString());
            EditorGUILayout.LabelField("NocturneShader のマテリアル", mats.Count + " 個");
            if (GUILayout.Button("移行の画面を開く（衣装の追加など）")) NSMigrateWindow.Open(avatar);
            if (s.converted.Count > 0 && GUILayout.Button("元のシェーダーのマテリアルに戻す"))
                EditorUtility.DisplayDialog("NocturneShader", NSMigrate.Restore(s, avatar) + " 個のメッシュを、移行前のマテリアルに戻しました。もう一度移行するときは、右クリック →「HS-Lab > アバターを NocturneShader に移行する」です。影用ライトもいらないときは、このオブジェクトを消してください。", "OK");
            if (GUILayout.Button("位置と設定を元に戻す"))
            {
                string error;
                if (ShadowLightTool.Attach(avatar, out error) == null) EditorUtility.DisplayDialog("NocturneShader", error, "OK");
            }
        }
    }
}
