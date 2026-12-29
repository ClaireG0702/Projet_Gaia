using UnityEngine;
using System.Collections.Generic;
using System.Collections;

public class WFCGenerator : MonoBehaviour
{
    [SerializeField] private DiamondSquare terrain;

    [Header("Grille")]
    public int width = 10;
    public int height = 10;
    public float cellSize = 5f;

    [Header("Motifs")]
    public List<TileDefinition> tiles;

    [Header("Generation")]
    public int maxAttempts = 100;
    public bool generateOnStart = true;

    [SerializeField, Range(0f, 60f)] private float maxBuildSlope = 25f;

    private List<TileDefinition>[] grid;

    IEnumerator Start()
    {
        if (!generateOnStart)
            yield break;

        if (terrain == null)
        {
            Debug.LogError("La référence au terrain DiamondSquare n'est pas assignée.", this);
            yield break;
        }

        if (!terrain.IsGenerated)
        {
            terrain.GenerateMap();
        }
        yield return null;

        Physics.SyncTransforms();
        Generate();
    }

    public void Generate()
    {
        ClearGrid();

        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            InitializeGrid();

            bool success = true;

            while (true)
            {
                int cell = GetLowestEntropyCell();

                // Toutes les cases sont résolues
                if (cell == -1)
                    break;

                TileDefinition chosen =
                    WeightedRandom(grid[cell]);

                grid[cell] = new List<TileDefinition>
                {
                    chosen
                };

                if (!Propagate(cell))
                {
                    success = false;
                    break;
                }
            }

            if (success)
            {
                SpawnBuildings();
                Debug.Log("Generation WFC reussie !");
                return;
            }
        }

        Debug.LogError("Impossible de generer la grille.");
    }

    void InitializeGrid()
    {
        grid = new List<TileDefinition>[width * height];

        for (int i = 0; i < grid.Length; i++)
        {
            grid[i] = new List<TileDefinition>(tiles);
        }
    }

    int GetLowestEntropyCell()
    {
        int min = int.MaxValue;
        List<int> candidates = new List<int>();

        for (int i = 0; i < grid.Length; i++)
        {
            int count = grid[i].Count;

            if (count > 1 && count < min)
            {
                min = count;
                candidates.Clear();
                candidates.Add(i);
            }
            else if (count == min && count > 1)
            {
                candidates.Add(i);
            }
        }

        if (candidates.Count == 0)
            return -1;

        return candidates[
            Random.Range(0, candidates.Count)
        ];
    }

    TileDefinition WeightedRandom(
        List<TileDefinition> options)
    {
        float total = 0;

        foreach (var tile in options)
            total += Mathf.Max(0, tile.weight);

        if (total <= 0)
            return options[Random.Range(0, options.Count)];

        float random = Random.value * total;

        foreach (var tile in options)
        {
            random -= Mathf.Max(0, tile.weight);

            if (random <= 0)
                return tile;
        }

        return options[options.Count - 1];
    }

    bool Propagate(int startCell)
    {
        Queue<int> queue = new Queue<int>();
        queue.Enqueue(startCell);

        while (queue.Count > 0)
        {
            int current = queue.Dequeue();

            foreach (int neighbor in GetNeighbors(current))
            {
                bool changed = false;

                for (int i = grid[neighbor].Count - 1; i >= 0; i--)
                {
                    TileDefinition candidate = grid[neighbor][i];

                    bool compatible = false;

                    foreach (var source in grid[current])
                    {
                        if (TileRules.AreCompatible(source, candidate))
                        {
                            compatible = true;
                            break;
                        }
                    }

                    if (!compatible)
                    {
                        grid[neighbor].RemoveAt(i);
                        changed = true;
                    }
                }

                if (grid[neighbor].Count == 0)
                    return false;

                if (changed)
                    queue.Enqueue(neighbor);
            }
        }

        return true;
    }

    List<int> GetNeighbors(int index)
    {
        List<int> neighbors = new List<int>();

        int x = index % width;
        int z = index / width;

        if (x > 0)
            neighbors.Add(index - 1);

        if (x < width - 1)
            neighbors.Add(index + 1);

        if (z > 0)
            neighbors.Add(index - width);

        if (z < height - 1)
            neighbors.Add(index + width);

        return neighbors;
    }

    void SpawnBuildings()
    {

        if (terrain == null)
        {
            Debug.LogError("La référence au terrain DiamondSquare n'est pas assignée.", this);
            return;
        }

        MeshCollider terrainCollider = terrain.GetComponent<MeshCollider>();
        if (terrainCollider == null)
        {
            Debug.LogError("Le terrain n'a pas de MeshCollider.", terrain);
            return;
        }

        MeshFilter terrainFilter = terrain.GetComponent<MeshFilter>();
        Mesh terrainMesh = terrainFilter.sharedMesh;

        if (terrainMesh == null)
        {
            Debug.LogError("Le MeshFilter du terrain n'a pas de mesh.", terrain);
            return;
        }

        terrainCollider.sharedMesh = null;
        terrainCollider.sharedMesh = terrainMesh;
        Physics.SyncTransforms();

        float cellWidth = terrain.MapSize / width;
        float cellDepth = terrain.MapSize / height;

        int spawned = 0;
        int missedRaycast = 0;
        int tooSteep = 0;

        Physics.SyncTransforms();

        for (int i = 0; i < grid.Length; i++)
        {
            TileDefinition tile = grid[i][0];

            if (tile == null || tile.prefab == null)
                continue;

            int x = i % width;
            int z = i / width;

            // Le terrain est centré sur son origine : on centre aussi la grille.
            float localX = -terrain.MapSize * 0.5f + (x + 0.5f) * cellWidth;
            float localZ = -terrain.MapSize * 0.5f + (z + 0.5f) * cellDepth;

            Vector3 terrainLocalPosition = new Vector3(localX, 0f, localZ);
            Vector3 worldPosition = terrain.transform.TransformPoint(terrainLocalPosition);

            float rayLength = terrainCollider.bounds.size.magnitude + 10f;
            Vector3 up = terrain.transform.up;
            Ray ray = new Ray(worldPosition + up * rayLength, -up);

            if (!terrainCollider.Raycast(ray, out RaycastHit hit, rayLength * 2f))
            {
                missedRaycast++;
                continue;
            }

            // Évite de placer un chalet sur une pente trop raide.
            float slope = Vector3.Angle(hit.normal, terrain.transform.up);
            if (slope > maxBuildSlope)
            {
                tooSteep++;
                continue;
            }

            Instantiate(
                tile.prefab,
                hit.point,
                terrain.transform.rotation,
                transform);

            spawned++;
        }
    }

    void ClearGrid()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Destroy(transform.GetChild(i).gameObject);
        }
    }
}
