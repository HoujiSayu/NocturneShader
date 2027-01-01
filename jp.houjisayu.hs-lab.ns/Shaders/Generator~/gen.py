# NocturneShader の 2 つの .shader を作る。中身を変えるときはこのファイルを直して python gen.py を実行する
import os; os.chdir(os.path.join(os.path.dirname(os.path.abspath(__file__)),'..'))
P='''Shader "HS-Lab/NocturneShader%(suffix)s"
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
        [Toggle(_MASKMAP)] _UseMask ("マスクを使う", Float) = 0
        [NoScaleOffset] _MaskTex ("マスク", 2D) = "white" {}
        [Enum(R,0,G,1,B,2,A,3)] _MaskMatCap ("乗算マットキャップのマスク", Int) = 0
        [Enum(R,0,G,1,B,2,A,3)] _MaskMatCapAdd ("加算マットキャップのマスク", Int) = 0
        [Enum(R,0,G,1,B,2,A,3)] _MaskRim ("輪郭の光のマスク", Int) = 1
        [Enum(R,0,G,1,B,2,A,3)] _MaskEmission ("発光のマスク", Int) = 2
        [Enum(R,0,G,1,B,2,A,3)] _MaskGloss ("ツヤのマスク", Int) = 3

        [Header(Light)]
        _LightBoost ("明るさの補正", Range(1,4)) = 1
        _MinLight ("明るさの下限", Range(0,1)) = 0.1
        [Toggle(_LTCGI)] _UseLTCGI ("LTCGI（ワールドの画面の光）を受ける", Float) = 0

        [Header(Shade)]
        [NoScaleOffset] _RampTex ("グラデーション", 2DArray) = "white" {}
        [IntRange] _ShadeRamp ("陰のグラデーション番号", Range(0,31)) = 0
        [Toggle(_EDGESHADE)] _UseEdge ("縁を暗くする", Float) = 0
        [IntRange] _EdgeRamp ("縁の暗さのグラデーション番号", Range(0,31)) = 0

        [Header(Rim)]
        _RimColor ("輪郭の光の色", Color) = (0.12,0.12,0.12,1)
        _RimStart ("始まり", Range(0,1)) = 0.55
        _RimEnd ("終わり", Range(0,1.01)) = 0.95
        _RimAlbedo ("元の色を混ぜる", Range(0,1)) = 0

        [Header(Specular)]
        [Toggle(_SPECULAR)] _UseSpecular ("ツヤを使う", Float) = 0
        _SpecColor2 ("ツヤの色", Color) = (0.2,0.2,0.2,1)
        _SpecAlbedo ("ツヤに元の色を混ぜる", Range(0,1)) = 0
        _Roughness ("粗さ", Range(0.05,1)) = 0.5
        [Toggle] _SpecToon ("塗りのようなツヤにする", Float) = 0
        _SpecStart ("塗りのツヤの始まり", Range(0,1)) = 0.4
        _SpecEnd ("塗りのツヤの終わり", Range(0,1.01)) = 0.6

        [Header(Hair)]
        [Toggle(_HAIRSPECULAR)] _UseHair ("髪の輪を使う", Float) = 0
        [IntRange] _HairRamp ("髪の輪のグラデーション番号", Range(0,31)) = 0

        _HairAlbedo ("髪の輪に元の色を混ぜる", Range(0,1)) = 1

        [Header(MatCap)]
        [Toggle(_MATCAP)] _UseMatCap ("マットキャップ (乗算) を使う", Float) = 0
        [NoScaleOffset] _MatCapTex ("マットキャップ", 2D) = "white" {}
        _MatCapColor ("色", Color) = (1,1,1,1)
        [Toggle(_MATCAP_ADD)] _UseMatCapAdd ("マットキャップ (加算) を使う", Float) = 0
        [NoScaleOffset] _MatCapAddTex ("マットキャップ (加算)", 2D) = "black" {}
        _MatCapAddColor ("色 (加算)", Color) = (1,1,1,1)
        _MatCapAddAlbedo ("元の色を混ぜる (加算)", Range(0,1)) = 0

        [Header(Emission)]
        [Toggle(_EMISSION)] _UseEmission ("発光を使う", Float) = 0
        [HDR] _EmissionColor ("発光の色", Color) = (0,0,0,1)
        _EmissionAlbedo ("発光に元の色を混ぜる", Range(0,1)) = 0
        [Toggle(_EMISSIONMAP)] _UseEmissionMap ("発光テクスチャを使う", Float) = 0
        [NoScaleOffset] _EmissionMap ("発光テクスチャ", 2D) = "white" {}
        [NoScaleOffset] _EmissionMap2 ("発光テクスチャ 2", 2D) = "black" {}
        [HDR] _EmissionColor2 ("発光 2 の色", Color) = (0,0,0,1)
        [Toggle(_AUDIOLINK)] _UseAudioLink ("AudioLink で発光を揺らす", Float) = 0
        [Enum(Bass,0,LowMid,1,HighMid,2,Treble,3)] _AudioLinkBand ("帯域", Float) = 0
        _AudioLinkStrength ("揺らす強さ", Range(0,1)) = 1
        _AudioLinkIdle ("AudioLink が無い所での明るさ", Range(0,1)) = 1
%(olprop)s
        [Header(Shadow)]
        _SelfShadowStrength ("自分の影の濃さ", Range(0,1)) = 1
        [Toggle] _SelfShadowFace ("顔として扱う（顔の影を顔自身には落とさない）", Float) = 0
        _SelfShadowOffset ("自分の影のずらし (m)", Range(0,0.05)) = 0.009
        _SelfShadowReach ("密着した物の影を拾う深さ (m)", Range(0,0.05)) = 0.006
        _SelfShadowSmooth ("影の輪郭をならす広さ (m)", Range(0.0002,0.005)) = 0.0004
        _SelfShadowEdge ("影の輪郭のぼかし", Range(0.02,0.5)) = 0.15
        _SelfShadowForm ("光の反対側を影にする", Range(0,1)) = 1
        _SelfShadowLight ("遠い物の影をぼかす (光源の半径 m)", Range(0,0.5)) = 0.08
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
            #pragma shader_feature_local_fragment _SPECULAR
            #pragma shader_feature_local_fragment _MATCAP
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local_fragment _EMISSIONMAP
            #pragma shader_feature_local_fragment _EDGESHADE
            #pragma shader_feature_local_fragment _MATCAP_ADD
            #pragma shader_feature_local_vertex _LTCGI
            #pragma shader_feature_local_vertex _AUDIOLINK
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
%(olpass)s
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
'''
olprop='''
        [Header(Outline)]
        _OutlineColor ("輪郭線の色", Color) = (0.45,0.3,0.28,1)
        _OutlineWidth ("輪郭線の太さ (cm)", Range(0,1)) = 0.03
        [NoScaleOffset] _OutlineMask ("太さのマスク（黒い所は線を出さない）", 2D) = "white" {}
        _OutlineFixWidth ("近くで見たとき細くする", Range(0,1)) = 0
'''
olpass='''
        Pass
        {
            Name "OUTLINE"
            Tags { "LightMode"="ForwardBase" }
            Stencil { Ref [_StencilRef] Comp [_StencilComp] Pass [_StencilPass] }
            Cull Front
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
            #define HS_PASS_BASE
            #define HS_OUTLINE
            #include "NocturneShader.hlsl"
            ENDHLSL
        }
'''
for n,s,a,b in(("NocturneShader"," ","",""),("NocturneShader_Outline"," (Outline)",olprop,olpass)):
    open("%s.shader"%n,"w",encoding="utf-8",newline="\n").write(P%dict(suffix=s.rstrip(),olprop=a,olpass=b))
