using System.Collections.Generic;
using System.Text;
using UnityEngine;

// L-system paramétrique minimal qui nstancie un prefab uniquement dans 2 biomes

public class LSystemGenerator : MonoBehaviour
{
    [System.Serializable]
    public class Species
    {
        public string name = "Sapin";
        public string axiom = "F";
        public string[] rules = { "F=F[+F]F[-F]F" };
        public float angle = 25f;
        public float length = 0.5f;
        [Range(1, 4)] public int iterations = 2;
        public GameObject segmentPrefab;  // optionnel : cube si null
    }

    public DiamondSquare terrain;
    public Species[] species;
    [Min(0)] public int countPerSpecies = 15;

    private System.Random rng;

    private void Start()
    {
        if (terrain == null) terrain = FindAnyObjectByType<DiamondSquare>();
        if (terrain == null) return;

        terrain.TerrainGenerated += OnTerrainGenerated;
        terrain.BiomesGenerated += OnBiomesGenerated;
        if (terrain.BiomeGrid != null) GenerateAll();
    }

    private void OnDestroy()
    {
        if (terrain != null)
        {
            terrain.TerrainGenerated -= OnTerrainGenerated;
            terrain.BiomesGenerated -= OnBiomesGenerated;
        }
    }

    private void OnTerrainGenerated(DiamondSquare _) => GenerateAll();
    private void OnBiomesGenerated() => GenerateAll();

    [ContextMenu("Générer la végétation")]
    public void GenerateAll()
    {
        Clear();
        if (terrain == null || terrain.Heights == null || terrain.BiomeGrid == null) return;
        if (species == null || species.Length == 0) return;

        rng = new System.Random(terrain.Seed * 131 + 17);
        foreach (var sp in species)
            for (int i = 0; i < countPerSpecies; i++)
                Spawn(sp);
    }

    private void Spawn(Species sp)
    {
        if (!TryFindSpot(out Vector3 pos)) return;

        string word = Derive(sp);
        Vector3 cursor = pos;
        Quaternion rot = Quaternion.identity;
        var stack = new Stack<(Vector3, Quaternion)>();

        foreach (char c in word)
            Interpret(c, sp, ref cursor, ref rot, stack);
    }

    private bool TryFindSpot(out Vector3 pos)
    {
        pos = Vector3.zero;
        int n = terrain.Heights.GetLength(0);

        for (int i = 0; i < 30; i++)
        {
            int x = rng.Next(n), y = rng.Next(n);
            var b = terrain.BiomeGrid[x, y];
            if (b == BiomeType.Foret || b == BiomeType.Neige)
            {
                pos = terrain.CellToWorld(x, y);
                return true;
            }
        }
        return false;
    }

    private string Derive(Species sp)
    {
        string word = sp.axiom;
        for (int i = 0; i < sp.iterations; i++)
        {
            var sb = new StringBuilder();
            foreach (char c in word) sb.Append(ApplyRules(c, sp));
            word = sb.ToString();
            if (word.Length > 5000) break; // garde-fou
        }
        return word;
    }

    private string ApplyRules(char c, Species sp)
    {
        foreach (string r in sp.rules)
            if (r.Length >= 3 && r[0] == c && r[1] == '=') return r.Substring(2);
        return c.ToString();
    }

    private void Interpret(char c, Species sp, ref Vector3 pos, ref Quaternion rot,
                           Stack<(Vector3, Quaternion)> stack)
    {
        switch (c)
        {
            case 'F':
                Vector3 dir = rot * Vector3.up;
                Vector3 end = pos + dir * sp.length;
                SpawnSegment(pos, end, sp);
                pos = end;
                break;
            case '+': rot *= Quaternion.Euler(0, 0, sp.angle); break;
            case '-': rot *= Quaternion.Euler(0, 0, -sp.angle); break;
            case '[': stack.Push((pos, rot)); break;
            case ']': (pos, rot) = stack.Pop(); break;
        }
    }

    private void SpawnSegment(Vector3 a, Vector3 b, Species sp)
    {
        Vector3 dir = b - a;
        float dist = dir.magnitude;
        if (dist < 0.001f) return;

        GameObject seg;
        if (sp.segmentPrefab != null)
            seg = Instantiate(sp.segmentPrefab, transform);
        else
        {
            seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
            seg.transform.SetParent(transform, false);
            Destroy(seg.GetComponent<Collider>()); // évite du coût physique
        }

        seg.transform.position = (a + b) * 0.5f;
        seg.transform.rotation = Quaternion.FromToRotation(Vector3.up, dir.normalized);
        seg.transform.localScale = new Vector3(0.1f, dist, 0.1f);
    }

    [ContextMenu("Effacer la végétation")]
    public void Clear()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            var go = transform.GetChild(i).gameObject;
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }
    }
}