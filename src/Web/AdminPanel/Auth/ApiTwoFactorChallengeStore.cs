// <copyright file="ApiTwoFactorChallengeStore.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Auth;

using System.Collections.Concurrent;
using System.Security.Cryptography;

/// <summary>
/// Stores short-lived REST login challenges which wait for the second factor.
/// </summary>
/// <remarks>
/// Unlike the interactive Blazor circuit, every REST request is served by a fresh controller instance,
/// so the pending login state between the password step and the second factor has to live in a
/// bounded, expiring server-side store keyed by an unguessable token.
/// </remarks>
public sealed class ApiTwoFactorChallengeStore
{
    private const int MaximumChallenges = 1024;
    private static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(5);

    private readonly ConcurrentDictionary<string, Challenge> _challenges = new(StringComparer.Ordinal);
    private readonly TimeProvider _time;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApiTwoFactorChallengeStore"/> class.
    /// </summary>
    /// <param name="time">The clock used for expiry.</param>
    public ApiTwoFactorChallengeStore(TimeProvider time)
    {
        this._time = time;
    }

    /// <summary>
    /// Issues a new single-purpose challenge token for the specified user.
    /// </summary>
    /// <param name="userId">The identifier of the user which passed the password check.</param>
    /// <param name="isPersistent">Whether the resulting cookie should survive an application restart.</param>
    /// <returns>The opaque challenge token.</returns>
    public string Issue(Guid userId, bool isPersistent)
    {
        var now = this._time.GetUtcNow();
        foreach (var expired in this._challenges.Where(pair => pair.Value.ExpiresAt <= now).Select(pair => pair.Key).ToList())
        {
            this._challenges.TryRemove(expired, out _);
        }

        if (this._challenges.Count >= MaximumChallenges)
        {
            throw new InvalidOperationException("Too many pending two-factor login challenges. Try again later.");
        }

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        this._challenges[token] = new Challenge(userId, isPersistent, now + ChallengeLifetime);
        return token;
    }

    /// <summary>
    /// Reads the user behind a pending challenge without consuming it, so a mistyped code can be retried.
    /// </summary>
    /// <param name="token">The challenge token from the first login response.</param>
    /// <param name="userId">The identifier of the user.</param>
    /// <param name="isPersistent">Whether the resulting cookie should survive an application restart.</param>
    /// <returns><c>true</c>, if the challenge exists and has not expired.</returns>
    public bool TryGet(string? token, out Guid userId, out bool isPersistent)
    {
        userId = Guid.Empty;
        isPersistent = false;
        if (string.IsNullOrEmpty(token) || !this._challenges.TryGetValue(token, out var challenge))
        {
            return false;
        }

        if (challenge.ExpiresAt <= this._time.GetUtcNow())
        {
            this._challenges.TryRemove(token, out _);
            return false;
        }

        userId = challenge.UserId;
        isPersistent = challenge.IsPersistent;
        return true;
    }

    /// <summary>
    /// Removes a challenge after it has been completed.
    /// </summary>
    /// <param name="token">The challenge token.</param>
    public void Remove(string? token)
    {
        if (!string.IsNullOrEmpty(token))
        {
            this._challenges.TryRemove(token, out _);
        }
    }

    private sealed record Challenge(Guid UserId, bool IsPersistent, DateTimeOffset ExpiresAt);
}
