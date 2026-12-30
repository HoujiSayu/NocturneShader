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
    #if defined(_AUDIOLINK)
        Texture2D<float4> _AudioTexture;
    #endif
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
half _LightBoost, _MinLight;
half _ShadeRamp, _EdgeRamp, _HairRamp;
half4 _RimColor;
half _RimStart, _RimEnd;
half4 _SpecColor2;
half _Roughness;
half _SpecAlbedo, _HairAlbedo;
half4 _MatCapColor, _MatCapAddColor;
half4 _EmissionColor, _EmissionColor2;
half _EmissionAlbedo;
half _AudioLinkBand, _AudioLinkStrength, _AudioLinkIdle;
half _RimAlbedo, _MatCapAddAlbedo, _SpecToon, _SpecStart, _SpecEnd;
uint _MaskMatCap, _MaskMatCapAdd, _MaskRim, _MaskEmission, _MaskGloss;
half4 _OutlineColor;
float _OutlineWidth, _OutlineFixWidth;
Texture2D _OutlineMask; SamplerState hs_linear_repeat_sampler;
float _WorldShadowOffset, _SelfShadowOffset, _SelfShadowReach, _SelfShadowSmooth, _SelfShadowEdge, _SelfShadowThin, _SelfShadowForm, _SelfShadowLight, _SelfShadowID;
half _SelfShadowStrength, _SelfShadowFace;

struct appdata
{
    float4 vertex : POSITION;
    float3 normal : NORMAL;
    float4 tangent : TANGENT;
    float2 uv : TEXCOORD0;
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

half3 HSRamp(half x, half index)
{
    return _RampTex.Sample(sampler_linear_clamp, float3(x, 0.5, index)).rgb;
}

// 明るさの下限。いちばん明るい色成分が下限に届くまで、白い光を足す（色付きの照明の色味は残る）
half3 HSLightFloor(half3 light)
{
    return light + max(0, _MinLight - max(light.r, max(light.g, light.b)));
}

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
    half2 front : TEXCOORD5;                    // x 正面から当たる度合い / y 発光の強さ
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
        p += n * width;
    #endif
    o.pos = UnityWorldToClipPos(p);
    o.uv = TRANSFORM_TEX(v.uv, _MainTex);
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
        o.front.x = HSFrontLight(_WorldSpaceLightPos0.xyz, V);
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
    o.shadeDir = L;

    // AudioLink: 選んだ帯域の強さで発光を揺らす。無いワールドでは決めた明るさのまま
    o.front.y = 1;
    #if defined(_AUDIOLINK) && defined(SHADER_STAGE_VERTEX)
        uint aw, ah;
        _AudioTexture.GetDimensions(aw, ah);
        o.front.y = _AudioLinkIdle;
        if (aw > 16) o.front.y = lerp(1, _AudioTexture[uint2(0, (uint)_AudioLinkBand)].r, _AudioLinkStrength);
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
        half3 edgeLight = HSLightFloor(saturate(i.ambient.rgb + _LightColor0.rgb * i.front.x));
        col.rgb = lerp(unity_FogColor.rgb, col.rgb * _OutlineColor.rgb * edgeLight, i.ambient.a);
        return col;
    #else

    half side = facing ? 1 : -1;
    half3 Ng = normalize(i.normal) * side;
    half3 N = Ng;
    half3 V = normalize(i.view);
    half3 L = normalize(i.shadeDir);

    #if defined(_NORMALMAP)
        half3 nt = UnpackNormalWithScale(UNITY_SAMPLE_TEX2D_SAMPLER(_BumpMap, _MainTex, i.uv), _BumpScale);
        N = normalize(i.tangent * nt.x + i.bitangent * nt.y + Ng * nt.z);
    #endif

    // マスク 1 枚を各機能で分け合う
    #if defined(_MASKMAP)
        half4 mask = UNITY_SAMPLE_TEX2D_SAMPLER(_MaskTex, _MainTex, i.uv);
        #define HS_MASK(channel) mask[channel]
    #else
        #define HS_MASK(channel) 1
    #endif
    half3 albedo = col.rgb;

    half nl = saturate(dot(N, L) * 0.5 + 0.5);

    // 陰と縁の暗さ
    col.rgb *= HSRamp(nl, _ShadeRamp);
    #if defined(_EDGESHADE)
        col.rgb *= HSRamp(saturate(dot(Ng, V)), _EdgeRamp);
    #endif
    half3 add = 0;

    #if defined(_MATCAP) || defined(_MATCAP_ADD)
        half3 up = normalize(half3(0, 1, 0) - V * (V.y * 0.9));
        half2 muv = half2(dot(cross(V, up), N), dot(up, N)) * 0.5 + 0.5;
        #if defined(_MATCAP)
            col.rgb *= lerp(1, _MatCapTex.Sample(sampler_linear_clamp, muv).rgb * _MatCapColor.rgb, HS_MASK(_MaskMatCap));
        #endif
        #if defined(_MATCAP_ADD)
            add += _MatCapAddTex.Sample(sampler_linear_clamp, muv).rgb * _MatCapAddColor.rgb * lerp(1, albedo, _MatCapAddAlbedo) * HS_MASK(_MaskMatCapAdd);
        #endif
    #endif

    // 輪郭の光
    half ndv = dot(N, V);
    half rim = saturate((1 - saturate(dot(N, normalize(i.rimDir))) - _RimStart) / (_RimEnd - _RimStart));
    rim *= rim;
    add += _RimColor.rgb * lerp(1, albedo, _RimAlbedo) * (rim * nl * HS_MASK(_MaskRim));

    #if defined(_SPECULAR)
        // 塗りのようなツヤ: 陰と同じ向きの光で決めるので、どのワールドでも出る
        half toon = pow(saturate(dot(N, normalize(V + L))), 1 / (_Roughness * _Roughness));
        toon = saturate((toon - _SpecStart) / max(_SpecEnd - _SpecStart, 0.01)) * _SpecToon;
        add += _SpecColor2.rgb * lerp(1, albedo, _SpecAlbedo) * (toon * HS_MASK(_MaskGloss));
    #endif

    #if defined(_HAIRSPECULAR)
        // 髪の輪: 頭の上方向を抜いた向きと毛の流れの角度で決める
        half3 headUp = normalize(unity_ObjectToWorld._m01_m11_m21);
        half3 h = normalize(i.hairDir + Ng - headUp * dot(Ng, headUp));
        add += HSRamp(dot(i.bitangent, h) * 0.5 + 0.5, _HairRamp) * lerp(1, albedo, _HairAlbedo) * (nl * HS_MASK(_MaskGloss));
    #endif

    // 光の色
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
    half3 light = saturate(i.ambient.rgb + direct * frontLight);
    light = HSLightFloor(light);
    light = max(light, saturate(light * _LightBoost));

    col.rgb = (col.rgb + add) * light;

    #if defined(_SPECULAR)
        half3 hv = normalize(V + _WorldSpaceLightPos0.xyz);
        half nh = saturate(dot(N, hv)), lh = saturate(dot(_WorldSpaceLightPos0.xyz, hv));
        half r2 = _Roughness * _Roughness;
        half d = nh * nh * (r2 - 1) + 1.00001;
        half term = r2 * 0.04 / (d * d * max(0.1, lh * lh) * (_Roughness * 4 + 2));
        col.rgb += _SpecColor2.rgb * lerp(1, albedo, _SpecAlbedo) * direct * ((1 - _SpecToon) * term * saturate(dot(N, _WorldSpaceLightPos0.xyz)) * HS_MASK(_MaskGloss));
    #endif

    #if defined(_EMISSION)
        half3 glow = _EmissionColor.rgb;
        #if defined(_EMISSIONMAP)
            half4 e1 = UNITY_SAMPLE_TEX2D_SAMPLER(_EmissionMap, _MainTex, i.uv);
            half4 e2 = UNITY_SAMPLE_TEX2D_SAMPLER(_EmissionMap2, _MainTex, i.uv);
            glow = glow * e1.rgb * e1.a;
        #endif
        glow *= lerp(1, albedo, _EmissionAlbedo) * HS_MASK(_MaskEmission);
        #if defined(_EMISSIONMAP)
            glow += _EmissionColor2.rgb * e2.rgb * e2.a;
        #endif
        col.rgb += glow * i.front.y;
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
        c.xy = ndc * m * 0.5 + 0.5;
        density = m * sqrt(HS_WARP_K / (length(ndc) + HS_WARP_K));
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
    half3 light = saturate(_LightColor0.rgb * (atten * i.frontFog.x));
    return half4(col.rgb * HSRamp(saturate(nl * 0.5 + 0.5), _ShadeRamp) * light * (i.frontFog.y * col.a), 1);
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
        o.pos.xy *= HSWarp(o.pos.xy / max(o.pos.w, 1e-4));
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
