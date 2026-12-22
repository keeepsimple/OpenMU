// <copyright file="CustomAppearancePacketTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Network.Packets.Tests;

using MUnique.OpenMU.Network.Packets.ServerToClient;

/// <summary>
/// Tests the layout of the <see cref="CustomAppearance"/> packet (0xBF/0x62).
/// </summary>
[TestFixture]
public class CustomAppearancePacketTests
{
    /// <summary>
    /// The packet has 11 bytes, the expected header and little-endian fields at the expected offsets.
    /// </summary>
    [Test]
    public void LengthHeaderAndOffsets()
    {
        var data = new byte[CustomAppearance.Length];
        _ = new CustomAppearance(data) { PlayerId = 0x1234, WingNumber = 247, WingLevel = 13, PetNumber = 200 };

        Assert.That(CustomAppearance.Length, Is.EqualTo(11));
        Assert.That(data, Is.EqualTo(new byte[] { 0xC1, 0x0B, 0xBF, 0x62, 0x34, 0x12, 0xF7, 0x00, 0x0D, 0xC8, 0x00 }));
    }
}
