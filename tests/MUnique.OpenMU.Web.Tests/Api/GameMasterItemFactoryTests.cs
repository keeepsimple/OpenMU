// <copyright file="GameMasterItemFactoryTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.Api;

using MUnique.OpenMU.GameLogic.Administration;
using MUnique.OpenMU.Interfaces;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>Verifies socket count handling of the shared GM item factory.</summary>
[TestFixture]
public sealed class GameMasterItemFactoryTests
{
    /// <summary>The socket count defaults to the definition maximum and accepts explicit smaller values.</summary>
    [Test]
    public void SocketCountDefaultsToMaximumAndAllowsValidExplicitValue()
    {
        var definition = new BasicModel.ItemDefinition { MaximumSockets = 3, MaximumItemLevel = 15 };

        Assert.That(GameMasterItemFactory.CreateItem(definition, new ItemSpecification(0, 1)).SocketCount, Is.EqualTo(3));
        Assert.That(GameMasterItemFactory.CreateItem(definition, new ItemSpecification(0, 1, SocketCount: 2)).SocketCount, Is.EqualTo(2));
        Assert.That(GameMasterItemFactory.CreateItem(definition, new ItemSpecification(0, 1, SocketCount: 0)).SocketCount, Is.Zero);
    }

    /// <summary>A socket count above the definition maximum is invalid.</summary>
    [Test]
    public void SocketCountAboveMaximumIsInvalid()
    {
        var definition = new BasicModel.ItemDefinition { MaximumSockets = 3, MaximumItemLevel = 15 };

        Assert.That(GameMasterItemFactory.IsValid(definition, new ItemSpecification(0, 1, SocketCount: 3)), Is.True);
        Assert.That(GameMasterItemFactory.IsValid(definition, new ItemSpecification(0, 1, SocketCount: 4)), Is.False);
    }

    /// <summary>Non-socket items accept null or zero sockets and reject positive or negative-maximum socket counts.</summary>
    [Test]
    public void NonSocketDefinitionRejectsPositiveSocketsAndNegativeMaximum()
    {
        var zeroSockets = new BasicModel.ItemDefinition { MaximumSockets = 0, MaximumItemLevel = 15 };
        Assert.That(GameMasterItemFactory.IsValid(zeroSockets, new ItemSpecification(0, 1, SocketCount: null)), Is.True);
        Assert.That(GameMasterItemFactory.IsValid(zeroSockets, new ItemSpecification(0, 1, SocketCount: 0)), Is.True);
        Assert.That(GameMasterItemFactory.IsValid(zeroSockets, new ItemSpecification(0, 1, SocketCount: 1)), Is.False);
        Assert.That(GameMasterItemFactory.CreateItem(zeroSockets, new ItemSpecification(0, 1)).SocketCount, Is.Zero);

        var negativeMax = new BasicModel.ItemDefinition { MaximumSockets = -1, MaximumItemLevel = 15 };
        Assert.That(GameMasterItemFactory.IsValid(negativeMax, new ItemSpecification(0, 1, SocketCount: 0)), Is.False);
    }
}
