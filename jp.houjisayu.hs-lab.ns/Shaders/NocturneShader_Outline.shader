Shader "HS-Lab/NocturneShader (Outline)"
{
    Properties
    {
        [Header(Base)]
        _MainTex ("テクスチャ", 2D) = "white" {}
        _Color ("色", Color) = (1,1,1,1)
        [HSMode] _Mode ("透明の種類", Float) = 0
        _Cutoff ("切り抜きの境目", Range(0,1)) = 0.5
        [Toggle(_NORMALMAP)] _UseBump ("ノーマルマップを使う", Float) = 0
        [Normal] _BumpMap ("ノーマルマップ", 2D) = "bump" {}
        _BumpScale ("ノーマルの強さ", Range(-10,10)) = 1
        _BumpShade ("ノーマルマップを陰に使う", Range(0,1)) = 1
        _BumpMatCap ("ノーマルマップをマットキャップに使う", Range(0,1)) = 1
        _BumpRim ("ノーマルマップを輪郭の光に使う", Range(0,1)) = 1
        _BumpSpec ("ノーマルマップをツヤに使う", Range(0,1)) = 1
        [Toggle(_MASKMAP)] _UseMask ("マスクを使う", Float) = 0
        [NoScaleOffset] _MaskTex ("マスク", 2D) = "white" {}
        [Toggle(_MASKMAP2)] _UseMask2 ("マスクの 2 枚目を使う", Float) = 0
        [NoScaleOffset] _MaskTex2 ("マスク 2 枚目", 2D) = "white" {}
        [Enum(R,0,G,1,B,2,A,3,None,4,R2,5,G2,6,B2,7,A2,8)] _MaskMatCap ("マットキャップ 1 のマスク", Int) = 0
        [Enum(R,0,G,1,B,2,A,3,None,4,R2,5,G2,6,B2,7,A2,8)] _MaskMatCapAdd ("マットキャップ 2 のマスク", Int) = 0
        [Enum(R,0,G,1,B,2,A,3,None,4,R2,5,G2,6,B2,7,A2,8)] _MaskRim ("輪郭の光のマスク", Int) = 1
        [Enum(R,0,G,1,B,2,A,3,None,4,R2,5,G2,6,B2,7,A2,8)] _MaskEmission ("発光のマスク", Int) = 2
        [Enum(R,0,G,1,B,2,A,3,None,4,R2,5,G2,6,B2,7,A2,8)] _MaskGloss ("ツヤのマスク", Int) = 3
        [Enum(R,0,G,1,B,2,A,3,None,4,R2,5,G2,6,B2,7,A2,8)] _MaskMetal ("金属のマスク", Int) = 4
        [Enum(R,0,G,1,B,2,A,3,None,4,R2,5,G2,6,B2,7,A2,8)] _MaskSmooth ("なめらかさのマスク", Int) = 4
        [Enum(R,0,G,1,B,2,A,3,None,4,R2,5,G2,6,B2,7,A2,8)] _MaskBacklight ("逆光ライトのマスク", Int) = 4
        [Enum(R,0,G,1,B,2,A,3,None,4,R2,5,G2,6,B2,7,A2,8)] _MaskGlitter ("ラメのマスク", Int) = 4

        [Header(Light)]
        _LightBoost ("明るさの補正", Range(1,4)) = 1
        _MinLight ("明るさの下限", Range(0,1)) = 0.1
        _LightMax ("明るさの上限", Range(0,4)) = 1
        _LightMono ("光の色味を消す", Range(0,1)) = 0
        _Unlit ("光を受けない割合", Range(0,1)) = 0
        [Toggle(_FACESHADE)] _UseFaceShade ("顔の陰を画像で決める", Float) = 0
        [NoScaleOffset] _FaceShadeTex ("顔の陰の画像", 2D) = "white" {}
        _FaceShadeTilt ("光の上下の影響", Range(0,1)) = 0
        [Toggle] _ShadeSun ("陰をワールドの光の向きで付ける", Float) = 0
        _DarkDir ("光の無い所での光の向き", Vector) = (0.001,0.002,0.001,0)
        _ShadeEnv ("環境光で陰を薄くする", Range(0,1)) = 0
        [Toggle(_LTCGI)] _UseLTCGI ("LTCGI（ワールドの画面の光）を受ける", Float) = 0

        [Header(Shade)]
        [NoScaleOffset] _RampTex ("グラデーション", 2DArray) = "white" {}
        [IntRange] _ShadeRamp ("陰のグラデーション番号", Range(0,31)) = 0
        [Toggle(_EDGESHADE)] _UseEdge ("縁を暗くする", Float) = 0
        [IntRange] _EdgeRamp ("縁の暗さのグラデーション番号", Range(0,31)) = 0

        [Header(Back face)]
        _BackColor ("裏面の色（A = 塗る強さ）", Color) = (0,0,0,0)
        _BackShade ("裏面を影にする", Range(0,1)) = 0
        [Toggle] _BackFlip ("裏面では面の向きを反転する", Float) = 1

        [Header(Rim)]
        _RimColor ("輪郭の光の色", Color) = (0.12,0.12,0.12,1)
        _RimStart ("始まり", Range(0,1)) = 0.55
        _RimEnd ("終わり", Range(0,1.01)) = 0.95
        _RimAlbedo ("元の色を混ぜる", Range(0,1)) = 0
        _RimPower ("縁への寄り方（0 = 標準の柔らかい光）", Range(0,50)) = 0
        _RimDir ("光の当たる側に寄せる（縁への寄り方を指定したとき）", Range(0,1)) = 0
        _RimShade ("陰の所では弱める（縁への寄り方を指定したとき）", Range(0,1)) = 0
        _RimLit ("ワールドの光に合わせる", Range(0,1)) = 1
        [Enum(Normal,0,Add,1,Screen,2,Multiply,3)] _RimMode ("重ね方", Int) = 1

        [Header(Specular)]
        [Toggle(_SPECULAR)] _UseSpecular ("ツヤを使う", Float) = 0
        _SpecColor2 ("ツヤの色", Color) = (0.2,0.2,0.2,1)
        _SpecAlbedo ("ツヤに元の色を混ぜる", Range(0,1)) = 0
        _Roughness ("粗さ", Range(0.05,1)) = 0.5
        [Toggle] _SpecToon ("塗りのようなツヤにする", Float) = 0
        _SpecStart ("塗りのツヤの始まり", Range(0,1)) = 0.4
        _SpecEnd ("塗りのツヤの終わり", Range(0,1.01)) = 0.6
        [Toggle] _SpecLight ("塗りのツヤをワールドの光の向きに合わせる", Float) = 0

        [Header(Metal)]
        [Toggle(_METAL)] _UseMetal ("金属・映り込みを使う", Float) = 0
        _Metallic ("金属の度合い", Range(0,1)) = 0
        _Smoothness ("なめらかさ", Range(0,1)) = 0.5
        _Reflectance ("金属でない所の映り込み", Range(0,1)) = 0.04
        _ReflColor ("映り込みの色", Color) = (1,1,1,1)
        [Toggle] _ReflOwn ("専用の映り込み画像をいつも使う", Float) = 0
        [NoScaleOffset] _ReflTex ("専用の映り込み画像", Cube) = "black" {}
        _ReflTexColor ("専用の映り込み画像の色", Color) = (1,1,1,1)
        _ReflTexLit ("専用の映り込み画像をワールドの光に合わせる", Range(0,1)) = 1

        [Header(Backlight)]
        [Toggle(_BACKLIGHT)] _UseBacklight ("逆光ライトを使う", Float) = 0
        [HDR] _BacklightColor ("色", Color) = (0.85,0.8,0.7,1)
        _BacklightAlbedo ("元の色を混ぜる", Range(0,1)) = 0
        _BacklightPower ("逆光のときだけに絞る", Range(0,20)) = 5
        _BacklightView ("見ている向きの影響", Range(0,1)) = 1
        _BacklightStart ("始まり", Range(0,1)) = 0.3
        _BacklightEnd ("終わり", Range(0,1.01)) = 0.4

        [Header(Glitter)]
        [Toggle(_GLITTER)] _UseGlitter ("ラメを使う", Float) = 0
        [HDR] _GlitterColor ("色", Color) = (1,1,1,1)
        _GlitterAlbedo ("元の色を混ぜる", Range(0,1)) = 0
        _GlitterLit ("ワールドの光に合わせる", Range(0,1)) = 1
        _GlitterTile ("細かさ XY / 粒の大きさ / またたきの鋭さ", Vector) = (256,256,0.16,50)
        _GlitterMove ("またたく速さ / 角度の影響 / 光の向き / 色のばらつき", Vector) = (0.25,0,0,0)
        _GlitterPower ("コントラスト", Float) = 1
        _GlitterSense ("角度への敏感さ", Float) = 0.25
        _GlitterRandom ("粒の大きさのばらつき", Range(0,1)) = 0
        _GlitterShade ("陰の所では弱める", Range(0,1)) = 0

        [Header(Hair)]
        [Toggle(_HAIRSPECULAR)] _UseHair ("髪の輪を使う", Float) = 0
        [IntRange] _HairRamp ("髪の輪のグラデーション番号", Range(0,31)) = 0

        _HairAlbedo ("髪の輪に元の色を混ぜる", Range(0,1)) = 1

        [Header(MatCap)]
        [Toggle(_MATCAP)] _UseMatCap ("マットキャップ 1 を使う", Float) = 0
        [NoScaleOffset] _MatCapTex ("マットキャップ 1", 2D) = "white" {}
        _MatCapColor ("色 1", Color) = (1,1,1,1)
        _MatCapStrength ("強さ 1", Range(0,1)) = 1
        [Enum(Normal,0,Add,1,Screen,2,Multiply,3)] _MatCapMode ("重ね方 1", Int) = 3
        _MatCapLit ("ワールドの光に合わせる 1", Range(0,1)) = 0
        _MatCapAlbedo ("元の色を混ぜる 1", Range(0,1)) = 0
        _MatCapShade ("陰の所では弱める 1", Range(0,1)) = 0
        [Toggle(_MATCAP_ADD)] _UseMatCapAdd ("マットキャップ 2 を使う", Float) = 0
        [NoScaleOffset] _MatCapAddTex ("マットキャップ 2", 2D) = "black" {}
        _MatCapAddColor ("色 2", Color) = (1,1,1,1)
        _MatCapAddStrength ("強さ 2", Range(0,1)) = 1
        [Enum(Normal,0,Add,1,Screen,2,Multiply,3)] _MatCapAddMode ("重ね方 2", Int) = 1
        _MatCapAddLit ("ワールドの光に合わせる 2", Range(0,1)) = 1
        _MatCapAddAlbedo ("元の色を混ぜる 2", Range(0,1)) = 0
        _MatCapAddShade ("陰の所では弱める 2", Range(0,1)) = 0

        [Header(Emission)]
        [Toggle(_EMISSION)] _UseEmission ("発光を使う", Float) = 0
        [HDR] _EmissionColor ("発光の色", Color) = (0,0,0,1)
        _EmissionAlbedo ("発光に元の色を混ぜる", Range(0,1)) = 0
        [Toggle(_EMISSIONMAP)] _UseEmissionMap ("発光テクスチャを使う", Float) = 0
        [NoScaleOffset] _EmissionMap ("発光テクスチャ", 2D) = "white" {}
        [NoScaleOffset] _EmissionMap2 ("発光テクスチャ 2", 2D) = "black" {}
        [HDR] _EmissionColor2 ("発光 2 の色", Color) = (0,0,0,1)
        _EmissionStrength ("発光の重ねる強さ", Range(0,1)) = 1
        [Enum(Normal,0,Add,1,Screen,2,Multiply,3)] _EmissionMode ("発光の重ね方", Int) = 1
        _EmissionStrength2 ("発光 2 の重ねる強さ", Range(0,1)) = 1
        [Enum(Normal,0,Add,1,Screen,2,Multiply,3)] _EmissionMode2 ("発光 2 の重ね方", Int) = 1
        _EmissionLit ("明るい所では発光を弱める", Range(0,1)) = 0
        [Toggle(_AUDIOLINK)] _UseAudioLink ("AudioLink で発光を揺らす", Float) = 0
        [Enum(Bass,0,LowMid,1,HighMid,2,Treble,3)] _AudioLinkBand ("帯域", Float) = 0
        _AudioLinkStrength ("揺らす強さ", Range(0,1)) = 1
        _AudioLinkIdle ("AudioLink が無い所での明るさ", Range(0,1)) = 1
        _AudioLinkPulse ("AudioLink が無い所での点滅（X 強さ / Y 速さ / Z 早く暗くする量）", Vector) = (0,0,0,0)
        _AudioLinkWave ("光の流れ（XY UV での向きと長さ / Z ずらし / W 縁へ流す量）", Vector) = (0,0,0,0)

        [Header(Outline)]
        _OutlineColor ("輪郭線の色", Color) = (0.45,0.3,0.28,1)
        _OutlineWidth ("輪郭線の太さ (cm)", Range(0,1)) = 0.03
        [NoScaleOffset] _OutlineMask ("太さのマスク（黒い所は線を出さない）", 2D) = "white" {}
        _OutlineFixWidth ("近くで見たとき細くする", Range(0,1)) = 0
        _OutlineAlbedo ("線に元の画像の色を混ぜる", Range(0,1)) = 1
        [Toggle(_OUTLINETEX)] _UseOutlineTex ("線の画像を使う", Float) = 0
        [NoScaleOffset] _OutlineTex ("線の画像", 2D) = "white" {}
        _OutlineLight ("線をワールドの光に合わせる", Range(0,1)) = 1
        _OutlineLitColor ("光の当たる側の線の色（A = 強さ）", Color) = (1,1,1,0)
        _OutlineLitAlbedo ("光の当たる側に線の画像の色を混ぜる", Range(0,1)) = 0
        _OutlineLitScale ("光の当たる側の広さ", Float) = 10
        _OutlineLitOffset ("光の当たる側のずらし", Float) = -8
        _OutlineZBias ("線を奥にずらす (m)", Float) = 0
        [Toggle] _OutlineObject ("物の拡大率に合わせて線も太くする", Float) = 0
        [Toggle] _OutlineVertex ("頂点カラーの R を太さに使う", Float) = 0
        [Toggle] _OutlineDelete ("太さ 0 の所は面ごと描かない", Float) = 0

        [Header(Shadow)]
        _SelfShadowStrength ("自分の影の濃さ", Range(0,1)) = 1
        [Toggle] _SelfShadowFace ("顔として扱う（顔の影を顔自身には落とさない）", Float) = 0
        _SelfShadowOffset ("自分の影のずらし (m)", Range(0,0.05)) = 0.009
        _SelfShadowReach ("密着した物の影を拾う深さ (m)", Range(0,0.05)) = 0.006
        _SelfShadowSmooth ("影の輪郭をならす広さ (m)", Range(0.0002,0.005)) = 0.0004
        _SelfShadowEdge ("影の輪郭のぼかし", Range(0.02,0.5)) = 0.15
        _SelfShadowForm ("光の反対側を影にする", Range(0,1)) = 1
        _SelfShadowLight ("遠い物の影をぼかす (光源の半径 m)", Range(0,0.5)) = 0.08
        _SelfShadowFar ("影を出す距離 (m)。0 = 離れていても出す", Range(0,30)) = 5
        [IntRange] _SelfShadowID ("影用ライトの番号", Range(0,999)) = 8
        _SelfShadowThin ("細い毛先の影の残し方", Range(0.3,0.8)) = 0.5
        _WorldShadowOffset ("ワールドの影のずらし (m)", Range(0,0.3)) = 0.1

        [Header(Rendering)]
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("描かない面", Float) = 2
        [Toggle] _AlphaToMask ("切り抜きの縁をなめらかに", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("SrcBlend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("DstBlend", Float) = 0
        [Toggle] _ZWrite ("ZWrite", Float) = 1
        [IntRange] _StencilRef ("Stencil Ref", Range(0,255)) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp ("Stencil Comp", Float) = 8
        [Enum(UnityEngine.Rendering.StencilOp)] _StencilPass ("Stencil Pass", Float) = 0
    }

    SubShader
    {
        Tags { "DisableBatching"="True" "RenderType"="Opaque" "Queue"="Geometry" "VRCFallback"="Toon" }

        Pass
        {
            Name "BASE"
            Tags { "LightMode"="ForwardBase" }
            Stencil { Ref [_StencilRef] Comp [_StencilComp] Pass [_StencilPass] }
            Cull [_Cull]
            ZWrite [_ZWrite]
            Blend [_SrcBlend] [_DstBlend], One OneMinusSrcAlpha
            AlphaToMask [_AlphaToMask]
            HLSLPROGRAM
            #pragma target 5.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase nolightmap nodynlightmap nodirlightmap
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma shader_feature_local _ _ALPHATEST_ON _ALPHABLEND_ON _DITHER_ON
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _HAIRSPECULAR
            #pragma shader_feature_local_fragment _MASKMAP
            #pragma shader_feature_local_fragment _MASKMAP2
            #pragma shader_feature_local_fragment _SPECULAR
            #pragma shader_feature_local_fragment _MATCAP
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local_fragment _EMISSIONMAP
            #pragma shader_feature_local_fragment _EDGESHADE
            #pragma shader_feature_local_fragment _MATCAP_ADD
            #pragma shader_feature_local_fragment _METAL
            #pragma shader_feature_local_fragment _BACKLIGHT
            #pragma shader_feature_local_fragment _FACESHADE
            #pragma shader_feature_local_fragment _GLITTER
            #pragma shader_feature_local_vertex _LTCGI
            #pragma shader_feature_local_fragment _AUDIOLINK
            #define HS_PASS_BASE
            #include "NocturneShader.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "ADD"
            Tags { "LightMode"="ForwardAdd" }
            Stencil { Ref [_StencilRef] Comp [_StencilComp] Pass [_StencilPass] }
            Cull [_Cull]
            ZWrite Off
            Blend One One, Zero One
            BlendOp Max, Add
            HLSLPROGRAM
            #pragma target 5.0
            #pragma vertex vert
            #pragma fragment frag
            // ライトの影は受けない（ほかの人のライトが落とす影を拾わないため）。自分の影は SHADE が担当
            #pragma multi_compile_fwdadd
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma shader_feature_local _ _ALPHATEST_ON _ALPHABLEND_ON _DITHER_ON
            #define HS_PASS_ADD
            #include "NocturneShader.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "SHADE"
            Tags { "LightMode"="ForwardAdd" }
            Stencil { Ref [_StencilRef] Comp [_StencilComp] Pass [_StencilPass] }
            Cull [_Cull]
            ZWrite Off
            Blend Zero SrcColor, Zero One
            HLSLPROGRAM
            #pragma target 5.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdadd_fullshadows
            #pragma skip_variants POINT POINT_COOKIE DIRECTIONAL DIRECTIONAL_COOKIE SHADOWS_CUBE SHADOWS_SCREEN
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma shader_feature_local _ _ALPHATEST_ON _ALPHABLEND_ON _DITHER_ON
            #define HS_PASS_SHADE
            #include "NocturneShader.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "OUTLINE"
            Tags { "LightMode"="ForwardBase" }
            Stencil { Ref [_StencilRef] Comp [_StencilComp] Pass [_StencilPass] }
            Cull Front
            ZTest Less
            ZWrite [_ZWrite]
            Blend [_SrcBlend] [_DstBlend], One OneMinusSrcAlpha
            AlphaToMask [_AlphaToMask]
            HLSLPROGRAM
            #pragma target 5.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ VERTEXLIGHT_ON
            #pragma shader_feature_local _ _ALPHATEST_ON _ALPHABLEND_ON _DITHER_ON
            #pragma shader_feature_local_fragment _OUTLINETEX
            #define HS_PASS_BASE
            #define HS_OUTLINE
            #include "NocturneShader.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "SHADOW"
            Tags { "LightMode"="ShadowCaster" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 5.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_shadowcaster
            #pragma multi_compile_instancing
            #pragma shader_feature_local _ _ALPHATEST_ON _ALPHABLEND_ON _DITHER_ON
            #define HS_PASS_SHADOW
            #include "NocturneShader.hlsl"
            ENDHLSL
        }
    }
}
