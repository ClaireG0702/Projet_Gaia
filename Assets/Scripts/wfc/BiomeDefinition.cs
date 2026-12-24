using UnityEngine;

// Un biome = poids + voisins autorisés + bornes de percentile (0-1) et les percentiles évitent les seuils absolus
[CreateAssetMenu(fileName = "BiomeDefinition", menuName = "Gaia/Biome Definition")]
public class BiomeDefinition : ScriptableObject
{
    public BiomeType type;
    public float weight = 1f;
    public BiomeType[] allowedNeighbors;

    [Header("Prior (percentiles 0-1)")]
    [Range(0f, 1f)] public float altitudeMin = 0f;
    [Range(0f, 1f)] public float altitudeMax = 1f;
    [Range(0f, 1f)] public float humidityMin = 0f;
    [Range(0f, 1f)] public float humidityMax = 1f;

    public float PriorityAt(float alt, float hum)
    {
        float a = (alt >= altitudeMin && alt <= altitudeMax) ? 1f : 0.01f;
        float h = (hum >= humidityMin && hum <= humidityMax) ? 1f : 0.01f;
        return a * h;
    }
}