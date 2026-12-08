Shader "ShapeChange/World Avatar Volume"
{
    SubShader
    {
        Tags { "RenderType"="ShapeChangeClosedSurface" "DisableBatching"="True" }
        Pass
        {
            Name "SHAPECHANGE_VOLUME"
            CGPROGRAM
            #pragma vertex VolumeVert
            #pragma fragment VolumeFrag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #include "World Avatar Shape Uniforms.cginc"
            float _UdonShapeChangeWorldNormalBlend;
            #include "World Avatar Volume.cginc"
            ENDCG
        }
    }
    Fallback Off
}
