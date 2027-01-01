// NocturneShader - 軽量アバターシェーダー（HS-Lab）
// 方針: 画素ごとに変わらない計算（環境光・陰の向き・光の色）は頂点で済ませ、使わない機能はキーワードで丸ごと消す
#ifndef NOCTURNE_SHADER_INCLUDED
#define NOCTURNE_SHADER_INCLUDED

#include "UnityCG.cginc"
#include "AutoLight.cginc"

half4 _LightColor0;

// ワールド側の光（頂点で読むので、画素の負担は増えない）
#if defined(HS_PASS_BASE) && defined(SHADER_STAGE_VERTEX)
    #include "External/LightVolumes/LightVolumes.cginc"
    #if defined(_LTCGI)
        #define LTCGI_AVATAR_MODE
        #define LTCGI_SPECULAR_OFF
        #include "External/LTCGI/LTCGI.cginc"
    #endif
#endif

#if defined(_AUDIOLINK)
    Texture2D<float4> _AudioTexture;
#endif
UNITY_DECLARE_TEX2D(_MainTex);
UNITY_DECLARE_TEX2D_NOSAMPLER(_BumpMap);
UNITY_DECLARE_TEX2D_NOSAMPLER(_MaskTex);
Texture2DArray _RampTex;
Texture2D _MatCapTex, _MatCapAddTex;
SamplerState sampler_linear_clamp;             // 端で折り返して反対側の色を拾わないようにする
UNITY_DECLARE_TEX2D_NOSAMPLER(_EmissionMap);
UNITY_DECLARE_TEX2D_NOSAMPLER(_EmissionMap2);

float4 _MainTex_ST;
half4 _Color;
half _Cutoff, _BumpScale;
half _LightBoost, _MinLight, _LightMax, _LightMono, _Unlit;
half _BumpShade, _BumpMatCap, _BumpRim, _BumpSpec;
half4 _BackColor;
float4 _DarkDir;
half _ShadeSun, _FaceShadeTilt;
half _BackShade, _BackFlip, _ShadeEnv;
half _ShadeRamp, _EdgeRamp, _HairRamp;
half4 _RimColor;
half _RimStart, _RimEnd, _RimPower, _RimDir, _RimShade, _RimLit;
uint _RimMode;
half4 _SpecColor2;
half _Roughness;
half _SpecAlbedo, _HairAlbedo, _SpecLight;
half4 _ReflColor;
half _Metallic, _Smoothness, _Reflectance, _ReflOwn, _ReflTexLit;
half4 _ReflTexColor;
UNITY_DECLARE_TEXCUBE_NOSAMPLER(_ReflTex);
half4 _ReflTex_HDR;
half _EmissionStrength, _EmissionStrength2, _EmissionLit;
uint _EmissionMode, _EmissionMode2;
half _MatCapShade, _MatCapAddShade, _GlitterShade, _GlitterRandom;
UNITY_DECLARE_TEX2D_NOSAMPLER(_MaskTex2);
UNITY_DECLARE_TEX2D_NOSAMPLER(_FaceShadeTex);
half4 _MatCapColor, _MatCapAddColor;
half _MatCapStrength, _MatCapAddStrength, _MatCapLit, _MatCapAddLit, _MatCapAlbedo;
uint _MatCapMode, _MatCapAddMode;
half4 _BacklightColor;
half _BacklightPower, _BacklightView, _BacklightStart, _BacklightEnd, _BacklightAlbedo;
half4 _GlitterColor;
float4 _GlitterTile, _GlitterMove;
half _GlitterPower, _GlitterSense, _GlitterAlbedo, _GlitterLit;
half4 _EmissionColor, _EmissionColor2;
half _EmissionAlbedo;
half _AudioLinkBand, _AudioLinkStrength, _AudioLinkIdle;
float4 _AudioLinkPulse, _AudioLinkWave;
half _RimAlbedo, _MatCapAddAlbedo, _SpecToon, _SpecStart, _SpecEnd;
uint _MaskMatCap, _MaskMatCapAdd, _MaskRim, _MaskEmission, _MaskGloss, _MaskMetal, _MaskSmooth, _MaskBacklight, _MaskGlitter;
half4 _OutlineColor;
float _OutlineWidth, _OutlineFixWidth, _OutlineZBias;
half4 _OutlineLitColor;
half _OutlineLitScale, _OutlineLitOffset, _OutlineLitAlbedo, _OutlineAlbedo, _OutlineLight, _OutlineVertex, _OutlineDelete, _OutlineObject;
UNITY_DECLARE_TEX2D_NOSAMPLER(_OutlineTex);
Texture2D _OutlineMask; SamplerState hs_linear_repeat_sampler;
float _WorldShadowOffset, _SelfShadowOffset, _SelfShadowReach, _SelfShadowSmooth, _SelfShadowEdge, _SelfShadowThin, _SelfShadowForm, _SelfShadowLight, _SelfShadowID, _SelfShadowFar;
half _SelfShadowStrength, _SelfShadowFace;

struct appdata
{
    float4 vertex : POSITION;
    float3 normal : NORMAL;
    float4 tangent : TANGENT;
    float2 uv : TEXCOORD0;
    #if defined(HS_OUTLINE)
        half4 color : COLOR;
    #endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

// ---- 共通 ----

// 両目の中心。左右の目で陰やツヤがずれないようにする
float3 HSEyeCenter()
{
    #if defined(USING_STEREO_MATRICES)
        return (unity_StereoWorldSpaceCameraPos[0] + unity_StereoWorldSpaceCameraPos[1]) * 0.5;
    #else
        return _WorldSpaceCameraPos;
    #endif
}

// 見る人が遠いほど、自分の影を薄くする（1 近い 〜 0 遠い）。0 になったら影の描画をまるごと省く
// 画面を拡大して撮るカメラでは、その分だけ近くにいるものとして扱う
float HSNear(float far)
{
    float3 at = float3(unity_ObjectToWorld._m03, unity_ObjectToWorld._m13, unity_ObjectToWorld._m23);
    float d = distance(HSEyeCenter(), at) / max(1, abs(unity_CameraProjection._m11) / 1.7320508);
    return far > 0 ? smoothstep(0, 1, (far - d) / (far * 0.3)) : 1;      // 消える距離の 7 割から、なめらかに薄くする（5m なら 3.5m から）
}

// 4x4 の網点。VR でも片目ずつ同じ模様になるよう、画面の画素で決める
half HSDither(float4 pos)
{
    const float4x4 m = float4x4(0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5);
    uint2 p = uint2(pos.xy) & 3;
    return (m[p.y][p.x] + 0.5) / 16;
}

half4 HSBaseColor(float2 uv, float4 pos)
{
    half4 c = UNITY_SAMPLE_TEX2D(_MainTex, uv) * _Color;
    #if defined(_ALPHABLEND_ON)
        clip(c.a - 0.004);
    #elif defined(_DITHER_ON)
        clip(c.a - HSDither(pos));
        c.a = 1;
    #elif defined(_ALPHATEST_ON)
        c.a = saturate((c.a - _Cutoff) / max(fwidth(c.a), 0.0001) + 0.5);
        clip(c.a - 0.001);
    #else
        c.a = 1;
    #endif
    return c;
}

// rgb 色 / a 影になっていない度合い
half4 HSRamp4(half x, half index)
{
    return _RampTex.Sample(sampler_linear_clamp, float3(x, 0.5, index));
}
half3 HSRamp(half x, half index) { return HSRamp4(x, index).rgb; }

// 明るさの下限。いちばん明るい色成分が下限に届くまで、白い光を足す（色付きの照明の色味は残る）
half3 HSLightFloor(half3 light)
{
    return light + max(0, _MinLight - max(light.r, max(light.g, light.b)));
}

// 光の色の仕上げ: 上限・下限・白黒・光を受けない割合（どれも lilToon と同じ順番）
half3 HSLight(half3 light)
{
    light = HSLightFloor(min(light, _LightMax));
    light = max(light, min(light * _LightBoost, _LightMax));
    light = lerp(light, dot(light, half3(0.333333, 0.333333, 0.333333)), _LightMono);
    return lerp(light, 1, _Unlit);
}

// 重ね方: 0 通常 / 1 加算 / 2 スクリーン / 3 乗算
half3 HSBlend(half3 below, half3 above, half a, uint mode)
{
    half3 r = mode == 0 ? above : mode == 3 ? below * above : below + above;
    if (mode == 2) r = max(r - below * above, below);
    return lerp(below, r, a);
}

// マスクは 1 枚の RGBA を各機能で分け合う。4 = マスクなし、5〜8 = 2 枚目の RGBA
half HSPick(half4 mask, half4 mask2, uint channel)
{
    return channel == 4 ? 1 : channel > 4 ? mask2[(channel - 5) & 3] : mask[channel & 3];
}

#if defined(_GLITTER)
// ラメ: 画像を細かいマス目に分け、マスごとに 1 粒を置く。粒ごとに向きを変え、見る角度と時間でまたたかせる
half3 HSGlitter(float2 uv, half3 N, half3 V, half3 L)
{
    float2 p = uv * _GlitterTile.xy;
    float2 fine = max(fwidth(p), 1e-5);
    p /= max(1, floor(max(fine.x, fine.y)));        // 遠くでは粒をまとめて、ちらつきを防ぐ
    float2 cell = floor(p), local = p - cell;
    float best = 1e3; float3 pick = 0;
    [unroll] for (int k = 0; k < 4; k++)
    {
        float2 o = float2(k & 1, k >> 1);
        float3 r = frac(sin(float3(dot(cell + o, float2(127.1, 311.7)), dot(cell + o, float2(269.5, 183.3)), dot(cell + o, float2(419.2, 371.9)))) * 43758.5453);
        float2 d = o - 0.5 + r.xy - local;
        float l = dot(d, d);
        l = lerp(l, l / max(r.z, 0.001), _GlitterRandom);
        if (l < best) { best = l; pick = r; }
    }
    float3 way = normalize(abs(frac(pick * 7.31 + _Time.x * _GlitterMove.x) * 2 - 1) * 2 - 1 + 1e-4);
    float t = (dot(way, UNITY_MATRIX_V[2].xyz) + 1) * _GlitterSense;
    half shine = saturate(1 - _GlitterTile.w * abs(frac(t) - 0.5) * 4);
    shine = pow(max(shine, 1e-4), _GlitterPower) * saturate((_GlitterTile.z - best) / max(fwidth(best), 1e-4));
    half nh = saturate(dot(N, normalize(V + L * _GlitterMove.z)));
    shine *= saturate(nh * _GlitterMove.y + 1 - _GlitterMove.y);
    return shine * (1 - frac(pick * 91.7) * _GlitterMove.w);
}
#endif

// 影用ライトの目印: ごく暗く、赤:緑 = 1 : 0.25（リニア）
bool HSIsAnyShadowLight()
{
    half3 c = _LightColor0.rgb;
    return c.r > 1e-7 && c.r < 0.01 && abs(c.g - c.r * 0.25) < c.r * 0.02;
}
// 誰の影用ライトか: ライトの届く距離 (range) = 6m + 番号 × 1mm。番号はアバターごとに変える (0〜999)。
// 影を描く側にも読む側にも伝わるので、同じシェーダーを使う別の人の影も区別できる
#define HS_RANGE 6.0
bool HSIsMyRange(float range)
{
    return abs(range - HS_RANGE - _SelfShadowID * 0.001) < 0.0004;
}

// 影の画像は 1 枚で全身を写し、真ん中（顔）だけ約 2.7 倍に拡大して記録する。影を描く側と読む側の両方で同じゆがみをかける。
// 描く側ではライトの色が分からないので、ライトの角度（39.7 度）を目印にする。ほかのライトの影はゆがめない
#define HS_WARP_COT 2.7700      // 1 / tan(39.7 度 / 2)
#define HS_WARP_K 0.6           // 小さいほど顔が細かく、手足が粗くなる
float HSWarp(float2 ndc)
{
    return (1 + HS_WARP_K) / (length(ndc) + HS_WARP_K);
}

// 自分の影だけを受ける: このシェーダーの影は、奥行きを手前側の狭い範囲 (HS_OWN〜1) に縮めて記録する。
// ほかのシェーダーの影は番号を持てないが、この範囲に入らないので、いつも「自分より奥」になって影にならない。
// 例外はライトから Near Plane の約 1.2 倍までの所だけ。Near Plane を 6cm にして、体が入りようのない大きさ（ライトの中心の数 cm）にしている
#define HS_OWN 0.8
// 自分の影は、ライトから 1.5m より奥だけを記録する。Near Plane を小さくしても細かさが落ちないよう、1.5m〜6m を範囲いっぱいに引き伸ばす
#define HS_OWN_NEAR 1.5
// 影の画像には、奥行きといっしょに「顔が落とした影か」の目印も入れる: 影の画像の奥行きは 16 ビット（65536 段）なので、
// 顔は奇数の段、ほかは偶数の段だけを使う。顔はこれを見て、鼻や口の影が自分自身に落ちないようにする（首には、あごの影がふつうに落ちる）
float HSTag(float z) { return (floor(z * 32767.5) * 2 - (_SelfShadowFace > 0.5 ? 1 : 0)) / 65535; }
bool HSIsFace(float z) { return ((uint)(z * 65535 + 0.5) & 1) == 1; }

// 後ろから見ると自分の影はほとんど見えないので、横から後ろへ回るにつれて薄くする（1 前 〜 0 後ろ）。0 なら影の描画を省く。
// 体の大きさを変えても合うよう、水平の向きだけで決める。mesh ごとに少し違うので、影を描く側は margin の分だけ余裕を持って描く。
// 光に背を向けた面も影にする設定 (_SelfShadowForm)・すぐ近く・上から見下ろすとき・寝転ぶなど光が真上に近いときは、省かない
float HSFront(float3 light, float3 dir, float margin)
{
    float3 at = float3(unity_ObjectToWorld._m03, unity_ObjectToWorld._m13, unity_ObjectToWorld._m23), eye = HSEyeCenter();
    float2 v = eye.xz - at.xz;
    float d = length(v);
    float front = smoothstep(-0.82, -0.45, dot(v, -dir.xz) / max(d * length(dir.xz), 1e-4) + margin);
    float keep = max(max(1 - smoothstep(0.4, 0.6, d), smoothstep(0.75, 0.85, abs(dir.y))), smoothstep(-0.5, 0, eye.y - light.y));
    return _SelfShadowForm > 0 ? 1 : max(front, keep);
}
// アバターが画面の外にいるか。VR の左右の目の違いや、広げた腕の分は、余裕を見ておく
bool HSOutOfView()
{
    const float R = 2;
    float3 v = mul(unity_WorldToCamera, float4(unity_ObjectToWorld._m03, unity_ObjectToWorld._m13, unity_ObjectToWorld._m23, 1)).xyz;
    float2 t = 1.3 / max(abs(float2(unity_CameraProjection._m00, unity_CameraProjection._m11)), 1e-3);
    float2 off = (abs(v.xy) - v.z * t) / sqrt(1 + t * t);
    return unity_CameraProjection._m33 == 0 && (v.z < -R || max(off.x, off.y) > R);
}
// 3m より離れたら、影の画像の真ん中だけを使って小さく描く（1 = 全部を使う）。画面での細かさは 3m のときと同じくらいに保たれる。
// 影を描く側と読む側で同じ値になるよう、アバターの全部の mesh に共通の「ライトの 3.2m 先」（顔）までの距離で決める
float HSShrink(float3 light, float3 dir)
{
    float d = distance(HSEyeCenter(), light + dir * 3.2) / max(1, abs(unity_CameraProjection._m11) / 1.7320508);
    return clamp(3 / max(d, 1e-3), 0.4, 1);
}

// 光の向きに足す向き。w が 1 なら、物（顔など）の向きを基準にする
float3 HSDarkDir()
{
    float3 d = mul((float3x3)unity_ObjectToWorld, _DarkDir.xyz);
    return _DarkDir.w > 0.5 ? d * (length(_DarkDir.xyz) * rsqrt(max(dot(d, d), 1e-12))) : _DarkDir.xyz;
}

// 正面から当たる光ほど明るく。真後ろの光は輪郭だけに残す（輪郭の分は画素側）
half HSFrontLight(float3 L, float3 V)
{
    return saturate(dot(L, V) + 0.25);
}

// ---- ForwardBase ----
#if defined(HS_PASS_BASE)

#if defined(SHADOWS_SCREEN)
    UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
#endif

struct v2f
{
    float4 pos : SV_POSITION;
    float2 uv : TEXCOORD0;
    float3 normal : TEXCOORD1;
    half3 view : TEXCOORD2;
    half3 shadeDir : TEXCOORD3;                 // 陰を付ける向き
    half4 ambient : TEXCOORD4;                  // rgb 環境光 / a フォグ
    half2 front : TEXCOORD5;                    // x 正面から当たる度合い / y 輪郭線の、光が当たる側の度合い
    float3 worldPos : TEXCOORD6;
    UNITY_LIGHTING_COORDS(7, 8)
    #if defined(_NORMALMAP) || defined(_HAIRSPECULAR)
        float3 tangent : TEXCOORD9;
        float3 bitangent : TEXCOORD10;
    #endif
    half3 rimDir : TEXCOORD11;                  // 輪郭の光を測る向き（光の側を少し広くする）
    #if defined(_HAIRSPECULAR)
        half3 hairDir : TEXCOORD12;
    #endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

half3 HSVertexLights(float3 p)
{
    #if defined(VERTEXLIGHT_ON)
        float4 x = unity_4LightPosX0 - p.x, y = unity_4LightPosY0 - p.y, z = unity_4LightPosZ0 - p.z;
        float4 d2 = (x * x + y * y + z * z) * unity_4LightAtten0;
        float4 a = saturate(1 - d2 / 25);
        a = a * a / (1 + d2);
        return unity_LightColor[0].rgb * a.x + unity_LightColor[1].rgb * a.y + unity_LightColor[2].rgb * a.z + unity_LightColor[3].rgb * a.w;
    #else
        return 0;
    #endif
}

v2f vert(appdata v)
{
    v2f o;
    UNITY_INITIALIZE_OUTPUT(v2f, o);
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_TRANSFER_INSTANCE_ID(v, o);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

    float3 p = mul(unity_ObjectToWorld, v.vertex).xyz;
    float3 n = UnityObjectToWorldNormal(v.normal);
    #if defined(HS_OUTLINE)
        float width = _OutlineWidth * 0.01 * lerp(1, saturate(distance(HSEyeCenter(), p)), _OutlineFixWidth);
        #if defined(SHADER_STAGE_VERTEX)
            width *= _OutlineMask.SampleLevel(hs_linear_repeat_sampler, TRANSFORM_TEX(v.uv, _MainTex), 0).r;
        #endif
        width *= lerp(1, v.color.r, _OutlineVertex);
        p += lerp(n, mul((float3x3)unity_ObjectToWorld, v.normal), _OutlineObject) * width;     // 1 = 物の拡大率に合わせて線も太くする
        p -= normalize(HSEyeCenter() - p) * _OutlineZBias;
    #endif
    o.pos = UnityWorldToClipPos(p);
    o.uv = TRANSFORM_TEX(v.uv, _MainTex);
    #if defined(HS_OUTLINE)
        if (_OutlineDelete > 0.5 && abs(width) < 1e-7) o.pos = asfloat(0x7FC00000u);     // 太さ 0 の所は、面ごと描かない
    #endif
    o.normal = n;
    o.worldPos = p;
    #if defined(_NORMALMAP) || defined(_HAIRSPECULAR)
        o.tangent = UnityObjectToWorldDir(v.tangent.xyz);
        o.bitangent = cross(n, o.tangent) * v.tangent.w * unity_WorldTransformParams.w;
    #endif

    float3 V = HSEyeCenter() - p;
    float3 toEye = UNITY_MATRIX_V[2].xyz;
    V = normalize(V + toEye * max(0.25 - dot(V, toEye) * 2, 0));    // 目の前まで近づいたときに向きが暴れないようにする
    o.view = V;

    // 環境光: Light Volumes があればそれを、無ければ通常のライトプローブを使う
    float3 l0, lr, lg, lb;
    #if defined(SHADER_STAGE_VERTEX)
        LightVolumeSH(p, l0, lr, lg, lb);
        [branch] if (LightVolumesEnabled() == 0) l0 += float3(unity_SHBr.z, unity_SHBg.z, unity_SHBb.z) / 3;
    #else
        l0 = lr = lg = lb = 0;
    #endif
    // 「見ている側から来る光」だけを使う（向きによるムラを顔に出さない）
    float3 l1 = float3(dot(lr, V), dot(lg, V), dot(lb, V));
    o.ambient.rgb = max(0, l0 + max(0, l1 * (2.0 / 3.0))) * 1.2 + HSVertexLights(p);

    // LTCGI の画面の光（拡散光だけ）
    #if defined(_LTCGI) && defined(SHADER_STAGE_VERTEX)
        half3 screenLight = 0, unused = 0;
        LTCGI_Contribution(p, normalize(n + V), V, 1, 0, screenLight, unused);
        o.ambient.rgb += screenLight;
    #endif

    #if defined(SHADOWS_SCREEN)
        o.front.x = lerp(HSFrontLight(_WorldSpaceLightPos0.xyz, V), 1, _ShadeSun);
    #else
        o.front.x = 1;      // 影のないワールドの光は、向きが当てにならないので弱めない
    #endif

    // 陰の向き: 主な光 + 環境光の偏り。視線と真上を混ぜて、どのワールドでも自然な陰にする
    float3 L = _WorldSpaceLightPos0.xyz * (dot(_LightColor0.rgb, 1.0 / 3.0) * o.front.x) + (lr + lg + lb) / 3;
    L *= rsqrt(max(dot(L, L), 1e-8));
    L = normalize(L + V * 1.5 + float3(0, 1, 0));
    o.rimDir = normalize(V - L * 0.25);
    #if defined(_HAIRSPECULAR)
        o.hairDir = L * 0.5 + V * 0.3;
    #endif
    // 移行したマテリアルでは、ワールドの光の向きをそのまま使う（元の見た目に合わせるため）
    o.shadeDir = _ShadeSun > 0.5 ? normalize(_WorldSpaceLightPos0.xyz * dot(_LightColor0.rgb, half3(0.04, 0.458, 0.006)) + (lr + lg + lb) / 3 + HSDarkDir() + float3(0, 1e-5, 0)) : L;

    o.front.y = 1;

    #if defined(HS_OUTLINE)
        // 輪郭線の、光が当たる側の度合い
        float2 flatN = mul((float3x3)UNITY_MATRIX_V, n).xy, flatL = mul((float3x3)UNITY_MATRIX_V, _WorldSpaceLightPos0.xyz + float3(0, 0.001, 0)).xy;
        o.front.y = saturate((dot(flatN, flatL) * rsqrt(max(dot(flatN, flatN) * dot(flatL, flatL), 1e-8)) * 0.5 + 0.5) * _OutlineLitScale + _OutlineLitOffset) * _OutlineLitColor.a;
    #endif

    UNITY_TRANSFER_LIGHTING(o, v.uv);
    UNITY_CALC_FOG_FACTOR(o.pos.z);
    #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
        o.ambient.a = saturate(unityFogFactor);
    #else
        o.ambient.a = 1;
    #endif
    return o;
}

half4 frag(v2f i, bool facing : SV_IsFrontFace) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(i);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

    half4 col = HSBaseColor(i.uv, i.pos);

    #if defined(HS_OUTLINE)
        half3 edgeLight = HSLight(i.ambient.rgb + _LightColor0.rgb * i.front.x);
        col.rgb = lerp(1, col.rgb, _OutlineAlbedo);
        #if defined(_OUTLINETEX)
            col *= UNITY_SAMPLE_TEX2D_SAMPLER(_OutlineTex, _MainTex, i.uv);
        #endif
        col.rgb = lerp(col.rgb * _OutlineColor.rgb, lerp(1, col.rgb, _OutlineLitAlbedo) * _OutlineLitColor.rgb, i.front.y);
        #if defined(_ALPHABLEND_ON)
            col.a *= _OutlineColor.a;
        #endif
        col.rgb = lerp(unity_FogColor.rgb, col.rgb * lerp(1, edgeLight, _OutlineLight), i.ambient.a);
        return col;
    #else

    half side = facing ? 1 : 1 - 2 * _BackFlip;
    half3 Ng = normalize(i.normal) * side;
    half3 N = Ng;
    half3 V = normalize(i.view);
    half3 L = normalize(i.shadeDir);

    half3 Ns = Ng, Nm = Ng, Nr = Ng, Nh = Ng;      // 陰・マットキャップ・輪郭の光・ツヤに使う向き
    #if defined(_NORMALMAP)
        half3 nt = UnpackNormalWithScale(UNITY_SAMPLE_TEX2D_SAMPLER(_BumpMap, _MainTex, i.uv), _BumpScale);
        N = normalize(i.tangent * nt.x + i.bitangent * nt.y + Ng * nt.z);
        Ns = normalize(lerp(Ng, N, _BumpShade)); Nm = normalize(lerp(Ng, N, _BumpMatCap)); Nr = normalize(lerp(Ng, N, _BumpRim)); Nh = normalize(lerp(Ng, N, _BumpSpec));
    #endif

    #if defined(_MASKMAP)
        half4 mask = UNITY_SAMPLE_TEX2D_SAMPLER(_MaskTex, _MainTex, i.uv);
        #if defined(_MASKMAP2)
            half4 mask2 = UNITY_SAMPLE_TEX2D_SAMPLER(_MaskTex2, _MainTex, i.uv);
        #else
            half4 mask2 = 1;
        #endif
        #define HS_MASK(channel) HSPick(mask, mask2, channel)
    #else
        #define HS_MASK(channel) 1
    #endif
    half3 albedo = col.rgb;
    half nl = saturate(dot(Ns, L) * 0.5 + 0.5);
    #if defined(_FACESHADE)
        // 顔の陰を画像で決める。R 光が顔の右側にあるとき / G 左側 / B ふつうの陰を残す割合 / A 陰の濃さ
        half4 face = UNITY_SAMPLE_TEX2D_SAMPLER(_FaceShadeTex, _MainTex, i.uv);
        float3 ahead = float3(unity_ObjectToWorld._m02, unity_ObjectToWorld._m12 * _FaceShadeTilt, unity_ObjectToWorld._m22);
        float3 lamp = float3(L.x, L.y * _FaceShadeTilt, L.z);
        half turn = dot(ahead, lamp) * rsqrt(max(dot(ahead, ahead) * dot(lamp, lamp), 1e-8));
        half line_ = dot(L.xz, float2(unity_ObjectToWorld._m00, unity_ObjectToWorld._m20)) > 0 ? face.g : face.r;
        nl = lerp(saturate(turn * 0.5 + line_ * 0.5 + 0.25), nl, face.b);
    #endif
    if (!facing) nl *= 1 - _BackShade;
    nl = max(nl, 0.012);      // 左端は「落ちる影の色」なので、陰には使わない

    // 陰と縁の暗さ
    half4 shade = HSRamp4(nl, _ShadeRamp);
    #if defined(_FACESHADE)
        shade = lerp(1, shade, face.a);
    #endif
    col.rgb *= lerp(shade.rgb, 1, saturate(i.ambient.rgb * _ShadeEnv));
    #if defined(_EDGESHADE)
        col.rgb *= HSRamp(saturate(dot(Ng, V)), _EdgeRamp);
    #endif

    // 光の色
    half ndv = dot(N, V);
    UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);
    half3 direct = _LightColor0.rgb * atten;
    half frontLight = i.front.x;
    #if defined(SHADOWS_SCREEN)
        // 逆光のときは輪郭だけを照らす
        half back = saturate((0.75 - ndv + dot(N, _WorldSpaceLightPos0.xyz)) * 1.5 + 0.25 - frontLight * 0.75);
        // 後ろに物がない本当の輪郭だけに絞る。この種類の光があるときは、画面の奥行きが必ず作られている
        [branch] if (back > 0.01)
        {
            float2 uv = i.pos.xy / _ScreenParams.xy;
            float2 off = mul((float3x3)UNITY_MATRIX_V, Ng).xy * float2(UNITY_MATRIX_P._m00, -UNITY_MATRIX_P._m11) * (0.02 / i.pos.w);
            float2 z = float2(LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(uv + off, 0, 0))),
                              LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(uv + off * 0.4, 0, 0))));
            back *= dot(saturate((z - i.pos.w - 0.2) * 2), 0.5);
        }
        frontLight = saturate(frontLight + back * back);
    #endif
    half3 light = HSLight(i.ambient.rgb + direct * frontLight);
    col.rgb *= light;

    // 主な光の向き（光の無いワールドでは _DarkDir）
    half3 sun = _ShadeSun > 0.5 ? L : normalize(_WorldSpaceLightPos0.xyz * dot(_LightColor0.rgb, 0.3333) + HSDarkDir() + float3(0, 1e-5, 0));

    // 逆光ライト: 光を背にした側の縁を明るくする
    #if defined(_BACKLIGHT)
        half against = pow(saturate(0.5 - dot(V, sun) * 0.5), _BacklightPower);
        half lit = dot(normalize(sun - V * _BacklightView), N) * 0.5 + 0.5;
        lit = saturate((lit - _BacklightStart) / max(_BacklightEnd - _BacklightStart, 0.002));
        col.rgb += _BacklightColor.rgb * lerp(1, albedo, _BacklightAlbedo) * light * (facing ? against * lit * HS_MASK(_MaskBacklight) : 0);
    #endif

    // 金属と映り込み: 金属の所は元の色を消し、まわりの景色（リフレクションプローブ）を映す
    #if defined(_METAL)
        half metal = _Metallic * HS_MASK(_MaskMetal), smooth = _Smoothness * HS_MASK(_MaskSmooth);
        half blur = 1 - smooth;
        half3 f0 = lerp(_Reflectance, albedo, metal);
        half3 way = reflect(-V, Nh);
        half lod = blur * (1.7 - 0.7 * blur) * 6;
        half3 scene;
        [branch] if (_ReflOwn > 0.5 || unity_SpecCube0_HDR.x == 0)     // 専用の映り込み画像（まわりの景色が無いワールドでも使う）
            scene = DecodeHDR(UNITY_SAMPLE_TEXCUBE_SAMPLER_LOD(_ReflTex, unity_SpecCube0, way, lod), _ReflTex_HDR) * _ReflTexColor.rgb * lerp(1, light, _ReflTexLit);
        else
            scene = DecodeHDR(UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0, way, lod), unity_SpecCube0_HDR);
        half grazing = saturate(smooth + 0.04 + metal * 0.96), edge = pow(1 - saturate(dot(Nh, V)), 5);
        half3 mirror = scene * lerp(f0, grazing, edge) / (blur * blur * blur * blur + 1);
        col.rgb = col.rgb * (1 - metal) + mirror * _ReflColor.rgb * HS_MASK(_MaskGloss);
    #endif

    #if defined(_SPECULAR)
        // 塗りのようなツヤ: 標準では陰と同じ向きの光で決めるので、どのワールドでも出る
        half3 hv = normalize(V + lerp(L, sun, _SpecLight));
        half gate = HS_MASK(_MaskSmooth);
        half rough = max(lerp(1, _Roughness, gate), 0.05);
        half3 gloss = _SpecColor2.rgb * lerp(1, albedo, _SpecAlbedo) * HS_MASK(_MaskGloss);
        half3 f = 1;
        #if defined(_METAL)
            f = f0 * 25;        // 0.04 を 1 とした反射の強さ
        #endif
        half toon = pow(saturate(dot(Nh, hv)), 1 / (rough * rough));
        toon = saturate((toon - _SpecStart) / max(_SpecEnd - _SpecStart, 0.01)) * _SpecToon;
        col.rgb += gloss * light * toon;
        half3 dir = lerp(_WorldSpaceLightPos0.xyz, sun, _SpecLight);
        hv = normalize(V + dir);
        half nh = saturate(dot(Nh, hv)), lh = saturate(dot(dir, hv));
        half r2 = rough * rough;
        half d = nh * nh * (r2 - 1) + 1.00001;
        half term = r2 * 0.04 / (d * d * max(0.1, lh * lh) * (rough * 4 + 2));
        col.rgb += gloss * f * lerp(direct, light * shade.a, _SpecLight) * ((1 - _SpecToon) * term * saturate(dot(Nh, dir)));
    #endif

    #if defined(_MATCAP) || defined(_MATCAP_ADD)
        half3 up = normalize(half3(0, 1, 0) - V * (V.y * 0.99));
        half2 muv = half2(dot(cross(V, up), Nm), dot(up, Nm)) * 0.5 + 0.5;
        #if defined(_MATCAP)
            half4 cap = _MatCapTex.SampleLevel(sampler_linear_clamp, muv, 0);
            cap.rgb *= _MatCapColor.rgb * lerp(1, light, _MatCapLit) * lerp(1, albedo, _MatCapAlbedo);
            col.rgb = HSBlend(col.rgb, cap.rgb, cap.a * _MatCapStrength * lerp(1, shade.a, _MatCapShade) * HS_MASK(_MaskMatCap), _MatCapMode);
        #endif
        #if defined(_MATCAP_ADD)
            half4 cap2 = _MatCapAddTex.SampleLevel(sampler_linear_clamp, muv, 0);
            cap2.rgb *= _MatCapAddColor.rgb * lerp(1, light, _MatCapAddLit) * lerp(1, albedo, _MatCapAddAlbedo);
            col.rgb = HSBlend(col.rgb, cap2.rgb, cap2.a * _MatCapAddStrength * lerp(1, shade.a, _MatCapAddShade) * HS_MASK(_MaskMatCapAdd), _MatCapAddMode);
        #endif
    #endif

    // 輪郭の光。_RimPower が 0 なら光の側を少し広くした柔らかい光、それ以外は縁への寄り方を指定する
    half rim;
    if (_RimPower > 0)
    {
        rim = pow(saturate(1 - abs(dot(Nr, V))), _RimPower) * lerp(1, saturate(dot(Nr, sun) * 0.5 + 0.5), _RimDir);
        rim = saturate((rim - _RimStart) / max(_RimEnd - _RimStart, 0.002)) * lerp(1, shade.a, _RimShade);
    }
    else
    {
        rim = saturate((1 - saturate(dot(Nr, normalize(i.rimDir))) - _RimStart) / (_RimEnd - _RimStart));
        rim *= rim * nl;
    }
    col.rgb = HSBlend(col.rgb, _RimColor.rgb * lerp(1, albedo, _RimAlbedo) * lerp(1, light, _RimLit), rim * HS_MASK(_MaskRim), _RimMode);

    #if defined(_HAIRSPECULAR)
        // 髪の輪: 頭の上方向を抜いた向きと毛の流れの角度で決める
        half3 headUp = normalize(unity_ObjectToWorld._m01_m11_m21);
        half3 h = normalize(i.hairDir + Ng - headUp * dot(Ng, headUp));
        col.rgb += HSRamp(dot(i.bitangent, h) * 0.5 + 0.5, _HairRamp) * lerp(1, albedo, _HairAlbedo) * light * (nl * HS_MASK(_MaskGloss));
    #endif

    #if defined(_GLITTER)
        col.rgb += HSGlitter(i.uv, N, V, sun) * _GlitterColor.rgb * lerp(1, albedo, _GlitterAlbedo) * lerp(1, light, _GlitterLit) * lerp(1, shade.a, _GlitterShade) * HS_MASK(_MaskGlitter);
    #endif

    if (!facing) col.rgb = lerp(col.rgb, _BackColor.rgb * light, _BackColor.a);

    #if defined(_EMISSION)
        half3 dim = lerp(1, saturate((1 - light) * sqrt(light)), _EmissionLit);       // 明るい所では光らせない
        half beat = 1;
        #if defined(_AUDIOLINK) && defined(SHADER_STAGE_FRAGMENT)
            // AudioLink: 選んだ帯域の強さで発光を揺らす。無いワールドでは決めた明るさで、点滅の設定があれば「明るい → 暗い」を繰り返す
            float late = dot(i.uv, _AudioLinkWave.xy) + _AudioLinkWave.z + _AudioLinkWave.w * (1 - saturate(dot(N, V)));
            uint aw, ah;
            _AudioTexture.GetDimensions(aw, ah);
            if (aw > 16) beat = lerp(1, saturate(_AudioTexture.SampleLevel(sampler_linear_clamp, float2(late, (_AudioLinkBand + 0.5) / 64), 0).r), _AudioLinkStrength);
            else beat = _AudioLinkIdle * saturate(1 - saturate(frac(_Time.y * _AudioLinkPulse.y - late) + _AudioLinkPulse.z) * _AudioLinkPulse.x);
        #endif
        half4 glow = half4(_EmissionColor.rgb, _EmissionStrength * beat);
        #if defined(_EMISSIONMAP)
            glow *= UNITY_SAMPLE_TEX2D_SAMPLER(_EmissionMap, _MainTex, i.uv);
        #endif
        col.rgb = HSBlend(col.rgb, glow.rgb * dim * lerp(1, albedo, _EmissionAlbedo) * HS_MASK(_MaskEmission), glow.a, _EmissionMode);
        #if defined(_EMISSIONMAP)
            glow = half4(_EmissionColor2.rgb, _EmissionStrength2 * beat) * UNITY_SAMPLE_TEX2D_SAMPLER(_EmissionMap2, _MainTex, i.uv);
            col.rgb = HSBlend(col.rgb, glow.rgb * dim, glow.a, _EmissionMode2);
        #endif
    #endif

    col.rgb = lerp(unity_FogColor.rgb, col.rgb, i.ambient.a);
    return col;
    #endif
}
#endif

// ---- ForwardAdd ----
// HS_PASS_ADD = 普通のライト（今より明るいときだけ置き換える = 何個当たっても白飛びしない） / HS_PASS_SHADE = 影用ライト（下の色に影の色を掛ける）。担当でないライトは頂点の段階で消す
#if defined(HS_PASS_ADD) || defined(HS_PASS_SHADE)

struct v2f
{
    float4 pos : SV_POSITION;
    float2 uv : TEXCOORD0;
    float3 normal : TEXCOORD1;
    float3 worldPos : TEXCOORD2;
    half2 frontFog : TEXCOORD3;
    UNITY_LIGHTING_COORDS(4, 5)
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

v2f vert(appdata v)
{
    v2f o;
    UNITY_INITIALIZE_OUTPUT(v2f, o);
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_TRANSFER_INSTANCE_ID(v, o);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    #if !defined(HS_PASS_SHADE)
        bool mine = !HSIsAnyShadowLight();
    #elif defined(SPOT) && defined(SHADOWS_DEPTH)
        bool mine = HSIsAnyShadowLight() && HSIsMyRange(1 / length(unity_WorldToLight[2].xyz));
    #else
        bool mine = false;
    #endif
    #if defined(HS_PASS_SHADE)
        float near = HSNear(_SelfShadowFar) * HSFront(_WorldSpaceLightPos0.xyz, normalize(unity_WorldToLight[2].xyz), 0);
        mine = mine && near > 0;
    #else
        float near = 1;
    #endif
    if (!mine) { o.pos = float4(2, 2, 2, 1); return o; }
    float3 p = mul(unity_ObjectToWorld, v.vertex).xyz;
    o.pos = UnityWorldToClipPos(p);
    o.uv = TRANSFORM_TEX(v.uv, _MainTex);
    o.normal = UnityObjectToWorldNormal(v.normal);
    o.worldPos = p;
    o.frontFog.x = HSFrontLight(normalize(UnityWorldSpaceLightDir(p)), normalize(HSEyeCenter() - p));
    UNITY_TRANSFER_LIGHTING(o, v.uv);
    UNITY_CALC_FOG_FACTOR(o.pos.z);
    #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
        o.frontFog.y = saturate(unityFogFactor);
    #else
        o.frontFog.y = 1;
    #endif
    o.frontFog.y *= near;
    return o;
}

#if defined(HS_PASS_SHADE) && defined(SPOT) && defined(SHADOWS_DEPTH)
// 影をマス目に合わせてすき間なくならし（ギザギザを消す）、真ん中の濃さで輪郭を引き直す。
// 広さは実際の長さ (m) で決めるので、解像度が変わっても輪郭の形はほぼ同じ（1.5〜4 マスの範囲）。広さより細い線は消える
void HSShadowTaps(float t, float radius, out float4 weight, out float4 pos)
{
    const float4 d = float4(-3.5, -1.5, 0.5, 2.5);
    float base = floor(t + 0.5), f = t - base;
    float4 a = (d - f) / radius, b = (d + 1 - f) / radius;
    a = saturate(1 - a * a); a *= a;
    b = saturate(1 - b * b); b *= b;
    weight = a + b;
    pos = base + d + b / max(weight, 1e-5);     // 2 マスを 1 回の読み取りでまとめて読む
    weight /= dot(weight, 1);
}

// 影を落とす物が遠いほど輪郭をぼかす（PCSS）。_SelfShadowLight = 光源の半径 (m)。0 なら使わない
// 近い物（毛束など）は下の細かい読み方のまま残し、ぼけ幅が 4 マスを超える所だけ円形に広く読む
#define HS_SOFT_REACH 0.5       // ぼけを調べる、影を落とす物までの最大の距離 (m)
float2 HSDisc(int k, float turn, float r)
{
    float2 d; sincos(k * 2.39996323 + turn, d.y, d.x);
    return d * r;
}
// 影の画像の 1 点が、ここを影にしないか（顔が、顔の影を無視するとき用）
half HSOpen(float z, float here) { return z <= here || HSIsFace(z) ? 1 : 0; }
half HSSelfShadow(float3 p, float4 screen, half nl)
{
    float4 c = mul(unity_WorldToShadow[0], float4(p, 1));
    c.xyz /= c.w;
    float2 size;
    _ShadowMapTexture.GetDimensions(size.x, size.y);
    float row = length(unity_WorldToShadow[0][0].xyz) * 2;      // = sqrt(cot^2 + 1)
    float density = 1, own = 0, stretch = 1;
    if (abs(row - sqrt(HS_WARP_COT * HS_WARP_COT + 1)) < 0.002)
    {
        float2 ndc = c.xy * 2 - 1;
        float m = HSWarp(ndc);
        float shrink = HSShrink(_WorldSpaceLightPos0.xyz, normalize(unity_WorldToLight[2].xyz));
        c.xy = ndc * m * shrink * 0.5 + 0.5;
        density = shrink * m * sqrt(HS_WARP_K / (length(ndc) + HS_WARP_K));
        own = HS_OWN;
        // ライトから HS_OWN_NEAR の所の奥行きの値が 1 になる倍率（影を描く側と同じ）
        float4 zn = unity_WorldToShadow[0][2], wn = unity_WorldToShadow[0][3];
        float k0 = dot(zn.xyz, wn.xyz) / dot(wn.xyz, wn.xyz);
        stretch = 1 / (k0 + (zn.w - k0 * wn.w) / HS_OWN_NEAR);
    }
    float texels = row * 0.5 / c.w * size.x * density;      // 1m が影の画像で何マスか
    float2 uv = c.xy * size;
    bool face = _SelfShadowFace > 0.5 && own > 0;
    float wide = 0, bias = 0, turn = 0;
    [branch] if (_SelfShadowLight > 0)
    {
        // 影の画像の値から、ライトからの距離を求める係数
        float4 zr = unity_WorldToShadow[0][2], wr = unity_WorldToShadow[0][3];
        float za = dot(zr.xyz, wr.xyz) / dot(wr.xyz, wr.xyz), zb = zr.w - za * wr.w;
        float cone = _SelfShadowLight / c.w;
        turn = frac(52.9829189 * frac(dot(floor(screen.xy), float2(0.06711056, 0.00583715)))) * 6.2831853;
        float2 found = 0;
        [loop] for (int k = 0; k < 16; k++)
        {
            float d = (k + 0.5) / 16 * cone * HS_SOFT_REACH;
            float z = _ShadowMapTexture.Load(int3(uv + HSDisc(k, turn, d * texels), 0)).r;
            if (face && HSIsFace(z)) z = 0;
            z = max((z - own) / (1 - own), 0) / stretch;              // ほかの人の影は、いちばん奥として扱う
            float h = c.w - zb / (z - za);                  // どれだけ手前にあるか
            found += h * cone > d * 0.3 && h > 0.001 ? float2(min(h, HS_SOFT_REACH), 1) : 0;
        }
        if (found.y > 0)
        {
            float blur = found.x / found.y * cone;
            wide = blur * texels;
            // 広く読むと自分の面に当たるので、面の傾きに合わせて手前へずらす
            float d = c.w - blur * min(sqrt(1 - nl * nl) / max(nl, 0.05), 4);
            bias = za + zb / d - c.z;
        }
    }
    c.z = lerp(own, 1, (c.z + bias) * stretch);
    float soft = saturate((wide - 2) / 8);
    half s = 0;
    [branch] if (wide > 4)
    {
        [loop] for (int k = 0; k < 24; k++)
        {
            float2 q = uv + HSDisc(k, turn, sqrt((k + 0.5) / 24) * wide);
            [branch] if (face) s += HSOpen(_ShadowMapTexture.Load(int3(q, 0)).r, c.z);
            else s += UNITY_SAMPLE_SHADOW(_ShadowMapTexture, float3(q / size, c.z));
        }
        s /= 24;
    }
    else
    {
        float radius = clamp(max(_SelfShadowSmooth * texels, wide), 1.5, 4);
        float4 wx, wy, px, py;
        HSShadowTaps(uv.x, radius, wx, px);
        HSShadowTaps(uv.y, radius, wy, py);
        [branch] if (face)
        {
            // 2×2 マスずつ読み、1 マスごとに見分けてから、ふつうの読み方と同じ重みで混ぜる
            const float4 d = float4(-3.5, -1.5, 0.5, 2.5);
            float4 cx = floor(uv.x + 0.5) + d, cy = floor(uv.y + 0.5) + d;
            [unroll] for (int j = 0; j < 4; j++)
                [unroll] for (int i = 0; i < 4; i++)
                {
                    float4 z = _ShadowMapTexture.GatherRed(sampler_linear_clamp, (float2(cx[i], cy[j]) + 0.5) / size);
                    float4 o = float4(HSOpen(z.x, c.z), HSOpen(z.y, c.z), HSOpen(z.z, c.z), HSOpen(z.w, c.z));
                    float fx = px[i] - cx[i], fy = py[j] - cy[j];
                    s += wx[i] * wy[j] * lerp(lerp(o.w, o.z, fx), lerp(o.x, o.y, fx), fy);
                }
        }
        else
        {
        px /= size.x; py /= size.y;
        [unroll] for (int y = 0; y < 4; y++)
            [unroll] for (int x = 0; x < 4; x++)
                s += wx[x] * wy[y] * UNITY_SAMPLE_SHADOW(_ShadowMapTexture, float3(px[x], py[y], c.z));
        }
    }
    // 広く読んだ所のざらつきを、となりの画素と平均して減らす
    float2 odd = frac(floor(screen.xy) * 0.5) * 2 - 0.5;
    s -= ddx_fine(s) * odd.x * soft;
    s -= ddy_fine(s) * odd.y * soft;
    half e = lerp(max(_SelfShadowEdge, fwidth(s) * 0.7), 0.5, soft);
    half thin = lerp(_SelfShadowThin, 0.5, soft);
    return smoothstep(thin - e, thin + e, s);
}
#endif

half4 frag(v2f i, bool facing : SV_IsFrontFace) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(i);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

    half4 col = HSBaseColor(i.uv, i.pos);
    half3 N = normalize(i.normal) * (facing ? 1 : -1);
    half nl = dot(N, normalize(UnityWorldSpaceLightDir(i.worldPos)));

    #if defined(HS_PASS_SHADE)
        half3 tint = 1;
        #if defined(SPOT) && defined(SHADOWS_DEPTH)
            float4 lc = mul(unity_WorldToLight, float4(i.worldPos, 1));
            // 照らす範囲の端に向けて薄くする（影が急に切れないように）
            half inside = lc.z > 0 ? saturate((0.5 - length(lc.xy) / lc.w) * 8) : 0;
            // 少し奥にあるものとして判定し、肌に密着した髪の影も拾う（自分自身の影は _SelfShadowOffset 側で避ける）
            float3 sp = i.worldPos - normalize(UnityWorldSpaceLightDir(i.worldPos)) * _SelfShadowReach;
            half s = HSSelfShadow(sp, i.pos, nl);
            // 光に背を向けた面も影にする。境目は影の画像だとざらつくので、面の向きで決める
            half form = smoothstep(0, 0.2, nl);
            half k = lerp((1 - s) * form, 1 - min(s, form), _SelfShadowForm) * inside * _SelfShadowStrength;
            // 影の色 = 陰のグラデーションの一番暗い色。もう陰になっている所は、その分を差し引いて二重に暗くしない
            half3 V = normalize(HSEyeCenter() - i.worldPos);
            half shade = saturate(dot(N, normalize(V * 1.5 + half3(0, 1, 0))) * 0.5 + 0.5);
            half3 dark = min(1, HSRamp(0, _ShadeRamp) / max(HSRamp(shade, _ShadeRamp), 0.01));
            tint = lerp(1, dark, k * i.frontFog.y * col.a);
        #endif
        return half4(tint, 1);
    #else
    UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);
    half3 light = min(_LightColor0.rgb * (atten * i.frontFog.x), _LightMax);
    return half4(col.rgb * HSRamp(max(nl * 0.5 + 0.5, 0.012), _ShadeRamp) * light * (i.frontFog.y * col.a), 1);
    #endif
}
#endif

// ---- ShadowCaster ----
#if defined(HS_PASS_SHADOW)
#if defined(_ALPHATEST_ON) || defined(_ALPHABLEND_ON) || defined(_DITHER_ON)
    #define HS_CUTOUT
#endif

struct v2f
{
    linear noperspective centroid float4 pos : SV_POSITION;     // SV_DepthLessEqual を使うときの決まり
    #if defined(HS_CUTOUT)
        float2 uv : TEXCOORD0;
    #endif
    nointerpolation float tagged : TEXCOORD1;   // 自分の影用ライトに描いているとき 1
    UNITY_VERTEX_OUTPUT_STEREO
};

v2f vert(appdata v)
{
    v2f o;
    UNITY_INITIALIZE_OUTPUT(v2f, o);
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    float3 p = mul(unity_ObjectToWorld, v.vertex).xyz;
    // 影の描画のときだけ、光から遠ざける（ワールドの影は粗いので大きめ、自分用のライトは小さめ）。奥行きの描画では動かさない
    if (unity_LightShadowBias.x != 0)
    {
        bool ortho = UNITY_MATRIX_P._m33 != 0;
        p -= normalize(UnityWorldSpaceLightDir(p)) * (ortho ? _WorldShadowOffset : _SelfShadowOffset);
    }
    float4 clip = UnityWorldToClipPos(p);
    o.pos = UnityApplyLinearShadowBias(clip);
    if (unity_LightShadowBias.x != 0 && UNITY_MATRIX_P._m33 == 0 && abs(UNITY_MATRIX_P._m00 - HS_WARP_COT) < 0.002)
    {
        float range = abs(UNITY_MATRIX_P._m23 / UNITY_MATRIX_P._m22);
        // ほかの人の影用ライトには影を落とさない
        if (range > HS_RANGE - 0.0005 && range < HS_RANGE + 1 && !HSIsMyRange(range)) { o.pos = float4(2, 2, 2, 1); return o; }
        // 遠くて影を出さないときは、影の画像にも描かない（薄くなって消えた所より少し先から）
        if (HSNear(_SelfShadowFar * 1.1) <= 0) { o.pos = float4(2, 2, 2, 1); return o; }
        // 後ろ姿と、画面の外にいるときも描かない
        float3 dir = -normalize(UNITY_MATRIX_V[2].xyz), light = -mul(float3(UNITY_MATRIX_V._m03, UNITY_MATRIX_V._m13, UNITY_MATRIX_V._m23), (float3x3)UNITY_MATRIX_V);
        if (HSFront(light, dir, 0.1) <= 0 || HSOutOfView()) { o.pos = float4(2, 2, 2, 1); return o; }
        o.pos.xy *= HSWarp(o.pos.xy / max(o.pos.w, 1e-4)) * HSShrink(light, dir);
        float stretch = 1 / (UNITY_MATRIX_P._m23 / HS_OWN_NEAR - UNITY_MATRIX_P._m22);
        o.pos.z = lerp(clip.z * stretch + (o.pos.z - clip.z), o.pos.w, HS_OWN);
        o.tagged = 1;
    }
    #if defined(HS_CUTOUT)
        o.uv = TRANSFORM_TEX(v.uv, _MainTex);
    #endif
    return o;
}

half4 frag(v2f i, out float depth : SV_DepthLessEqual) : SV_Target
{
    depth = i.tagged > 0.5 ? HSTag(i.pos.z) : i.pos.z;
    #if defined(HS_CUTOUT)
        clip(UNITY_SAMPLE_TEX2D(_MainTex, i.uv).a * _Color.a - _Cutoff);
    #endif
    return 0;
}
#endif

#endif
