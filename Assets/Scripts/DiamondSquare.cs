using UnityEngine;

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

    public float MapSize => mapSize;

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

        if (Application.isPlaying && updateInPlayMode)
        {
            GenerateMap();
        }
    }

    private void OnDestroy()
    {
        if (generatedMesh != null)
        {
            Destroy(generatedMesh);
        }
    }

    [ContextMenu("Générer la map Diamond-Square")]
    public void GenerateMap()
    {
        CacheComponents();

        int resolution = Resolution;
        float[,] heights = GenerateHeightmap(resolution);
        BuildMesh(heights, resolution);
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
}
