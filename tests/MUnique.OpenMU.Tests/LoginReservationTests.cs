// <copyright file="LoginReservationTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Threading;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameLogic.Views.Login;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// OpenMU-BR: tests that a login reserves the account at the login server before it loads the
/// account, so that a quick reconnect can't load a copy which the old session is still saving over
/// (weavisel/Visel, 2026-10-15).
/// </summary>
[TestFixture]
public class LoginReservationTests
{
    private const string LoginName = "qa";

    private readonly List<string> _calls = new();

    private readonly List<GameServerContext> _contexts = new();

    private Mock<ILoginServer> _loginServer = null!;

    private Mock<IEventPublisher> _eventPublisher = null!;

    private Mock<IPlayerContext> _playerContext = null!;

    private Account? _account;

    /// <summary>
    /// Sets up the mocks of a fresh game server.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this._calls.Clear();
        this._account = new Persistence.BasicModel.Account { LoginName = LoginName };
        this._loginServer = new Mock<ILoginServer>();
        this._eventPublisher = new Mock<IEventPublisher>();
        this._playerContext = new Mock<IPlayerContext> { DefaultValue = DefaultValue.Mock };
        this._playerContext
            .Setup(c => c.AuthenticateAsync(LoginName, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(AccountState.Normal);
        this._playerContext
            .Setup(c => c.GetAccountByLoginNameAsync(LoginName, It.IsAny<CancellationToken>()))
            .Callback(() => this._calls.Add("load"))
            .ReturnsAsync(() => this._account);
    }

    /// <summary>
    /// Disposes the game server contexts of the test, which stops their timers.
    /// </summary>
    /// <returns>The task.</returns>
    [TearDown]
    public async Task TearDownAsync()
    {
        foreach (var context in this._contexts)
        {
            await context.DisposeAsync().ConfigureAwait(false);
        }

        this._contexts.Clear();
    }

    /// <summary>
    /// The account is reserved first and loaded afterwards.
    /// </summary>
    [Test]
    public async ValueTask ReservesTheAccountBeforeLoadingItAsync()
    {
        this.SetupReservation(true);
        var player = await this.CreatePlayerAtLoginScreenAsync().ConfigureAwait(false);

        await new LoginAction().LoginAsync(player, LoginName, "pw").ConfigureAwait(false);

        Assert.That(this._calls, Is.EqualTo(new[] { "reserve", "load" }));
        Assert.That(player.Account, Is.SameAs(this._account));
        this.VerifyLoginResult(player, LoginResult.Ok);
        this._loginServer.Verify(l => l.LogOffAsync(It.IsAny<string>(), It.IsAny<byte>()), Times.Never);
    }

    /// <summary>
    /// An account which is still reserved by another session is refused, and the reservation of
    /// the other session is left alone.
    /// </summary>
    [Test]
    public async ValueTask RefusesAnAccountWhichIsStillReservedAsync()
    {
        this.SetupReservation(false);
        var player = await this.CreatePlayerAtLoginScreenAsync().ConfigureAwait(false);

        await new LoginAction().LoginAsync(player, LoginName, "pw").ConfigureAwait(false);

        Assert.That(player.Account, Is.Not.SameAs(this._account));
        this.VerifyLoginResult(player, LoginResult.AccountAlreadyConnected);
        this._eventPublisher.Verify(e => e.PlayerAlreadyLoggedInAsync(It.IsAny<byte>(), LoginName), Times.Once);
        this._loginServer.Verify(l => l.LogOffAsync(It.IsAny<string>(), It.IsAny<byte>()), Times.Never);
    }

    /// <summary>
    /// A template account may be logged in several times, so it neither needs nor keeps a reservation.
    /// </summary>
    /// <param name="reserved">Whether the login server granted the reservation.</param>
    [TestCase(true)]
    [TestCase(false)]
    public async ValueTask TemplateAccountDoesNotKeepTheReservationAsync(bool reserved)
    {
        this._account!.IsTemplate = true;
        this.SetupReservation(reserved);
        var player = await this.CreatePlayerAtLoginScreenAsync().ConfigureAwait(false);

        await new LoginAction().LoginAsync(player, LoginName, "pw").ConfigureAwait(false);

        Assert.That(player.Account, Is.SameAs(this._account));
        this.VerifyLoginResult(player, LoginResult.Ok);
        this._loginServer.Verify(l => l.LogOffAsync(LoginName, It.IsAny<byte>()), reserved ? Times.Once() : Times.Never());
    }

    /// <summary>
    /// When the account can't be loaded after it was reserved, the reservation is released again.
    /// </summary>
    [Test]
    public async ValueTask ReleasesTheReservationWhenTheAccountCanNotBeLoadedAsync()
    {
        this._account = null;
        this.SetupReservation(true);
        var player = await this.CreatePlayerAtLoginScreenAsync().ConfigureAwait(false);

        await new LoginAction().LoginAsync(player, LoginName, "pw").ConfigureAwait(false);

        this.VerifyLoginResult(player, LoginResult.ConnectionError);
        this._loginServer.Verify(l => l.LogOffAsync(LoginName, It.IsAny<byte>()), Times.Once);
    }

    /// <summary>
    /// After too many failed logins, the address can't try further passwords of the account, not even the right one.
    /// Another address isn't affected, so that nobody can lock out the owner of an account.
    /// </summary>
    [Test]
    public async ValueTask LocksOutTheAddressAfterTooManyFailedLoginsAsync()
    {
        this.SetupReservation(true);
        this._playerContext
            .Setup(c => c.AuthenticateAsync(LoginName, "wrong", It.IsAny<CancellationToken>()))
            .ReturnsAsync((AccountState?)null);
        var attacker = new RemoteLoginTestPlayer(this.CreateGameServer(), "192.0.2.1");
        await attacker.PlayerState.TryAdvanceToAsync(PlayerState.LoginScreen).ConfigureAwait(false);
        var owner = new RemoteLoginTestPlayer(this.CreateGameServer(), "192.0.2.2");
        await owner.PlayerState.TryAdvanceToAsync(PlayerState.LoginScreen).ConfigureAwait(false);

        for (var i = 0; i < LoginThrottle.MaximumFailures; i++)
        {
            await new LoginAction().LoginAsync(attacker, LoginName, "wrong").ConfigureAwait(false);
        }

        await new LoginAction().LoginAsync(attacker, LoginName, "pw").ConfigureAwait(false);
        this.VerifyLoginResult(attacker, LoginResult.TemporaryBlocked);
        Assert.That(attacker.Account, Is.Not.SameAs(this._account));

        await new LoginAction().LoginAsync(owner, LoginName, "pw").ConfigureAwait(false);
        this.VerifyLoginResult(owner, LoginResult.Ok);
    }

    /// <summary>
    /// A session which gave up its account doesn't save anymore.
    /// </summary>
    private void SetupReservation(bool result)
    {
        this._loginServer
            .Setup(l => l.TryLoginAsync(LoginName, It.IsAny<byte>()))
            .Callback(() => this._calls.Add("reserve"))
            .ReturnsAsync(result);
    }

    private void VerifyLoginResult(Player player, LoginResult result)
    {
        Mock.Get(player.ViewPlugIns.GetPlugIn<IShowLoginResultPlugIn>()!)
            .Verify(p => p.ShowLoginResultAsync(result), Times.Once);
    }

    private async ValueTask<Player> CreatePlayerAtLoginScreenAsync()
    {
        var player = new LoginTestPlayer(this.CreateGameServer());
        await player.PlayerState.TryAdvanceToAsync(PlayerState.LoginScreen).ConfigureAwait(false);
        return player;
    }

    private GameServerContext CreateGameServer()
    {
        var gameServer = LoginTestSetup.CreateGameServerContext(LoginTestSetup.CreatePersistence(this._playerContext.Object), this._loginServer.Object, this._eventPublisher.Object);
        this._contexts.Add(gameServer);
        return gameServer;
    }

    private sealed class RemoteLoginTestPlayer(IGameContext gameContext, string ipAddress) : LoginTestPlayer(gameContext), IHasIpAddress
    {
        public string? IpAddress => ipAddress;
    }
}
