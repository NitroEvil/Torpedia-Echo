using Torpedia;

namespace TorpediaEcho;

/// <summary>
/// What the level's cells hold.
/// </summary>
internal static class SeaCells
{
    /// <summary>
    /// Whether a cell is rock or outside the world.
    /// </summary>
    internal static bool IsBlocked(int x, int y)
    {
        VoxelData voxel = TerrainManager.Instance.GetVoxelDataFromWorld(x, y);
        return voxel.IsOutOfBounds || TerrainField.IsSolid(voxel.Type);
    }

    /// <summary>
    /// Whether a cell is open space under the seabed: a cave, or one of the tunnels that join caves, which the game
    /// marks as background.
    /// </summary>
    internal static bool IsCave(int x, int y) => TerrainManager.Instance.GetVoxelDataFromWorld(x, y).Type is VoxelType.Cave or VoxelType.Background;
}
