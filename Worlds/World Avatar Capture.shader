Shader "ShapeChange/World Avatar Capture"
{
    Properties
    {
        _MainTex ("Source texture", 2D) = "white" {}
        _Color ("Source tint", Color) = (1,1,1,1)
        _Cutoff ("Alpha cutoff", Range(0,1)) = 0.1
    }

    CGINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MainTex;
    float4 _MainTex_ST;
    half4 _Color;
    float _Cutoff;
    float4 _UdonShapeChangeWorldOrigin, _UdonShapeChangeWorldRight, _UdonShapeChangeWorldForward;
    float _UdonShapeChangeWorldClip, _UdonShapeChangeWorldCaptureDirection;

    struct CapturePixel
    {
        float4 position : SV_POSITION;
        float2 uv : TEXCOORD0;
        float3 source : TEXCOORD1;
    };

    CapturePixel vert(appdata_base input)
    {
        CapturePixel output;
        output.position = UnityObjectToClipPos(input.vertex);
        output.uv = TRANSFORM_TEX(input.texcoord, _MainTex);
        float3 offset = mul(unity_ObjectToWorld, input.vertex).xyz - _UdonShapeChangeWorldOrigin.xyz;
        output.source = float3(dot(offset, _UdonShapeChangeWorldRight.xyz), offset.y,
            dot(offset, _UdonShapeChangeWorldForward.xyz)) / max(_UdonShapeChangeWorldOrigin.w, 0.1);
        // Keep the capture and the shell lookup in the same subject coordinates.
        // The camera still supplies visibility/depth; its viewport no longer sets the UV mapping.
        if (abs(_UdonShapeChangeWorldCaptureDirection) > 0.5)
        {
            float2 ndc = float2(-_UdonShapeChangeWorldCaptureDirection * output.source.x, output.source.y - 0.55) / 0.75;
            ndc.y *= _ProjectionParams.x;
            output.position.xy = ndc * output.position.w;
        }
        return output;
    }

    half4 Surface(CapturePixel input)
    {
        clip(_UdonShapeChangeWorldOrigin.w - 0.1);
        if (_UdonShapeChangeWorldClip > 0.5)
        {
            clip(float3(0.85, 1.30, 0.75) - float3(abs(input.source.x), input.source.y, abs(input.source.z)));
            clip(input.source.y + 0.24);
        }
        return tex2D(_MainTex, input.uv) * _Color;
    }

    half4 Opaque(CapturePixel input) : SV_Target
    {
        return half4(Surface(input).rgb, 1);
    }

    half4 Cutout(CapturePixel input) : SV_Target
    {
        half4 color = Surface(input);
        clip(color.a - max(_Cutoff, 0.01));
        return half4(color.rgb, 1);
    }

    half4 Transparent(CapturePixel input) : SV_Target
    {
        half4 color = Surface(input);
        clip(color.a - 0.08);
        return half4(color.rgb, 1);
    }
    ENDCG

    SubShader
    {
        Tags { "RenderType"="Opaque" "DisableBatching"="True" }
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment Opaque
            ENDCG
        }
    }

    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "DisableBatching"="True" }
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment Cutout
            ENDCG
        }
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment Transparent
            ENDCG
        }
    }

    Fallback Off
}
