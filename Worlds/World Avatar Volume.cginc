struct VolumeVertex
{
    float4 position : POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct VolumePixel
{
    float4 position : SV_POSITION;
    float3 surface : TEXCOORD0;
    float3 local : TEXCOORD1;
    float3 textureCoordinates : TEXCOORD2;
    float4 silhouetteSpan : TEXCOORD3;
    UNITY_VERTEX_OUTPUT_STEREO
};

float3 WorldVolumePosition(float3 radial, out float3 surface)
{
    float3 direction = SCRotateFace(radial);
    float3 axes = abs(direction);
    if (_SCMode == 6 || _SCMode == 7) axes = float3(length(direction.xz), abs(direction.y), 0);
    if (_SCMode == 8) axes = float3(length(direction.xy), abs(direction.z), 0);

    float maximum = max(max(axes.x, axes.y), max(axes.z, 0.001));
    float3 power = pow(axes / maximum, 32.0);
    bool rounded = _SCSmoothEnvelope > 0.5 || SCPanel();
    float divisor = rounded ? maximum * pow(power.x + power.y + power.z, 1.0 / 32.0) : maximum;
    if (_SCMode == 3 || _SCMode == 4 || _SCMode == 5) divisor = 1;

    float3 halfSize = SCGetShape().bodyHalfSize;
    if (SCPanel())
    {
        halfSize = float3(max(_SCPanelWidth, 0.1) * 0.5, _SCMode == 15 ? 0.7 : 0.5,
            max(_SCThickness, 0.004) * 0.5) * max(_SCSize, 0.05);
    }

    surface = direction / divisor;
    float3 result = surface * halfSize + float3(0, halfSize.y, 0);
    if (_SCMode == 15) result.xz += float2(0.35, 1) * SCClothWave(result.y, 1);
    return result;
}

float3 WorldVolumeTextureCoordinates(float3 surface)
{
    float x = surface.x;
    float height = surface.y;
    float facing = surface.z;
    bool bodyWithHead = _SCMode == 2 || _SCMode == 3 || _SCMode == 5;
    float4 neck = _UdonShapeChangeWorldBones[1];
    float4 hips = _UdonShapeChangeWorldBones[0];
    float neckHeight = neck.w > 0.5 ? neck.y : _SCMeasure.x;
    float top = bodyWithHead || _SCMode == 6 ? neckHeight - 0.065 : 1.10;
    float bottom = bodyWithHead ? (hips.w > 0.5 ? hips.y * 0.43 : 0.18) : 0;

    if (_SCMode >= 3 && _SCMode <= 5)
    {
        // Wrap the front and back around the sphere rather than stamping a planar image on it.
        x = atan2(surface.x, max(abs(surface.z), 0.001)) * (2 / UNITY_PI);
        height = asin(clamp(surface.y, -1, 1)) * (2 / UNITY_PI);
    }
    else if (_SCMode == 6 || _SCMode == 7)
    {
        float radius = length(surface.xz);
        x = atan2(surface.x, max(abs(surface.z), 0.001)) * (2 / UNITY_PI);
        if (_SCMode == 6)
        {
            // The cylindrical wall uses height and angle. Only the top receives the face.
            float topCap = smoothstep(0.95, 0.997, surface.y) * (1 - smoothstep(0.91, 1, radius));
            float4 head = _UdonShapeChangeWorldBones[2];
            float headHeight = head.w > 0.5 ? head.y : _SCHead.y;
            float headExtent = clamp((headHeight - neckHeight) * 1.45, 0.10, 0.23);
            float capV = headHeight - surface.z * headExtent;
            float sideV = lerp(bottom, max(bottom + 0.1, top), saturate(height * 0.5 + 0.5));
            return float3(lerp(x, surface.x, topCap), lerp(sideV, capV, topCap), lerp(facing, 1, topCap));
        }
    }
    else if (_SCMode == 8)
    {
        x /= max(0.35, sqrt(saturate(1 - height * height)));
    }
    else if (_SCMode <= 2)
    {
        float side = smoothstep(0.91, 0.995, abs(surface.x));
        x = lerp(x, sign(x) * (0.62 + 0.38 * abs(surface.z)), side);
    }

    return float3(x, lerp(bottom, max(bottom + 0.1, top), saturate(height * 0.5 + 0.5)), facing);
}

VolumePixel VolumeVert(VolumeVertex input)
{
    UNITY_SETUP_INSTANCE_ID(input);
    VolumePixel output;
    UNITY_INITIALIZE_OUTPUT(VolumePixel, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
    output.local = WorldVolumePosition(normalize(input.position.xyz), output.surface);
    output.textureCoordinates = WorldVolumeTextureCoordinates(output.surface);
    output.textureCoordinates.y = 0.5 + (output.textureCoordinates.y - 0.55) / 1.5;
    output.silhouetteSpan = float4(0.31, 0.69, 0.31, 0.69);
    if (_UdonShapeChangeWorldAppearanceReady > 0.5)
    {
        float v = output.textureCoordinates.y;
        output.silhouetteSpan = float4(SCWorldSilhouetteSpan(_UdonShapeChangeWorldFront, v),
            SCWorldSilhouetteSpan(_UdonShapeChangeWorldBack, v));
    }
    output.position = UnityObjectToClipPos(float4(output.local,1));
    return output;
}

half4 VolumeFrag(VolumePixel input) : SV_Target
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    float3 radial = normalize(input.surface);
    float3 normal = cross(ddy(input.local), ddx(input.local));
    normal *= dot(normal, radial) < 0 ? -1 : 1;
    normal = SCNormalize(normal, radial);
    half light = lerp(1, 0.65 + 0.35 * saturate(dot(normal, half3(0.30,0.80,0.50))),
        saturate(_UdonShapeChangeWorldNormalBlend));
    float u = saturate(input.textureCoordinates.x * 0.5 + 0.5);
    float v = input.textureCoordinates.y;
    float2 frontUV = float2(lerp(input.silhouetteSpan.y, input.silhouetteSpan.x, u), v);
    float2 backUV = float2(lerp(input.silhouetteSpan.z, input.silhouetteSpan.w, u), v);
    return half4(SCWorldProjectedColor(frontUV, backUV, input.textureCoordinates.z, half3(0.30,0.33,0.37), true) * light, 1);
}
