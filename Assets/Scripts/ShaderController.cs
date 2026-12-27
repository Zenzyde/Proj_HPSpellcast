
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

public class ShaderController : MonoBehaviour
{
    private static readonly int SpellSeedId =
        Shader.PropertyToID("_SpellSeed");

    private static readonly int PreviousSeedId =
        Shader.PropertyToID("_PreviousSeed");

    private static readonly int FeatureTextureId =
        Shader.PropertyToID("_FeatureTexture");

    private static readonly int PreviousFeatureTextureId =
        Shader.PropertyToID("_PreviousFeatureTexture");

    private static readonly int TransitionId =
        Shader.PropertyToID("_Transition");

    private static readonly int ReactionId =
        Shader.PropertyToID("_Reaction");

    private static readonly int GestureInfluenceId =
        Shader.PropertyToID("_GestureInfluence");

    private static readonly int IntensityId =
        Shader.PropertyToID("_Intensity");

    [Header("Shader")]
    [SerializeField] private Shader skyboxShader;

    [SerializeField, Range(0f, 3f)]
    private float atmosphereIntensity = 1f;

    [SerializeField, Range(0f, 1f)]
    private float gestureInfluence = 0.7f;

    [Header("Transition")]
    [SerializeField, Min(0.1f)]
    private float transitionDuration = 2.2f;

    [SerializeField, Min(0.1f)]
    private float reactionDuration = 1.2f;

    private Material runtimeMaterial;
    private Material previousSkybox;

    private Texture2D neutralFeatureTexture;

    private Vector4 currentSeed;
    private Texture currentFeatureTexture;

    private Coroutine transitionCoroutine;
    private float currentTransition = 1f;

    private static readonly int CameraForwardId =
    Shader.PropertyToID("_CameraForward");

    [Header("Camera")]
    [SerializeField] private Camera targetCamera;

    [Header("Debug")]
    [SerializeField] private bool debugGesture = true;

    private void LateUpdate()
    {
        if (runtimeMaterial == null)
            return;

        if (targetCamera == null)
            targetCamera = Camera.main;

        if (targetCamera == null)
            return;

        runtimeMaterial.SetVector(
            CameraForwardId,
            targetCamera.transform.forward
        );
    }

    private void OnEnable()
    {
        previousSkybox = RenderSettings.skybox;

        if (skyboxShader == null)
        {
            skyboxShader = Shader.Find("Custom/ProceduralSkyboxShader");
        }

        if (skyboxShader == null)
        {
            Debug.LogError(
                "ProceduralSkyboxShader shader could not be found.",
                this
            );

            enabled = false;
            return;
        }

        runtimeMaterial = new Material(skyboxShader)
        {
            name = "Runtime Procedural Spell Skybox"
        };

        runtimeMaterial.SetFloat("_DebugGesture", debugGesture ? 1f : 0f);

        neutralFeatureTexture = CreateNeutralFeatureTexture();

        currentFeatureTexture = neutralFeatureTexture;
        currentSeed = new Vector4(0.1f, 0.2f, 0.3f, 0.4f);

        runtimeMaterial.SetVector(SpellSeedId, currentSeed);
        runtimeMaterial.SetVector(PreviousSeedId, currentSeed);

        runtimeMaterial.SetTexture(
            FeatureTextureId,
            currentFeatureTexture
        );

        runtimeMaterial.SetTexture(
            PreviousFeatureTextureId,
            currentFeatureTexture
        );

        runtimeMaterial.SetFloat(TransitionId, 1f);
        runtimeMaterial.SetFloat(ReactionId, 0f);

        runtimeMaterial.SetFloat(
            GestureInfluenceId,
            gestureInfluence
        );

        runtimeMaterial.SetFloat(
            IntensityId,
            atmosphereIntensity
        );

        RenderSettings.skybox = runtimeMaterial;

        if (targetCamera == null)
            targetCamera = Camera.main;

        if (targetCamera != null)
        {
            runtimeMaterial.SetVector(
                CameraForwardId,
                targetCamera.transform.forward
            );
        }
    }

    /// <summary>
    /// Cast a spell and update the procedural skybox.
    ///
    /// The feature texture should be a 5x1 RGBA texture.
    /// Pass null to use neutral gesture features.
    /// </summary>
    public void SetSpell(
        string spellName,
        Texture2D gestureFeatureTexture = null)
    {
        if (runtimeMaterial == null)
        {
            Debug.LogWarning(
                "Spell skybox controller is not initialized.",
                this
            );

            return;
        }

        if (string.IsNullOrWhiteSpace(spellName))
        {
            Debug.LogWarning("Spell name cannot be empty.", this);
            return;
        }

        Texture newFeatures = neutralFeatureTexture;

        if (gestureFeatureTexture != null)
        {
            try
            {
                // Inspect the original image's alpha channel.
                Color[] sourcePixels = gestureFeatureTexture.GetPixels();

                int visiblePixels = 0;
                float maxAlpha = 0f;

                foreach (Color pixel in sourcePixels)
                {
                    if (pixel.a > 0.1f)
                        visiblePixels++;

                    maxAlpha = Mathf.Max(maxAlpha, pixel.a);
                }

                // Convert the original image into 5x1 feature data.
                newFeatures = Analyze(gestureFeatureTexture);

                // Inspect the actual generated feature values.
                Color[] features = ((Texture2D)newFeatures).GetPixels();
            }
            catch (System.Exception exception)
            {
                Debug.LogError(
                    $"Gesture analysis failed: {exception.Message}",
                    this
                );

                return;
            }
        }
        else
        {
            Debug.Log("No gesture image supplied. Using neutral features.");
        }

        // If another transition is running, continue from its
        // approximate current visual state.
        if (transitionCoroutine != null)
        {
            currentSeed = Vector4.Lerp(
                runtimeMaterial.GetVector(PreviousSeedId),
                runtimeMaterial.GetVector(SpellSeedId),
                currentTransition
            );

            StopCoroutine(transitionCoroutine);
            transitionCoroutine = null;
        }

        Vector4 newSeed = CreateSeed(spellName);

        // Preserve the previous atmosphere.
        runtimeMaterial.SetVector(PreviousSeedId, currentSeed);

        runtimeMaterial.SetTexture(
            PreviousFeatureTextureId,
            currentFeatureTexture
        );

        // Apply the new atmosphere.
        runtimeMaterial.SetVector(SpellSeedId, newSeed);

        runtimeMaterial.SetTexture(
            FeatureTextureId,
            newFeatures
        );

        currentSeed = newSeed;
        currentFeatureTexture = newFeatures;

        runtimeMaterial.SetFloat(TransitionId, 0f);
        runtimeMaterial.SetFloat(ReactionId, 1f);

        currentTransition = 0f;

        transitionCoroutine = StartCoroutine(
            RunTransition()
        );
    }

    private IEnumerator RunTransition()
    {
        float elapsed = 0f;

        while (elapsed < transitionDuration)
        {
            elapsed += Time.unscaledDeltaTime;

            float normalizedTime = Mathf.Clamp01(
                elapsed / transitionDuration
            );

            currentTransition = normalizedTime;

            float reactionProgress = Mathf.Clamp01(
                elapsed / reactionDuration
            );

            // The reaction fades away while the new sky takes over.
            float reaction = 1f - Mathf.SmoothStep(
                0f,
                1f,
                reactionProgress
            );

            runtimeMaterial.SetFloat(
                TransitionId,
                currentTransition
            );

            runtimeMaterial.SetFloat(
                ReactionId,
                reaction
            );

            yield return null;
        }

        runtimeMaterial.SetFloat(TransitionId, 1f);
        runtimeMaterial.SetFloat(ReactionId, 0f);

        currentTransition = 1f;
        transitionCoroutine = null;

        DynamicGI.UpdateEnvironment();
    }

    /// <summary>
    /// Updates the feature texture without changing the spell identity.
    /// Useful if gesture analysis finishes after the spell is identified.
    /// </summary>
    public void SetGestureFeatures(Texture2D gestureFeatureTexture)
    {
        if (runtimeMaterial == null)
            return;

        currentFeatureTexture =
            gestureFeatureTexture != null
                ? gestureFeatureTexture
                : neutralFeatureTexture;

        runtimeMaterial.SetTexture(
            FeatureTextureId,
            currentFeatureTexture
        );
    }

    public void SetAtmosphereIntensity(float intensity)
    {
        atmosphereIntensity = Mathf.Clamp(intensity, 0f, 3f);

        if (runtimeMaterial != null)
        {
            runtimeMaterial.SetFloat(
                IntensityId,
                atmosphereIntensity
            );
        }
    }

    public void SetGestureInfluence(float influence)
    {
        gestureInfluence = Mathf.Clamp01(influence);

        if (runtimeMaterial != null)
        {
            runtimeMaterial.SetFloat(
                GestureInfluenceId,
                gestureInfluence
            );
        }
    }

    // ------------------------------------------------------------
    // Deterministic spell name hashing
    // ------------------------------------------------------------

    private static Vector4 CreateSeed(string spellName)
    {
        unchecked
        {
            uint hash = 2166136261;

            foreach (char character in spellName.ToLowerInvariant())
            {
                hash ^= character;
                hash *= 16777619;
            }

            // Derive four deterministic bytes from the hash.
            uint a = hash;
            uint b = hash * 0x85EBCA6Bu + 0xC2B2AE35u;
            uint c = hash * 0x27D4EB2Fu + 0x165667B1u;
            uint d = hash * 0x9E3779B9u + 0x7F4A7C15u;

            return new Vector4(
                (a & 255) / 255f,
                (b & 255) / 255f,
                (c & 255) / 255f,
                (d & 255) / 255f
            );
        }
    }

    // ------------------------------------------------------------
    // Neutral gesture data
    // ------------------------------------------------------------

    private static Texture2D CreateNeutralFeatureTexture()
    {
        var texture = new Texture2D(
            5,
            1,
            TextureFormat.RGBA32,
            false,
            true
        )
        {
            name = "Neutral Spell Gesture Features",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };

        Color[] pixels =
        {
            // Pixel 0: centroid (x, y)
            new Color(0.5f, 0.5f, 0f, 1f),

            // Pixel 1: direction, directional strength
            new Color(0f, 0f, 0f, 1f),

            // Pixel 2: curvature, complexity
            new Color(0f, 0.5f, 0f, 1f),

            // Pixel 3: density, stroke width
            new Color(0.5f, 0.5f, 0f, 1f),

            // Pixel 4: symmetry, energy
            new Color(0.5f, 0.5f, 0f, 1f)
        };

        texture.SetPixels(pixels);
        texture.Apply(false, true);

        return texture;
    }

    private void OnDisable()
    {
        if (transitionCoroutine != null)
        {
            StopCoroutine(transitionCoroutine);
            transitionCoroutine = null;
        }

        if (runtimeMaterial != null)
        {
            if (RenderSettings.skybox == runtimeMaterial)
            {
                RenderSettings.skybox = previousSkybox;
            }

            Destroy(runtimeMaterial);
            runtimeMaterial = null;
        }

        if (neutralFeatureTexture != null)
        {
            Destroy(neutralFeatureTexture);
            neutralFeatureTexture = null;
        }
    }

    public struct GestureFeatures
    {
        public Vector2 centroid;
        public float direction;
        public float directionStrength;
        public float curvature;
        public float complexity;
        public float density;
        public float strokeWidth;
        public float symmetry;
        public float energy;
    }

    Texture2D Analyze(
        Texture2D source,
        float threshold = 0.1f)
    {
        GestureFeatures features = ExtractFeatures(
            source,
            threshold
        );

        Texture2D result = new Texture2D(
            5, 1,
            TextureFormat.RGBA32,
            false,
            true
        );

        result.name = "Spell Gesture Features";
        result.filterMode = FilterMode.Point;
        result.wrapMode = TextureWrapMode.Clamp;

        result.SetPixels(new[]
        {
            // Pixel 0: centroid
            new Color(
                features.centroid.x,
                features.centroid.y,
                0f, 1f
            ),

            // Pixel 1: direction and strength
            new Color(
                features.direction / 360f,
                features.directionStrength,
                0f, 1f
            ),

            // Pixel 2: curvature and complexity
            new Color(
                features.curvature,
                features.complexity,
                0f, 1f
            ),

            // Pixel 3: density and stroke width
            new Color(
                features.density,
                features.strokeWidth,
                0f, 1f
            ),

            // Pixel 4: symmetry and energy
            new Color(
                features.symmetry,
                features.energy,
                0f, 1f
            )
        });

        result.Apply(false, false);

        return result;
    }

    public static GestureFeatures ExtractFeatures(
        Texture2D source,
        float threshold = 0.1f)
    {
        if (source == null)
            throw new System.ArgumentNullException(nameof(source));

        int width = source.width;
        int height = source.height;

        if (width < 2 || height < 2)
            throw new System.ArgumentException(
                "Gesture image must be at least 2x2."
            );

        Color[] pixels = source.GetPixels();

        bool[,] mask = new bool[width, height];

        float totalWeight = 0f;
        float sumX = 0f;
        float sumY = 0f;

        int activePixels = 0;

        // ----------------------------------------------------
        // 1. Extract bright trail from the source image.
        // ----------------------------------------------------

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Color pixel = pixels[y * width + x];

                // Alpha determines whether this pixel belongs to the trail.
                float alpha = pixel.a;

                if (alpha < threshold)
                    continue;

                mask[x, y] = true;

                // Use alpha as the pixel weight.
                // This also supports antialiased edges.
                float weight = Mathf.Clamp01(
                    (alpha - threshold) / (1f - threshold)
                );

                totalWeight += weight;

                sumX += x * weight;
                sumY += y * weight;

                activePixels++;
            }
        }

        if (activePixels == 0 || totalWeight <= 0f)
            throw new System.ArgumentException(
                "No gesture trail detected. Check the threshold."
            );

        Vector2 centroid = new Vector2(
            sumX / totalWeight / (width - 1),
            sumY / totalWeight / (height - 1)
        );

        // ----------------------------------------------------
        // 2. Skeletonize the trail.
        // ----------------------------------------------------

        bool[,] skeleton = Thin(mask, width, height);

        // ----------------------------------------------------
        // 3. Order the skeleton pixels into a path.
        // ----------------------------------------------------

        List<Vector2Int> path = TracePath(
            skeleton,
            width,
            height
        );

        if (path.Count < 2)
            throw new System.ArgumentException(
                "Could not extract a continuous gesture path."
            );

        // ----------------------------------------------------
        // 4. Direction and curvature.
        // ----------------------------------------------------

        Vector2 first = path[0];
        Vector2 last = path[path.Count - 1];

        Vector2 displacement = last - first;

        float pathLength = 0f;

        for (int i = 1; i < path.Count; i++)
        {
            pathLength += Vector2.Distance(
                path[i - 1],
                path[i]
            );
        }

        // ----------------------------------------------------
        // Curvature using smoothed path directions
        // ----------------------------------------------------

        int lookAhead = Mathf.Clamp(path.Count / 60, 2, 8);

        float totalTurn = 0f;
        int turnCount = 0;

        for (int i = lookAhead; i < path.Count - lookAhead; i += lookAhead)
        {
            Vector2 a = (Vector2)path[i] -
                        (Vector2)path[i - lookAhead];

            Vector2 b = (Vector2)path[i + lookAhead] -
                        (Vector2)path[i];

            if (a.sqrMagnitude < 0.001f ||
                b.sqrMagnitude < 0.001f)
                continue;

            float angle = Vector2.Angle(a, b);

            totalTurn += angle;
            turnCount++;
        }

        float curvature = turnCount > 0
            ? (totalTurn / turnCount) / 180f
            : 0f;

        float straightness = pathLength > 0f
            ? displacement.magnitude / pathLength
            : 0f;

        // Image coordinates have Y increasing upwards.
        // If your source image uses a different convention,
        // flip the Y component here.
        float direction = Mathf.Repeat(
            Mathf.Atan2(
                displacement.y,
                displacement.x
            ) * Mathf.Rad2Deg,
            360f
        );

        // ----------------------------------------------------
        // 5. Density and stroke width.
        // ----------------------------------------------------

        int skeletonPixels = CountPixels(
            skeleton,
            width,
            height
        );

        float density = (float)activePixels /
            (width * height);

        float averageStrokeWidth = skeletonPixels > 0
            ? (float)activePixels / skeletonPixels
            : 0f;

        float strokeWidth = Mathf.Clamp01(
            averageStrokeWidth / Mathf.Min(width, height)
        );

        // ----------------------------------------------------
        // 6. Complexity.
        // ----------------------------------------------------

        float totalTurnRadians = totalTurn * Mathf.Deg2Rad;

        float complexity = Mathf.Clamp01(
            totalTurnRadians / (Mathf.PI * 4f)
        );

        // ----------------------------------------------------
        // 7. Symmetry.
        // ----------------------------------------------------

        float symmetry = CalculateSymmetry(
            mask,
            width,
            height,
            centroid
        );

        // ----------------------------------------------------
        // 8. Energy.
        // ----------------------------------------------------

        float energy = 0f;

        foreach (Color pixel in pixels)
        {
            energy += pixel.grayscale * pixel.a;
        }

        energy /= pixels.Length;

        energy = Mathf.Clamp01(energy * 5f);

        return new GestureFeatures
        {
            centroid = centroid,
            direction = direction,
            directionStrength = Mathf.Clamp01(straightness),
            curvature = Mathf.Clamp01(curvature),
            complexity = complexity,
            density = Mathf.Clamp01(density * 4f),
            strokeWidth = strokeWidth,
            symmetry = symmetry,
            energy = energy
        };
    }

    // ========================================================
    // Zhang-Suen skeletonization
    // ========================================================

    private static bool[,] Thin(
        bool[,] source,
        int width,
        int height)
    {
        bool[,] image = (bool[,])source.Clone();

        bool changed;

        do
        {
            changed = false;

            for (int pass = 0; pass < 2; pass++)
            {
                List<Vector2Int> remove = new();

                for (int y = 1; y < height - 1; y++)
                {
                    for (int x = 1; x < width - 1; x++)
                    {
                        if (!image[x, y])
                            continue;

                        bool p2 = image[x, y + 1];
                        bool p3 = image[x + 1, y + 1];
                        bool p4 = image[x + 1, y];
                        bool p5 = image[x + 1, y - 1];
                        bool p6 = image[x, y - 1];
                        bool p7 = image[x - 1, y - 1];
                        bool p8 = image[x - 1, y];
                        bool p9 = image[x - 1, y + 1];

                        bool[] neighbors =
                        {
                            p2, p3, p4, p5,
                            p6, p7, p8, p9
                        };

                        int count = 0;
                        int transitions = 0;

                        for (int i = 0; i < 8; i++)
                        {
                            if (neighbors[i])
                                count++;

                            if (!neighbors[i] &&
                                neighbors[(i + 1) % 8])
                                transitions++;
                        }

                        if (count < 2 || count > 6 ||
                            transitions != 1)
                            continue;

                        bool conditionA;
                        bool conditionB;

                        if (pass == 0)
                        {
                            conditionA = !(p2 && p4 && p6);
                            conditionB = !(p4 && p6 && p8);
                        }
                        else
                        {
                            conditionA = !(p2 && p4 && p8);
                            conditionB = !(p2 && p6 && p8);
                        }

                        if (conditionA && conditionB)
                            remove.Add(new Vector2Int(x, y));
                    }
                }

                foreach (Vector2Int p in remove)
                {
                    image[p.x, p.y] = false;
                    changed = true;
                }
            }

        } while (changed);

        return image;
    }

    // ========================================================
    // Skeleton path tracing
    // ========================================================

    private static List<Vector2Int> TracePath(
        bool[,] skeleton,
        int width,
        int height)
    {
        List<Vector2Int> path = new();

        Vector2Int start = new Vector2Int(-1, -1);

        // Prefer an endpoint.
        // Otherwise use a deterministic starting point for loops.
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (!skeleton[x, y])
                    continue;

                int neighbors = CountNeighbors(
                    skeleton, x, y, width, height
                );

                if (neighbors == 1)
                {
                    start = new Vector2Int(x, y);
                    break;
                }

                if (start.x < 0)
                    start = new Vector2Int(x, y);
            }

            if (start.x >= 0 &&
                CountNeighbors(
                    skeleton,
                    start.x,
                    start.y,
                    width,
                    height
                ) == 1)
                break;
        }

        if (start.x < 0)
            return path;

        bool[,] visited = new bool[width, height];

        Vector2Int current = start;
        Vector2Int previous = new Vector2Int(-1, -1);

        path.Add(current);
        visited[current.x, current.y] = true;

        int maxSteps = width * height;

        for (int step = 0; step < maxSteps; step++)
        {
            Vector2Int best = new Vector2Int(-1, -1);
            float bestScore = float.NegativeInfinity;

            Vector2 incoming = previous.x >= 0
                ? (Vector2)(current - previous)
                : Vector2.zero;

            for (int oy = -1; oy <= 1; oy++)
            {
                for (int ox = -1; ox <= 1; ox++)
                {
                    if (ox == 0 && oy == 0)
                        continue;

                    int nx = current.x + ox;
                    int ny = current.y + oy;

                    if (nx < 0 || nx >= width ||
                        ny < 0 || ny >= height)
                        continue;

                    if (!skeleton[nx, ny] ||
                        visited[nx, ny])
                        continue;

                    Vector2 candidate = new Vector2(nx, ny);
                    Vector2 outgoing = candidate - (Vector2)current;

                    // Prefer continuing in the same direction.
                    float score = incoming.sqrMagnitude > 0f
                        ? Vector2.Dot(
                            incoming.normalized,
                            outgoing.normalized
                        )
                        : 0f;

                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = new Vector2Int(nx, ny);
                    }
                }
            }

            if (best.x < 0)
                break;

            previous = current;
            current = best;

            visited[current.x, current.y] = true;
            path.Add(current);
        }

        return path;
    }

    // ========================================================
    // Image measurements
    // ========================================================

    private static int CountNeighbors(
        bool[,] image,
        int x,
        int y,
        int width,
        int height)
    {
        int count = 0;

        for (int oy = -1; oy <= 1; oy++)
        {
            for (int ox = -1; ox <= 1; ox++)
            {
                if (ox == 0 && oy == 0)
                    continue;

                int nx = x + ox;
                int ny = y + oy;

                if (nx >= 0 && nx < width &&
                    ny >= 0 && ny < height &&
                    image[nx, ny])
                    count++;
            }
        }

        return count;
    }

    private static int CountPixels(
        bool[,] image,
        int width,
        int height)
    {
        int count = 0;

        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                if (image[x, y])
                    count++;

        return count;
    }

    private static int CountBranchPoints(
        bool[,] image,
        int width,
        int height)
    {
        int count = 0;

        for (int y = 1; y < height - 1; y++)
        {
            for (int x = 1; x < width - 1; x++)
            {
                if (image[x, y] &&
                    CountNeighbors(
                        image, x, y, width, height
                    ) >= 3)
                {
                    count++;
                }
            }
        }

        return count;
    }

    private static float CalculateSymmetry(
        bool[,] image,
        int width,
        int height,
        Vector2 centroid)
    {
        float horizontalMatches = 0f;
        float horizontalTotal = 0f;

        float verticalMatches = 0f;
        float verticalTotal = 0f;

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (!image[x, y])
                    continue;

                horizontalTotal++;

                int mirrorX = Mathf.RoundToInt(
                    centroid.x * (width - 1) * 2f - x
                );

                if (mirrorX >= 0 && mirrorX < width &&
                    image[mirrorX, y])
                    horizontalMatches++;

                verticalTotal++;

                int mirrorY = Mathf.RoundToInt(
                    centroid.y * (height - 1) * 2f - y
                );

                if (mirrorY >= 0 && mirrorY < height &&
                    image[x, mirrorY])
                    verticalMatches++;
            }
        }

        float horizontal = horizontalTotal > 0
            ? horizontalMatches / horizontalTotal
            : 0f;

        float vertical = verticalTotal > 0
            ? verticalMatches / verticalTotal
            : 0f;

        return (horizontal + vertical) * 0.5f;
    }
}
