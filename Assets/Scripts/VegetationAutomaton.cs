using UnityEngine;
// Automate cellulaire de biomasse (végétation) grille 65×65 alignée sur DiamondSquare 
// Croissance logistique : growth·F·(1−b/M) − decay·b et F = humidité × biome × inhibition neige
public class VegetationAutomaton : MonoBehaviour
{
    public DiamondSquare terrain;
    public SnowAutomaton snow;

    [Header("Grille")]
    [Min(0.01f)] public float tickInterval = 0.2f;
    [Min(0.01f)] public float simulationSpeed = 1f;

    [Header("Croissance")]
    public float growthRate = 0.15f;
    public float decayRate = 0.02f;
    public float maxBiomass = 1f;

    [Header("Neige")]
    public float snowInhibitionThreshold = 0.5f;

    [Header("Prewarm")]
    [Range(0f, 120f)] public float prewarmSeconds = 30f;

    private int gridSize;
    private float[,] biomass;
    private float tickTimer;
    private bool ready;
    private int tickCount;
    private const int OverlayUpdateInterval = 5;

    private void Start()
    {
        if (terrain == null) terrain = FindAnyObjectByType<DiamondSquare>();
        if (terrain == null) return;
        terrain.TerrainGenerated += OnTerrainGenerated;
        terrain.BiomesGenerated += OnBiomesGenerated; 
        if (terrain.Heights != null) BuildGrid();
    }

    private void OnDestroy()
    {
        if (terrain != null)
        {
            terrain.TerrainGenerated -= OnTerrainGenerated;
            terrain.BiomesGenerated -= OnBiomesGenerated;
        }
    }

    private void OnTerrainGenerated(DiamondSquare _) => BuildGrid();
    private void OnBiomesGenerated() => BuildGrid();


    private void Update()
    {
        if (!ready) return;
        tickTimer += Time.deltaTime * simulationSpeed;
        tickTimer = Mathf.Min(tickTimer, tickInterval * 10f);
        while (tickTimer >= tickInterval)
        {
            tickTimer -= tickInterval;
            Step(tickInterval);
        }
    }

    private void BuildGrid()
    {
        ready = false;

        if (terrain == null || terrain.Heights == null || terrain.Humidity == null)
            return;

        gridSize = terrain.Heights.GetLength(0);
        biomass = new float[gridSize, gridSize];

        int prewarmTicks = Mathf.RoundToInt(prewarmSeconds / tickInterval);
        for (int i = 0; i < prewarmTicks; i++) Step(tickInterval);

        ready = true;
        terrain.SetBiomassOverlay(biomass);
        Debug.Log($"BiomeGrid null? {terrain.BiomeGrid == null} | " +
          $"Biome[30,30]={terrain.BiomeGrid?[30,30]} Biomass[30,30]={biomass[30,30]:F2} | " +
          $"Biome[10,10]={terrain.BiomeGrid?[10,10]} Biomass[10,10]={biomass[10,10]:F2}");
    }

    private void Step(float dt)
    {
        for (int x = 0; x < gridSize; x++)
            for (int y = 0; y < gridSize; y++)
                biomass[x, y] = ComputeNext(x, y, dt);

        tickCount++;
        if (tickCount % OverlayUpdateInterval == 0)
            terrain.SetBiomassOverlay(biomass);
    }

    private float ComputeNext(int x, int y, float dt)
    {
        if (terrain.Humidity == null) return biomass[x, y];
        float F = terrain.Humidity[x, y] * BiomeFactor(x, y) * SnowFactor(x, y);
        float b = biomass[x, y];
        float logistic = growthRate * F * (1f - b / maxBiomass);
        float decay = decayRate * b;
        return Mathf.Clamp(b + (logistic - decay) * dt, 0f, maxBiomass);
    }

    private float BiomeFactor(int x, int y)
    {
        if (terrain.BiomeGrid == null) return 0.5f;
        return terrain.BiomeGrid[x, y] switch
        {
            BiomeType.Foret => 1f,
            BiomeType.Neige => 0.2f,
            BiomeType.Roche => 0.1f,
            BiomeType.Eau => 0f,
            _ => 0.5f
        };
    }

    private float SnowFactor(int x, int y)
    {
        if (snow == null) return 1f;
        float depth = snow.GetSnowDepth(terrain.CellToWorld(x, y));
        return 1f - Mathf.Clamp01(depth / snowInhibitionThreshold);
    }

    // Pour la faune
    public bool TryGetBiomass(Vector3 worldPosition, out float value)
    {
        value = 0f;
        if (!ready || !TryWorldToCell(worldPosition, out int x, out int y)) return false;
        value = biomass[x, y];
        return true;
    }

    // Pour la faune
    public void ConsumeBiomass(Vector3 worldPosition, float amount)
    {
        if (!ready || !TryWorldToCell(worldPosition, out int x, out int y)) return;
        biomass[x, y] = Mathf.Max(0f, biomass[x, y] - amount);
    }

    private bool TryWorldToCell(Vector3 worldPosition, out int x, out int y)
    {
        x = y = 0;
        Vector3 local = terrain.transform.InverseTransformPoint(worldPosition);
        float u = local.x / terrain.MapSize + 0.5f;
        float v = local.z / terrain.MapSize + 0.5f;
        if (u < 0f || u > 1f || v < 0f || v > 1f) return false;
        x = Mathf.Clamp(Mathf.RoundToInt(u * (gridSize - 1)), 0, gridSize - 1);
        y = Mathf.Clamp(Mathf.RoundToInt(v * (gridSize - 1)), 0, gridSize - 1);
        return true;
    }
}