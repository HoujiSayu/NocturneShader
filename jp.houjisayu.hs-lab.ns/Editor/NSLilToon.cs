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
            bool outline = (multi ? On(s, "_UseOutline") : shader.Contains("Outline")) && F(s, "_OutlineWidth") > 0;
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
            m.SetFloat("_MinLight", Mathf.Max(0.1f, F(s, "_LightMinLimit")));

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
                var c1 = s.GetColor("_EmissionColor"); var map1 = e1 ? T(s, "_EmissionMap") : null; var map2 = e2 ? T(s, "_Emission2ndMap") : null;
                m.SetColor("_EmissionColor", e1 ? c1 * (c1.a * F(s, "_EmissionBlend", 1)) : Color.black);
                m.SetFloat("_EmissionAlbedo", F(s, "_EmissionMainStrength"));
                if (e1) m.SetInt("_MaskEmission", masks.Add(T(s, "_EmissionBlendMask"), 1));
                if (e2)
                {
                    var c2 = s.GetColor("_Emission2ndColor"); var k2 = T(s, "_Emission2ndBlendMask");
                    if (k2 != null) { var baked = Bake(map2 ?? Texture2D.whiteTexture, k2, 1, b => b.SetTexture("_T0", k2)); map2 = SaveTexture(baked, folder, name + "_Emission2", true); }
                    m.SetColor("_EmissionColor2", c2 * (c2.a * F(s, "_Emission2ndBlend", 1)));
                    if (map2 == null) map2 = Texture2D.whiteTexture;
                }
                if (On(s, "_UseAudioLink") && (On(s, "_AudioLink2Emission") || On(s, "_AudioLink2Emission2nd")))
                {
                    Key(m, "_AUDIOLINK", "_UseAudioLink", true);
                    m.SetFloat("_AudioLinkBand", Mathf.Clamp(Mathf.Floor(s.GetVector("_AudioLinkUVParams").w * 4), 0, 3));
                    var idle = s.GetVector("_AudioLinkDefaultValue");       // 音が無い所での明るさ（lilToon の点滅は、平均の明るさにする）
                    m.SetFloat("_AudioLinkIdle", Mathf.Clamp01(idle.x * (1 - 0.5f * Mathf.Clamp01(idle.y))));
                }
                Key(m, "_EMISSIONMAP", "_UseEmissionMap", map1 != null || map2 != null);
                m.SetTexture("_EmissionMap", map1); m.SetTexture("_EmissionMap2", map2);
            }

            // マットキャップ: 乗算と加算を 1 枚ずつ
            foreach (var p in new[] { "MatCap", "MatCap2nd" })
            {
                if (!On(s, "_Use" + p)) continue;
                int blend = (int)F(s, "_" + p + "BlendMode", 1);
                var tex = T(s, "_" + p + "Tex"); var color = s.GetColor("_" + p + "Color");
                float power = F(s, "_" + p + "Blend", 1) * color.a;
                var mask = T(s, "_" + p + "BlendMask");
                if (blend == 0) { notes.Add(s.name + ": 「通常」で重ねるマットキャップは、外しました"); continue; }
                var use = blend == 3 ? "_UseMatCap" : "_UseMatCapAdd";
                if (m.GetFloat(use) > 0.5f) { notes.Add(s.name + ": 同じ重ね方のマットキャップが 2 枚あるので、1 枚目だけにしました"); continue; }
                if (blend == 3)
                {
                    Key(m, "_MATCAP", use, true); m.SetTexture("_MatCapTex", tex); m.SetColor("_MatCapColor", Opaque(color));
                    m.SetInt("_MaskMatCap", masks.Add(mask, power));
                }
                else
                {
                    Key(m, "_MATCAP_ADD", use, true); m.SetTexture("_MatCapAddTex", tex != null ? tex : Texture2D.whiteTexture); m.SetColor("_MatCapAddColor", Scaled(color, power));
                    m.SetInt("_MaskMatCapAdd", masks.Add(mask, 1)); m.SetFloat("_MatCapAddAlbedo", F(s, "_" + p + "MainStrength"));
                }
            }

            // 輪郭の光。lilToon の「ぼかしと境目」を、始まりと終わりの位置に直す
            bool rim = On(s, "_UseRim") && (int)F(s, "_RimBlendMode", 1) != 3;
            if (rim)
            {
                var c = s.GetColor("_RimColor"); float border = F(s, "_RimBorder", 0.5f), blur = F(s, "_RimBlur", 0.65f), power = 1 / Mathf.Max(0.01f, F(s, "_RimFresnelPower", 3.5f));
                m.SetColor("_RimColor", Scaled(c, c.a));
                float a = Mathf.Pow(Mathf.Clamp01(border - blur * 0.5f), power), b = Mathf.Pow(Mathf.Clamp01(border + blur * 0.5f), power);
                a = Mathf.Clamp(b - (b - a) * 1.7f, 0, 0.98f);      // こちらの光は端ほど急に強くなるので、半分の強さになる位置をそろえる
                m.SetFloat("_RimStart", a); m.SetFloat("_RimEnd", Mathf.Max(b, a + 0.02f)); m.SetFloat("_RimAlbedo", F(s, "_RimMainStrength"));
                m.SetInt("_MaskRim", masks.Add(T(s, "_RimColorTex"), 1));
            }
            else m.SetColor("_RimColor", Color.black);

            // ツヤ
            if (On(s, "_UseReflection") && F(s, "_ApplySpecular", 1) > 0.5f)
            {
                var c = s.GetColor("_ReflectionColor");
                Key(m, "_SPECULAR", "_UseSpecular", true);
                float rough = 1 - F(s, "_Smoothness", 1), border = F(s, "_SpecularBorder", 0.5f), blur = F(s, "_SpecularBlur");
                bool toon = On(s, "_SpecularToon");
                // 塗りのツヤは色をそのまま足す。写実的なツヤは反射の強さ（標準 0.04）も掛かる
                m.SetColor("_SpecColor2", Scaled(c, toon ? c.a : c.a * Mathf.Lerp(F(s, "_Reflectance", 0.04f) / 0.04f, 25, F(s, "_Metallic"))));
                m.SetFloat("_SpecAlbedo", toon ? 0 : F(s, "_Metallic"));
                m.SetFloat("_Roughness", Mathf.Clamp(toon ? rough : rough * rough, 0.05f, 1));
                m.SetFloat("_SpecToon", toon ? 1 : 0); m.SetFloat("_SpecStart", Mathf.Clamp01(border - blur * 0.5f)); m.SetFloat("_SpecEnd", Mathf.Clamp01(border + blur * 0.5f));
                m.SetInt("_MaskGloss", masks.Add(T(s, "_ReflectionColorTex") ?? T(s, "_SmoothnessTex"), 1));
                if (F(s, "_ApplyReflection") > 0.5f && F(s, "_Metallic") > 0.3f) notes.Add(s.name + ": 金属の映り込みは無いので、質感が変わります");
            }

            if (outline)
            {
                m.SetColor("_OutlineColor", Opaque(s.GetColor("_OutlineColor"))); m.SetFloat("_OutlineWidth", F(s, "_OutlineWidth"));
                m.SetTexture("_OutlineMask", T(s, "_OutlineWidthMask")); m.SetFloat("_OutlineFixWidth", F(s, "_OutlineFixWidth", 0.5f));
                if (F(s, "_OutlineVertexR2Width") > 0) notes.Add(s.name + ": 頂点カラーで決めている輪郭線の太さは、引き継げません");
            }

            if (masks.Needed)
            {
                m.SetTexture("_MaskTex", SaveTexture(masks.Bake(), folder, name + "_Mask", false));
                Key(m, "_MASKMAP", "_UseMask", true);
                if (masks.Full) notes.Add(s.name + ": マスクの種類が多いので、一部を外しました");
            }

            var lost = new[] { ("_UseGlitter", "ラメ"), ("_UseBacklight", "逆光ライト"), ("_UseParallax", "視差"), ("_UseBump2ndMap", "2 枚目のノーマルマップ"), ("_AudioLink2EmissionGrad", "AudioLink の色変化"), ("_AudioLink2Vertex", "AudioLink で動く形") }
                .Where(x => On(s, x.Item1)).Select(x => x.Item2).ToList();
            if (s.HasProperty("_DissolveParams") && s.GetVector("_DissolveParams").x > 0) lost.Add("Dissolve");
            if (s.HasProperty("_MainTex_ScrollRotate") && s.GetVector("_MainTex_ScrollRotate") != Vector4.zero) lost.Add("画像のスクロール");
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
            if (baker == null && !alpha) return src;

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
            public bool Needed { get { return list.Any(x => x.texture != null || x.scale < 0.999f); } }

            public int Add(Texture texture, float scale)
            {
                var x = (texture, Mathf.Clamp01(scale));
                int i = list.IndexOf(x);
                if (i >= 0) return i;
                if (list.Count == 4) { Full = true; return Mathf.Max(0, list.FindIndex(y => y.texture == null)); }
                list.Add(x);
                return list.Count - 1;
            }

            public Texture2D Bake()
            {
                var b = new Material(Shader.Find("Hidden/HS-Lab/NSBake"));
                var scale = Vector4.one;
                for (int i = 0; i < list.Count; i++) { b.SetTexture("_T" + i, list[i].texture != null ? list[i].texture : Texture2D.whiteTexture); scale[i] = list[i].scale; }
                b.SetVector("_Scale", scale);
                int size = Mathf.Min(2048, list.Where(x => x.texture != null).Select(x => Mathf.Max(x.texture.width, x.texture.height)).DefaultIfEmpty(4).Max());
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
            var shade = new Color[W]; var rim = new Color[W];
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
                float r = Toon(Mathf.Pow(1 - x, F(s, "_RimShadeFresnelPower", 1)), F(s, "_RimShadeBorder", 0.5f), F(s, "_RimShadeBlur", 1), 0) * edgeColor.a;
                rim[i] = Color.Lerp(Color.white, edgeColor.linear, r).gamma;
            }
            // 左端の色が、落ちる影の色になる。いちばん暗い所の色を使い、影を使っていない・薄すぎるマテリアルでは標準の色にする
            var darkest = shade.OrderBy(x => x.linear.grayscale).First();
            shade[0] = darkest.linear.grayscale > 0.85f ? DefaultShade : darkest;
            for (int i = 0; i < W; i++) { shade[i].a = 1; rim[i].a = 1; }
            t.SetPixels(shade, 0); t.SetPixels(rim, 1);
            t.Apply(false);
            return t;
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

        static Texture2D SaveTexture(Texture2D t, string folder, string name, bool color)
        {
            Directory.CreateDirectory(folder);
            var path = Free(folder, name + ".png");
            File.WriteAllBytes(path, t.EncodeToPNG());
            int size = Mathf.Max(t.width, t.height);
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path);
            var i = (TextureImporter)AssetImporter.GetAtPath(path);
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
