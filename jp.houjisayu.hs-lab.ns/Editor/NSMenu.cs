// Expression Menu の「Nocturne」ページ。影用ライトを付けたときに Modular Avatar の部品として置き、
// ダイヤルで動かすアニメーションは、アップロード時に今のマテリアルに合わせて作る
using System.Collections.Generic;
using System.Linq;
using nadena.dev.modular_avatar.core;
using nadena.dev.ndmf;
using nadena.dev.ndmf.animator;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Control = VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu.Control;

namespace HoujiSayu.HSLab.NS
{
    static class NSMenu
    {
        // メニューの名前、同期パラメータ、動かすマテリアルの値、0% と 100% のときの値
        static readonly (string label, string parameter, string property, float min, float max)[] Dials =
        {
            ("Shadow Strength", "Nocturne/Strength", "_SelfShadowStrength", 0, 1),
            ("Shadow Blur", "Nocturne/Blur", "_SelfShadowLight", 0, 0.3f),
            ("Min Brightness", "Nocturne/MinLight", "_MinLight", 0, 0.5f),
        };

        // ---- 影用ライトを付けたとき ----
        public static GameObject Create(ShadowLight s, GameObject avatar)
        {
            var page = Item(s.transform, "Nocturne", Control.ControlType.SubMenu);
            page.MenuSource = SubmenuSource.Children;
            page.gameObject.AddComponent<ModularAvatarMenuInstaller>();
            var parameters = page.gameObject.AddComponent<ModularAvatarParameters>();

            var on = Item(page.transform, "Shadow", Control.ControlType.Toggle);
            on.Control.parameter = new Control.Parameter { name = "Nocturne/Shadow" };
            on.isDefault = true;
            var toggle = on.gameObject.AddComponent<ModularAvatarObjectToggle>();
            var light = new AvatarObjectReference();
            light.Set(s.target.gameObject);
            // Object Toggle は、条件から外れると元の状態（ライトはオン）に戻す。だから「オフのときに消す」と書く
            toggle.Objects = new List<ToggledObject> { new ToggledObject { Object = light, Active = false } };
            toggle.Inverted = true;

            var materials = ShadowLightTool.Materials(avatar);
            foreach (var d in Dials)
            {
                var item = Item(page.transform, d.label, Control.ControlType.RadialPuppet);
                item.Control.subParameters = new[] { new Control.Parameter { name = d.parameter } };
                parameters.parameters.Add(new ParameterConfig
                {
                    nameOrPrefix = d.parameter, remapTo = "", syncType = ParameterSyncType.Float,
                    defaultValue = Start(d, materials), hasExplicitDefaultValue = true, saved = true
                });
            }
            Undo.RegisterCreatedObjectUndo(page.gameObject, "影用ライト");
            return page.gameObject;
        }

        static ModularAvatarMenuItem Item(Transform parent, string name, Control.ControlType type)
        {
            var o = new GameObject(name);       // Modular Avatar はオブジェクトの名前をメニューの名前に使う
            o.transform.SetParent(parent, false);
            var item = o.AddComponent<ModularAvatarMenuItem>();
            item.Control = new Control { name = name, type = type, value = 1, parameter = new Control.Parameter { name = "" } };
            item.isSynced = true; item.isSaved = true; item.automaticValue = false;
            return item;
        }

        // ダイヤルの最初の位置 = マテリアルに入っている値（ばらばらなら、いちばん多い値）
        static float Start((string label, string parameter, string property, float min, float max) d, List<Material> materials)
        {
            float now = materials.Count > 0 ? materials.GroupBy(m => m.GetFloat(d.property)).OrderByDescending(g => g.Count()).First().Key
                : new Material(Shader.Find("HS-Lab/NocturneShader")).GetFloat(d.property);
            return Mathf.InverseLerp(d.min, d.max, now);
        }

        // ---- アップロードするとき ----
        public static void Build(ShadowLight s, BuildContext ctx)
        {
            if (s.menu == null) return;
            var avatar = ctx.AvatarRootObject;
            var materials = ShadowLightTool.Materials(avatar);
            var renderers = avatar.GetComponentsInChildren<Renderer>(true).Where(r => r.sharedMaterials.Any(ShadowLightTool.Is)).ToList();
            var items = avatar.GetComponentsInChildren<ModularAvatarMenuItem>(true);
            var parameters = s.menu.GetComponent<ModularAvatarParameters>();
            foreach (var d in Dials)
            {
                var item = items.FirstOrDefault(x => x.Control != null && x.Control.subParameters != null && x.Control.subParameters.Any(p => p != null && p.name == d.parameter));
                int i = parameters == null ? -1 : parameters.parameters.FindIndex(p => p.nameOrPrefix == d.parameter);
                if (item == null || materials.Count == 0)
                {
                    // ダイヤルを消してあるときは、同期パラメータも使わない
                    if (i >= 0) parameters.parameters.RemoveAt(i);
                    if (item != null) Object.DestroyImmediate(item.gameObject);
                    continue;
                }
                if (i >= 0)
                {
                    var p = parameters.parameters[i];
                    p.defaultValue = Start(d, materials);
                    parameters.parameters[i] = p;
                }
                var tree = new BlendTree { name = d.label, blendType = BlendTreeType.Simple1D, blendParameter = d.parameter, useAutomaticThresholds = false };
                tree.children = new[]
                {
                    new ChildMotion { motion = Clip(ctx, renderers, avatar, d.label + " 0%", d.property, d.min), threshold = 0, timeScale = 1 },
                    new ChildMotion { motion = Clip(ctx, renderers, avatar, d.label + " 100%", d.property, d.max), threshold = 1, timeScale = 1 }
                };
                ctx.AssetSaver.SaveAsset(tree);
                var merge = item.gameObject.AddComponent<ModularAvatarMergeBlendTree>();
                merge.BlendTree = tree;
                merge.PathMode = MergeAnimatorPathMode.Absolute;
            }
        }

        // 同期が届く前でも、ダイヤルの最初の位置で見えるようにする
        public static void SetDefaults(BuildContext ctx)
        {
            var expression = ctx.AvatarDescriptor.expressionParameters;
            if (expression == null) return;
            foreach (var c in ctx.Extension<AnimatorServicesContext>().ControllerContext.GetAllControllers())
                foreach (var d in Dials)
                {
                    AnimatorControllerParameter p;
                    var e = expression.FindParameter(d.parameter);
                    if (e == null || !c.Parameters.TryGetValue(d.parameter, out p)) continue;
                    p.defaultFloat = e.defaultValue;
                    c.SetParameter(d.parameter, p);
                }
        }

        static AnimationClip Clip(BuildContext ctx, List<Renderer> renderers, GameObject avatar, string name, string property, float value)
        {
            var clip = new AnimationClip { name = name };
            foreach (var r in renderers)
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(AnimationUtility.CalculateTransformPath(r.transform, avatar.transform), r.GetType(), "material." + property), AnimationCurve.Constant(0, 1 / 60f, value));
            ctx.AssetSaver.SaveAsset(clip);
            return clip;
        }
    }
}
