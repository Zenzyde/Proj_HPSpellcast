
Shader "Custom/ProceduralSkyboxShader"
{
    Properties
    {
        _SpellSeed ("Spell Seed", Vector) = (0.1, 0.2, 0.3, 0.4)
        _PreviousSeed ("Previous Spell Seed", Vector) = (0.1, 0.2, 0.3, 0.4)

        _FeatureTexture ("Current Gesture Features (5x1)", 2D) = "black" {}
        _PreviousFeatureTexture ("Previous Gesture Features (5x1)", 2D) = "black" {}

        _Transition ("Transition", Range(0, 1)) = 1
        _Reaction ("Reaction", Range(0, 1)) = 0
        _Intensity ("Atmosphere Intensity", Range(0, 3)) = 1
        _GestureInfluence ("Gesture Influence", Range(0, 1)) = 0.7
        _SkyboxCenter ("Skybox Center", Vector) = (0, 0, 1, 0)
        _TransitionCenter ("Transition Center", Vector) = (0, 0, 1, 0)
        [Toggle] _DebugGesture ("Debug Gesture Features", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Background"
            "RenderType" = "Background"
            "PreviewType" = "Skybox"
        }

        Cull Off
        ZWrite Off
        ZTest LEqual

        Pass
        {
            HLSLPROGRAM

            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_FeatureTexture);
            SAMPLER(sampler_FeatureTexture);

            TEXTURE2D(_PreviousFeatureTexture);
            SAMPLER(sampler_PreviousFeatureTexture);

            CBUFFER_START(UnityPerMaterial)
                float4 _SpellSeed;
                float4 _PreviousSeed;

                float _Transition;
                float _Reaction;
                float _Intensity;
                float _GestureInfluence;
                float3 _SkyboxCenter;
                float3 _TransitionCenter;
                float _DebugGesture;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 directionWS : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;

                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.directionWS = TransformObjectToWorldDir(input.positionOS.xyz);

                return output;
            }

            // ------------------------------------------------------------
            // Hashing and noise
            // ------------------------------------------------------------

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float Noise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);

                f = f * f * (3.0 - 2.0 * f);

                float a = Hash21(i);
                float b = Hash21(i + float2(1, 0));
                float c = Hash21(i + float2(0, 1));
                float d = Hash21(i + float2(1, 1));

                return lerp(
                    lerp(a, b, f.x),
                    lerp(c, d, f.x),
                    f.y
                );
            }

            float Fbm(float2 p)
            {
                float value = 0.0;
                value += Noise(p) * 0.5714;
                p *= 2.03;

                value += Noise(p) * 0.2857;
                p *= 2.03;

                value += Noise(p) * 0.1429;

                return value;
            }

            float GroundNoise(float2 p)
            {
                float value = 0.0;
                float amplitude = 0.5;

                [unroll]
                for (int i = 0; i < 3; i++)
                {
                    value += Noise(p) * amplitude;
                    p *= 2.03;
                    amplitude *= 0.5;
                }

                return value;
            }

            // ------------------------------------------------------------
            // Gesture feature data
            //
            // Feature texture is 5 pixels wide and 1 pixel high.
            // Each pixel stores one RGBA feature group.
            // ------------------------------------------------------------

            
            float4 ReadCurrentFeature(float index)
            {
                float2 uv = float2((index + 0.5) / 5.0, 0.5);
                return SAMPLE_TEXTURE2D_LOD(
                    _FeatureTexture,
                    sampler_FeatureTexture,
                    uv,
                    0
                );
            }

            float4 ReadPreviousFeature(float index)
            {
                float2 uv = float2((index + 0.5) / 5.0, 0.5);
                return SAMPLE_TEXTURE2D_LOD(
                    _PreviousFeatureTexture,
                    sampler_PreviousFeatureTexture,
                    uv,
                    0
                );
            }


            struct GestureData
            {
                float2 center;
                float direction;
                float directionStrength;
                float curvature;
                float complexity;
                float density;
                float strokeWidth;
                float symmetry;
                float energy;
            };

            GestureData ReadGesture()
            {
                float4 f0 = ReadCurrentFeature(0);

                float4 f1 = ReadCurrentFeature(1);

                float4 f2 = ReadCurrentFeature(2);

                float4 f3 = ReadCurrentFeature(3);

                float4 f4 = ReadCurrentFeature(4);

                GestureData g;

                // Pixel 0: gesture centroid
                g.center = f0.rg;

                // Pixel 1: direction and directional strength
                g.direction = f1.r * 6.2831853;
                g.directionStrength = f1.g;

                // Pixel 2: curvature magnitude and complexity
                g.curvature = f2.r;
                g.complexity = f2.g;

                // Pixel 3: density and stroke width
                g.density = f3.r;
                g.strokeWidth = f3.g;

                // Pixel 4: symmetry and energy
                g.symmetry = f4.r;
                g.energy = f4.g;

                return g;
            }

            // ------------------------------------------------------------
            // Spell seed parameters
            // ------------------------------------------------------------

            float SeedValue(float4 seed, float offset)
            {
                float4 v = frac(
                    seed * float4(
                        12.9898,
                        78.233,
                        37.719,
                        19.913
                    )
                    + offset * float4(
                        0.17,
                        0.31,
                        0.53,
                        0.71
                    )
                );

                float h = dot(v, v.yzwx + 19.19);

                return frac(h * (h + 0.17) * 17.17);
            }

            float3 HueToRgb(float hue)
            {
                float3 rgb = abs(
                    frac(hue + float3(0.0, 0.6666667, 0.3333333))
                    * 6.0 - 3.0
                );

                return saturate(rgb - 1.0);
            }

            float3 GetCenteredDirection(float3 direction, float3 center)
            {
                center = normalize(center);

                float3 worldUp = float3(0, 1, 0);

                // Avoid a degenerate cross product when the center points vertically.
                if (abs(dot(center, worldUp)) > 0.99)
                    worldUp = float3(0, 0, 1);

                float3 right = normalize(cross(worldUp, center));
                float3 up = normalize(cross(center, right));

                return float3(
                    dot(direction, center),
                    dot(direction, up),
                    dot(direction, right)
                );
            }

            float3 RenderGround(
                float3 direction,
                GestureData gesture,
                float4 seed,
                float time
            )
            {
                // Project the viewing direction onto a virtual ground plane.
                float groundDepth = max(-direction.y, 0.12);

                float2 groundUV = direction.xz / groundDepth;

                // Control the scale of the visible ground detail.
                groundUV *= 2.0;

                // ------------------------------------------------------------
                // Select a dominant environment from gesture features
                // ------------------------------------------------------------

                float grassScore = saturate(
                    gesture.density * 1.5
                    + gesture.directionStrength * 0.7
                    - gesture.symmetry * 0.8
                );

                float snowScore = saturate(
                    gesture.symmetry * 1.5
                    + gesture.energy * 0.3
                );

                float waterScore = saturate(
                    gesture.curvature * 1.5
                    + (1.0 - gesture.directionStrength) * 0.7
                );

                float rockScore = saturate(
                    gesture.complexity * 1.2
                    + gesture.density * 0.4
                );

                // Convert scores into much more decisive weights.
                float4 scores = float4(
                    grassScore,
                    snowScore,
                    waterScore,
                    rockScore
                );

                scores = pow(scores + 0.05, 4.0);

                float4 weights = scores / max(
                    dot(scores, float4(1, 1, 1, 1)),
                    0.001
                );

                // ------------------------------------------------------------
                // Ground detail
                // ------------------------------------------------------------

                float largeNoise = GroundNoise(
                    groundUV * 0.35 + seed.xy * 10.0
                );

                float detailNoise = GroundNoise(
                    groundUV * 2.0 + seed.zw * 10.0
                );

                float fineNoise = Noise(groundUV * 25.0);

                // ------------------------------------------------------------
                // Grass
                // ------------------------------------------------------------

                // Longitudinal streaks resembling grass blades.
                float grassPattern = Noise(
                    float2(
                        groundUV.x * 5.0,
                        groundUV.y * 45.0
                    )
                );

                float grassVariation = GroundNoise(groundUV * 7.0);

                float3 grassColor = lerp(
                    float3(0.015, 0.055, 0.008),
                    float3(0.12, 0.38, 0.035),
                    grassVariation
                );

                grassColor *= lerp(0.55, 1.5, grassPattern);

                // Occasional brighter vegetation.
                grassColor += smoothstep(
                    0.65,
                    0.9,
                    grassPattern
                ) * float3(0.08, 0.16, 0.015);

                // ------------------------------------------------------------
                // Snow and ice
                // ------------------------------------------------------------

                float snowVariation = GroundNoise(groundUV * 4.0);

                float3 snowColor = lerp(
                    float3(0.25, 0.43, 0.58),
                    float3(0.85, 0.94, 1.0),
                    snowVariation
                );

                // Strong ice highlights.
                float icePattern = Noise(groundUV * 65.0);

                snowColor += pow(icePattern, 12.0) * 0.35;

                // ------------------------------------------------------------
                // Water
                // ------------------------------------------------------------

                float ripple1 = sin(
                    groundUV.x * 12.0
                    + groundUV.y * 4.0
                    + time * 0.8
                );

                float ripple2 = sin(
                    groundUV.x * 7.0
                    - groundUV.y * 9.0
                    - time * 0.55
                );

                float ripples = pow(
                    saturate(
                        (ripple1 + ripple2) * 0.25 + 0.5
                    ),
                    8.0
                );

                float3 waterColor = lerp(
                    float3(0.003, 0.025, 0.075),
                    float3(0.015, 0.18, 0.32),
                    detailNoise
                );

                waterColor += ripples * float3(0.3, 0.5, 0.65);

                // ------------------------------------------------------------
                // Rock
                // ------------------------------------------------------------

                float rockVariation = GroundNoise(groundUV * 9.0);

                float rockPattern = Noise(groundUV * 30.0);

                float3 rockColor = lerp(
                    float3(0.045, 0.035, 0.025),
                    float3(0.42, 0.28, 0.16),
                    rockVariation
                );

                rockColor *= lerp(0.6, 1.4, rockPattern);

                // ------------------------------------------------------------
                // Combine dominant environment
                // ------------------------------------------------------------

                float3 groundColor =
                    grassColor * weights.x +
                    snowColor * weights.y +
                    waterColor * weights.z +
                    rockColor * weights.w;

                // Stronger large-scale variation.
                groundColor *= lerp(
                    0.55,
                    1.35,
                    largeNoise
                );

                return groundColor;
            }

            // ------------------------------------------------------------
            // Procedural atmosphere
            // ------------------------------------------------------------

            float3 RenderAtmosphere(
                float3 direction,
                float4 seed,
                GestureData gesture,
                float reaction,
                float cameraAngularDistance
            )
            {
                float time = _Time.y;

                // Rotate the procedural sky around the selected center.
                float3 centeredDirection = GetCenteredDirection(
                    direction,
                    _SkyboxCenter
                );

                float2 uv;

                uv.x = atan2(
                    centeredDirection.z,
                    centeredDirection.x
                ) * 0.15915494 + 0.5;

                uv.y = asin(
                    clamp(centeredDirection.y, -1.0, 1.0)
                ) * 0.31830989 + 0.5;

                float hue = SeedValue(seed, 0.0);
                float hueVariation = SeedValue(seed, 1.0);
                float scale = lerp(1.5, 5.5, SeedValue(seed, 2.0));
                float flowSpeed = lerp(0.04, 0.25, SeedValue(seed, 3.0));
                float turbulence = lerp(0.5, 2.0, SeedValue(seed, 4.0));
                float ribbonCount = lerp(3.0, 9.0, SeedValue(seed, 5.0));

                float3 baseColor = HueToRgb(hue);
                float3 secondaryColor = HueToRgb(
                    frac(hue + 0.12 + hueVariation * 0.22)
                );

                float3 highlightColor = HueToRgb(
                    frac(hue + 0.48 + hueVariation * 0.12)
                );

                // Gesture features influence the whole sky.
                float gestureInfluence = _GestureInfluence;

                float2 p = uv;

                float2 gestureCenter = lerp(
                    float2(0.5, 0.5),
                    gesture.center,
                    gestureInfluence
                );

                // Directional gesture influence
                float gestureDirection = gesture.direction;

                float directionStrength = saturate(
                    gesture.directionStrength
                );

                float directionInfluence =
                    directionStrength * gestureInfluence;

                float2 flowDirection = float2(
                    cos(gestureDirection),
                    sin(gestureDirection)
                );

                // Direction controls the general flow.
                // Curvature adds a perpendicular distortion.
                p += flowDirection * directionInfluence * 0.16;

                p += float2(
                    -flowDirection.y,
                    flowDirection.x
                ) * gesture.curvature * gestureInfluence * 0.12;

                // Domain distortion creates flowing, organic structures.
                float2 warp;
                warp.x = Fbm(p * scale + time * flowSpeed);
                warp.y = Fbm(
                    p * scale + float2(5.2, 1.3) - time * flowSpeed
                );

                p += (warp - 0.5) * 0.24 * turbulence;

                // Gesture centroid creates a broad atmospheric influence.
                float2 centerDelta = p - gestureCenter;
                float centerDistance = length(centerDelta);

                float radialInfluence = exp(-centerDistance * 2.2);

                // Curved, layered aurora-like curtains.
                float curtainPhase =
                    p.x * ribbonCount
                    + sin(p.y * 5.0 + time * flowSpeed * 3.0)
                    + warp.x * turbulence * 2.0
                    + gesture.curvature * 2.0;

                float curtains = sin(curtainPhase * 3.14159);
                curtains = pow(saturate(curtains * 0.5 + 0.5), 5.0);

                float curtainVariation = Fbm(
                    p * float2(7.0, 3.5) + time * flowSpeed
                );

                curtains *= smoothstep(
                    0.15,
                    0.85,
                    curtainVariation + gesture.density * 0.25
                        + gesture.complexity * 0.20
                );

                // Large-scale magical clouds.
                float cloudNoise = Fbm(
                    p * scale * 1.4
                    + float2(time * flowSpeed, -time * flowSpeed * 0.6)
                );

                float cloudShape = smoothstep(
                    0.30,
                    0.78,
                    cloudNoise + gesture.complexity * 0.30
                );

                // Curved energy streams.
                float streamAngle = atan2(centerDelta.y, centerDelta.x);

                float streamWave = sin(
                    streamAngle * (3.0 + gesture.symmetry * 7.0)
                    + centerDistance * 12.0
                    + gesture.curvature * 3.0
                    - time * flowSpeed * 4.0
                );

                float streams = pow(
                    saturate(1.0 - abs(streamWave)),
                    12.0
                );

                streams *= exp(-centerDistance * 1.5);

                // Fine magical filaments.
                float filamentNoise = Fbm(
                    p * scale * 5.0
                    + warp * 2.0
                    + time * flowSpeed * 2.0
                );

                float filaments = smoothstep(
                    0.72,
                    0.92,
                    filamentNoise
                );

                // Tiny stars and magical particles.
                float2 starGrid = floor(p * 180.0);

                float starRandom = Hash21(
                    starGrid + seed.xy * 100.0
                );

                float stars = step(0.992, starRandom);

                stars *= 0.5 + 0.5 * sin(
                    time * (1.0 + starRandom * 3.0)
                    + starRandom * 30.0
                );

                // Gesture density controls the visual complexity.
                float atmosphereMask = saturate(
                    cloudShape * 0.75
                    + curtains * 0.85
                    + streams * 0.45
                );

                float3 color = baseColor * (
                    0.12 + cloudShape * 0.55
                );

                color += secondaryColor * curtains * 1.35;
                color += highlightColor * streams * 1.25;
                color += secondaryColor * filaments * 0.35;
                color += highlightColor * stars * 1.5;

                // Soft glow around the gesture's centroid.
                color += highlightColor
                    * radialInfluence
                    * gesture.energy
                    * 0.3;

                // Symmetry creates more structured magical formations.
                color *= lerp(
                    0.85,
                    1.15,
                    saturate(gesture.symmetry)
                );

                // ------------------------------------------------------------
                // Camera-centered magical reaction
                // ------------------------------------------------------------

                // Reaction starts at the camera's forward direction
                // and expands outward as the reaction progresses.

                if (reaction > 0.001)
                {
                    float reactionRadius = (1.0 - reaction) * 1.5;

                    float ringDistance = abs(
                        cameraAngularDistance - reactionRadius
                    );

                    float reactionRing = exp(-ringDistance * 30.0)
                        * reaction;

                    float reactionFlash = reaction
                        * exp(-cameraAngularDistance * 4.0);

                    color += highlightColor * reactionRing * 2.5;
                    color += secondaryColor * reactionFlash * 1.5;
                }

                // ------------------------------------------------------------
                // Ground and horizon
                // ------------------------------------------------------------

                // ------------------------------------------------------------
                // Distant landscape silhouette and horizon
                // ------------------------------------------------------------

                float horizonNoise = Fbm(
                    direction.xz * 9.0 + seed.xy * 20.0
                );

                // A varying horizon height creates a distant landscape silhouette.
                float horizonHeight = -0.015 + (horizonNoise - 0.5) * 0.12;

                // Smooth transition between ground and sky.
                float skyMask = smoothstep(
                    horizonHeight - 0.015,
                    horizonHeight + 0.035,
                    direction.y
                );

                float3 groundColor = RenderGround(
                    direction,
                    gesture,
                    seed,
                    time
                );

                // Blend the two environments.
                color = lerp(
                    groundColor,
                    color,
                    skyMask
                );

                // Atmospheric haze near the horizon.
                float horizonGlow = exp(
                    -abs(direction.y - horizonHeight) * 24.0
                );

                float3 hazeColor = lerp(
                    groundColor,
                    secondaryColor,
                    0.65
                );

                color = lerp(
                    color,
                    hazeColor,
                    horizonGlow * 0.22
                );

                color += secondaryColor * horizonGlow * 0.12;

                return color * _Intensity;
            }

            // ------------------------------------------------------------
            // Fragment shader
            // ------------------------------------------------------------

            half4 Frag(Varyings input) : SV_Target
            {
                if (_DebugGesture > 0.5)
                {
                    float3 direction = normalize(input.directionWS);

                    float horizontal = atan2(direction.x, direction.z);
                    float normalizedAngle =
                        (horizontal + 3.14159265) / 6.2831853;

                    // Ten bands: R and G for each of the five feature pixels.
                    float slot = floor(normalizedAngle * 10.0);
                    slot = clamp(slot, 0.0, 9.0);

                    float featureIndex = floor(slot * 0.5);
                    float channel = fmod(slot, 2.0);

                    float4 feature = ReadCurrentFeature(featureIndex);

                    float value = channel < 0.5
                        ? feature.r
                        : feature.g;

                    return float4(value, value, value, 1.0);
                }

                float3 direction = normalize(input.directionWS);

                float cameraAngularDistance = 0.0;

                // Only calculate angular distance when it is needed.
                if (_Transition < 1.0 || _Reaction > 0.001)
                {
                    float3 transitionCenter = normalize(
                        _TransitionCenter.xyz
                    );

                    float cameraAlignment = dot(
                        direction,
                        transitionCenter
                    );

                    cameraAngularDistance = acos(
                        clamp(cameraAlignment, -1.0, 1.0)
                    );
                }

                GestureData currentGesture = ReadGesture();

                // Read previous gesture data for the outgoing atmosphere.
                float4 oldF0 = ReadPreviousFeature(0);

                float4 oldF1 = ReadPreviousFeature(1);

                float4 oldF2 = ReadPreviousFeature(2);

                float4 oldF3 = ReadPreviousFeature(3);

                float4 oldF4 = ReadPreviousFeature(4);

                float3 color;

                // ------------------------------------------------------------
                // No transition: render only the current environment.
                // ------------------------------------------------------------

                if (_Transition >= 1.0)
                {
                    color = RenderAtmosphere(
                        direction,
                        _SpellSeed,
                        currentGesture,
                        _Reaction,
                        cameraAngularDistance
                    );
                }
                else
                {
                    // --------------------------------------------------------
                    // Transition: render both environments.
                    // --------------------------------------------------------

                    float4 oldF0 = ReadPreviousFeature(0);
                    float4 oldF1 = ReadPreviousFeature(1);
                    float4 oldF2 = ReadPreviousFeature(2);
                    float4 oldF3 = ReadPreviousFeature(3);
                    float4 oldF4 = ReadPreviousFeature(4);

                    GestureData previousGesture;

                    previousGesture.center = oldF0.rg;
                    previousGesture.direction = oldF1.r * 6.2831853;
                    previousGesture.directionStrength = oldF1.g;
                    previousGesture.curvature = oldF2.r;
                    previousGesture.complexity = oldF2.g;
                    previousGesture.density = oldF3.r;
                    previousGesture.strokeWidth = oldF3.g;
                    previousGesture.symmetry = oldF4.r;
                    previousGesture.energy = oldF4.g;

                    float3 oldAtmosphere = RenderAtmosphere(
                        direction,
                        _PreviousSeed,
                        previousGesture,
                        0.0,
                        cameraAngularDistance
                    );

                    float3 newAtmosphere = RenderAtmosphere(
                        direction,
                        _SpellSeed,
                        currentGesture,
                        _Reaction,
                        cameraAngularDistance
                    );

                    float waveRadius = _Transition * 3.14159265;
                    float waveSoftness = 0.12;

                    float transitionMask = 1.0 - smoothstep(
                        waveRadius - waveSoftness,
                        waveRadius + waveSoftness,
                        cameraAngularDistance
                    );

                    transitionMask = lerp(
                        transitionMask,
                        1.0,
                        smoothstep(0.98, 1.0, _Transition)
                    );

                    color = lerp(
                        oldAtmosphere,
                        newAtmosphere,
                        transitionMask
                    );
                }

                return half4(color, 1.0);
            }

            ENDHLSL
        }
    }

    FallBack Off
}
