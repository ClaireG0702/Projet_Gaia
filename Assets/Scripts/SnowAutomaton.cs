using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Neige en deux couches :
///
/// 1. FLOCONS (visuel) : particules qui tombent autour de la caméra, avec LOD
///    (taille et fréquence de mise à jour selon la distance). Ils se posent sur
///    le relief et, en touchant le sol, ajoutent de la neige dans l'automate.
///
/// 2. AUTOMATE CELLULAIRE (neige au sol) : une grille posée sur le terrain où
///    chaque cellule a un état = épaisseur de neige. À chaque tick, toutes les
///    cellules sont mises à jour en même temps selon des règles locales :
///      - accumulation : chaque cellule reçoit de la neige (plus en altitude) ;
///      - fonte        : sous la limite pluie-neige, la neige fond ;
///      - tassement    : chaque cellule perd une fraction de sa neige → équilibre ;
///      - glissement   : si la surface (sol + neige) est plus pentue que l'angle
///                       de repos vers un voisin, une partie de la neige glisse
///                       vers ce voisin → avalanches, neige qui s'accumule au pied
///                       des pentes et sur les plateaux, rochers raides dégagés.
/// </summary>
public class SnowAutomaton : MonoBehaviour
{
    [Header("Terrain")]
    [Tooltip("Laisser vide pour trouver automatiquement le DiamondSquare de la scène")]
    public DiamondSquare terrain;

    [Header("Flocons : zone autour de la caméra")]
    public float areaWidth = 100f;
    public float areaDepth = 100f;
    [Tooltip("Hauteur d'apparition des flocons au-dessus de la caméra")]
    public float spawnHeightAboveCamera = 30f;

    [Header("Flocons")]
    public GameObject snowPrefab;
    public int maxFlakes = 1500;
    public float flakeSize = 0.08f;
    public float fallSpeed = 3f;
    [Tooltip("Amplitude du balancement des flocons pendant la chute")]
    public float swayAmplitude = 0.4f;
    [Tooltip("Épaisseur ajoutée à la cellule touchée par un flocon")]
    public float flakeDeposit = 0.003f;

    [Header("LOD : distances depuis la caméra")]
    public float nearDistance = 20f;
    public float midDistance = 50f;

    [Header("LOD : fréquence de mise à jour (1 = chaque frame)")]
    public int nearUpdateRate = 1;
    public int midUpdateRate = 2;
    public int farUpdateRate = 4;

    [Header("LOD : taille des flocons")]
    public float nearScale = 1f;
    public float midScale = 0.8f;
    public float farScale = 0.6f;

    [Header("Vent (unités / seconde)")]
    public Vector2 wind = new Vector2(0.6f, 0.2f);

    [Header("Automate cellulaire : neige au sol")]
    public bool enableSnowCover = true;
    [Tooltip("Côté max de la grille. Plus fin = plus précis mais plus coûteux")]
    [Range(33, 513)] public int maxGridResolution = 257;
    [Tooltip("Intervalle entre deux générations de l'automate (secondes)")]
    [Min(0.01f)] public float tickInterval = 0.1f;
    [Tooltip("Épaisseur ajoutée partout par seconde (en altitude)")]
    public float snowfallRate = 0.02f;
    [Tooltip("Proportion de neige reçue en bas de la carte par rapport aux sommets")]
    [Range(0f, 1f)] public float lowlandSnowfallFactor = 0.2f;
    [Tooltip("Angle de repos : au-delà, la neige glisse vers le voisin le plus bas")]
    [Range(10f, 60f)] public float reposeAngle = 35f;
    [Tooltip("Proportion de l'excès qui glisse à chaque tick")]
    [Range(0f, 1f)] public float slideRate = 0.5f;
    [Tooltip("Limite pluie-neige (altitude 0-1) : au-dessus la neige tient, en dessous elle fond")]
    [Range(0f, 1f)] public float snowLineHeight = 0.4f;
    [Tooltip("Largeur de la transition sous la limite pluie-neige")]
    [Range(0.01f, 0.5f)] public float snowLineFade = 0.15f;
    [Tooltip("Vitesse de fonte bien en dessous de la limite. Doit dépasser snowfallRate pour que le bas reste vert")]
    public float meltRate = 0.05f;
    [Tooltip("La neige qui glisse hors de la carte disparaît (sinon elle s'empile sur les bords)")]
    public bool openEdges = true;
    [Tooltip("Tassement : chaque cellule perd cette fraction de sa neige par seconde. " +
             "Crée un équilibre : épaisseur ≈ snowfallRate / settleRate (1 à 2 unités par défaut)")]
    [Range(0f, 0.1f)] public float settleRate = 0.01f;
    [Tooltip("Sécurité : épaisseur maximale absolue")]
    public float maxSnowDepth = 10f;

    [Tooltip("Secondes simulées d'un coup au démarrage, pour ne pas partir d'un sol nu")]
    [Range(0f, 300f)] public float prewarmSeconds = 60f;
    [Tooltip("Accélère l'automate (pratique pour une démo)")]
    [Range(0.1f, 20f)] public float simulationSpeed = 1f;

    [Header("Rendu de la neige au sol")]
    public Color snowColor = new Color(0.93f, 0.95f, 0.98f);
    [Tooltip("Épaisseur à partir de laquelle la neige couvre complètement le sol")]
    [Min(0.01f)] public float fullCoverageDepth = 0.6f;
    [Tooltip("Intervalle de mise à jour de la texture (secondes)")]
    public float paintInterval = 0.25f;

    // ------------------------------------------------------------------

    private class Flake
    {
        public Transform transform;
        public Vector3 baseScale;
        public int currentLOD = -1;
        public float speedFactor;
        public float swayFrequency;
        public float phase;
    }

    private readonly List<Flake> flakes = new List<Flake>();
    private Camera playerCamera;
    private int frameTick;

    // Automate
    private int gridSize;            // côté de la grille de l'automate
    private int gridStep;            // 1 cellule = gridStep points de la heightmap
    private float cellSpacing;       // distance entre deux cellules (unités locales)
    private float[,] ground;         // hauteur du sol (unités locales du terrain)
    private float[,] snowfallFactor; // multiplicateur d'accumulation par cellule
    private float[,] meltFactor;     // intensité de fonte par cellule
    private float[,] depth;          // ÉTAT de chaque cellule : épaisseur de neige
    private float[,] delta;          // variations calculées pendant le tick
    private float tickTimer;
    private float paintTimer;
    private bool gridReady;

    // Rendu
    private float[,] coverage;

    private static readonly Vector2Int[] Neighbors =
    {
        new Vector2Int(1, 0), new Vector2Int(-1, 0),
        new Vector2Int(0, 1), new Vector2Int(0, -1)
    };

    // ------------------------------------------------------------------
    // Cycle de vie
    // ------------------------------------------------------------------

    private void Start()
    {
        playerCamera = Camera.main;

        if (terrain == null)
        {
#if UNITY_2023_1_OR_NEWER
            terrain = FindAnyObjectByType<DiamondSquare>();
#else
            terrain = FindObjectOfType<DiamondSquare>();
#endif
        }

        if (terrain == null)
        {
            Debug.LogWarning("SnowAutomaton : aucun DiamondSquare trouvé, la neige tombera jusqu'à Y = 0.", this);
        }
        else
        {
            terrain.TerrainGenerated += OnTerrainGenerated;

            // Le terrain se génère dans son Awake : il est souvent déjà prêt ici.
            if (terrain.IsGenerated)
                BuildGrid();
        }

        if (snowPrefab == null)
            Debug.LogWarning("SnowAutomaton : aucun prefab de flocon assigné.", this);

        for (int i = 0; i < maxFlakes; i++)
            SpawnFlake();
    }

    private void OnDestroy()
    {
        if (terrain != null)
            terrain.TerrainGenerated -= OnTerrainGenerated;

    }

    private void Update()
    {
        if (playerCamera == null)
            playerCamera = Camera.main;

        UpdateFlakes();

        if (!gridReady || !enableSnowCover)
            return;

        tickTimer += Time.deltaTime * simulationSpeed;

        // Évite de rattraper des centaines de ticks après une grosse saccade
        tickTimer = Mathf.Min(tickTimer, tickInterval * 10f);

        while (tickTimer >= tickInterval)
        {
            tickTimer -= tickInterval;
            StepAutomaton(tickInterval);
        }

        paintTimer += Time.deltaTime;
        if (paintTimer >= paintInterval)
        {
            paintTimer = 0f;
            PaintSnow();
        }
    }

    private void OnTerrainGenerated(DiamondSquare generated)
    {
        // Nouveau relief : on repart d'un sol sans neige.
        BuildGrid();
    }

    // ------------------------------------------------------------------
    // Automate cellulaire
    // ------------------------------------------------------------------

    private void BuildGrid()
    {   //bloque l'update pendant l'allocation
        gridReady = false;  
        int heightmapSize = terrain.GridSize;
        if (heightmapSize < 2)
            return;

        // La heightmap fait 2^n + 1 points : on prend 1 point sur gridStep
        // (puissance de 2) pour rester sous maxGridResolution.
        gridStep = 1;
        while ((heightmapSize - 1) / gridStep + 1 > maxGridResolution && gridStep < heightmapSize - 1)
            gridStep *= 2;

        gridSize = (heightmapSize - 1) / gridStep + 1;
        cellSpacing = terrain.MapSize / (gridSize - 1f);

        ground = new float[gridSize, gridSize];
        snowfallFactor = new float[gridSize, gridSize];
        meltFactor = new float[gridSize, gridSize];
        depth = new float[gridSize, gridSize];
        delta = new float[gridSize, gridSize];

        float[,] heights = terrain.Heights;
        float heightScale = terrain.HeightScale;

        for (int x = 0; x < gridSize; x++)
        {
            for (int y = 0; y < gridSize; y++)
            {
                float h = heights[x * gridStep, y * gridStep];

                ground[x, y] = h * heightScale;
                snowfallFactor[x, y] = Mathf.Lerp(lowlandSnowfallFactor, 1f, h);
                // 1 bien en dessous de la limite pluie-neige, 0 au-dessus
                meltFactor[x, y] = 1f - Mathf.SmoothStep(0f, 1f,
                    Mathf.InverseLerp(snowLineHeight - snowLineFade, snowLineHeight, h));
            }
        }

        int prewarmTicks = Mathf.RoundToInt(prewarmSeconds / tickInterval);
        for (int i = 0; i < prewarmTicks; i++)
            StepAutomaton(tickInterval);

        gridReady = true;
        PaintSnow();
    }

    /// <summary>
    /// Une génération de l'automate. Mise à jour synchrone : on calcule toutes
    /// les variations dans "delta" à partir de l'état courant, puis on les
    /// applique d'un coup (aucune cellule ne voit l'état déjà modifié d'une autre).
    /// </summary>
    private void StepAutomaton(float dt)
    {
        float maxDrop = Mathf.Tan(reposeAngle * Mathf.Deg2Rad) * cellSpacing;
        Array.Clear(delta, 0, delta.Length);

        // Règle 1 : glissement vers le voisin le plus bas si la pente dépasse l'angle de repos
        for (int x = 0; x < gridSize; x++)
        {
            for (int y = 0; y < gridSize; y++)
            {
                float snow = depth[x, y];
                if (snow <= 0f)
                    continue;

                float surface = ground[x, y] + snow;
                float bestDrop = maxDrop;
                int bestX = -1, bestY = -1;

                foreach (Vector2Int offset in Neighbors)
                {
                    int nx = x + offset.x;
                    int ny = y + offset.y;
                    if (nx < 0 || ny < 0 || nx >= gridSize || ny >= gridSize)
                        continue;

                    float drop = surface - (ground[nx, ny] + depth[nx, ny]);
                    if (drop > bestDrop)
                    {
                        bestDrop = drop;
                        bestX = nx;
                        bestY = ny;
                    }
                }

                if (bestX < 0)
                    continue;

                // On déplace de quoi se rapprocher de l'équilibre, sans dépasser la neige dispo
                float amount = Mathf.Min(snow, (bestDrop - maxDrop) * 0.5f * slideRate);
                delta[x, y] -= amount;
                delta[bestX, bestY] += amount;
            }
        }

        // Règles 2, 3 et 4 : accumulation, fonte, tassement, puis application de l'état suivant
        float snowfall = snowfallRate * dt;
        float melt = meltRate * dt;
        float settle = settleRate * dt;

        for (int x = 0; x < gridSize; x++)
        {
            for (int y = 0; y < gridSize; y++)
            {
                float next = depth[x, y] + delta[x, y]
                             + snowfall * snowfallFactor[x, y]
                             - melt * meltFactor[x, y]
                             - settle * depth[x, y];

                depth[x, y] = Mathf.Clamp(next, 0f, maxSnowDepth);
            }
        }

        // Bord ouvert : la neige qui atteint le bord quitte la carte
        if (openEdges)
        {
            int last = gridSize - 1;
            for (int i = 0; i < gridSize; i++)
            {
                depth[i, 0] = 0f;
                depth[i, last] = 0f;
                depth[0, i] = 0f;
                depth[last, i] = 0f;
            }
        }
    }

    /// <summary>Ajoute de la neige dans la cellule située sous une position monde.</summary>
    public void AddSnow(Vector3 worldPosition, float amount)
    {
        if (gridReady && TryWorldToSnowCell(worldPosition, out int x, out int y))
            depth[x, y] = Mathf.Min(maxSnowDepth, depth[x, y] + amount);
    }

    /// <summary>
    /// Épaisseur de neige sous une position monde (0 si hors terrain).
    /// Servira aux créatures (ralentir dans la neige profonde) et aux chalets.
    /// </summary>
    public float GetSnowDepth(Vector3 worldPosition)
    {
        if (!gridReady || !TryWorldToSnowCell(worldPosition, out int x, out int y))
            return 0f;

        return depth[x, y];
    }

    private bool TryWorldToSnowCell(Vector3 worldPosition, out int x, out int y)
    {
        x = y = 0;

        Vector3 local = terrain.transform.InverseTransformPoint(worldPosition);
        float u = local.x / terrain.MapSize + 0.5f;
        float v = local.z / terrain.MapSize + 0.5f;

        if (u < 0f || u > 1f || v < 0f || v > 1f)
            return false;

        x = Mathf.Clamp(Mathf.RoundToInt(u * (gridSize - 1)), 0, gridSize - 1);
        y = Mathf.Clamp(Mathf.RoundToInt(v * (gridSize - 1)), 0, gridSize - 1);
        return true;
    }

    // ------------------------------------------------------------------
    // Rendu de la neige au sol
    // ------------------------------------------------------------------

    /// <summary>
    /// La neige est peinte dans la texture du terrain, avec une couverture
    /// progressive : une fine couche laisse voir l'herbe ou la roche dessous,
    /// une couche épaisse est blanche. Pas de mesh supplémentaire.
    /// </summary>
    private void PaintSnow()
    {
        if (coverage == null || coverage.GetLength(0) != gridSize)
            coverage = new float[gridSize, gridSize];

        float full = Mathf.Max(0.001f, fullCoverageDepth);

        for (int x = 0; x < gridSize; x++)
            for (int y = 0; y < gridSize; y++)
                coverage[x, y] = Mathf.SmoothStep(0f, 1f, depth[x, y] / full);

        terrain.ApplySnowCoverage(coverage, snowColor);
    }

    // ------------------------------------------------------------------
    // Flocons
    // ------------------------------------------------------------------

    private void SpawnFlake()
    {
        if (snowPrefab == null)
            return;

        Vector3 position = RandomPositionAroundCamera(randomHeight: true);
        GameObject obj = Instantiate(snowPrefab, position, Quaternion.identity, transform);

        Flake flake = new Flake
        {
            transform = obj.transform,
            baseScale = Vector3.one * flakeSize * UnityEngine.Random.Range(0.5f, 1.2f),
            speedFactor = UnityEngine.Random.Range(0.8f, 1.2f),
            swayFrequency = UnityEngine.Random.Range(0.5f, 1.5f),
            phase = UnityEngine.Random.Range(0f, Mathf.PI * 2f)
        };

        flakes.Add(flake);
    }

    private void UpdateFlakes()
    {
        frameTick++;

        Vector3 cameraPosition = GetCameraPosition();
        float time = Time.time;

        float minX = cameraPosition.x - areaWidth / 2f;
        float maxX = cameraPosition.x + areaWidth / 2f;
        float minZ = cameraPosition.z - areaDepth / 2f;
        float maxZ = cameraPosition.z + areaDepth / 2f;

        for (int i = 0; i < flakes.Count; i++)
        {
            Flake flake = flakes[i];
            if (flake.transform == null)
                continue;

            Vector3 position = flake.transform.position;

            // --- LOD selon la distance horizontale à la caméra ---
            float dx = position.x - cameraPosition.x;
            float dz = position.z - cameraPosition.z;
            float distance = Mathf.Sqrt(dx * dx + dz * dz);

            int lod;
            int updateRate;
            float scaleMultiplier;

            if (distance < nearDistance)
            {
                lod = 0; updateRate = nearUpdateRate; scaleMultiplier = nearScale;
            }
            else if (distance < midDistance)
            {
                lod = 1; updateRate = midUpdateRate; scaleMultiplier = midScale;
            }
            else
            {
                lod = 2; updateRate = farUpdateRate; scaleMultiplier = farScale;
            }

            updateRate = Mathf.Max(1, updateRate);

            if (flake.currentLOD != lod)
            {
                flake.currentLOD = lod;
                flake.transform.localScale = flake.baseScale * scaleMultiplier;
            }

            // Les flocons lointains sont mis à jour moins souvent (étalés sur les frames)
            if (frameTick % updateRate != i % updateRate)
                continue;

            // On compense : pas de temps plus grand = même vitesse apparente
            float dt = Time.deltaTime * updateRate;

            // --- Mouvement continu : chute + vent + balancement ---
            float sway = time * flake.swayFrequency + flake.phase;
            position.y -= fallSpeed * flake.speedFactor * dt;
            position.x += (wind.x + Mathf.Sin(sway) * swayAmplitude) * dt;
            position.z += (wind.y + Mathf.Cos(sway * 0.8f) * swayAmplitude) * dt;

            // --- Recyclage horizontal autour de la caméra ---
            bool wrapped = false;
            if (position.x < minX) { position.x = maxX; wrapped = true; }
            else if (position.x > maxX) { position.x = minX; wrapped = true; }
            if (position.z < minZ) { position.z = maxZ; wrapped = true; }
            else if (position.z > maxZ) { position.z = minZ; wrapped = true; }

            // --- Contact avec le relief ---
            float groundY = GetGroundHeight(position);
            if (position.y <= groundY)
            {
                // Un flocon recyclé qui réapparaît sous une montagne ne dépose rien
                if (!wrapped)
                    AddSnow(position, flakeDeposit);

                position = RandomPositionAroundCamera(randomHeight: false);
            }

            flake.transform.position = position;
        }
    }

    private Vector3 RandomPositionAroundCamera(bool randomHeight)
    {
        Vector3 center = GetCameraPosition();

        Vector3 position = new Vector3(
            center.x + UnityEngine.Random.Range(-areaWidth / 2f, areaWidth / 2f),
            0f,
            center.z + UnityEngine.Random.Range(-areaDepth / 2f, areaDepth / 2f));

        float groundY = GetGroundHeight(position);
        float top = Mathf.Max(groundY + 2f, center.y + spawnHeightAboveCamera);

        position.y = randomHeight ? UnityEngine.Random.Range(groundY, top) : top;
        return position;
    }

    private float GetGroundHeight(Vector3 position)
    {
        if (terrain != null && terrain.TryGetGroundHeight(position, out float groundY))
            return groundY;

        // Hors du terrain : on prend la base du terrain (ou 0)
        return terrain != null ? terrain.transform.position.y : 0f;
    }

    private Vector3 GetCameraPosition()
    {
        return playerCamera != null ? playerCamera.transform.position : transform.position;
    }
}
