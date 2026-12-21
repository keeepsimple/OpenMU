# C1 BF 60 - WorldBossRaidState (by server)

## Is sent when

A world boss raid is active and its state is broadcast periodically, on phase changes or when a player enters the event map.

## Causes the following actions on the client side

The custom client shows or updates the world boss HUD with the shared health bar, countdown and damage leaderboard.

## Structure

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 1 |   Byte   | 0xC1  | [Packet type](PacketTypes.md) |
| 1 | 1 |    Byte   |      | Packet header - length of the packet |
| 2 | 1 |    Byte   | 0xBF  | Packet header - packet type identifier |
| 3 | 1 |    Byte   | 0x60  | Packet header - sub packet type identifier |
| 4 | 1 | Byte |  | Phase; 0 = inactive, 1 = countdown, 2 = active. |
| 5 | 2 | ShortLittleEndian |  | BossMonsterNumber |
| 7 | 2 | ShortLittleEndian |  | MapNumber |
| 9 | 1 | Byte |  | PosX |
| 10 | 1 | Byte |  | PosY |
| 11 | 4 | IntegerLittleEndian |  | CurrentHealth |
| 15 | 4 | IntegerLittleEndian |  | MaxHealth |
| 19 | 2 | ShortLittleEndian |  | RemainingSeconds |
| 21 | 2 | ShortLittleEndian |  | ParticipantCount |
| 23 | 2 | ShortLittleEndian |  | OwnRank; 0 when the receiving player did not deal any damage yet. |
| 25 | 4 | IntegerLittleEndian |  | OwnDamage |
| 29 | 24 | String |  | BossName; The name of the boss, encoded as UTF-8 and null-padded. |
| 53 | 1 | Byte |  | TopCount |
| 54 | WorldBossRaidLeaderboardEntry.Length * TopCount | Array of WorldBossRaidLeaderboardEntry |  | Entries |

### WorldBossRaidLeaderboardEntry Structure

One entry of the World Boss Raid damage leaderboard.

Length: 15 Bytes

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 10 | String |  | Name; The name of the participant, encoded as UTF-8 and null-padded. |
| 10 | 4 | IntegerLittleEndian |  | Damage; The total damage dealt to the world boss. |
| 14 | 1 | Byte |  | Flags; Bit 0 is set for a bot, bit 1 for the receiving player itself. |