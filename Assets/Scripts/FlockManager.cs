using System.Collections.Generic;
using UnityEngine;

// Gère une population de BoidAgents
public class FlockManager : MonoBehaviour
{
    [Header("Références")]
    public DiamondSquare terrain;
    public SnowAutomaton snow;
    public VegetationAutomaton vegetation;

    [Header("Population")]
    public int populationSize = 20;
    public GameObject agentPrefab;
    public float generationDuration = 20f;

    public List<BoidAgent> Agents { get; private set; } = new List<BoidAgent>();

    private float genTimer;
    private int generation;

    private void Start()
    {
        if (terrain == null) terrain = FindAnyObjectByType<DiamondSquare>();
        if (snow == null) snow = FindAnyObjectByType<SnowAutomaton>();
        if (vegetation == null) vegetation = FindAnyObjectByType<VegetationAutomaton>();

        SpawnAgents();
        for (int i = 0; i < Agents.Count; i++)
            Agents[i].ResetAgent(RandomWalkablePosition());
    }

    private void SpawnAgents()
    {
        for (int i = 0; i < populationSize; i++)
        {
            GameObject go;
            if (agentPrefab != null)
                go = Instantiate(agentPrefab, transform);
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                go.transform.SetParent(transform, false);
                Destroy(go.GetComponent<Collider>());
            }

            var agent = go.GetComponent<BoidAgent>() ?? go.AddComponent<BoidAgent>();
            agent.terrain = terrain;
            agent.snow = snow;
            agent.vegetation = vegetation;
            agent.manager = this;

            // Poids aléatoires (le GA les remplacera)
            var p = go.GetComponent<PerceptronController>();
            if (p == null) p = go.AddComponent<PerceptronController>();
            var randWeights = new float[PerceptronController.WeightCount];
            for (int w = 0; w < randWeights.Length; w++)
                randWeights[w] = Random.Range(-1f, 1f);
            p.SetWeights(randWeights);
            agent.perceptron = p;

            Agents.Add(agent);
        }
    }

    private void Update()
    {
        genTimer += Time.deltaTime;
        if (genTimer >= generationDuration)
        {
            genTimer = 0f;
            EndGeneration();
        }
    }

    private void EndGeneration()
    {
        generation++;
        for (int i = 0; i < Agents.Count; i++)
            Agents[i].ResetAgent(RandomWalkablePosition());
    }

    private Vector3 RandomWalkablePosition()
    {
        if (terrain == null || terrain.Heights == null) return transform.position;
        int n = terrain.Heights.GetLength(0);
        for (int i = 0; i < 30; i++)
        {
            int x = Random.Range(0, n), y = Random.Range(0, n);
            if (terrain.BiomeGrid != null && terrain.BiomeGrid[x, y] == BiomeType.Foret)
                return terrain.CellToWorld(x, y);
        }
        return terrain.CellToWorld(n / 2, n / 2);
    }
}