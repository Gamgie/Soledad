// One bloom for the whole DomeMaster (DomeOutput): the renders a Dome180 is made of would each bloom on their own, and
// the glow of a strong light would stop at the border of its render.
// The image is already tonemapped, so a sun is no more than white: pass 0 undoes a simple tonemap (c / (1.02 - luminance)),
// which gives whites their strength back, and keeps what is above the threshold.
// Passes: 0 bright parts, 1 downsample, 2 upsample (mixed with the level above), 3 image + bloom, inside the circle.
Shader "Hidden/Soledad/DomeBloom"
{
    Properties { _MainTex ("", 2D) = "black" {} }

    HLSLINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MainTex, _BloomTex;
    float4 _MainTex_TexelSize, _BloomTex_TexelSize;
    float _Threshold, _Scatter, _Intensity;

    float3 Box(sampler2D tex, float2 uv, float2 d)
    {
        return (tex2D(tex, uv + float2(-d.x, -d.y)).rgb + tex2D(tex, uv + float2(d.x, -d.y)).rgb
              + tex2D(tex, uv + float2(-d.x, d.y)).rgb + tex2D(tex, uv + float2(d.x, d.y)).rgb) * 0.25;
    }

    float3 Tent(sampler2D tex, float2 uv, float2 d)
    {
        float3 c = tex2D(tex, uv).rgb * 4;
        c += (tex2D(tex, uv + float2(d.x, 0)).rgb + tex2D(tex, uv - float2(d.x, 0)).rgb
            + tex2D(tex, uv + float2(0, d.y)).rgb + tex2D(tex, uv - float2(0, d.y)).rgb) * 2;
        c += tex2D(tex, uv + d).rgb + tex2D(tex, uv - d).rgb
           + tex2D(tex, uv + float2(d.x, -d.y)).rgb + tex2D(tex, uv + float2(-d.x, d.y)).rgb;
        return c / 16;
    }

    float4 FragBright(v2f_img i) : SV_Target
    {
        float3 c = saturate(Box(_MainTex, i.uv, _MainTex_TexelSize.xy));
        float m = dot(c, float3(0.2126, 0.7152, 0.0722)); // luminance: a saturated orange is not a light
        c /= 1.02 - m;                              // white = 50
        m /= 1.02 - m;
        return float4(c * max(0, m - _Threshold) / max(m, 1e-4), 1);
    }
    float4 FragDown(v2f_img i) : SV_Target { return float4(Tent(_MainTex, i.uv, _MainTex_TexelSize.xy), 1); }
    float4 FragUp(v2f_img i) : SV_Target
    {
        return float4(lerp(tex2D(_MainTex, i.uv).rgb, Tent(_BloomTex, i.uv, _BloomTex_TexelSize.xy), _Scatter), 1);
    }
    float4 FragFinal(v2f_img i) : SV_Target
    {
        float4 c = tex2D(_MainTex, i.uv);
        float2 p = i.uv * 2 - 1;
        float inside = saturate((1 - length(p)) * 0.5 * _MainTex_TexelSize.z);
        float3 b = Tent(_BloomTex, i.uv, _BloomTex_TexelSize.xy) * _Intensity * inside;
        b = b / (1 + max(b.r, max(b.g, b.b)));      // no hard clipping
        c.rgb = 1 - (1 - saturate(c.rgb)) * (1 - b); // screen
        return c;
    }
    ENDHLSL

    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass { HLSLPROGRAM
            #pragma vertex vert_img
            #pragma fragment FragBright
            ENDHLSL }
        Pass { HLSLPROGRAM
            #pragma vertex vert_img
            #pragma fragment FragDown
            ENDHLSL }
        Pass { HLSLPROGRAM
            #pragma vertex vert_img
            #pragma fragment FragUp
            ENDHLSL }
        Pass { HLSLPROGRAM
            #pragma vertex vert_img
            #pragma fragment FragFinal
            ENDHLSL }
    }
}
