using System.Collections.Generic;
using UnityEngine;

// WFC de biomes sur la grille du terrain (même résolution que la heightmap) avec les priors (altitude/humidité en percentiles) qui filtrent les domaines initiaux puis le WFC utilise les allowedNeighbors de chaque BiomeDefinition.

public class WFCBiomeGenerator : MonoBehaviour
{
    public DiamondSquare terrain;
    public BiomeDefinition[] biomes;
    [Min(1)] public int maxAttempts = 5;

    private Dictionary<BiomeType, BiomeDefinition> defs;
    private System.Random rng;
    private BiomeType[,] grid;
    private int gridSize;
    private float[,] altP, humP;

    private void Start()
    {
        if (terrain == null) terrain = FindAnyObjectByType<DiamondSquare>();
        if (terrain == null) return;

        defs = new Dictionary<BiomeType, BiomeDefinition>();
        foreach (var b in biomes) defs[b.type] = b;

        terrain.TerrainGenerated += OnTerrainGenerated;
        if (terrain.Heights != null) Generate();
    }

    private void OnTerrainGenerated(DiamondSquare _) => Generate();

    private void OnDestroy()
    {
        if (terrain != null) terrain.TerrainGenerated -= OnTerrainGenerated;
    }

    [ContextMenu("Regénérer les biomes")]
    public void Generate()
    {
        gridSize = terrain.Heights.GetLength(0);
        rng = new System.Random(terrain.Seed * 31 + 7);
        altP = Percentiles(terrain.Heights);
        humP = Percentiles(terrain.Humidity);

        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            var result = TryGenerate();
            if (result != null) { grid = result; terrain.SetBiomeGrid(result); LogCounts(); return; }
        }
        Debug.LogWarning("WFCBiomeGenerator: échec après maxAttempts.", this);
    }

    public bool TryGetBiome(Vector3 worldPosition, out BiomeType biome)
    {
        biome = default;
        if (grid == null) return false;
        Vector3 local = terrain.transform.InverseTransformPoint(worldPosition);
        float u = local.x / terrain.MapSize + 0.5f;
        float v = local.z / terrain.MapSize + 0.5f;
        if (u < 0 || u > 1 || v < 0 || v > 1) return false;
        int bx = Mathf.Clamp(Mathf.RoundToInt(u * (gridSize - 1)), 0, gridSize - 1);
        int by = Mathf.Clamp(Mathf.RoundToInt(v * (gridSize - 1)), 0, gridSize - 1);
        biome = grid[bx, by];
        return true;
    }

    // WFC

    private BiomeType[,] TryGenerate()
    {
        var domains = InitDomains();
        while (true)
        {
            var (x, y) = LowestEntropy(domains);
            if (x < 0) return Extract(domains);
            if (!Collapse(domains, x, y)) return null;
        }
    }

    private List<BiomeType>[,] InitDomains()
    {
        var all = new List<BiomeType>();
        foreach (var b in biomes) all.Add(b.type);

        var domains = new List<BiomeType>[gridSize, gridSize];
        for (int x = 0; x < gridSize; x++)
            for (int y = 0; y < gridSize; y++)
                domains[x, y] = new List<BiomeType>(all);
        return domains;
    }

    private (int x, int y) LowestEntropy(List<BiomeType>[,] domains)
    {
        int bx = -1, by = -1, best = int.MaxValue;
        for (int x = 0; x < gridSize; x++)
            for (int y = 0; y < gridSize; y++)
            {
                int n = domains[x, y].Count;
                if (n == 0) return (-1, -1); // cellule vide → échec, Extract renverra null
                if (n > 1 && n < best) { best = n; bx = x; by = y; }
            }
        return (bx, by);
    }

    private bool Collapse(List<BiomeType>[,] domains, int x, int y)
    {
        domains[x, y] = new List<BiomeType> { WeightedPick(domains[x, y], x, y) };
        return Propagate(domains, x, y);
    }

    private BiomeType WeightedPick(List<BiomeType> options, int x, int y)
    {
        float total = 0f;
        foreach (var t in options) total += EffectiveWeight(t, x, y);
        float r = (float)rng.NextDouble() * total;
        foreach (var t in options)
        {
            r -= EffectiveWeight(t, x, y);
            if (r <= 0f) return t;
        }
        return options[0];
    }
    
    private float EffectiveWeight(BiomeType t, int x, int y)
        => defs[t].weight * defs[t].PriorityAt(altP[x, y], humP[x, y]);

    private static readonly (int, int)[] Neighbors = { (1,0), (-1,0), (0,1), (0,-1) };

    private bool Propagate(List<BiomeType>[,] domains, int sx, int sy)
    {
        var queue = new Queue<(int, int)>();
        queue.Enqueue((sx, sy));
        while (queue.Count > 0)
        {
            var (x, y) = queue.Dequeue();
            foreach (var (dx, dy) in Neighbors)
            {
                int nx = x + dx, ny = y + dy;
                if (nx < 0 || ny < 0 || nx >= gridSize || ny >= gridSize) continue;
                if (Prune(domains[nx, ny], domains[x, y]))
                {
                    if (domains[nx, ny].Count == 0) return false;
                    queue.Enqueue((nx, ny));
                }
            }
        }
        return true;
    }

    // Retire de target les types incompatibles avec tous les types de source
    // Retourne true si la liste a changé (donc il faut propager)
    private bool Prune(List<BiomeType> target, List<BiomeType> source)
    {
        int before = target.Count;
        for (int i = target.Count - 1; i >= 0; i--)
        {
            bool ok = false;
            foreach (var s in source)
                if (TileRules.AreCompatible(defs[s], defs[target[i]])) { ok = true; break; }
            if (!ok) target.RemoveAt(i);
        }
        return target.Count != before;
    }

    private BiomeType[,] Extract(List<BiomeType>[,] domains)
    {
        var result = new BiomeType[gridSize, gridSize];
        for (int x = 0; x < gridSize; x++)
            for (int y = 0; y < gridSize; y++)
            {
                if (domains[x, y].Count == 0) return null;
                result[x, y] = domains[x, y][0];
            }
        return result;
    }

    //percentiles

    // Remplace chaque valeur par son percentile [0..1] dans la grille
    private static float[,] Percentiles(float[,] source)
    {
        int n = source.GetLength(0);
        var flat = new float[n * n];
        for (int x = 0; x < n; x++)
            for (int y = 0; y < n; y++)
                flat[x * n + y] = source[x, y];
        System.Array.Sort(flat);

        var result = new float[n, n];
        for (int x = 0; x < n; x++)
            for (int y = 0; y < n; y++)
                result[x, y] = Rank(flat, source[x, y]) / (float)(flat.Length - 1);
        return result;
    }

    private static int Rank(float[] sorted, float value)
    {
        int lo = 0, hi = sorted.Length - 1;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (sorted[mid] < value) lo = mid + 1; else hi = mid;
        }
        return lo;
    }

    private void LogCounts()
    {
        var counts = new Dictionary<BiomeType, int>();
        foreach (var b in biomes) counts[b.type] = 0;
        for (int x = 0; x < gridSize; x++)
            for (int y = 0; y < gridSize; y++)
                counts[grid[x, y]]++;
        int total = gridSize * gridSize;
        string msg = $"Biomes ({gridSize}×{gridSize}) : ";
        foreach (var kv in counts) msg += $"{kv.Key}={kv.Value * 100f / total:F0}% ";
        Debug.Log(msg, this);
    }
    
    [Header("Debug")]
    [Range(1, 8)] public int debugCubeStride = 3;
}