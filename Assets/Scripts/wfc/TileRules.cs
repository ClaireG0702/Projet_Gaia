using UnityEngine;

public static class TileRules
{
    public static bool AreCompatible(TileDefinition a, TileDefinition b)
        => AreCompatible(a.allowedNeighbors, a.type, b.allowedNeighbors, b.type);

    public static bool AreCompatible(BiomeDefinition a, BiomeDefinition b)
        => AreCompatible(a.allowedNeighbors, a.type, b.allowedNeighbors, b.type);

    // Symétrique : A→B doit être listé par A ET B→A listé par B.
    // Évite d'avoir à synchroniser les deux sens dans les assets.
    private static bool AreCompatible<T>(T[] neighborsA, T typeA, T[] neighborsB, T typeB)
        => System.Array.IndexOf(neighborsA, typeB) >= 0
        && System.Array.IndexOf(neighborsB, typeA) >= 0;
}