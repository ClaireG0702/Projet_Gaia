using UnityEngine;

public static class TileRules
{
    // Symétrique : A→B doit être listé par A ET B→A listé par B.
    // Évite d'avoir à synchroniser les deux sens dans les assets.
    public static bool AreCompatible(TileDefinition a, TileDefinition b)
        => Contains(a.allowedNeighbors, b) && Contains(b.allowedNeighbors, a);

    public static bool AreCompatible(BiomeDefinition a, BiomeDefinition b)
        => Contains(a.allowedNeighbors, b.type) && Contains(b.allowedNeighbors, a.type);

    // Marche pour TileDefinition (List<TileDefinition>) et BiomeType (BiomeType[])
    private static bool Contains<T>(System.Collections.Generic.IList<T> list, T item)
        => list != null && list.Contains(item);
}