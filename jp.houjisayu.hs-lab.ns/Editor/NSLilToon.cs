// lilToon のマテリアルを NocturneShader に変換する。影の色はグラデーション 1 枚に、マスクは 1 枚の画像にまとめ、色の調整や重ねた画像は 1 枚に焼き込む
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace HoujiSayu.HSLab.NS
{
    public static class NSLilToon
    {
        static readonly Color DefaultShade = new Color(0.82f, 0.76f, 0.85f);     // lilToon の標準の影の色

        public static bool Is(Material m)
        {
            return m.shader != null && m.shader.name.Contains("lilToon") && m.HasProperty("_MainTex") && m.HasProperty("_UseShadow");
        }

        // 変換できない種類なら理由を返す
        public static string Unsupported(Material m)
        {
            var n = m.shader.name;
            int multi = n.Contains("Multi") ? (int)F(m, "_TransparentMode") : 0;
            if (n.Contains("Fur") || multi == 4 || multi == 5) return "ファー";
            if (n.Contains("Gem") || multi == 6) return "宝石";
            if (n.Contains("Refraction") || multi == 3) return "屈折";
            if (n.Contains("FakeShadow")) return "疑似影";
            if (n.Contains("Overlay")) return "オーバーレイ";
            return null;
        }

        public static Material Convert(Material s, string folder, ICollection<string> notes)
        {
            var shader = s.shader.name;
            bool multi = shader.Contains("Multi");
            bool outline = (multi ? On(s, "_UseOutline") : shader.Contains("Outline"));     // 太さ 0 でも、すき間から見える裏側を線の色で塗る働きがある
            if (F(s, "_OutlineWidth") <= 0 && (On(s, "_OutlineDeleteMesh") || F(s, "_Cull", 2) == 0)) outline = false;
            int mode = multi ? Mathf.Clamp((int)F(s, "_TransparentMode"), 0, 2) : shader.Contains("Cutout") ? 1 : shader.Contains("Transparent") ? 2 : 0;
            var name = Regex.Replace(s.name, " \\(lilToon\\)$", "");
            var m = new Material(Shader.Find(outline ? "HS-Lab/NocturneShader (Outline)" : "HS-Lab/NocturneShader")) { name = name + " (NocturneShader)" };
            HSModeDrawer.SetMode(m, mode);
            foreach (var p in new[] { "_Cull", "_ZWrite", "_StencilRef", "_StencilComp", "_StencilPass" }) if (s.HasProperty(p)) m.SetFloat(p, F(s, p));
            m.renderQueue = s.renderQueue;
            m.SetFloat("_Cutoff", Mathf.Clamp01(F(s, "_Cutoff", 0.5f)));

            // 色と画像
            m.SetTexture("_MainTex", Main(s, folder, name, mode));
            m.SetTextureScale("_MainTex", s.GetTextureScale("_MainTex")); m.SetTextureOffset("_MainTex", s.GetTextureOffset("_MainTex"));
            m.SetColor("_Color", s.GetColor("_Color"));
            var bump = On(s, "_UseBumpMap") ? T(s, "_BumpMap") : null;
            m.SetTexture("_BumpMap", bump); m.SetFloat("_BumpScale", F(s, "_BumpScale", 1)); Key(m, "_NORMALMAP", "_UseBump", bump != null);
            m.SetFloat("_BumpShade", F(s, "_ShadowNormalStrength", 1)); m.SetFloat("_BumpMatCap", F(s, "_MatCapNormalStrength", 1)); m.SetFloat("_BumpRim", F(s, "_RimNormalStrength", 1)); m.SetFloat("_BumpSpec", F(s, "_SpecularNormalStrength", 1));
            m.SetFloat("_MinLight", Mathf.Clamp01(F(s, "_LightMinLimit"))); m.SetFloat("_LightMax", Mathf.Clamp(F(s, "_LightMaxLimit", 1), 0.01f, 4));
            if (s.HasProperty("_LightDirectionOverride")) { var v = s.GetVector("_LightDirectionOverride"); if (((Vector3)v).sqrMagnitude > 1e-9f) m.SetVector("_DarkDir", v); }
            if (On(s, "_UseShadow") && F(s, "_ShadowMaskType") == 2 && T(s, "_ShadowStrengthMask") != null)
            {
                m.SetTexture("_FaceShadeTex", T(s, "_ShadowStrengthMask")); m.SetFloat("_FaceShadeTilt", F(s, "_ShadowFlatBlur")); Key(m, "_FACESHADE", "_UseFaceShade", true);
            }
            m.SetFloat("_ShadeSun", 1); m.SetFloat("_SelfShadowForm", 0); m.SetFloat("_LightMono", F(s, "_MonochromeLighting")); m.SetFloat("_Unlit", F(s, "_AsUnlit"));
            m.SetFloat("_BackShade", F(s, "_BackfaceForceShadow")); m.SetFloat("_BackFlip", F(s, "_FlipNormal") > 0.5f ? 1 : 0); m.SetFloat("_ShadeEnv", On(s, "_UseShadow") ? F(s, "_ShadowEnvStrength") : 0); if (s.HasProperty("_BackfaceColor")) m.SetColor("_BackColor", s.GetColor("_BackfaceColor"));

            // 影の色と、縁の暗さ
            bool edge = On(s, "_UseRimShade");
            var ramp = Ramp(s, edge);
            Save(ramp, folder, name + "_Ramp.asset");
            m.SetTexture("_RampTex", ramp); m.SetFloat("_ShadeRamp", 0); m.SetFloat("_EdgeRamp", 1);
            Key(m, "_EDGESHADE", "_UseEdge", edge);

            var masks = new Masks();

            // 発光
            bool e1 = On(s, "_UseEmission"), e2 = On(s, "_UseEmission2nd");
            if (e1 || e2)
            {
                Key(m, "_EMISSION", "_UseEmission", true);
                Texture[] maps = { null, null };
                m.SetColor("_EmissionColor", Color.black);
                var used = new[] { "_Emission", "_Emission2nd" }.Where(p => On(s, "_Use" + p.Substring(1))).ToArray();     // 2 番だけを使うマテリアルは、1 番として引き継ぐ
                m.SetFloat("_EmissionLit", F(s, used[0] + "Fluorescence"));
                for (int i = 0; i < used.Length; i++)
                {
                    var p = used[i]; var to = i == 0 ? "" : "2"; var c = s.GetColor(p + "Color");
                    maps[i] = T(s, p + "Map"); var limit = T(s, p + "BlendMask");
                    int mode1 = (int)F(s, p + "BlendMode", 1); float k = c.a * F(s, p + "Blend", 1);
                    var blink = s.HasProperty(p + "Blink") ? s.GetVector(p + "Blink") : Vector4.zero;
                    if (blink.x > 0) { k *= 1 - 0.5f * Mathf.Clamp01(blink.x); if (blink.x > 0.05f) notes.Add(s.name + ": 発光の点滅は止まり、平均の明るさになります"); }
                    if (On(s, p + "UseGrad") && T(s, p + "GradTex") != null) { var g = Average(T(s, p + "GradTex"), false); c.r *= g.x; c.g *= g.y; c.b *= g.z; notes.Add(s.name + ": 発光の色の変化は止まり、平均の色になります"); }
                    m.SetInt("_EmissionMode" + to, mode1); m.SetFloat("_EmissionStrength" + to, mode1 == 1 ? 1 : Mathf.Clamp01(k));
                    c *= mode1 == 1 ? k : 1; c.a = 1; m.SetColor("_EmissionColor" + to, c);
                    if (i == 0) { m.SetFloat("_EmissionAlbedo", F(s, p + "MainStrength")); m.SetInt("_MaskEmission", masks.Add(limit, 1)); }
                    else if (limit != null) maps[i] = SaveTexture(Bake(maps[i] ?? Texture2D.whiteTexture, limit, 1, b => b.SetTexture("_T0", limit)), folder, name + "_Emission2", true);
                    else if (maps[i] == null) maps[i] = SaveTexture(White(), folder, name + "_Emission2", true);
                }
                if (On(s, "_UseAudioLink") && (On(s, "_AudioLink2Emission") || On(s, "_AudioLink2Emission2nd")))
                {
                    Key(m, "_AUDIOLINK", "_UseAudioLink", true);
                    m.SetFloat("_AudioLinkBand", Mathf.Clamp(Mathf.Floor(s.GetVector("_AudioLinkUVParams").w * 4), 0, 3));
                    var idle = s.GetVector("_AudioLinkDefaultValue");       // AudioLink が無い所での明るさと点滅
                    var way = s.GetVector("_AudioLinkUVParams"); int uvMode = (int)F(s, "_AudioLinkUVMode");
                    if (uvMode >= 3) m.SetFloat("_AudioLinkIdle", Mathf.Clamp01(idle.x * (1 - 0.5f * Mathf.Clamp01(idle.y))));     // マスクや位置で流す形は引き継げないので、平均の明るさにする
                    else
                    {
                        m.SetFloat("_AudioLinkIdle", Mathf.Clamp01(idle.x)); m.SetVector("_AudioLinkPulse", new Vector4(idle.y, idle.z, idle.w, 0));
                        var wave = new Vector4(0, 0, way.y, uvMode == 1 ? way.x : 0);
                        if (uvMode == 2)
                        {
                            // UV の真ん中を中心に回した横の位置で流す。_MainTex のタイリングの分は戻しておく
                            float dx = Mathf.Cos(way.z) * way.x, dy = -Mathf.Sin(way.z) * way.x; var tile = s.GetTextureScale("_MainTex"); var shift = s.GetTextureOffset("_MainTex");
                            wave.x = Mathf.Abs(tile.x) > 1e-4f ? dx / tile.x : 0; wave.y = Mathf.Abs(tile.y) > 1e-4f ? dy / tile.y : 0;
                            wave.z += way.x * 0.5f - (dx + dy) * 0.5f - wave.x * shift.x - wave.y * shift.y;
                        }
                        m.SetVector("_AudioLinkWave", wave);
                    }
                }
                Key(m, "_EMISSIONMAP", "_UseEmissionMap", maps[0] != null || maps[1] != null);
                m.SetTexture("_EmissionMap", maps[0]); m.SetTexture("_EmissionMap2", maps[1]);
            }

            // マットキャップは 2 枚とも、重ね方も含めてそのまま引き継ぐ
            foreach (var p in new[] { "MatCap", "MatCap2nd" })
            {
                if (!On(s, "_Use" + p)) continue;
                var to = p == "MatCap" ? "_MatCap" : "_MatCapAdd";
                var color = s.GetColor("_" + p + "Color");
                Key(m, p == "MatCap" ? "_MATCAP" : "_MATCAP_ADD", "_Use" + to.Substring(1), true);
                m.SetTexture(to + "Tex", MatCap(s, "_" + p, folder, name)); m.SetColor(to + "Color", Opaque(color));
                m.SetFloat(to + "Strength", Mathf.Clamp01(F(s, "_" + p + "Blend", 1) * color.a)); m.SetInt(to + "Mode", (int)F(s, "_" + p + "BlendMode", 1));
                m.SetFloat(to + "Shade", On(s, "_UseShadow") ? F(s, "_" + p + "ShadowMask") : 0); m.SetFloat(to + "Lit", F(s, "_" + p + "EnableLighting", 1)); m.SetFloat(to + "Albedo", F(s, "_" + p + "MainStrength"));
                m.SetInt("_Mask" + to.Substring(1), masks.Add(T(s, "_" + p + "BlendMask"), 1));
            }

            // 輪郭の光
            if (On(s, "_UseRim"))
            {
                var c = s.GetColor("_RimColor"); float border = F(s, "_RimBorder", 0.5f), blur = F(s, "_RimBlur", 0.65f);
                m.SetColor("_RimColor", (int)F(s, "_RimBlendMode", 1) == 1 ? Scaled(c, c.a) : Opaque(c));
                m.SetFloat("_RimPower", Mathf.Max(0.01f, F(s, "_RimFresnelPower", 3.5f))); m.SetFloat("_RimStart", Mathf.Clamp01(border - blur * 0.5f)); m.SetFloat("_RimEnd", Mathf.Clamp01(border + blur * 0.5f));
                m.SetFloat("_RimAlbedo", F(s, "_RimMainStrength")); m.SetFloat("_RimDir", F(s, "_RimDirStrength")); m.SetFloat("_RimShade", On(s, "_UseShadow") ? F(s, "_RimShadowMask") : 0); m.SetFloat("_RimLit", F(s, "_RimEnableLighting", 1));
                m.SetInt("_RimMode", (int)F(s, "_RimBlendMode", 1)); m.SetInt("_MaskRim", masks.Add(T(s, "_RimColorTex"), (int)F(s, "_RimBlendMode", 1) == 1 ? 1 : c.a));
            }
            else m.SetColor("_RimColor", Color.black);

            // 逆光ライト
            if (On(s, "_UseBacklight"))
            {
                var c = s.GetColor("_BacklightColor"); float border = F(s, "_BacklightBorder", 0.35f), blur = F(s, "_BacklightBlur", 0.05f);
                Key(m, "_BACKLIGHT", "_UseBacklight", true);
                m.SetColor("_BacklightColor", c.linear * c.a); m.SetFloat("_BacklightAlbedo", F(s, "_BacklightMainStrength")); m.SetFloat("_BacklightPower", F(s, "_BacklightDirectivity", 5)); m.SetFloat("_BacklightView", F(s, "_BacklightViewStrength", 1));
                m.SetFloat("_BacklightStart", Mathf.Clamp01(border - blur * 0.5f)); m.SetFloat("_BacklightEnd", Mathf.Clamp01(border + blur * 0.5f)); m.SetInt("_MaskBacklight", masks.Add(T(s, "_BacklightColorTex"), 1));
            }

            // ツヤ・金属・映り込み
            if (On(s, "_UseReflection"))
            {
                var c = s.GetColor("_ReflectionColor"); float metal = Mathf.GammaToLinearSpace(F(s, "_Metallic")), base0 = Mathf.GammaToLinearSpace(F(s, "_Reflectance", 0.04f));      // lilToon では、この 2 つは色と同じ補正をかけてから使われる
                bool mirror = On(s, "_ApplyReflection"), gloss = F(s, "_ApplySpecular", 1) > 0.5f;
                int mask = masks.Add(T(s, "_ReflectionColorTex"), 1), smooth = masks.Add(T(s, "_SmoothnessTex"), 1);
                m.SetInt("_MaskGloss", mask); m.SetInt("_MaskSmooth", smooth);
                bool metalOn = mirror || metal > 0.01f;
                if (metalOn)
                {
                    Key(m, "_METAL", "_UseMetal", true);
                    m.SetFloat("_Metallic", metal); m.SetFloat("_Smoothness", F(s, "_Smoothness", 1)); m.SetFloat("_Reflectance", base0);
                    m.SetColor("_ReflColor", mirror ? Scaled(c, c.a) : Color.black);
                    m.SetInt("_MaskMetal", masks.Add(T(s, "_MetallicGlossMap"), 1));
                    if (mirror)
                    {
                        m.SetFloat("_ReflOwn", F(s, "_ReflectionCubeOverride")); m.SetTexture("_ReflTex", T(s, "_ReflectionCubeTex")); m.SetFloat("_ReflTexLit", F(s, "_ReflectionCubeEnableLighting", 1));
                        if (s.HasProperty("_ReflectionCubeColor")) m.SetColor("_ReflTexColor", s.GetColor("_ReflectionCubeColor"));
                    }
                }
                if (gloss && c.a > 0)
                {
                    Key(m, "_SPECULAR", "_UseSpecular", true);
                    float rough = 1 - F(s, "_Smoothness", 1), border = F(s, "_SpecularBorder", 0.5f), blur = F(s, "_SpecularBlur");
                    bool toon = On(s, "_SpecularToon");
                    // 塗りのツヤは色をそのまま足す。写実的なツヤは反射の強さ（標準 0.04）も掛かる（金属を使うときはシェーダー側で掛ける）
                    m.SetColor("_SpecColor2", Scaled(c, toon || metalOn ? c.a : c.a * base0 / 0.04f));
                    m.SetFloat("_SpecAlbedo", 0);
                    m.SetFloat("_Roughness", Mathf.Clamp(toon ? rough : rough * rough, 0.05f, 1));
                    m.SetFloat("_SpecToon", toon ? 1 : 0); m.SetFloat("_SpecStart", Mathf.Clamp01(border - blur * 0.5f)); m.SetFloat("_SpecEnd", Mathf.Clamp01(border + blur * 0.5f)); m.SetFloat("_SpecLight", 1);
                }
            }

            // ラメ
            if (On(s, "_UseGlitter"))
            {
                var c = s.GetColor("_GlitterColor");
                Key(m, "_GLITTER", "_UseGlitter", true);
                m.SetColor("_GlitterColor", c.linear * c.a); m.SetFloat("_GlitterAlbedo", F(s, "_GlitterMainStrength")); m.SetFloat("_GlitterLit", F(s, "_GlitterEnableLighting", 1));
                m.SetVector("_GlitterTile", s.GetVector("_GlitterParams1")); m.SetVector("_GlitterMove", s.GetVector("_GlitterParams2"));
                m.SetFloat("_GlitterRandom", F(s, "_GlitterScaleRandomize")); m.SetFloat("_GlitterShade", On(s, "_UseShadow") ? F(s, "_GlitterShadowMask") : 0); m.SetFloat("_GlitterPower", F(s, "_GlitterPostContrast", 1)); m.SetFloat("_GlitterSense", F(s, "_GlitterSensitivity", 0.25f)); m.SetInt("_MaskGlitter", masks.Add(T(s, "_GlitterColorTex"), 1));
                var shape = On(s, "_GlitterApplyShape") ? T(s, "_GlitterShapeTex") : null;
                if (shape != null) { var g = Average(shape, true); var k = c.linear * c.a; m.SetColor("_GlitterColor", new Color(k.r * g.x, k.g * g.y, k.b * g.z)); }       // 形の画像の分だけ、全体の明るさをそろえる
                if (shape != null) notes.Add(s.name + ": ラメの粒の形の画像は、丸い粒になります");
            }

            if (outline) Outline(s, m, folder, name);

            if (masks.Needed)
            {
                m.SetTexture("_MaskTex", SaveTexture(masks.Bake(0), folder, name + "_Mask", false));
                if (masks.Second) { m.SetTexture("_MaskTex2", SaveTexture(masks.Bake(4), folder, name + "_Mask2", false)); Key(m, "_MASKMAP2", "_UseMask2", true); }
                Key(m, "_MASKMAP", "_UseMask", true);
                if (masks.Full) notes.Add(s.name + ": マスクの種類が多いので、一部を外しました");
            }

            var lost = new[] { ("_UseParallax", "視差"), ("_UseBump2ndMap", "2 枚目のノーマルマップ"), ("_AudioLink2EmissionGrad", "AudioLink の色変化"), ("_AudioLink2Vertex", "AudioLink で動く形"), ("_UDIMDiscardCompile", "UDIM で消す機能"), ("_IDMaskCompile", "番号で消す機能") }
                .Where(x => On(s, x.Item1)).Select(x => x.Item2).ToList();
            if (s.HasProperty("_DissolveParams") && s.GetVector("_DissolveParams").x > 0) lost.Add("Dissolve");
            if (s.HasProperty("_MainTex_ScrollRotate") && s.GetVector("_MainTex_ScrollRotate") != Vector4.zero) lost.Add("画像のスクロール");
            if (On(s, "_UseReflection") && On(s, "_UseAnisotropy")) lost.Add("異方性のツヤ（ふつうのツヤになる）");
            if (s.HasProperty("_DistanceFade") && s.GetVector("_DistanceFade").z > 0) lost.Add("距離で色を変える機能");
            if (On(s, "_UseMatCap") && On(s, "_MatCapCustomNormal") || On(s, "_UseMatCap2nd") && On(s, "_MatCap2ndCustomNormal")) lost.Add("マットキャップ専用のノーマルマップ");
            if (new[] { "_Emission", "_Emission2nd" }.Any(p => On(s, "_Use" + p.Substring(1)) && s.HasProperty(p + "Map_ScrollRotate") && s.GetVector(p + "Map_ScrollRotate") != Vector4.zero)) lost.Add("発光のスクロール");
            if (On(s, "_UseShadow") && F(s, "_ShadowMaskType") == 1 && T(s, "_ShadowStrengthMask") != null) lost.Add("顔の陰を平らにする画像");
            if (lost.Count > 0) notes.Add(s.name + ": 引き継げない効果 = " + string.Join("、", lost));
            return m;
        }

        // ---- 画像 ----

        // 色の調整・重ねた画像・透明度のマスクがあれば 1 枚に焼き込む。なければ元の画像をそのまま使う
        static Texture Main(Material s, string folder, string name, int mode)
        {
            var src = T(s, "_MainTex");
            bool color = (s.HasProperty("_MainTexHSVG") && s.GetVector("_MainTexHSVG") != new Vector4(0, 1, 1, 1)) || F(s, "_MainGradationStrength") > 0 || On(s, "_UseMain2ndTex") || On(s, "_UseMain3rdTex");
            bool alpha = mode > 0 && F(s, "_AlphaMaskMode") > 0;
            var baker = color ? Shader.Find("Hidden/ltsother_baker") : null;
            bool ao = On(s, "_UseShadow") && T(s, "_ShadowBorderMask") != null && F(s, "_ShadowStrength", 1) > 0;
            if (baker == null && !alpha && !ao) return src;

            Texture now = src != null ? src : Texture2D.whiteTexture;
            RenderTexture step = null;
            if (baker != null)
            {
                var b = new Material(baker);
                b.CopyPropertiesFromMaterial(s);
                b.shaderKeywords = new string[0];
                b.SetColor("_Color", Color.white);      // 色はマテリアル側に残す
                b.SetTextureScale("_MainTex", Vector2.one); b.SetTextureOffset("_MainTex", Vector2.zero);
                var size = new[] { src, On(s, "_UseMain2ndTex") ? T(s, "_Main2ndTex") : null, On(s, "_UseMain3rdTex") ? T(s, "_Main3rdTex") : null }.Where(x => x != null).Select(x => x.width).DefaultIfEmpty(1024).Max();
                step = Target(Mathf.Min(4096, size), now.height * Mathf.Min(4096, size) / Mathf.Max(1, now.width), true);
                Graphics.Blit(now, step, b, 0);
                Object.DestroyImmediate(b);
                now = step;
            }
            if (ao)
            {
                var b = AlwaysShaded(s);
                if (Changes(now, b))
                {
                    var next = Target(now.width, now.height, true);
                    Graphics.Blit(now, next, b, 3);
                    if (step != null) RenderTexture.ReleaseTemporary(step);
                    now = step = next;
                }
                Object.DestroyImmediate(b);
                if (step == null && !alpha) return src;
            }
            Texture2D result;
            if (alpha)
                result = Bake(now, T(s, "_AlphaMask"), 2, b =>
                {
                    b.SetTexture("_AlphaMask", T(s, "_AlphaMask") ?? Texture2D.whiteTexture);
                    b.SetTextureScale("_AlphaMask", s.GetTextureScale("_AlphaMask")); b.SetTextureOffset("_AlphaMask", s.GetTextureOffset("_AlphaMask"));
                    foreach (var p in new[] { "_AlphaMaskMode", "_AlphaMaskScale", "_AlphaMaskValue" }) b.SetFloat(p, F(s, p));
                });
            else result = Read(step, true);
            if (step != null) RenderTexture.ReleaseTemporary(step);
            return SaveTexture(result, folder, name + "_Main", true);
        }

        // いつも影にする場所の画像（lilToon の AO マスク）を、元の画像に焼き込む準備
        static Material AlwaysShaded(Material s)
        {
            var b = new Material(Shader.Find("Hidden/HS-Lab/NSBake"));
            b.SetTexture("_T0", T(s, "_ShadowBorderMask"));
            b.SetTexture("_T1", F(s, "_ShadowMaskType") == 0 ? T(s, "_ShadowStrengthMask") ?? Texture2D.whiteTexture : Texture2D.whiteTexture);
            bool own = F(s, "_ShadowColorType") != 1;
            int i = 1;
            foreach (var n in new[] { "", "2nd", "3rd" })
            {
                b.SetTexture("_Shade" + i, (own ? T(s, "_Shadow" + n + "ColorTex") : null) ?? Texture2D.blackTexture);     // blackTexture は不透明度も 0
                Vector4 c = Linear(s.HasProperty("_Shadow" + n + "Color") ? s.GetColor("_Shadow" + n + "Color") : Color.white); c.w = i == 1 ? 1 : Alpha(s, "_Shadow" + n + "Color");
                b.SetVector("_ShadeColor" + i, c);
                float border = F(s, "_Shadow" + n + "Border"), blur = F(s, "_Shadow" + n + "Blur");
                b.SetVector("_ShadeEdge" + i, new Vector4(Mathf.Clamp01(border - blur * 0.5f), Mathf.Clamp01(border + blur * 0.5f), Mathf.Clamp01(border - blur * 0.5f - F(s, "_ShadowBorderRange")), 0));
                i++;
            }
            b.SetVector("_AOShift", s.HasProperty("_ShadowAOShift") ? s.GetVector("_ShadowAOShift") : new Vector4(1, 0, 1, 0));
            b.SetVector("_AOShift2", s.HasProperty("_ShadowAOShift2") ? s.GetVector("_ShadowAOShift2") : new Vector4(1, 0, 0, 0));
            b.SetVector("_ShadeLine", s.HasProperty("_ShadowBorderColor") ? (Vector4)Linear(s.GetColor("_ShadowBorderColor")) : Vector4.zero);
            Vector4 whole = Linear(s.GetColor("_Color")); b.SetVector("_Whole", whole);
            b.SetVector("_ShadeOption", new Vector4(F(s, "_ShadowStrength", 1), F(s, "_ShadowMainStrength"), F(s, "_ShadowPostAO"), 0));
            return b;
        }

        // 焼き込んでも見た目が変わらないなら、画像を増やさない
        static bool Changes(Texture now, Material b)
        {
            const int N = 256;
            RenderTexture x = Target(N, N, true), y = Target(N, N, true);
            Graphics.Blit(now, x); Graphics.Blit(now, y, b, 3);
            Texture2D p = Read(x, true), q = Read(y, true);
            RenderTexture.ReleaseTemporary(x); RenderTexture.ReleaseTemporary(y);
            var c = p.GetPixels32(); var d = q.GetPixels32();
            Object.DestroyImmediate(p); Object.DestroyImmediate(q);
            int n = 0;
            for (int i = 0; i < c.Length; i++) if (c[i].a > 8 && Mathf.Abs(c[i].r - d[i].r) + Mathf.Abs(c[i].g - d[i].g) + Mathf.Abs(c[i].b - d[i].b) > 15) n++;
            return n > N * N / 2000;
        }

        // マットキャップの画像。ぼかし・拡大の設定があるときだけ、かけた後の画像を作る
        static Texture MatCap(Material s, string p, string folder, string name)
        {
            var t = T(s, p + "Tex");
            if (t == null) return Texture2D.whiteTexture;
            float lod = F(s, p + "Lod"); var scale = s.GetTextureScale(p + "Tex"); var offset = s.GetTextureOffset(p + "Tex");
            if (lod <= 0 && scale == Vector2.one && offset == Vector2.zero) return t;
            var b = new Material(Shader.Find("Hidden/HS-Lab/NSBake"));
            b.SetVector("_Cap", new Vector4(scale.x, scale.y, offset.x, offset.y)); b.SetFloat("_CapLod", lod);
            int size = Mathf.Clamp(t.width, 32, 512);
            var rt = Target(size, size, true);
            Graphics.Blit(t, rt, b, 4);
            var r = Read(rt, true);
            RenderTexture.ReleaseTemporary(rt); Object.DestroyImmediate(b);
            return SaveTexture(r, folder, name + p, true, true);
        }

        static void Outline(Material s, Material m, string folder, string name)
        {
            var c = s.GetColor("_OutlineColor");
            m.SetColor("_OutlineColor", c); m.SetFloat("_OutlineWidth", F(s, "_OutlineWidth"));
            m.SetTexture("_OutlineMask", T(s, "_OutlineWidthMask")); m.SetFloat("_OutlineFixWidth", F(s, "_OutlineFixWidth", 0.5f));
            m.SetFloat("_OutlineObject", 1); m.SetFloat("_OutlineZBias", F(s, "_OutlineZBias")); m.SetFloat("_OutlineDelete", F(s, "_OutlineDeleteMesh")); m.SetFloat("_OutlineLight", F(s, "_OutlineEnableLighting", 1));
            m.SetFloat("_OutlineVertex", F(s, "_OutlineVertexR2Width") == 1 ? 1 : 0);

            // 線の画像。無ければ単色で、元の画像と同じ物なら読み込みを増やさない
            var tex = T(s, "_OutlineTex");
            var tone = s.HasProperty("_OutlineTexHSVG") ? s.GetVector("_OutlineTexHSVG") : new Vector4(0, 1, 1, 1);
            bool plain = tone == new Vector4(0, 1, 1, 1);
            bool same = tex != null && plain && tex == m.GetTexture("_MainTex") && (Vector4)s.GetColor("_Color") == Vector4.one;
            m.SetFloat("_OutlineAlbedo", same ? 1 : 0);
            if (tex != null && !same)
            {
                if (!plain && Shader.Find("Hidden/ltsother_baker") != null)
                {
                    var b = new Material(Shader.Find("Hidden/ltsother_baker"));
                    b.SetVector("_MainTexHSVG", tone);
                    int size = Mathf.Min(1024, tex.width);
                    var rt = Target(size, size * tex.height / Mathf.Max(1, tex.width), true);
                    Graphics.Blit(tex, rt, b, 0);
                    var r = Read(rt, true);
                    RenderTexture.ReleaseTemporary(rt); Object.DestroyImmediate(b);
                    tex = SaveTexture(r, folder, name + "_OutlineTex", true);
                }
                Key(m, "_OUTLINETEX", "_UseOutlineTex", true); m.SetTexture("_OutlineTex", tex);
            }
            if (s.HasProperty("_OutlineLitColor"))
            {
                m.SetColor("_OutlineLitColor", s.GetColor("_OutlineLitColor")); m.SetFloat("_OutlineLitAlbedo", F(s, "_OutlineLitApplyTex"));
                m.SetFloat("_OutlineLitScale", F(s, "_OutlineLitScale", 10)); m.SetFloat("_OutlineLitOffset", F(s, "_OutlineLitOffset", -8));
            }
        }

        static Texture2D Bake(Texture main, Texture other, int pass, System.Action<Material> setup)
        {
            var b = new Material(Shader.Find("Hidden/HS-Lab/NSBake"));
            setup(b);
            var big = other != null && other.width > main.width ? other : main;
            var rt = Target(big.width, big.height, true);
            Graphics.Blit(main, rt, b, pass);
            var t = Read(rt, true);
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(b);
            return t;
        }

        static Texture2D White()
        {
            var t = new Texture2D(4, 4, TextureFormat.RGBA32, false); t.SetPixels32(Enumerable.Repeat(new Color32(255, 255, 255, 255), 16).ToArray()); t.Apply();
            return t;
        }

        // 画像の平均の色（リニア）。alpha なら不透明度も掛ける
        static Vector3 Average(Texture x, bool alpha)
        {
            var rt = Target(64, 64, true);
            Graphics.Blit(x, rt);
            var t = Read(rt, true);
            RenderTexture.ReleaseTemporary(rt);
            var sum = Vector3.zero;
            foreach (var p in t.GetPixels()) sum += Linear(p) * (alpha ? p.a : 1);
            Object.DestroyImmediate(t);
            return sum / (64 * 64);
        }

        static RenderTexture Target(int w, int h, bool color)
        {
            return RenderTexture.GetTemporary(Mathf.Clamp(w, 4, 4096), Mathf.Clamp(h, 4, 4096), 0, RenderTextureFormat.ARGB32, color ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear);
        }

        static Texture2D Read(RenderTexture rt, bool color)
        {
            var before = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false, !color);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            t.Apply();
            RenderTexture.active = before;
            return t;
        }

        // マスク 1 枚（RGBA）を各機能で分け合う。同じ画像・同じ強さなら同じ場所を使う
        class Masks
        {
            readonly List<(Texture texture, float scale)> list = new List<(Texture, float)>();
            public bool Full;
            public bool Needed { get { return list.Count > 0; } }
            public bool Second { get { return list.Count > 4; } }

            public int Add(Texture texture, float scale)
            {
                if (texture == null && scale >= 0.999f) return 4;      // マスクなし
                var x = (texture, Mathf.Clamp01(scale));
                int i = list.IndexOf(x);
                if (i >= 0) return i < 4 ? i : i + 1;
                if (list.Count == 8) { Full = true; return 4; }
                list.Add(x);
                i = list.Count - 1;
                return i < 4 ? i : i + 1;        // 4 は「マスクなし」なので、2 枚目は 5 から
            }

            public Texture2D Bake(int first)
            {
                var part = list.Skip(first).Take(4).ToList();
                var b = new Material(Shader.Find("Hidden/HS-Lab/NSBake"));
                var scale = Vector4.one;
                for (int i = 0; i < part.Count; i++) { b.SetTexture("_T" + i, part[i].texture != null ? part[i].texture : Texture2D.whiteTexture); scale[i] = part[i].scale; }
                b.SetVector("_Scale", scale);
                int size = Mathf.Min(2048, part.Where(x => x.texture != null).Select(x => Mathf.Max(x.texture.width, x.texture.height)).DefaultIfEmpty(4).Max());
                var rt = Target(size, size, false);
                Graphics.Blit(Texture2D.whiteTexture, rt, b, 0);
                var t = Read(rt, false);
                RenderTexture.ReleaseTemporary(rt);
                Object.DestroyImmediate(b);
                return t;
            }
        }

        // ---- 影の色のグラデーション ----

        // 1 枚目 = 陰（左が光の反対側）、2 枚目 = 縁の暗さ（左が輪郭）。計算は lilToon と同じ
        static Texture2DArray Ramp(Material s, bool edge)
        {
            const int W = 128;
            var t = new Texture2DArray(W, 1, 2, TextureFormat.RGBA32, false, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            bool use = On(s, "_UseShadow");
            float strength = F(s, "_ShadowStrength", 1);
            Vector3 c1 = Tint(s, "_ShadowColor", "_ShadowColorTex"), c2 = Tint(s, "_Shadow2ndColor", "_Shadow2ndColorTex"), c3 = Tint(s, "_Shadow3rdColor", "_Shadow3rdColorTex");
            float a2 = Alpha(s, "_Shadow2ndColor"), a3 = Alpha(s, "_Shadow3rdColor");
            Vector3 line = s.HasProperty("_ShadowBorderColor") ? Linear(s.GetColor("_ShadowBorderColor")) : Vector3.zero;
            var open = new float[W]; var shade = new Color[W]; var rim = new Color[W];
            var edgeColor = edge ? s.GetColor("_RimShadeColor") : Color.white;
            for (int i = 0; i < W; i++)
            {
                float x = (i + 0.5f) / W;
                var c = Vector3.one;
                if (use)
                {
                    float l1 = Toon(x, F(s, "_ShadowBorder", 0.5f), F(s, "_ShadowBlur", 0.1f), 0), l2 = Toon(x, F(s, "_Shadow2ndBorder"), F(s, "_Shadow2ndBlur"), 0), l3 = Toon(x, F(s, "_Shadow3rdBorder"), F(s, "_Shadow3rdBlur"), 0);
                    float lb = Toon(x, F(s, "_ShadowBorder", 0.5f), F(s, "_ShadowBlur", 0.1f), F(s, "_ShadowBorderRange"));
                    c = Vector3.Lerp(c1, c2, (1 - l2) * a2);
                    c = Vector3.Lerp(c, c3, (1 - l3) * a3);
                    c = Vector3.Min(c, Vector3.one);
                    for (int k = 0; k < 3; k++) c[k] = Mathf.Lerp(c[k], 1, lb * line[k]);
                    c = Vector3.Lerp(c, Vector3.one, Mathf.Lerp(1, l1, strength));
                }
                shade[i] = new Color(c.x, c.y, c.z).gamma;
                open[i] = use ? Toon(x, F(s, "_ShadowBorder", 0.5f), F(s, "_ShadowBlur", 0.1f), 0) : 1;
                float r = Toon(Mathf.Pow(1 - x, F(s, "_RimShadeFresnelPower", 1)), F(s, "_RimShadeBorder", 0.5f), F(s, "_RimShadeBlur", 1), 0) * edgeColor.a;
                rim[i] = Color.Lerp(Color.white, edgeColor.linear, r).gamma;
            }
            // 左端の色が、落ちる影の色になる。いちばん暗い所の色を使い、薄すぎるときは同じ色合いのまま濃くする。影を使っていない（色合いが無い）マテリアルでは標準の色にする
            var darkest = shade.OrderBy(x => x.linear.grayscale).First();
            shade[0] = darkest.linear.grayscale > 0.85f ? Deeper(darkest) : darkest;
            for (int i = 0; i < W; i++) { shade[i].a = open[i]; rim[i].a = 1; }
            t.SetPixels(shade, 0); t.SetPixels(rim, 1);
            t.Apply(false);
            return t;
        }

        static Color Deeper(Color c)
        {
            var x = Linear(c);
            float top = Mathf.Max(x.x, Mathf.Max(x.y, x.z)), low = Mathf.Min(x.x, Mathf.Min(x.y, x.z));
            if (top - low < 0.02f) return DefaultShade;
            for (int k = 0; k < 3; k++) x[k] = Mathf.Pow(x[k] / top, 2.5f);
            var d = new Color(x.x, x.y, x.z);
            d *= Mathf.Min(1, 0.65f / d.grayscale); d.a = 1;
            return d.gamma;
        }

        // 顔と体で、落ちる影の色をそろえる（別々だと首の所で色が変わる）。肌の影は濃く見えやすいので、少し薄める
        public static void MatchSkin(ICollection<Material> face, ICollection<Material> body)
        {
            if (face.Count == 0 || body.Count == 0) return;
            var dark = ((Texture2DArray)body.First().GetTexture("_RampTex")).GetPixels(0)[0];
            dark = Color.Lerp(dark, Color.white, 0.3f);
            foreach (var m in face.Concat(body))
            {
                var t = m.GetTexture("_RampTex") as Texture2DArray;
                if (t == null || !t.isReadable) continue;
                var p = t.GetPixels(0); p[0] = dark; t.SetPixels(p, 0); t.Apply(false);
                EditorUtility.SetDirty(t);
            }
        }

        static float Toon(float v, float border, float blur, float range)
        {
            float a = Mathf.Clamp01(border - blur * 0.5f - range), b = Mathf.Clamp01(border + blur * 0.5f);
            return Mathf.Clamp01((v - a) / Mathf.Max(b - a, 0.002f));
        }

        // 影の色。影の色の画像があるときは、元の画像に比べて平均で何倍になるかも掛ける
        static Vector3 Tint(Material s, string color, string texture)
        {
            if (!s.HasProperty(color)) return Vector3.one;
            var c = Linear(s.GetColor(color));
            var t = T(s, texture);
            if (t == null || F(s, "_ShadowColorType") == 1) return c;
            var a = Small(T(s, "_MainTex") ?? Texture2D.whiteTexture); var b = Small(t);
            Vector3 sum = Vector3.zero, tinted = Vector3.zero;
            for (int i = 0; i < a.Length; i++)
            {
                if (b[i].a <= 0.01f) continue;
                sum += new Vector3(a[i].r, a[i].g, a[i].b) * b[i].a; tinted += Vector3.Lerp(new Vector3(a[i].r, a[i].g, a[i].b), new Vector3(b[i].r, b[i].g, b[i].b), b[i].a) * b[i].a;
            }
            for (int k = 0; k < 3; k++) if (sum[k] > 0.01f) c[k] *= Mathf.Clamp(tinted[k] / sum[k], 0.1f, 1);
            return c;
        }

        static Color[] Small(Texture t)
        {
            var rt = RenderTexture.GetTemporary(64, 64, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            Graphics.Blit(t, rt);
            var before = RenderTexture.active; RenderTexture.active = rt;
            var r = new Texture2D(64, 64, TextureFormat.RGBAHalf, false, true);
            r.ReadPixels(new Rect(0, 0, 64, 64), 0, 0);
            var p = r.GetPixels();
            RenderTexture.active = before; RenderTexture.ReleaseTemporary(rt); Object.DestroyImmediate(r);
            return p;
        }

        // ---- 保存 ----

        public static Object Save(Object o, string folder, string file)
        {
            Directory.CreateDirectory(folder);
            var path = Free(folder, file);
            AssetDatabase.CreateAsset(o, path);
            o.name = Path.GetFileNameWithoutExtension(path);
            return o;
        }

        static Texture2D SaveTexture(Texture2D t, string folder, string name, bool color, bool clamp = false)
        {
            Directory.CreateDirectory(folder);
            var path = Free(folder, name + ".png");
            File.WriteAllBytes(path, t.EncodeToPNG());
            int size = Mathf.Max(t.width, t.height);
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path);
            var i = (TextureImporter)AssetImporter.GetAtPath(path);
            if (clamp) i.wrapMode = TextureWrapMode.Clamp;
            i.sRGBTexture = color; i.alphaIsTransparency = color; i.streamingMipmaps = true; i.maxTextureSize = Mathf.NextPowerOfTwo(size); i.textureCompression = TextureImporterCompression.CompressedHQ;
            i.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static string Free(string folder, string file)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) file = file.Replace(c, '_');
            return AssetDatabase.GenerateUniqueAssetPath(folder + "/" + file);
        }

        // ---- 値の読み取り ----
        static float F(Material m, string p, float none = 0) { return m.HasProperty(p) ? m.GetFloat(p) : none; }
        static bool On(Material m, string p) { return F(m, p) > 0.5f; }
        static Texture T(Material m, string p) { var t = m.HasProperty(p) ? m.GetTexture(p) : null; return t == null ? null : t; }
        static float Alpha(Material m, string p) { return m.HasProperty(p) ? m.GetColor(p).a : 0; }
        static Vector3 Linear(Color c) { c = c.linear; return new Vector3(c.r, c.g, c.b); }
        static Color Opaque(Color c) { c.a = 1; return c; }
        // 色の強さを k 倍にする（リニアで掛けて、マテリアルの色の決まりの sRGB に戻す）
        static Color Scaled(Color c, float k) { var x = (c.linear * k).gamma; x.a = 1; return x; }
        static void Key(Material m, string key, string prop, bool on) { m.SetFloat(prop, on ? 1 : 0); if (on) m.EnableKeyword(key); else m.DisableKeyword(key); }
    }
}
