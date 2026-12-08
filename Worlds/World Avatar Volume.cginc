struct VolumeVertex
{
    float4 position : POSITION;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct VolumePixel
{
    float4 position : SV_POSITION;
    float3 radial : TEXCOORD0;
    float3 local : TEXCOORD1;
    float2 surface : TEXCOORD2;
    UNITY_VERTEX_OUTPUT_STEREO
};

float3 WorldVolumePosition(float3 radial, out float2 surface)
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

    surface = radial.xy / divisor;
    float3 result = direction * halfSize / divisor + float3(0, halfSize.y, 0);
    if (_SCMode == 15) result.xz += float2(0.35, 1) * SCClothWave(result.y, 1);
    return result;
}

VolumePixel VolumeVert(VolumeVertex input)
{
    UNITY_SETUP_INSTANCE_ID(input);
    VolumePixel output;
    UNITY_INITIALIZE_OUTPUT(VolumePixel, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
    output.radial = normalize(input.position.xyz);
    output.local = WorldVolumePosition(output.radial, output.surface);
    output.position = UnityObjectToClipPos(float4(output.local,1));
    return output;
}

half4 VolumeFrag(VolumePixel input) : SV_Target
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    float3 radial = normalize(input.radial);
    float3 normal = cross(ddy(input.local), ddx(input.local));
    normal *= dot(normal, radial) < 0 ? -1 : 1;
    normal = SCNormalize(normal, radial);
    half light = lerp(1, 0.65 + 0.35 * saturate(dot(normal, half3(0.30,0.80,0.50))),
        saturate(_UdonShapeChangeWorldNormalBlend));
    bool withHead = _SCMode == 2 || _SCMode == 3 || _SCMode == 5;
    float4 neck = _UdonShapeChangeWorldBones[1];
    float4 hips = _UdonShapeChangeWorldBones[0];
    float top = withHead ? (neck.w > 0.5 ? neck.y : _SCMeasure.x) - 0.065 : 1.10;
    float bottom = withHead ? (hips.w > 0.5 ? hips.y * 0.43 : 0.18) : 0;
    float2 face = clamp(input.surface, -1, 1);
    float3 source = float3(face.x * (withHead ? 0.22 : 0.28), lerp(bottom, max(bottom+0.1,top), face.y * 0.5 + 0.5), radial.z * 0.20);
    return half4(SCWorldColor(source, radial, half3(0.30,0.33,0.37), true) * light, 1);
}
