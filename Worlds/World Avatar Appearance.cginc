#ifndef SHAPECHANGE_WORLD_APPEARANCE_INCLUDED
#define SHAPECHANGE_WORLD_APPEARANCE_INCLUDED

sampler2D _UdonShapeChangeWorldFront, _UdonShapeChangeWorldBack;
float _UdonShapeChangeWorldAppearanceReady, _UdonShapeChangeWorldClosed;
float4 _UdonShapeChangeWorldBones[15];

bool SCWorldClosedMode(float mode)
{
    return mode < 9 || mode >= 14;
}

half3 SCWorldColor(float3 source, float3 normal, half3 fallback, bool closedBody)
{
    if (_UdonShapeChangeWorldAppearanceReady < 0.5) return fallback;
    float2 uv = float2(source.x, source.y - 0.55) / 1.5;
    float2 frontUV = float2(0.5 - uv.x, 0.5 + uv.y);
    float2 backUV = float2(0.5 + uv.x, 0.5 + uv.y);
    half4 front = tex2D(_UdonShapeChangeWorldFront, frontUV);
    half4 back = tex2D(_UdonShapeChangeWorldBack, backUV);
    front *= all(abs(uv) < 0.5);
    back *= all(abs(uv) < 0.5);
    half facing = smoothstep(-0.45, 0.45, normal.z);
    half4 color = lerp(back, front, facing);
    half4 nearbyFront = tex2Dlod(_UdonShapeChangeWorldFront, float4(0.5, frontUV.y, 0, 5));
    half4 nearbyBack = tex2Dlod(_UdonShapeChangeWorldBack, float4(0.5, backUV.y, 0, 5));
    half4 nearby = lerp(nearbyBack, nearbyFront, facing);
    // A gap at the edge of the recorded silhouette should carry the palette at
    // the same height instead of exposing the mode's demonstration tint.
    half4 average = tex2Dlod(_UdonShapeChangeWorldFront, float4(0.5, 0.5, 0, 8)) +
        tex2Dlod(_UdonShapeChangeWorldBack, float4(0.5, 0.5, 0, 8));
    half3 fill = lerp(fallback, saturate(average.rgb / max(average.a, 0.002)), smoothstep(0.001, 0.06, average.a));
    fill = lerp(fill, saturate(nearby.rgb / max(nearby.a, 0.002)), smoothstep(0.008, 0.5, nearby.a));
    if (!closedBody)
    {
        // A visible detail facing away from the camera can still be present in the opposite capture.
        half4 other = lerp(front, back, facing);
        color += other * (1 - smoothstep(0.025, 0.55, color.a));
    }
    return lerp(fill, saturate(color.rgb / max(color.a, 0.002)), smoothstep(0.025, 0.7, color.a));
}

float SCWorldSegmentDistance(float3 position, float4 start, float4 end)
{
    if (min(start.w, end.w) < 0.5) return 10;
    float3 axis = end.xyz - start.xyz;
    return length(position - start.xyz - axis * saturate(dot(position - start.xyz, axis) / max(dot(axis, axis), 0.00001)));
}

void SCWorldKeptPart(float3 source, float mode, float size, out float3 destination, out float3 partData)
{
    destination = source;
    partData = 0;
    if (mode != 2 && mode != 3 && mode != 5) return;

    float3 bodyHalfSize = SCGetShape().bodyHalfSize;
    float4 head = _UdonShapeChangeWorldBones[2];
    float4 neck = _UdonShapeChangeWorldBones[1];
    if (head.w > 0.5)
    {
        if (neck.w < 0.5) neck = float4(head.xyz - float3(0, 0.12, 0), 1);
        float3 axis = normalize(head.xyz - neck.xyz + float3(0, 0.0001, 0));
        float3 relative = source - neck.xyz;
        float along = dot(relative, axis);
        float transverse = length(relative - axis * along);
        float keep = smoothstep(-0.024, 0.035, along) * (1 - smoothstep(0.18, 0.30, transverse));
        if (keep > 0.02)
        {
            float bodyTop = (mode == 3 ? 1.70 : 2.0) * bodyHalfSize.y;
            float headFront = max(0, bodyHalfSize.z - 0.05 * size);
            destination = float3(0, bodyTop, headFront) + relative * (mode == 3 ? 0.84 : 0.72) * size;
            partData = float3(keep, 1, 1);
            return;
        }
    }
    if (mode != 3) return;

    float torso = SCWorldSegmentDistance(source, _UdonShapeChangeWorldBones[0], neck);
    float distance = 10;
    int closest = -1;
    [unroll] for (int first = 3; first < 15; first += 3)
    {
        float current = min(SCWorldSegmentDistance(source, _UdonShapeChangeWorldBones[first], _UdonShapeChangeWorldBones[first + 1]),
            SCWorldSegmentDistance(source, _UdonShapeChangeWorldBones[first + 1], _UdonShapeChangeWorldBones[first + 2]));
        if (current < distance)
        {
            distance = current;
            closest = first;
        }
    }

    if (closest < 0 || _UdonShapeChangeWorldBones[closest].w < 0.5) return;
    float limbKeep = (1 - smoothstep(0.045, 0.125, distance)) * smoothstep(0.0, 0.065, torso - distance);
    float side = closest == 3 || closest == 9 ? -1 : 1;
    bool arm = closest < 9;
    float part = (closest + 3) / 3;
    partData = float3(limbKeep, part, part * part);
    float3 anchor = arm ? float3(side * 0.91, 1.45, 0.43) : float3(side * 0.35, 0.08, 0.18);
    destination = anchor * bodyHalfSize + (source - _UdonShapeChangeWorldBones[closest].xyz) * (0.53 * size);
}

void SCWorldClipPart(float3 partData)
{
    clip(partData.x - 0.41);
    // Interpolating two different joint transforms across one triangle stretches
    // it over the shell. Reject the area where the two part IDs are mixed.
    clip(0.02 - abs(partData.z - partData.y * partData.y));
}
#endif
