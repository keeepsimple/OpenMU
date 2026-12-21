// <copyright file="IWorldBossRaidViewPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Views.World;

/// <summary>
/// Interface of a view which shows the world boss raid HUD and its result summary.
/// </summary>
public interface IWorldBossRaidViewPlugIn : IViewPlugIn
{
    /// <summary>
    /// Updates the world boss raid HUD with the given state.
    /// </summary>
    /// <param name="state">The current state of the raid.</param>
    ValueTask UpdateRaidStateAsync(WorldBossRaidStateUpdate state);

    /// <summary>
    /// Shows the result summary of a finished world boss raid.
    /// </summary>
    /// <param name="result">The result of the raid.</param>
    ValueTask ShowRaidResultAsync(WorldBossRaidResultInfo result);
}
