// アップロード（ビルド）時に、影用ライトとマテリアルへ番号を入れる NDMF プラグイン。元のアバターとマテリアルは変えない
using System.Collections.Generic;
using System.Linq;
using nadena.dev.ndmf;
using nadena.dev.ndmf.animator;
using UnityEditor;
using UnityEngine;

[assembly: ExportsPlugin(typeof(HoujiSayu.HSLab.NS.NSPlugin))]

namespace HoujiSayu.HSLab.NS
{
    public class NSPlugin : Plugin<NSPlugin>
    {
        public override string QualifiedName => "jp.houjisayu.hs-lab.ns";
        public override string DisplayName => "HS-Lab NocturneShader";

        protected override void Configure()
        {
            InPhase(BuildPhase.Generating).BeforePlugin("nadena.dev.modular-avatar").Run("Build shadow menu", ctx =>
            {
                var s = Find(ctx.AvatarRootObject);
                if (s != null) NSMenu.Build(s, ctx);
            });

            // 衣装の統合やアニメーションの結合が終わった後、AAO の最適化（Optimizing）より前
            InPhase(BuildPhase.Transforming).AfterPlugin("nadena.dev.modular-avatar")
                .WithRequiredExtension(typeof(AnimatorServicesContext), seq => seq.Run("Assign shadow light number", Assign));
        }

        static ShadowLight Find(GameObject avatar)
        {
            // オブジェクトを非表示にしている = 使わない
            return avatar.GetComponentsInChildren<ShadowLight>(true).FirstOrDefault(x => x.gameObject.activeSelf && x.target != null);
        }

        static void Assign(BuildContext ctx)
        {
            var avatar = ctx.AvatarRootObject;
            var services = ctx.Extension<AnimatorServicesContext>();
            var s = Find(avatar);
            int number = -1;
            if (s != null)
            {
                number = ShadowLightTool.BuildNumber(s, avatar);
                ShadowLightTool.SetNumber(s.target, number);
                s.target.shadowNearPlane = ShadowLightTool.NearPlane;       // 前の版で付けたライトも、ほかの人の体が影にならない値にする
                // アップロードする物はアバターだけを照らす。再生モードではアバターが Default の層にいるので、そのままにする
                if (!EditorApplication.isPlayingOrWillChangePlaymode) s.target.cullingMask = ShadowLightTool.AvatarLayers;
                NSMenu.SetDefaults(ctx);
            }

            // 移行ボタンで変換したマテリアルは、アニメーションで差し替える分も変換後の物にする。移行していない場所（今のマテリアルが別のシェーダー）は変えない
            if (s != null && s.converted.Count > 0) services.AnimationIndex.RewriteObjectCurves((b, o) =>
            {
                if (!(o is Material)) return o;
                var go = services.ObjectPathRemapper.GetObjectForPath(b.path);
                var r = go == null ? null : go.GetComponent<Renderer>();
                var slot = System.Text.RegularExpressions.Regex.Match(b.propertyName, "\\[(\\d+)\\]");
                int i = slot.Success ? int.Parse(slot.Groups[1].Value) : -1;
                if (r != null && i >= 0 && i < r.sharedMaterials.Length && !ShadowLightTool.Is(r.sharedMaterials[i])) return o;
                return NSMigrate.Converted(s, (Material)o);
            });

            var animated = NSOptimize.Animated(services);
            var map = new Dictionary<Material, Material>();
            var same = new Dictionary<string, Material>();
            System.Func<Material, Material> convert = m =>
            {
                if (!ShadowLightTool.Is(m)) return m;
                Material n;
                if (map.TryGetValue(m, out n)) return n;
                n = new Material(m) { name = m.name };
                if (number >= 0) n.SetFloat("_SelfShadowID", number);
                NSOptimize.Apply(n, animated);
                var key = NSOptimize.Key(n);
                Material first;
                if (same.TryGetValue(key, out first))
                {
                    Object.DestroyImmediate(n);     // 中身が同じ物は 1 個にまとめる
                    n = first;
                }
                else
                {
                    same[key] = n;
                    ctx.AssetSaver.SaveAsset(n);
                    ObjectRegistry.RegisterReplacedObject(m, n);
                }
                map[m] = n; map[n] = n;
                return n;
            };
            foreach (var r in avatar.GetComponentsInChildren<Renderer>(true)) r.sharedMaterials = r.sharedMaterials.Select(convert).ToArray();
            // アニメーションで差し替えるマテリアルも同じように直す
            services.AnimationIndex.RewriteObjectCurves(o => o is Material ? convert((Material)o) : o);
            if (map.Count > 0) Debug.Log("[HS-Lab NocturneShader] 影用ライトの番号 " + number + "、マテリアル " + map.Keys.Except(same.Values).Count() + " 個 → " + same.Count + " 個");
            foreach (var x in avatar.GetComponentsInChildren<ShadowLight>(true)) Object.DestroyImmediate(x);
        }
    }
}
