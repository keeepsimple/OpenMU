// <copyright file="ApiTwoFactorChallengeStoreTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.Api;

using MUnique.OpenMU.Web.AdminPanel.Auth;

/// <summary>Verifies TTL expiry, retriable reads and capacity bounds of <see cref="ApiTwoFactorChallengeStore"/>.</summary>
[TestFixture]
public sealed class ApiTwoFactorChallengeStoreTests
{
    /// <summary>Issued challenges can be read multiple times for code retries until explicitly removed.</summary>
    [Test]
    public void IssuesRetriableChallengeAndRemovesItOnCompletion()
    {
        var store = new ApiTwoFactorChallengeStore(new ManualTimeProvider());
        var expectedUserId = Guid.NewGuid();
        var token = store.Issue(expectedUserId, isPersistent: true);

        Assert.That(token, Has.Length.EqualTo(64));
        Assert.That(store.TryGet(token, out var firstUserId, out var firstPersistent), Is.True);
        Assert.That(firstUserId, Is.EqualTo(expectedUserId));
        Assert.That(firstPersistent, Is.True);

        Assert.That(store.TryGet(token, out var retryUserId, out var retryPersistent), Is.True);
        Assert.That(retryUserId, Is.EqualTo(expectedUserId));
        Assert.That(retryPersistent, Is.True);

        Assert.That(store.TryGet(null, out _, out _), Is.False);
        Assert.That(store.TryGet(string.Empty, out _, out _), Is.False);
        Assert.That(store.TryGet("unknown-challenge-token", out _, out _), Is.False);

        store.Remove(null);
        store.Remove(string.Empty);
        store.Remove(token);
        Assert.That(store.TryGet(token, out _, out _), Is.False);
    }

    /// <summary>Challenges remain valid just before five minutes and expire at five minutes.</summary>
    [Test]
    public void ExpiresChallengeAfterFiveMinutes()
    {
        var clock = new ManualTimeProvider();
        var store = new ApiTwoFactorChallengeStore(clock);
        var expectedUserId = Guid.NewGuid();
        var token = store.Issue(expectedUserId, isPersistent: false);

        clock.Advance(TimeSpan.FromMinutes(4).Add(TimeSpan.FromSeconds(59)));
        Assert.That(store.TryGet(token, out var activeUserId, out var persistent), Is.True);
        Assert.That(activeUserId, Is.EqualTo(expectedUserId));
        Assert.That(persistent, Is.False);

        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.That(store.TryGet(token, out _, out _), Is.False);
    }

    /// <summary>Active pending challenges are capped at 1024 and expired entries are purged on subsequent issue.</summary>
    [Test]
    public void EnforcesMaximumPendingChallengesAndReclaimsExpiredSlots()
    {
        var clock = new ManualTimeProvider();
        var store = new ApiTwoFactorChallengeStore(clock);
        for (var i = 0; i < 1024; i++)
        {
            store.Issue(Guid.NewGuid(), isPersistent: false);
        }

        Assert.Throws<InvalidOperationException>(() => store.Issue(Guid.NewGuid(), isPersistent: false));

        clock.Advance(TimeSpan.FromMinutes(5));
        var freshToken = store.Issue(Guid.NewGuid(), isPersistent: true);
        Assert.That(store.TryGet(freshToken, out _, out var persistent), Is.True);
        Assert.That(persistent, Is.True);
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow = new(2026, 12, 21, 5, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => this._utcNow;

        public void Advance(TimeSpan delta) => this._utcNow = this._utcNow.Add(delta);
    }
}
