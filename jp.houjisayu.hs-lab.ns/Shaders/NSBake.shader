// lilToon からの移行で、画像をまとめるときだけ使う（アバターには入らない）
Shader "Hidden/HS-Lab/NSBake"
{
    Properties
    {
        _MainTex ("", 2D) = "white" {}
        _T0 ("", 2D) = "white" {}
        _T1 ("", 2D) = "white" {}
        _T2 ("", 2D) = "white" {}
        _T3 ("", 2D) = "white" {}
        _Scale ("", Vector) = (1,1,1,1)
        _AlphaMask ("", 2D) = "white" {}
        _Shade1 ("", 2D) = "black" {}
        _Shade2 ("", 2D) = "black" {}
        _Shade3 ("", 2D) = "black" {}
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex, _T0, _T1, _T2, _T3, _AlphaMask;
        float4 _Scale, _AlphaMask_ST;
        float _AlphaMaskMode, _AlphaMaskScale, _AlphaMaskValue;
        float gray(sampler2D t, float2 uv) { return dot(tex2D(t, uv).rgb, float3(0.2126, 0.7152, 0.0722)); }
        ENDCG
        Pass    // 0: マスク 4 枚を 1 枚に
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target { return saturate(float4(gray(_T0, i.uv), gray(_T1, i.uv), gray(_T2, i.uv), gray(_T3, i.uv)) * _Scale); }
            ENDCG
        }
        Pass    // 1: 画像 × マスク
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target { return tex2D(_MainTex, i.uv) * tex2D(_T0, i.uv); }
            ENDCG
        }
        Pass    // 2: 透明度のマスクを焼き込む（lilToon の _AlphaMaskMode と同じ）
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target
            {
                float4 c = tex2D(_MainTex, i.uv);
                float a = saturate(tex2D(_AlphaMask, i.uv * _AlphaMask_ST.xy + _AlphaMask_ST.zw).r * _AlphaMaskScale + _AlphaMaskValue);
                if (_AlphaMaskMode == 1) c.a = a;
                if (_AlphaMaskMode == 2) c.a *= a;
                if (_AlphaMaskMode == 3) c.a = saturate(c.a + a);
                if (_AlphaMaskMode == 4) c.a = saturate(c.a - a);
                return c;
            }
            ENDCG
        }
        Pass    // 3: いつも影にする場所を焼き込む（光が正面から当たっているときの lilToon の計算と同じ）
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            sampler2D _Shade1, _Shade2, _Shade3;
            float4 _ShadeColor1, _ShadeColor2, _ShadeColor3, _ShadeEdge1, _ShadeEdge2, _ShadeEdge3, _AOShift, _AOShift2, _ShadeLine, _Whole, _ShadeOption;
            float toon(float v, float a, float b) { return (v - a) / max(b - a, 0.002); }
            float3 tint(sampler2D t, float2 uv, float3 albedo, float3 color) { float4 x = tex2D(t, uv); return lerp(albedo, x.rgb, x.a) * color; }
            float4 frag(v2f_img i) : SV_Target
            {
                float4 c = tex2D(_MainTex, i.uv);
                float3 mask = tex2D(_T0, i.uv).rgb;
                mask = saturate(float3(mask.r * _AOShift.x + _AOShift.y, mask.g * _AOShift.z + _AOShift.w, mask.b * _AOShift2.x + _AOShift2.y));
                float3 v = _ShadeOption.z > 0.5 ? 1 : mask;
                float4 l = float4(toon(v.r, _ShadeEdge1.x, _ShadeEdge1.y), toon(v.g, _ShadeEdge2.x, _ShadeEdge2.y), toon(v.b, _ShadeEdge3.x, _ShadeEdge3.y), toon(v.r, _ShadeEdge1.z, _ShadeEdge1.y));
                l = saturate(_ShadeOption.z > 0.5 ? l * mask.rgbr : l);
                l.x = lerp(1, l.x, _ShadeOption.x * tex2D(_T1, i.uv).r);
                float3 s = tint(_Shade1, i.uv, c.rgb, _ShadeColor1.rgb);
                s = lerp(s, tint(_Shade2, i.uv, c.rgb, _ShadeColor2.rgb), (1 - l.y) * _ShadeColor2.a);
                s = lerp(s, tint(_Shade3, i.uv, c.rgb, _ShadeColor3.rgb), (1 - l.z) * _ShadeColor3.a);
                s = lerp(s, s * c.rgb * _Whole.rgb, _ShadeOption.y);
                s = lerp(min(s, c.rgb), c.rgb, l.w * _ShadeLine.rgb);
                return float4(lerp(s, c.rgb, l.x), c.a);
            }
            ENDCG
        }
        Pass    // 4: マットキャップの拡大・ずらし・ぼかし
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 _Cap; float _CapLod;
            float4 frag(v2f_img i) : SV_Target { return tex2Dlod(_MainTex, float4(((i.uv * 2 - 1) * _Cap.xy + _Cap.zw) * 0.5 + 0.5, 0, _CapLod)); }
            ENDCG
        }
    }
}
