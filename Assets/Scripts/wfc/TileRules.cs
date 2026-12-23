using UnityEngine;

public static class TileRules
{
    // Symétrique : A→B doit être listé par A ET B→A listé par B.
    // Évite d'avoir à synchroniser les deux sens dans les assets.
    public static bool AreCompatible(TileDefinition a, TileDefinition b)
    {
        return System.Array.IndexOf(a.allowedNeighbors, b.type) >= 0
            && System.Array.IndexOf(b.allowedNeighbors, a.type) >= 0;
    }
}