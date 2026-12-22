# C1 BF 62 - CustomAppearance (by server)

## Is sent when

A player with a custom wing or pet comes into the scope of the receiving player, or a player in scope equips or unequips a custom wing or pet.

## Causes the following actions on the client side

The custom client overrides the wing and pet model of that player, or removes the override if the numbers are 0xFFFF.

## Structure

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 1 |   Byte   | 0xC1  | [Packet type](PacketTypes.md) |
| 1 | 1 |    Byte   |   11   | Packet header - length of the packet |
| 2 | 1 |    Byte   | 0xBF  | Packet header - packet type identifier |
| 3 | 1 |    Byte   | 0x62  | Packet header - sub packet type identifier |
| 4 | 2 | ShortLittleEndian |  | PlayerId; The id of the player, as the receiving player knows it. |
| 6 | 2 | ShortLittleEndian |  | WingNumber; The number of the custom wing in item group 12, or 0xFFFF if no custom wing is equipped. |
| 8 | 1 | Byte |  | WingLevel; The level of the wing. |
| 9 | 2 | ShortLittleEndian |  | PetNumber; The number of the custom pet in item group 13, or 0xFFFF if no custom pet is equipped. |