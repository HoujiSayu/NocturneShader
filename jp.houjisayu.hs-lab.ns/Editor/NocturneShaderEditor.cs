// NocturneShader: 「透明の種類」の切り替えと、NonToon マテリアルからの変換（元のマテリアルは変えず、複製を作る）
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace HoujiSayu.HSLab.NS
{
public class HSModeDrawer : MaterialPropertyDrawer
{
    static readonly string[] Names = { "不透明", "切り抜き", "半透明", "網点" };
    static readonly string[] Keys = { null, "_ALPHATEST_ON", "_ALPHABLEND_ON", "_DITHER_ON" };

    public override void OnGUI(Rect r, MaterialProperty p, GUIContent label, MaterialEditor e)
    {
        EditorGUI.showMixedValue = p.hasMixedValue;
        EditorGUI.BeginChangeCheck();
        int v = EditorGUI.Popup(r, label.text, (int)p.floatValue, Names);
        if (EditorGUI.EndChangeCheck())
        {
            p.floatValue = v;
            foreach (Material m in p.targets) SetMode(m, v);
        }
        EditorGUI.showMixedValue = false;
    }

    public static void SetMode(Material m, int v)
    {
        m.SetFloat("_Mode", v);
        for (int i = 1; i < Keys.Length; i++) if (i == v) m.EnableKeyword(Keys[i]); else m.DisableKeyword(Keys[i]);
        m.SetFloat("_SrcBlend", (float)(v == 2 ? BlendMode.SrcAlpha : BlendMode.One));
        m.SetFloat("_DstBlend", (float)(v == 2 ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
        m.SetFloat("_AlphaToMask", v == 1 ? 1 : 0);
        m.renderQueue = v == 0 ? -1 : v == 2 ? (int)RenderQueue.Transparent : (int)RenderQueue.AlphaTest;
        m.SetOverrideTag("RenderType", v == 0 ? "" : v == 2 ? "Transparent" : "TransparentCutout");
        m.SetOverrideTag("VRCFallback", v == 0 ? "Toon" : v == 2 ? "ToonTransparent" : "ToonCutout");
    }
}

public static class NocturneShaderConverter
{
    const string P = "_jp_lilxyzw_nontoon_", H = "_houjisayu_nontoon_";

    [MenuItem("Assets/NocturneShader/NonToon から変換（複製を作る）")]
    static void ConvertSelected()
    {
        foreach (var o in Selection.objects)
        {
            var s = o as Material;
            if (s == null || !s.HasProperty("_SharedGradients")) continue;
            var path = AssetDatabase.GetAssetPath(s);
            var dst = AssetDatabase.GenerateUniqueAssetPath(Path.GetDirectoryName(path) + "/" + s.name.Replace(" (NonToon)", "") + " (NocturneShader).mat");
            AssetDatabase.CreateAsset(Convert(s), dst);
        }
    }

    public static Material Convert(Material s)
    {
        bool outline = s.GetFloat("_OutlineWidth") > 0;
        var m = new Material(Shader.Find(outline ? "HS-Lab/NocturneShader (Outline)" : "HS-Lab/NocturneShader")) { name = s.name.Replace(" (NonToon)", "") + " (NocturneShader)" };
        int mode = s.GetInteger("_RenderingMode");
        HSModeDrawer.SetMode(m, mode);
        foreach (var n in new[] { "_Cull", "_ZWrite", "_SrcBlend", "_DstBlend", "_AlphaToMask", "_StencilRef", "_StencilComp", "_StencilPass" }) m.SetFloat(n, s.GetFloat(n));
        m.renderQueue = s.renderQueue;
        m.SetFloat("_Cutoff", s.GetFloat("_Cutoff"));

        m.SetTexture("_MainTex", s.GetTexture("_BaseTexture"));
        m.SetTexture("_BumpMap", s.GetTexture("_NormalMap")); m.SetFloat("_BumpScale", s.GetFloat("_NormalScale"));
        Key(m, "_NORMALMAP", "_UseBump", s.GetTexture("_NormalMap") != null);
        m.SetTexture("_MaskTex", s.GetTexture("_SharedMask"));
        Key(m, "_MASKMAP", "_UseMask", s.GetTexture("_SharedMask") != null);
        m.SetTexture("_RampTex", s.GetTexture("_SharedGradients"));
        m.SetFloat("_ShadeRamp", Mathf.Max(0, s.GetInteger(P + "shade_ShadeGradientIndex")));
        int edge = s.GetInteger(P + "rimshade_RimShadeGradientIndex");
        Key(m, "_EDGESHADE", "_UseEdge", edge >= 0); m.SetFloat("_EdgeRamp", Mathf.Max(0, edge));

        m.SetFloat("_LightBoost", s.GetFloat(P + "lighten_LightBoost"));
        if (s.HasProperty(H + "minlight_MinLight")) m.SetFloat("_MinLight", Mathf.Max(0.1f, s.GetFloat(H + "minlight_MinLight"))); // 元の値が暗すぎるときは標準まで上げる

        m.SetColor("_RimColor", s.GetColor(P + "rimlight_RimLightColor"));
        var rr = s.GetVector(P + "rimlight_RimLightRange"); m.SetFloat("_RimStart", rr.x); m.SetFloat("_RimEnd", rr.y);
        m.SetInt("_MaskRim", s.GetInteger(P + "rimlight_RimLightMaskChannel"));

        var sc = s.GetColor(P + "specular_SpecularColor");
        Key(m, "_SPECULAR", "_UseSpecular", sc.maxColorComponent > 0);
        m.SetColor("_SpecColor2", sc); m.SetFloat("_SpecAlbedo", s.GetFloat(P + "specular_SpecularMultiplyAlbedo")); m.SetFloat("_Roughness", Mathf.Max(0.05f, s.GetFloat("_Roughness")));
        m.SetInt("_MaskGloss", s.GetInteger(P + "specular_SpecularMaskChannel"));

        int hair = s.GetInteger(P + "hairspecular_HairSpecularGradientIndex");
        Key(m, "_HAIRSPECULAR", "_UseHair", hair >= 0); m.SetFloat("_HairRamp", Mathf.Max(0, hair));
        if (hair >= 0) { m.SetFloat("_SelfShadowOffset", 0.001f); m.SetFloat("_SelfShadowReach", 0); }   // 髪は影を落とす側: ほとんどずらさない
         m.SetFloat("_HairAlbedo", s.GetFloat(P + "hairspecular_HairSpecularMultiplyAlbedo"));

        bool mc = s.GetInteger(P + "matcaps_Enable") == 1;
        var mt = s.GetTexture(P + "matcaps_MatCapMultiply"); var mcol = s.GetColor(P + "matcaps_MatCapMultiplyColor");
        var at = s.GetTexture(P + "matcaps_MatCapAdd"); var acol = s.GetColor(P + "matcaps_MatCapAddColor");
        Key(m, "_MATCAP", "_UseMatCap", mc && (mt != null || mcol != Color.white));
        m.SetTexture("_MatCapTex", mt); m.SetColor("_MatCapColor", mcol); m.SetInt("_MaskMatCap", s.GetInteger(P + "matcaps_MatCapMultiplyMaskChannel"));
        Key(m, "_MATCAP_ADD", "_UseMatCapAdd", mc && at != null && acol.maxColorComponent > 0);
        m.SetTexture("_MatCapAddTex", at); m.SetColor("_MatCapAddColor", acol); m.SetInt("_MaskMatCapAdd", s.GetInteger(P + "matcaps_MatCapAddMaskChannel"));

        if (s.HasProperty(H + "emission_Enable") && s.GetInteger(H + "emission_Enable") == 1)
        {
            Key(m, "_EMISSION", "_UseEmission", true);
            // 変換先は HDR の色（リニアのまま使われる）なので、リニアに直して強さを掛ける
            m.SetColor("_EmissionColor", s.GetColor(H + "emission_EmissionColor").linear * s.GetFloat(H + "emission_EmissionStrength"));
            m.SetFloat("_EmissionAlbedo", s.GetFloat(H + "emission_EmissionMultiplyAlbedo"));
            m.SetInt("_MaskEmission", s.GetInteger(H + "emission_EmissionMaskChannel"));
            var e1 = s.GetTexture(H + "emission_EmissionMap"); var e2 = s.GetTexture(H + "emission_Emission2ndMap");
            float s2 = s.GetFloat(H + "emission_Emission2ndStrength");
            Key(m, "_EMISSIONMAP", "_UseEmissionMap", e1 != null || (e2 != null && s2 > 0));
            m.SetTexture("_EmissionMap", e1); m.SetTexture("_EmissionMap2", s2 > 0 ? e2 : null);
            m.SetColor("_EmissionColor2", s.GetColor(H + "emission_Emission2ndColor").linear * s2);
        }

        if (outline) { m.SetColor("_OutlineColor", s.GetColor("_OutlineColor")); m.SetFloat("_OutlineWidth", s.GetFloat("_OutlineWidth")); }
        m.SetFloat("_WorldShadowOffset", s.GetFloat("_NTShadowBias"));
        return m;
    }

    static void Key(Material m, string key, string prop, bool on)
    {
        m.SetFloat(prop, on ? 1 : 0);
        if (on) m.EnableKeyword(key); else m.DisableKeyword(key);
    }
}
}
