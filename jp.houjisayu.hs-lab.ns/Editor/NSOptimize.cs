// アップロード時の軽量化。見た目が変わらないと言い切れることだけを、マテリアルの複製に対して行う
using System.Collections.Generic;
using System.Linq;
using nadena.dev.ndmf.animator;
using UnityEditor;
using UnityEngine;

namespace HoujiSayu.HSLab.NS
{
    public static class NSOptimize
    {
        // その機能を切ってあるときは読まれない画像
        static readonly (string texture, string keyword)[] Textures =
        {
            ("_BumpMap", "_NORMALMAP"), ("_MaskTex", "_MASKMAP"), ("_MaskTex2", "_MASKMAP2"), ("_FaceShadeTex", "_FACESHADE"), ("_MatCapTex", "_MATCAP"), ("_MatCapAddTex", "_MATCAP_ADD"),
            ("_EmissionMap", "_EMISSIONMAP"), ("_EmissionMap2", "_EMISSIONMAP"), ("_OutlineTex", "_OUTLINETEX"),
        };

        // アニメーションで動かしているマテリアルの値の名前（動かしている値は、今の値だけを見て「使っていない」と決めない）
        public static HashSet<string> Animated(AnimatorServicesContext services)
        {
            return new HashSet<string>(services.ControllerContext.GetAllControllers()
                .SelectMany(c => c.AllReachableNodes()).OfType<VirtualClip>().Distinct()
                .SelectMany(c => c.GetFloatCurveBindings())
                .Where(b => b.propertyName.StartsWith("material."))
                .Select(b => b.propertyName.Split('.')[1]));
        }

        // m は複製（元のマテリアルを渡さない）
        public static void Apply(Material m, HashSet<string> animated)
        {
            System.Func<string, bool> still = p => !animated.Contains(p);
            System.Func<string, bool> black = p => still(p) && m.GetColor(p).maxColorComponent <= 0;
            System.Func<string, bool> zero = p => still(p) && m.GetFloat(p) == 0;
            System.Func<string, bool> none = p => m.GetTexture(p) == null;

            // 効果が出ない機能を切る
            if (none("_BumpMap") || zero("_BumpScale")) m.DisableKeyword("_NORMALMAP");
            if (black("_SpecColor2")) m.DisableKeyword("_SPECULAR");
            if (zero("_MatCapAddStrength") || (still("_MatCapAddMode") && (m.GetInt("_MatCapAddMode") == 1 || m.GetInt("_MatCapAddMode") == 2) && (none("_MatCapAddTex") || black("_MatCapAddColor")))) m.DisableKeyword("_MATCAP_ADD");
            if (zero("_MatCapStrength") || (still("_MatCapMode") && m.GetInt("_MatCapMode") == 3 && zero("_MatCapLit") && zero("_MatCapAlbedo") && none("_MatCapTex") && still("_MatCapColor") && (Vector4)m.GetColor("_MatCapColor") == Vector4.one)) m.DisableKeyword("_MATCAP");
            if (zero("_Metallic") && black("_ReflColor")) m.DisableKeyword("_METAL");
            if (black("_BacklightColor")) m.DisableKeyword("_BACKLIGHT");
            if (black("_GlitterColor")) m.DisableKeyword("_GLITTER");
            System.Func<string, bool> adds = p => still(p) && m.GetInt(p) == 1;       // 加算のときだけ「黒 = 何もしない」
            if (black("_EmissionColor2") && adds("_EmissionMode2")) m.SetTexture("_EmissionMap2", null);
            if (none("_EmissionMap") && none("_EmissionMap2")) m.DisableKeyword("_EMISSIONMAP");
            if (black("_EmissionColor") && adds("_EmissionMode") && none("_EmissionMap2")) m.DisableKeyword("_EMISSION");
            if (!m.IsKeywordEnabled("_EMISSION")) m.DisableKeyword("_EMISSIONMAP");
            if (!m.IsKeywordEnabled("_EMISSION") || zero("_AudioLinkStrength")) m.DisableKeyword("_AUDIOLINK");
            bool masked = !black("_RimColor") || (still("_RimMode") && m.GetInt("_RimMode") != 1) || new[] { "_SPECULAR", "_HAIRSPECULAR", "_MATCAP", "_MATCAP_ADD", "_EMISSION", "_METAL", "_BACKLIGHT", "_GLITTER" }.Any(m.IsKeywordEnabled);
            if (none("_MaskTex") || !masked) m.DisableKeyword("_MASKMAP");
            if (none("_MaskTex2") || !m.IsKeywordEnabled("_MASKMAP")) m.DisableKeyword("_MASKMAP2");
            if (!m.IsKeywordEnabled("_METAL")) m.SetTexture("_ReflTex", null);

            // 透明な所がない画像の「切り抜き」は、ふつうの不透明と同じ
            var main = m.GetTexture("_MainTex") as Texture2D;
            bool solid = m.GetTexture("_MainTex") == null || (main != null && !UnityEngine.Experimental.Rendering.GraphicsFormatUtility.HasAlphaChannel(main.graphicsFormat));
            if (solid && still("_Color") && m.GetColor("_Color").a >= 1 && still("_Cutoff") && m.GetFloat("_Cutoff") < 1) m.DisableKeyword("_ALPHATEST_ON");

            // 太さ 0 で、裏側も見えない輪郭線は描かない（描画が 1 回減る）
            if (m.shader.name == "HS-Lab/NocturneShader (Outline)" && zero("_OutlineWidth") && (m.GetFloat("_OutlineDelete") > 0.5f || m.GetFloat("_Cull") == 0))
            {
                int queue = m.renderQueue;
                m.shader = Shader.Find("HS-Lab/NocturneShader");
                m.renderQueue = queue;
            }

            foreach (var t in Textures) if (!m.IsKeywordEnabled(t.keyword)) m.SetTexture(t.texture, null);
            RemoveLeftovers(m);
        }

        // 前に使っていたシェーダーの設定が残っていると、使わない画像までアップロードされる
        static void RemoveLeftovers(Material m)
        {
            var so = new SerializedObject(m);
            foreach (var group in new[] { "m_TexEnvs", "m_Ints", "m_Floats", "m_Colors" })
            {
                var list = so.FindProperty("m_SavedProperties." + group);
                if (list == null) continue;
                for (int i = list.arraySize - 1; i >= 0; i--)
                    if (!m.HasProperty(list.GetArrayElementAtIndex(i).FindPropertyRelative("first").stringValue)) list.DeleteArrayElementAtIndex(i);
            }
            so.FindProperty("m_InvalidKeywords").ClearArray();
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // 名前以外がすべて同じマテリアルは、同じ文字列になる
        public static string Key(Material m)
        {
            var name = m.name;
            m.name = "";
            var key = m.shader.name + "\n" + EditorJsonUtility.ToJson(m);
            m.name = name;
            return key;
        }
    }
}
