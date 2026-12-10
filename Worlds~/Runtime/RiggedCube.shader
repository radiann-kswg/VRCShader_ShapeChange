Shader "NumberTales/ShapeChange Worlds/Rigged Cube"
{
    Properties
    {
        _Color ("Shell color", Color) = (0.2, 0.34, 0.42, 1)
        _MainTex ("Live body", 2D) = "black" {}
        _FaceTex ("Live face", 2D) = "black" {}
        _RigPose ("Height, width, lean X, lean Z", Vector) = (1, 1, 0, 0)
        _RigVisible ("Body available", Float) = 0
        _FaceVisible ("Face available", Float) = 0
        _CrownVisible ("Crown available", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }

        CGINCLUDE
        #include "UnityCG.cginc"

        float4 _RigPose;
        float _RigVisible;

        float4 ShellPose()
        {
            return lerp(float4(1, 1, 0, 0), _RigPose, saturate(_RigVisible));
        }

        float3 ShellPosition(float3 source, float4 pose)
        {
            float height = source.y + 0.5;
            return float3(source.x * pose.y + height * pose.z,
                height * pose.x - 0.5, source.z + height * pose.w);
        }

        float3 ShellNormal(float3 normal, float4 pose)
        {
            normal.x /= max(0.001, pose.y);
            normal.y = (normal.y - dot(normal.xz, pose.zw)) / max(0.001, pose.x);
            return normal;
        }
        ENDCG

        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            sampler2D _MainTex;
            sampler2D _FaceTex;
            half4 _Color;
            float _FaceVisible;
            float _CrownVisible;
            float4 _RigPoints[18];

            struct Attributes
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 source : TEXCOORD0;
                float3 faceNormal : TEXCOORD1;
                half3 worldNormal : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_OUTPUT(Varyings, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float4 pose = ShellPose();
                output.position = UnityObjectToClipPos(ShellPosition(input.vertex.xyz, pose));
                output.source = input.vertex.xyz;
                output.faceNormal = input.normal;
                output.worldNormal = UnityObjectToWorldNormal(ShellNormal(input.normal, pose));
                return output;
            }

            half Coverage(half4 capture)
            {
                // Some avatar passes write RGB only. A visible color also counts as covered.
                return max(capture.a, smoothstep(0.006, 0.035, max(capture.r, max(capture.g, capture.b))));
            }

            half4 SampleBody(float2 uv)
            {
                half4 body = tex2D(_MainTex, saturate(uv));
                half valid = min(min(uv.x, 1 - uv.x), min(uv.y, 1 - uv.y)) > 0;
                return half4(body.rgb, Coverage(body) * valid);
            }

            float2 UnitOr(float2 value, float2 fallback)
            {
                float magnitude = length(value);
                return magnitude > 0.0001 ? value / max(magnitude, 0.0001) : fallback;
            }

            half4 LimbStrip(float4 root, float4 joint, float4 tip, float across, float along, float widthFactor)
            {
                if (min(root.z, min(joint.z, tip.z)) < 0.5) return half4(0, 0, 0, 0);

                float2 a = joint.xy - root.xy;
                float2 b = tip.xy - joint.xy;
                float total = length(a) + length(b);
                if (total < 0.008) return half4(0, 0, 0, 0);

                float2 proximal = UnitOr(a, float2(0, -1));
                float2 distal = UnitOr(b, proximal);
                float2 atJoint = UnitOr(proximal + distal, proximal);
                float fraction = clamp(length(a) / total, 0.15, 0.85);
                float t = along < fraction ? along / fraction : (along - fraction) / (1 - fraction);
                float2 center = along < fraction ? lerp(root.xy, joint.xy, t) : lerp(joint.xy, tip.xy, t);
                float2 tangent = along < fraction ? lerp(proximal, atJoint, t) : lerp(atJoint, distal, t);
                float2 axis = UnitOr(tangent, proximal);
                float width = clamp(total * widthFactor, 0.012, 0.075);
                float2 transverse = float2(-axis.y, axis.x);
                return SampleBody(center + transverse * (across * 2 - 1) * width);
            }

            bool TorsoFrame(out float2 hips, out float2 chest, out float2 lowerSpan, out float2 upperSpan)
            {
                float4 hipBone = _RigPoints[0];
                float4 chestBone = _RigPoints[1];
                float4 neck = _RigPoints[2];
                float4 leftShoulder = _RigPoints[3];
                float4 rightShoulder = _RigPoints[6];
                float4 leftHip = _RigPoints[9];
                float4 rightHip = _RigPoints[12];

                hips = hipBone.xy;
                chest = chestBone.z > 0.5 ? chestBone.xy : neck.xy;
                float2 torso = UnitOr(chest - hips, float2(0, 1));
                float2 horizontal = float2(torso.y, -torso.x);
                float2 shoulders = float2(0, 0);
                if (min(leftShoulder.z, rightShoulder.z) > 0.5)
                    shoulders = leftShoulder.xy - rightShoulder.xy;
                upperSpan = UnitOr(shoulders, horizontal) * clamp(length(shoulders) * 0.42, 0.035, 0.20);

                float2 pelvis = float2(0, 0);
                if (min(leftHip.z, rightHip.z) > 0.5) pelvis = leftHip.xy - rightHip.xy;
                lowerSpan = UnitOr(pelvis, horizontal) * max(length(pelvis) * 0.66, length(upperSpan) * 0.60);
                return hipBone.z > 0.5 && max(chestBone.z, neck.z) > 0.5;
            }

            half4 Torso(float across, float along)
            {
                float2 hips, chest, lowerSpan, upperSpan;
                if (!TorsoFrame(hips, chest, lowerSpan, upperSpan)) return half4(0, 0, 0, 0);
                return SampleBody(lerp(hips, chest, along)
                    + lerp(lowerSpan, upperSpan, along) * (across * 2 - 1));
            }

            half4 FrontBody(float across, float height)
            {
                float2 hips, chest, lowerSpan, upperSpan;
                if (!TorsoFrame(hips, chest, lowerSpan, upperSpan)) return half4(0, 0, 0, 0);
                float4 neck = _RigPoints[2];
                float4 head = _RigPoints[15];
                float lateral = across * 2 - 1;
                if (min(neck.z, head.z) < 0.5)
                {
                    float t = saturate((height - 0.22) / 0.78);
                    return SampleBody(lerp(hips, chest, t) + lerp(lowerSpan, upperSpan, t) * lateral);
                }

                float2 torsoUp = UnitOr(neck.xy - hips, float2(0, 1));
                float2 headUp = UnitOr(head.xy - neck.xy, torsoUp);
                float neckToHead = clamp(length(head.xy - neck.xy), 0.016, 0.16);
                float2 leftEye = _RigPoints[16].xy;
                float2 rightEye = _RigPoints[17].xy;
                float2 eyes = (leftEye + rightEye) * 0.5;
                float eyeSpacing = length(leftEye - rightEye);
                bool trackedEyes = min(_RigPoints[16].z, _RigPoints[17].z) > 0.5
                    && eyeSpacing > 0.006 && dot(eyes - neck.xy, headUp) > 0.010;
                if (!trackedEyes)
                {
                    eyes = neck.xy + headUp * (neckToHead * 1.45);
                    eyeSpacing = neckToHead * 0.85;
                }

                headUp = UnitOr(eyes - neck.xy, headUp);
                float2 headRight = float2(headUp.y, -headUp.x);
                float neckHalf = clamp(eyeSpacing * 1.35, 0.022, 0.13);
                float headHalf = clamp(eyeSpacing * 2.1, neckHalf * 1.15, 0.18);
                float2 neckSpan = headRight * neckHalf;
                const float chestRow = 0.43;
                const float neckRow = 0.54;
                const float eyeRow = 0.77;

                if (height <= chestRow)
                {
                    float t = saturate((height - 0.22) / (chestRow - 0.22));
                    return SampleBody(lerp(hips, chest, t) + lerp(lowerSpan, upperSpan, t) * lateral);
                }

                float2 center, span;
                float edgeWidth;
                if (height <= neckRow)
                {
                    float t = (height - chestRow) / (neckRow - chestRow);
                    center = lerp(chest, neck.xy, t);
                    span = lerp(upperSpan, neckSpan, t);
                    edgeWidth = lerp(1.08, 0.62, smoothstep(0, 1, t));
                }
                else
                {
                    float t = saturate((height - neckRow) / (eyeRow - neckRow));
                    float crown = clamp(max(eyeSpacing * 1.20, neckToHead * 0.75), 0.020, 0.14);
                    center = height <= eyeRow ? lerp(neck.xy, eyes, t)
                        : eyes + headUp * crown * ((height - eyeRow) / (1 - eyeRow));
                    span = lerp(neckSpan, headRight * headHalf, smoothstep(0, 0.72, t));
                    edgeWidth = lerp(0.62, 1.08, smoothstep(0, 0.72, t));
                }

                // Both rows meet at the same neckline. Any surrounding pixels follow the captured silhouette.
                half4 body = SampleBody(center + span * lateral);
                body.a *= 1 - smoothstep(edgeWidth - 0.08, edgeWidth + 0.08, abs(lateral));
                return body;
            }

            half4 CrownColor(float2 uv)
            {
                half3 color = _Color.rgb;
                if (_CrownVisible > 0.5)
                {
                    float2 radial = uv - 0.5;
                    half4 crown = tex2D(_FaceTex, 0.5 + radial * 0.86);
                    half4 center = tex2D(_FaceTex, float2(0.5, 0.5));
                    half4 inner = tex2D(_FaceTex, 0.5 + radial * 0.42);
                    half4 rimSample = tex2D(_FaceTex, 0.5 + radial * 0.68);
                    // Extend the closest covered hair color into gaps around the capture.
                    half3 fill = lerp(_Color.rgb, center.rgb * 0.94, Coverage(center));
                    fill = lerp(fill, inner.rgb * 0.94, Coverage(inner));
                    fill = lerp(fill, rimSample.rgb * 0.97, Coverage(rimSample));
                    color = lerp(fill, crown.rgb, Coverage(crown));

                    if (uv.y < 0.15)
                    {
                        // The edge shares the front's last row, so the hair continues across the corner.
                        half4 fringe = FrontBody(uv.x, 1);
                        half3 front = lerp(_Color.rgb, fringe.rgb, fringe.a);
                        color = lerp(front, color, smoothstep(0.01, 0.15, uv.y));
                    }
                }
                return half4(color, 1);
            }

            half4 Legs(float across, float along)
            {
                bool left = across >= 0.5;
                int thigh = left ? 9 : 12;
                return LimbStrip(_RigPoints[thigh], _RigPoints[thigh + 1], _RigPoints[thigh + 2],
                    across * 2 - (left ? 1 : 0), along, 0.18);
            }

            half4 ShellColor(float3 source, float3 normal)
            {
                float height = saturate(source.y + 0.5);
                float across = saturate(source.x + 0.5);
                half4 color = 0;

                if (abs(normal.x) > 0.5)
                {
                    bool left = normal.x > 0;
                    float side = left ? source.z + 0.5 : 0.5 - source.z;
                    bool upper = height > 0.47;
                    float along = upper ? (1 - height) / 0.53 : 1 - height / 0.47;
                    int root = (upper ? 3 : 9) + (left ? 0 : 3);
                    half4 limb = LimbStrip(_RigPoints[root], _RigPoints[root + 1], _RigPoints[root + 2],
                        side, along, upper ? 0.19 : 0.18);
                    // Fall back to the adjacent clothing color when this limb is missing or occluded.
                    half4 torso = Torso(left ? 0.78 : 0.22, height);
                    color = lerp(torso, limb, limb.a);
                }
                else if (normal.y > 0.5)
                {
                    color = CrownColor(saturate(float2(across, source.z + 0.5)));
                }
                else if (normal.y < -0.5)
                {
                    color = Legs(across, lerp(0.76, 1, source.z + 0.5));
                }
                else
                {
                    bool front = normal.z < 0;
                    half4 torso = 0;
                    if (front)
                        torso = FrontBody(across, height);
                    else
                        torso = Torso(1 - across, saturate((height - 0.22) / 0.78));
                    half4 legs = Legs(front ? across : 1 - across, saturate(1 - height / 0.32));
                    color = lerp(torso, legs, (1 - smoothstep(0.20, 0.34, height)) * legs.a);
                }
                return color;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 color = _Color.rgb;
                if (_RigVisible > 0.5)
                {
                    half4 body = ShellColor(input.source, input.faceNormal);
                    color = lerp(color, body.rgb, body.a);
                }

                half3 normal = normalize(input.worldNormal);
                half light = 0.60 + 0.40 * saturate(dot(normal, half3(0.342, 0.848, -0.406)));
                color *= light;

                if (_FaceVisible > 0.5 && input.faceNormal.z < -0.5)
                {
                    float4 pose = ShellPose();
                    float2 faceSize = float2(0.47 * pose.x / max(pose.y, 0.001), 0.47);
                    faceSize.x = clamp(faceSize.x, 0.34, 0.78);
                    float2 uv = (input.source.xy - float2(0, 0.248)) / faceSize + 0.5;
                    float radius = length(uv * 2 - 1);
                    if (radius < 1)
                    {
                        float2 headUV = lerp(float2(0.12, 0.33), float2(0.88, 0.98), uv);
                        color = lerp(color, tex2D(_FaceTex, headUV).rgb, 1 - smoothstep(0.70, 1, radius));
                    }
                }
                return half4(color, 1);
            }
            ENDCG
        }

        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_shadowcaster
            #pragma multi_compile_instancing

            struct ShadowVaryings
            {
                V2F_SHADOW_CASTER;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            ShadowVaryings ShadowVert(appdata_base v)
            {
                ShadowVaryings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(ShadowVaryings, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float4 pose = ShellPose();
                v.vertex.xyz = ShellPosition(v.vertex.xyz, pose);
                v.normal = ShellNormal(v.normal, pose);
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                return o;
            }

            float4 ShadowFrag(ShadowVaryings i) : SV_Target
            {
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }
    }
}
