Shader "ShapeChange/World Avatar Display"
{
    Properties
    {
        _MainTex ("Avatar view", 2D) = "black" {}
        _WorldSphere ("Sphere mesh", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _WorldSphere, _UdonShapeChangeWorldSphereActive, _UdonShapeChangeWorldSize;
            float _UdonShapeChangeWorldNormalBlend;

            struct Attributes
            {
                float4 position : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 radial : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                UNITY_INITIALIZE_OUTPUT(Varyings, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.position = UnityObjectToClipPos(input.position);
                output.uv = input.uv;
                output.radial = input.position.xyz;
                return output;
            }

            half3 SphereColor(float3 direction)
            {
                // The orthographic source faces the player, so its screen right is the player's left.
                float2 uv = float2(0.5 - direction.x * 0.25, 0.5 + direction.y * 0.42);
                half4 image = tex2D(_MainTex, uv);
                half4 average = tex2Dlod(_MainTex, float4(0.5, 0.5, 0, 9));
                half3 baseColor = lerp(half3(0.30,0.33,0.37), saturate(average.rgb / max(average.a, 0.01)),
                    smoothstep(0.01, 0.12, average.a));
                half front = smoothstep(0.03, 0.25, direction.z);
                half3 color = lerp(baseColor, saturate(image.rgb / max(image.a, 0.01)), image.a * front);
                half light = 0.66 + 0.34 * saturate(dot(direction, half3(-0.28,0.82,0.49)));
                return color * lerp(1, light, saturate(_UdonShapeChangeWorldNormalBlend));
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                if (_WorldSphere > 0.5)
                    return half4(SphereColor(normalize(input.radial)), 1);
                if (_UdonShapeChangeWorldSphereActive < 0.5)
                    return half4(tex2D(_MainTex, input.uv).rgb, 1);

                float2 offset = (input.uv - 0.5) / (0.32 * clamp(_UdonShapeChangeWorldSize, 0.05, 1.5));
                float lengthSquared = dot(offset, offset);
                if (lengthSquared > 1)
                    return half4(0.095, 0.078, 0.068, 1);
                float3 direction = float3(-offset.x, offset.y, sqrt(saturate(1 - lengthSquared)));
                return half4(SphereColor(direction), 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
