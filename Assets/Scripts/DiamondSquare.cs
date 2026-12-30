using UnityEngine;

public enum TerrainDisplayMode { Height, Humidity, Biome, Biomass, Snow }

[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider))]
public class DiamondSquare : MonoBehaviour
{
    [Header("Génération")]
    [SerializeField] private int seed = 12345;
    [SerializeField, Range(0f, 1f)] private float roughness = 0.55f;
    [SerializeField, Min(0f)] private float initialDisplacement = 1f;
    [SerializeField, Min(0f)] private float heightScale = 12f;
    [SerializeField, Min(0.1f)] private float mapSize = 30f;
    [SerializeField] private bool generateOnStart = true;
    [SerializeField] private bool updateInPlayMode = true;

    [Header("Apparence")]
    [SerializeField] private Material terrainMaterial;

    [Header("Humidité")]
    [SerializeField, Range(1, 5)] private int humidityOctaves = 3;
    [SerializeField, Min(0.1f)] private float humidityFrequency = 2f;
    public event System.Action<DiamondSquare> TerrainGenerated;
    public event System.Action BiomesGenerated;

    public float MapSize => mapSize;
    public bool IsGenerated => Heights != null;
    public int GridSize => Heights != null ? Heights.GetLength(0) : 0;
    public float HeightScale => heightScale;
    public int Seed => seed;
    public float[,] Humidity { get; private set; }
    public BiomeType[,] BiomeGrid { get; private set; }

    [Header("Affichage")]
    public TerrainDisplayMode displayMode = TerrainDisplayMode.Height;
    private float[,] biomassOverlay;

    public void SetBiomeGrid(BiomeType[,] grid)
    {
        BiomeGrid = grid;
        if (Heights != null) GenerateTerrainTexture(Heights.GetLength(0));
        //La biomass est recalculée après les biomes
        BiomesGenerated?.Invoke();
    }

    // Peint la neige sur la texture du terrain
    public void ApplySnowCoverage(float[,] coverage, Color tint)
    {
        snowCoverage = coverage;
        snowTint = tint;
        if (Heights != null) GenerateTerrainTexture(Heights.GetLength(0));
    }

    public void SetDisplayMode(TerrainDisplayMode mode)
    {
        displayMode = mode;
        if (Heights != null) GenerateTerrainTexture(Heights.GetLength(0));
    }

    public void SetBiomassOverlay(float[,] biomass)
    {
        biomassOverlay = biomass;
        if (Heights != null) GenerateTerrainTexture(Heights.GetLength(0));
    }

    [ContextMenu("Vue : Hauteur")]              public void ShowHeight()   => SetDisplayMode(TerrainDisplayMode.Height);
    [ContextMenu("Vue : Humidité")]             public void ShowHumidity() => SetDisplayMode(TerrainDisplayMode.Humidity);
    [ContextMenu("Vue : Biomes")]               public void ShowBiome()    => SetDisplayMode(TerrainDisplayMode.Biome);
    [ContextMenu("Vue : Biomasse")]             public void ShowBiomass()  => SetDisplayMode(TerrainDisplayMode.Biomass);
    [ContextMenu("Vue : Neige")]                public void ShowSnow()     => SetDisplayMode(TerrainDisplayMode.Snow);

    public float[,] Heights { get; private set; }

    // Hauteur monde du sol sous une position (0 si hors terrain)
    public float GetHeight(Vector3 worldPosition)
    {
        return TryWorldToUV(worldPosition, out var u, out var v, out _)
            ? SampleBilinear(Heights, u, v) * heightScale
            : 0f;
    }

    // Wrapper booléen pour SnowAutomaton
    public bool TryGetGroundHeight(Vector3 worldPosition, out float worldY)
    {
        if (TryWorldToUV(worldPosition, out var u, out var v, out _))
        {
            worldY = SampleBilinear(Heights, u, v) * heightScale;
            return true;
        }
        worldY = 0f;
        return false;
    }

    // Position monde d'un point de la grille
    public Vector3 CellToWorld(int x, int y)
    {
        int last = Heights.GetLength(0) - 1;
        Vector3 local = new Vector3(
            (x / (float)last - 0.5f) * mapSize,
            Heights[x, y] * heightScale,
            (y / (float)last - 0.5f) * mapSize);
        return transform.TransformPoint(local);
    }

    public float GetHumidity(Vector3 worldPosition)
    {
        return TryWorldToUV(worldPosition, out var u, out var v, out _)
            ? SampleBilinear(Humidity, u, v)
            : 0f;
    }

    public bool TryGetBiome(Vector3 worldPosition, out BiomeType biome)
    {
        biome = default;
        if (BiomeGrid == null || !TryWorldToUV(worldPosition, out var u, out var v, out _))
            return false;
        int bx = Mathf.Min((int)(u * BiomeGrid.GetLength(0)), BiomeGrid.GetLength(0) - 1);
        int by = Mathf.Min((int)(v * BiomeGrid.GetLength(1)), BiomeGrid.GetLength(1) - 1);
        biome = BiomeGrid[bx, by];
        return true;
    }    

    private bool TryWorldToUV(Vector3 worldPosition, out float u, out float v, out Vector3 local)
    {
        u = v = 0f;
        local = Vector3.zero;
        if (Heights == null) return false;
        local = transform.InverseTransformPoint(worldPosition);
        u = local.x / mapSize + 0.5f;
        v = local.z / mapSize + 0.5f;
        return u >= 0f && u <= 1f && v >= 0f && v <= 1f;
    }

    private float SampleBilinear(float[,] grid, float u, float v)
    {
        if (grid == null) return 0f;
        int last = grid.GetLength(0) - 1;
        float gx = Mathf.Clamp01(u) * last;
        float gy = Mathf.Clamp01(v) * last;
        int x0 = Mathf.Min((int)gx, last - 1);
        int y0 = Mathf.Min((int)gy, last - 1);
        float tx = gx - x0, ty = gy - y0;
        return Mathf.Lerp(
            Mathf.Lerp(grid[x0, y0], grid[x0 + 1, y0], tx),
            Mathf.Lerp(grid[x0, y0 + 1], grid[x0 + 1, y0 + 1], tx),
            ty);
    }

    private Texture2D generatedTexture;
    private Color32[] baseTerrainColors;
    private float[,] snowCoverage;
    private Color snowTint = Color.white;
    private Mesh generatedMesh;
    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;
    private MeshCollider meshCollider;

    private const int SubdivisionPower = 6;
    private int Resolution => (1 << SubdivisionPower) + 1;

    private void Awake()
    {
        CacheComponents();

        if (generateOnStart)
        {
            GenerateMap();
        }
    }

    private void OnValidate()
    {
        roughness = Mathf.Clamp01(roughness);
        initialDisplacement = Mathf.Max(0f, initialDisplacement);
        heightScale = Mathf.Max(0f, heightScale);
        mapSize = Mathf.Max(0.1f, mapSize);

        //Recocher Update In Play Mode dans l'Inspector si on veut tester des nouvelles seeds à la main
       // if (Application.isPlaying && updateInPlayMode)
       // {
         //   GenerateMap();
        //}
    }

    private void OnDestroy()
    {
        if (generatedMesh != null)
        {
            Destroy(generatedMesh);
        }
        if (generatedTexture != null) 
        {
            Destroy(generatedTexture);
        }
    }

    [ContextMenu("Générer la map Diamond-Square")]
    public void GenerateMap()
    {
        CacheComponents();

        int resolution = Resolution;
        float[,] heights = GenerateHeightmap(resolution);
        NormalizeHeights(heights, resolution);
        Heights = heights;                    
        Humidity = GenerateHumidity(resolution);
        BuildMesh(heights, resolution);
        GenerateTerrainTexture(resolution);
        TerrainGenerated?.Invoke(this);
    }

    private void CacheComponents()
    {
        if (meshFilter == null)
        {
            meshFilter = GetComponent<MeshFilter>();
        }

        if (meshRenderer == null)
        {
            meshRenderer = GetComponent<MeshRenderer>();
        }

        if (meshCollider == null)
        {
            meshCollider = GetComponent<MeshCollider>();
        }
    }

    private float[,] GenerateHeightmap(int resolution)
    {
        System.Random random = new System.Random(seed);
        float[,] heights = new float[resolution, resolution];
        int last = resolution - 1;

        heights[0, 0] = RandomOffset(random, initialDisplacement);
        heights[0, last] = RandomOffset(random, initialDisplacement);
        heights[last, 0] = RandomOffset(random, initialDisplacement);
        heights[last, last] = RandomOffset(random, initialDisplacement);

        int step = last;
        float displacement = initialDisplacement;

        while (step > 1)
        {
            int halfStep = step / 2;

            for (int x = halfStep; x < last; x += step)
            {
                for (int y = halfStep; y < last; y += step)
                {
                    float average =
                        (heights[x - halfStep, y - halfStep] +
                         heights[x - halfStep, y + halfStep] +
                         heights[x + halfStep, y - halfStep] +
                         heights[x + halfStep, y + halfStep]) / 4f;

                    heights[x, y] = average + RandomOffset(random, displacement);
                }
            }

            for (int x = 0; x <= last; x += halfStep)
            {
                int startY = ((x / halfStep) % 2 == 0) ? halfStep : 0;

                for (int y = startY; y <= last; y += step)
                {
                    float total = 0f;
                    int count = 0;

                    AddNeighbor(heights, resolution, x - halfStep, y, ref total, ref count);
                    AddNeighbor(heights, resolution, x + halfStep, y, ref total, ref count);
                    AddNeighbor(heights, resolution, x, y - halfStep, ref total, ref count);
                    AddNeighbor(heights, resolution, x, y + halfStep, ref total, ref count);

                    heights[x, y] = total / count + RandomOffset(random, displacement);
                }
            }

            step = halfStep;
            displacement *= roughness;
        }

        return heights;
    }

    private static void AddNeighbor(
        float[,] heights,
        int resolution,
        int x,
        int y,
        ref float total,
        ref int count)
    {
        if (x < 0 || x >= resolution || y < 0 || y >= resolution)
        {
            return;
        }

        total += heights[x, y];
        count++;
    }
    // Chaque octave double la fréquence, divise l'amplitude par 2.
    private float[,] GenerateHumidity(int resolution)
    {
        var rng = new System.Random(seed * 7919 + 17);
        float ox = (float)rng.NextDouble() * 10000f;
        float oy = (float)rng.NextDouble() * 10000f;

        var result = new float[resolution, resolution];
        float amp = 1f, freq = humidityFrequency, total = 0f;
        for (int o = 0; o < humidityOctaves; o++)
        {
            AccumulateHumidity(result, resolution, amp, freq, ox, oy);
            total += amp;
            amp *= 0.5f;
            freq *= 2f;
        }
        for (int x = 0; x < resolution; x++)
            for (int y = 0; y < resolution; y++)
                result[x, y] = Mathf.Clamp01(result[x, y] / total);
        return result;
    }

    private static void AccumulateHumidity(float[,] grid, int resolution,
                                        float amp, float freq, float ox, float oy)
    {
        int last = resolution - 1;
        for (int x = 0; x < resolution; x++)
            for (int y = 0; y < resolution; y++)
                grid[x, y] += amp * Mathf.PerlinNoise(
                    ox + x / (float)last * freq,
                    oy + y / (float)last * freq);
    }

    private static float RandomOffset(System.Random random, float range)
    {
        return ((float)random.NextDouble() * 2f - 1f) * range;
    }

    private void BuildMesh(float[,] heights, int resolution)
    {
        if (generatedMesh != null)
        {
            Destroy(generatedMesh);
        }

        generatedMesh = new Mesh
        {
            name = "DiamondSquareTerrain"
        };

        Vector3[] vertices = new Vector3[resolution * resolution];
        Vector2[] uvs = new Vector2[vertices.Length];
        int[] triangles = new int[(resolution - 1) * (resolution - 1) * 6];
        FindHeightRange(heights, resolution, out float minimum, out float maximum);
        float heightRange = Mathf.Max(0.0001f, maximum - minimum);

        for (int x = 0; x < resolution; x++)
        {
            for (int y = 0; y < resolution; y++)
            {
                int index = x * resolution + y;
                float normalizedHeight = (heights[x, y] - minimum) / heightRange;
                float normalizedX = x / (resolution - 1f);
                float normalizedY = y / (resolution - 1f);

                vertices[index] = new Vector3(
                    (normalizedX - 0.5f) * mapSize,
                    normalizedHeight * heightScale,
                    (normalizedY - 0.5f) * mapSize);
                uvs[index] = new Vector2(normalizedX, normalizedY);
            }
        }

        int triangleIndex = 0;
        for (int x = 0; x < resolution - 1; x++)
        {
            for (int y = 0; y < resolution - 1; y++)
            {
                int bottomLeft = x * resolution + y;
                int bottomRight = (x + 1) * resolution + y;
                int topLeft = x * resolution + y + 1;
                int topRight = (x + 1) * resolution + y + 1;

                triangles[triangleIndex++] = bottomLeft;
                triangles[triangleIndex++] = topLeft;
                triangles[triangleIndex++] = topRight;
                triangles[triangleIndex++] = bottomLeft;
                triangles[triangleIndex++] = topRight;
                triangles[triangleIndex++] = bottomRight;
            }
        }

        generatedMesh.vertices = vertices;
        generatedMesh.uv = uvs;
        generatedMesh.triangles = triangles;
        generatedMesh.RecalculateNormals();
        generatedMesh.RecalculateBounds();

        Physics.BakeMesh(
            generatedMesh.GetEntityId(),
            meshCollider.convex,
            meshCollider.cookingOptions);

        meshFilter.sharedMesh = generatedMesh;
        if (terrainMaterial != null)
        {
            meshRenderer.sharedMaterial = terrainMaterial;
            ApplyTexture();
        }

        meshCollider.sharedMesh = null;
        meshCollider.sharedMesh = generatedMesh;
        Physics.SyncTransforms();
    }

    private static void FindHeightRange(
        float[,] heights,
        int resolution,
        out float minimum,
        out float maximum)
    {
        minimum = float.MaxValue;
        maximum = float.MinValue;

        for (int x = 0; x < resolution; x++)
        {
            for (int y = 0; y < resolution; y++)
            {
                float height = heights[x, y];
                minimum = Mathf.Min(minimum, height);
                maximum = Mathf.Max(maximum, height);
            }
        }
    }

    // Ramène les hauteurs dans [0, 1]
    private static void NormalizeHeights(float[,] heights, int resolution)
    {
        FindHeightRange(heights, resolution, out float minimum, out float maximum);
        float range = Mathf.Max(0.0001f, maximum - minimum);
        for (int x = 0; x < resolution; x++)
            for (int y = 0; y < resolution; y++)
                heights[x, y] = (heights[x, y] - minimum) / range;
    }

    // Change la couleur selon le mode
    private Color32 ComputeBaseColor(int x, int y, int resolution)
    {
        switch (displayMode)
        {
            case TerrainDisplayMode.Humidity: return HumidityColor(x, y);
            case TerrainDisplayMode.Biome:    return BiomeModeColor(x, y, resolution);
            case TerrainDisplayMode.Biomass:  return BiomassModeColor(x, y, resolution);
            case TerrainDisplayMode.Snow:     return SnowModeColor(x, y, resolution);
            default:                          return HeightColor(x, y);
        }
    }

    // Vert foncé en bas -> beige en haut
    private Color32 HeightColor(int x, int y)
    {
        float h = Heights[x, y];
        return Color.Lerp(
            new Color(0.10f, 0.20f, 0.12f),
            new Color(0.78f, 0.68f, 0.48f),
            Mathf.SmoothStep(0f, 1f, (h - 0.3f) / 0.5f));
    }

    // Beige sec -> bleu humide
    private Color32 HumidityColor(int x, int y)
    {
        if (Humidity == null) return Color.gray;
        return Color.Lerp(
            new Color(0.75f, 0.65f, 0.45f),
            new Color(0.15f, 0.45f, 0.85f),
            Humidity[x, y]);
    }

    // Couleurs de biome pures
    private Color32 BiomeModeColor(int x, int y, int resolution)
    {
        if (BiomeGrid == null) return Color.gray;
        int bx = Mathf.Min(x * BiomeGrid.GetLength(0) / resolution, BiomeGrid.GetLength(0) - 1);
        int by = Mathf.Min(y * BiomeGrid.GetLength(1) / resolution, BiomeGrid.GetLength(1) - 1);
        return BiomeColor(BiomeGrid[bx, by]);
    }

    // Noir (0) -> vert vif (1)
    private Color32 BiomassModeColor(int x, int y, int resolution)
    {
        if (biomassOverlay == null) return Color.black;
        int bx = Mathf.Min(x * biomassOverlay.GetLength(0) / resolution, biomassOverlay.GetLength(0) - 1);
        int by = Mathf.Min(y * biomassOverlay.GetLength(1) / resolution, biomassOverlay.GetLength(1) - 1);
        return Color.Lerp(Color.black, new Color(0.1f, 0.9f, 0.15f), biomassOverlay[bx, by]);
    }

    // Bleu très sombre (0) -> blanc (1)
    private Color32 SnowModeColor(int x, int y, int resolution)
    {
        if (snowCoverage == null) return Color.black;
        int sx = Mathf.Min(x * snowCoverage.GetLength(0) / resolution, snowCoverage.GetLength(0) - 1);
        int sy = Mathf.Min(y * snowCoverage.GetLength(1) / resolution, snowCoverage.GetLength(1) - 1);
        return Color.Lerp(new Color(0.10f, 0.15f, 0.25f), Color.white, snowCoverage[sx, sy]);
    }

    private static Color BiomeColor(BiomeType b) => b switch
    {
        BiomeType.Neige => new Color(1.0f, 1.0f, 1.0f),       // blanc
        BiomeType.Foret => new Color(0.10f, 0.55f, 0.10f),    // vert
        BiomeType.Roche => new Color(0.45f, 0.45f, 0.48f),    // gris
        BiomeType.Eau   => new Color(0.15f, 0.40f, 0.95f),    // bleu
        _ => Color.magenta,
    };

    private void GenerateTerrainTexture(int resolution)
    {
        if (generatedTexture == null || generatedTexture.width != resolution)
        {
            if (generatedTexture != null) Destroy(generatedTexture);
            generatedTexture = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false)
            {
                name = "TerrainBiomeTexture",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
        }

        baseTerrainColors = new Color32[resolution * resolution];
        for (int x = 0; x < resolution; x++)
            for (int y = 0; y < resolution; y++)
                baseTerrainColors[y * resolution + x] = ComputeBaseColor(x, y, resolution);

        ApplyTexture();
    }

    private void ApplyTexture()
    {
        if (generatedTexture == null || baseTerrainColors == null) return;

        generatedTexture.SetPixels32(baseTerrainColors);
        generatedTexture.Apply();

        if (terrainMaterial == null) return;
        meshRenderer.sharedMaterial = terrainMaterial;
        if (terrainMaterial.HasProperty("_BaseMap"))
            meshRenderer.sharedMaterial.SetTexture("_BaseMap", generatedTexture);
        if (terrainMaterial.HasProperty("_MainTex"))
            meshRenderer.sharedMaterial.SetTexture("_MainTex", generatedTexture);
    }

}
