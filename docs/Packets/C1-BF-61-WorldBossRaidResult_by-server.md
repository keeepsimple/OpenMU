# C1 BF 61 - WorldBossRaidResult (by server)

## Is sent when

A world boss raid ended because the boss was defeated or the time ran out.

## Causes the following actions on the client side

The custom client shows the raid summary with the own rank, damage, rewards and the top damage leaderboard.

## Structure

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 1 |   Byte   | 0xC1  | [Packet type](PacketTypes.md) |
| 1 | 1 |    Byte   |      | Packet header - length of the packet |
| 2 | 1 |    Byte   | 0xBF  | Packet header - packet type identifier |
| 3 | 1 |    Byte   | 0x61  | Packet header - sub packet type identifier |
| 4 | 1 | Byte |  | Outcome; 0 = defeated, 1 = escaped. |
| 5 | 2 | ShortLittleEndian |  | MapNumber |
| 7 | 2 | ShortLittleEndian |  | DurationSeconds |
| 9 | 2 | ShortLittleEndian |  | OwnRank |
| 11 | 4 | IntegerLittleEndian |  | OwnDamage |
| 15 | 4 | IntegerLittleEndian |  | RewardZen |
| 19 | 4 | IntegerLittleEndian |  | RewardExperience |
| 23 | 24 | String |  | BossName; The name of the boss, encoded as UTF-8 and null-padded. |
| 47 | 10 | String |  | KillerName; The name of the player who dealt the killing blow, encoded as UTF-8 and null-padded. |
| 57 | 1 | Byte |  | TopCount |
| 58 | WorldBossRaidLeaderboardEntry.Length * TopCount | Array of WorldBossRaidLeaderboardEntry |  | Entries |

### WorldBossRaidLeaderboardEntry Structure

One entry of the World Boss Raid damage leaderboard.

Length: 15 Bytes

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 10 | String |  | Name; The name of the participant, encoded as UTF-8 and null-padded. |
| 10 | 4 | IntegerLittleEndian |  | Damage; The total damage dealt to the world boss. |
| 14 | 1 | Byte |  | Flags; Bit 0 is set for a bot, bit 1 for the receiving player itself. |