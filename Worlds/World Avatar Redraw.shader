Shader "ShapeChange/World Avatar Redraw"
{
    Properties
    {
        _MainTex ("Source texture", 2D) = "white" {}
        _Color ("Source tint", Color) = (1,1,1,1)
        _Cutoff ("Alpha cutoff", Range(0,1)) = 0.1
    }

    CGINCLUDE
    #include "World Avatar Shape Uniforms.cginc"

    float _UdonShapeChangeWorldNormalBlend;
    sampler2D _MainTex;
    float4 _MainTex_ST;
    half4 _Color;
    float _Cutoff;
    float4 _UdonShapeChangeWorldOrigin, _UdonShapeChangeWorldRight, _UdonShapeChangeWorldForward;
    float _UdonShapeChangeWorldClip;
    float4 _UdonShapeChangeWorldDisplay;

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
        float3 partData : TEXCOORD3;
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
        output.partData = float3(1, 0, 0);

        if (_UdonShapeChangeWorldClosed > 0.5 && SCWorldClosedMode(_SCMode))
        {
            float3 destination;
            SCWorldKeptPart(source, _SCMode, _SCSize, destination, output.partData);
            vertex.xyz = destination;
        }
        else
        {
            SCDeform(vertex, normal, tangent, source.xy, float2(source.z,0), float2(0,0), EncodeNormal(normal),
                float3(0,0,0), float3(0,0,0), float3(0,0,0), 0);
        }
        float scale = _UdonShapeChangeWorldDisplay.w > 0 ? _UdonShapeChangeWorldDisplay.w : 1;
        output.position = UnityWorldToClipPos(_UdonShapeChangeWorldOrigin.xyz + _UdonShapeChangeWorldDisplay.xyz +
            height * scale * ToWorld(vertex.xyz));
        output.source = source;
        output.uv = TRANSFORM_TEX(input.uv, _MainTex);
        output.normal = SCNormalize(lerp(sourceNormal, normal, saturate(_UdonShapeChangeWorldNormalBlend)), sourceNormal);
        return output;
    }

    half4 Surface(DrawPixel input)
    {
        clip(_UdonShapeChangeWorldOrigin.w - 0.1);
        SCWorldClipPart(input.partData);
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
        Tags { "RenderType"="ShapeChangeClosedSurface" "DisableBatching"="True" }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex VolumeVert
            #pragma fragment VolumeFrag
            #pragma multi_compile_instancing
            #include "World Avatar Volume.cginc"
            ENDCG
        }
    }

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
