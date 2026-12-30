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
    }
}
