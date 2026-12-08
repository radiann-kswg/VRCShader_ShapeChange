Shader "ShapeChange/World Avatar Projector"
{
    Properties
    {
        _Color ("Shape color", Color) = (0.34,0.74,0.67,1)
        [HideInInspector] _ShapeSubjectOrigin ("Subject foot XYZ / height", Vector) = (0,0,0,0)
        [HideInInspector] _ShapeSubjectRight ("Subject right", Vector) = (1,0,0,0)
        [HideInInspector] _ShapeSubjectForward ("Subject forward", Vector) = (0,0,1,0)
        [HideInInspector] _ShapeViewOffset ("World display offset", Vector) = (0,0,0,0)
        [HideInInspector] _ShapeDisplayScale ("Display scale", Float) = 0.62
        [HideInInspector] _ShapeClipSource ("Clip shared avatar layer", Float) = 1
        [HideInInspector] _SCEnabled ("Shape enabled", Float) = 1
        [HideInInspector] _SCReady ("Shape ready", Float) = 1
        [HideInInspector] _SCAmount ("Shape amount", Float) = 1
        [HideInInspector] _SCMode ("Shape mode", Float) = 0
        [HideInInspector] _SCFrame ("Normalized origin and height", Vector) = (0,0,0,1)
        [HideInInspector] _SCMeasure ("Neck / head height / half width / half depth", Vector) = (0.76,0.23,0.17,0.10)
        [HideInInspector] _SCHead ("Head center XY / half width / center Z", Vector) = (0,0.9,0.08,0)
        [HideInInspector] _SCUpright ("Upright shape", Float) = 1
        [HideInInspector] _SCPreserveSurface ("Retain facial relief", Float) = 1
        [HideInInspector] _SCSurfaceFollow ("Shape following", Float) = 0.12
        [HideInInspector] _SCHeadFront ("Head front extent", Float) = 0.09
        [HideInInspector] _SCPanelBottom ("Torso panel bottom", Float) = 0.25
        [HideInInspector] _SCBodyBase ("Body base", Float) = 0.45
        [HideInInspector] _SCFaceStart ("Face starts at", Float) = 0.44
        [HideInInspector] _SCFaceCoverage ("Face coverage", Float) = 0.4
        _SCSize ("Size", Float) = 1
        _SCNormalBlend ("Deformation normals", Float) = 1
        [HideInInspector] _ShapeDeformNormals ("Internal deformation normals", Float) = 1
        _SCBoxAspect ("Box width / height / depth", Vector) = (1,1,1,0)
        _SCInflation ("Inflation", Float) = 1.3
        _SCThickness ("Thickness", Float) = 0.025
        _SCLayer ("Layer depth", Float) = 0.025
        _SCPressSpread ("Press spread", Float) = 0.5
        _SCPanelWidth ("Panel width", Float) = 0.7
        _SCClothBend ("Cloth bend", Float) = 0.06
        _SCSmoothEnvelope ("Smooth envelope", Float) = 1
        [HideInInspector] _SCPanelProfile ("Panel row bounds", 2D) = "black" {}
    }

    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" "DisableBatching"="True" }
        Pass
        {
            Cull Off
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #define _SCNormalBlend _ShapeDeformNormals
            #include "Packages/net.numbertales-radiann.shapechange/ShapeChange.hlsl"
            #undef _SCNormalBlend
            #include "World Avatar Appearance.cginc"

            float4 _ShapeSubjectOrigin, _ShapeSubjectRight, _ShapeSubjectForward, _ShapeViewOffset;
            half4 _Color;
            float _SCNormalBlend, _ShapeDisplayScale, _ShapeClipSource;

            struct VertexInput
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct PixelInput
            {
                float4 position : SV_POSITION;
                float3 source : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 sourceNormal : TEXCOORD2;
                float3 partData : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float3 SubjectCoordinates(float3 direction)
            {
                return float3(dot(direction, _ShapeSubjectRight.xyz), direction.y,
                    dot(direction, _ShapeSubjectForward.xyz));
            }

            float3 WorldCoordinates(float3 direction)
            {
                return direction.x * _ShapeSubjectRight.xyz + float3(0, direction.y, 0)
                    + direction.z * _ShapeSubjectForward.xyz;
            }

            float2 EncodeNormal(float3 normal)
            {
                float2 projected = normal.xy / dot(abs(normal), float3(1,1,1));
                if (normal.z >= 0) return projected;
                return (1 - abs(projected.yx)) * float2(projected.x >= 0 ? 1 : -1, projected.y >= 0 ? 1 : -1);
            }

            PixelInput vert(VertexInput input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                PixelInput output;
                UNITY_INITIALIZE_OUTPUT(PixelInput, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float height = max(_ShapeSubjectOrigin.w, 0.1);
                float3 worldPosition = mul(unity_ObjectToWorld, input.vertex).xyz;
                output.source = SubjectCoordinates(worldPosition - _ShapeSubjectOrigin.xyz) / height;
                float3 normal = SCNormalize(SubjectCoordinates(UnityObjectToWorldNormal(input.normal)), float3(0,1,0));
                float3 sourceNormal = normal;
                output.sourceNormal = sourceNormal;
                float3 axis = abs(normal.y) < 0.9 ? float3(0,1,0) : float3(1,0,0);
                float4 tangent = float4(normalize(cross(axis, normal)), 1);
                float4 deformed = float4(output.source, 1);
                output.partData = float3(1, 0, 0);

                // The live skinned vertex supplies the rest position for this pass.
                // Imported avatar UV channels do not contain ShapeChange's baked weights.
                if (_UdonShapeChangeWorldClosed > 0.5 && SCWorldClosedMode(_SCMode))
                {
                    float3 destination;
                    SCWorldKeptPart(output.source, _SCMode, _SCSize, destination, output.partData);
                    deformed.xyz = destination;
                }
                else
                {
                    SCDeform(deformed, normal, tangent, output.source.xy, float2(output.source.z, 0),
                        float2(0,0), EncodeNormal(normal), float3(0,0,0), float3(0,0,0), float3(0,0,0), 0);
                }
                float3 destination = _ShapeSubjectOrigin.xyz + _ShapeViewOffset.xyz
                    + (height * _ShapeDisplayScale) * WorldCoordinates(deformed.xyz);
                output.position = UnityWorldToClipPos(destination);
                output.normal = WorldCoordinates(SCNormalize(lerp(sourceNormal, normal, saturate(_SCNormalBlend)), normal));
                return output;
            }

            half4 frag(PixelInput input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                clip(_ShapeSubjectOrigin.w - 0.1);
                SCWorldClipPart(input.partData);
                if (_ShapeClipSource > 0.5)
                {
                    // These bounds are in the source frame, before any shape displacement.
                    clip(float3(0.85, 1.30, 0.75) - float3(abs(input.source.x), input.source.y, abs(input.source.z)));
                    clip(input.source.y + 0.24);
                }
                half3 normal = SCNormalize(input.normal, float3(0,1,0));
                half light = saturate(dot(normal, half3(0.36, 0.86, -0.36)));
                half3 color = SCWorldColor(input.source, normalize(input.sourceNormal), _Color.rgb, false);
                return half4(color * (0.58 + 0.42 * light), 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
