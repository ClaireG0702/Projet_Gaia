using UnityEngine;

public static class TileRules
{
    public static bool AreCompatible(TileType a, TileType b)
    {
        // Blue with every type.
        if (a == TileType.SmallChalet || b == TileType.SmallChalet)
            return true;

        // Red and Green, in both way.
        if ((a == TileType.LargeChalet && b == TileType.SmallHouse) ||
            (a == TileType.SmallHouse && b == TileType.LargeChalet))
            return true;

        // Green with Green.
        return a == TileType.SmallHouse && b == TileType.SmallHouse;
    }
}