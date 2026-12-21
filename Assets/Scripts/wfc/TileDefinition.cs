using UnityEngine;
using System.Collections.Generic;

[CreateAssetMenu(fileName = "NewTile", menuName = "WFC/Tile")]
public class TileDefinition : ScriptableObject
{
    public string tileName;

    public TileType type;
    public GameObject prefab;

    [Min(0.01f)]
    public float weight = 1f;

    public List<TileDefinition> allowedNeighbors;
}
