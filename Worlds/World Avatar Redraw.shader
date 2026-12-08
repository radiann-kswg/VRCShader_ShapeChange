Shader "ShapeChange/World Avatar Redraw"
{
    Properties
    {
        _MainTex ("Source texture", 2D) = "white" {}
        _Color ("Source tint", Color) = (1,1,1,1)
        _Cutoff ("Alpha cutoff", Range(0,1)) = 0.1
    }

    CGINCLUDE
    #include "UnityCG.cginc"
    #define _SCMode _UdonShapeChangeWorldMode
    #define _SCSize _UdonShapeChangeWorldSize
    #define _SCBoxAspect _UdonShapeChangeWorldBoxAspect
    #define _SCInflation _UdonShapeChangeWorldInflation
    #define _SCThickness _UdonShapeChangeWorldThickness
    #define _SCLayer _UdonShapeChangeWorldLayer
    #define _SCPressSpread _UdonShapeChangeWorldPressSpread
    #define _SCPanelWidth _UdonShapeChangeWorldPanelWidth
    #define _SCClothBend _UdonShapeChangeWorldClothBend
    #define _SCSmoothEnvelope _UdonShapeChangeWorldSmoothEnvelope
    #define _SCAmount _UdonShapeChangeWorldAmount
    #define _SCEnabled _UdonShapeChangeWorldEnabled
    #define _SCReady _UdonShapeChangeWorldReady
    #define _SCUpright _UdonShapeChangeWorldUpright
    #define _SCPreserveSurface _UdonShapeChangeWorldPreserveSurface
    #define _SCSurfaceFollow _UdonShapeChangeWorldSurfaceFollow
    #define _SCHeadFront _UdonShapeChangeWorldHeadFront
    #define _SCPanelBottom _UdonShapeChangeWorldPanelBottom
    #define _SCBodyBase _UdonShapeChangeWorldBodyBase
    #define _SCFaceStart _UdonShapeChangeWorldFaceStart
    #define _SCFaceCoverage _UdonShapeChangeWorldFaceCoverage
    #define _SCFrame _UdonShapeChangeWorldFrame
    #define _SCMeasure _UdonShapeChangeWorldMeasure
    #define _SCHead _UdonShapeChangeWorldHead
    #define _SCNormalBlend _UdonShapeChangeWorldInternalNormalBlend
    #define _SCPanelProfile _UdonShapeChangeWorldPanelProfile
    #define _SCProxy _UdonShapeChangeWorldProxy
    #define _SCUseProxy _UdonShapeChangeWorldUseProxy
    #define _SCSeated _UdonShapeChangeWorldSeated
    #define _SCRigReady _UdonShapeChangeWorldRigReady
    #define _SCFaceSize _UdonShapeChangeWorldFaceSize
    #define _SCAccessory _UdonShapeChangeWorldAccessory
    #define _SCAppendage _UdonShapeChangeWorldAppendage
    #define _SCArms _UdonShapeChangeWorldArms
    #define _SCLegs _UdonShapeChangeWorldLegs
    #define _SCArmMorph _UdonShapeChangeWorldArmMorph
    #define _SCLegMorph _UdonShapeChangeWorldLegMorph
    #define _SCArmL _UdonShapeChangeWorldArmL
    #define _SCArmR _UdonShapeChangeWorldArmR
    #define _SCLegL _UdonShapeChangeWorldLegL
    #define _SCLegR _UdonShapeChangeWorldLegR
    #include "Packages/net.numbertales-radiann.shapechange/ShapeChange.hlsl"

    sampler2D _MainTex;
    float4 _MainTex_ST;
    half4 _Color;
    float _Cutoff;
    float4 _UdonShapeChangeWorldOrigin, _UdonShapeChangeWorldRight, _UdonShapeChangeWorldForward;
    float _UdonShapeChangeWorldClip, _UdonShapeChangeWorldNormalBlend;

    struct DrawVertex
    {
        float4 position : POSITION;
        float3 normal : NORMAL;
        float2 uv : TEXCOORD0;
    };

    struct DrawPixel
    {
        float4 position : SV_POSITION;
        float2 uv : TEXCOORD0;
        float3 source : TEXCOORD1;
        float3 normal : TEXCOORD2;
    };

    float3 ToSubject(float3 direction)
    {
        return float3(dot(direction, _UdonShapeChangeWorldRight.xyz), direction.y,
            dot(direction, _UdonShapeChangeWorldForward.xyz));
    }

    float3 ToWorld(float3 direction)
    {
        return direction.x * _UdonShapeChangeWorldRight.xyz + float3(0, direction.y, 0)
            + direction.z * _UdonShapeChangeWorldForward.xyz;
    }

    float2 EncodeNormal(float3 normal)
    {
        float2 plane = normal.xy / dot(abs(normal), float3(1,1,1));
        if (normal.z >= 0) return plane;
        return (1 - abs(plane.yx)) * float2(plane.x >= 0 ? 1 : -1, plane.y >= 0 ? 1 : -1);
    }

    DrawPixel vert(DrawVertex input)
    {
        DrawPixel output;
        float height = max(_UdonShapeChangeWorldOrigin.w, 0.1);
        float3 source = ToSubject(mul(unity_ObjectToWorld, input.position).xyz - _UdonShapeChangeWorldOrigin.xyz) / height;
        float3 sourceNormal = SCNormalize(ToSubject(UnityObjectToWorldNormal(input.normal)), float3(0,1,0));
        float3 normal = sourceNormal;
        float3 axis = abs(normal.y) < 0.9 ? float3(0,1,0) : float3(1,0,0);
        float4 tangent = float4(normalize(cross(axis, normal)), 1);
        float4 vertex = float4(source, 1);

        // Use the skinned position to deform, and keep the source UV for texture sampling.
        SCDeform(vertex, normal, tangent, source.xy, float2(source.z,0), float2(0,0), EncodeNormal(normal),
            float3(0,0,0), float3(0,0,0), float3(0,0,0), 0);
        output.position = UnityWorldToClipPos(_UdonShapeChangeWorldOrigin.xyz + height * ToWorld(vertex.xyz));
        output.source = source;
        output.uv = TRANSFORM_TEX(input.uv, _MainTex);
        output.normal = SCNormalize(lerp(sourceNormal, normal, saturate(_UdonShapeChangeWorldNormalBlend)), sourceNormal);
        return output;
    }

    half4 Surface(DrawPixel input)
    {
        clip(_UdonShapeChangeWorldOrigin.w - 0.1);
        if (_UdonShapeChangeWorldClip > 0.5)
        {
            clip(float3(0.85, 1.30, 0.75) - float3(abs(input.source.x), input.source.y, abs(input.source.z)));
            clip(input.source.y + 0.24);
        }

        half light = 0.78 + 0.22 * saturate(dot(normalize(input.normal), half3(0.36,0.86,0.36)));
        half4 color = tex2D(_MainTex, input.uv) * _Color;
        return half4(color.rgb * light, color.a);
    }

    half4 Opaque(DrawPixel input) : SV_Target
    {
        return half4(Surface(input).rgb, 1);
    }

    half4 Cutout(DrawPixel input) : SV_Target
    {
        half4 color = Surface(input);
        clip(color.a - max(_Cutoff, 0.01));
        return half4(color.rgb, 1);
    }

    half4 Transparent(DrawPixel input) : SV_Target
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
            #pragma target 3.5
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
            #pragma target 3.5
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
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment Transparent
            ENDCG
        }
    }

    Fallback Off
}
