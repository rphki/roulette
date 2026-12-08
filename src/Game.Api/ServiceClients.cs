using System.Net;

namespace Game.Api;

public sealed class IdentityClient(IHttpClientFactory factory)
{
    public async Task<PlayerIdentity?> ValidateAsync(
        string? authorization,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(authorization))
        {
            return null;
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, "api/sessions/current");
        request.Headers.TryAddWithoutValidation("Authorization", authorization);
        using var response = await factory.CreateClient("identity").SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        var session = await response.Content.ReadFromJsonAsync<IdentitySessionDto>(
            cancellationToken: cancellationToken);
        return session is null ? null : new(session.PlayerId, session.PlayerName);
    }

    private sealed record IdentitySessionDto(string PlayerId, string PlayerName);
}

public sealed class WalletClient(IHttpClientFactory factory)
{
    public async Task<WalletBalance> EnsureAccountAsync(
        PlayerIdentity player,
        CancellationToken cancellationToken)
    {
        using var response = await factory.CreateClient("wallet").PostAsJsonAsync(
            "api/accounts/ensure",
            new { player.PlayerId, player.PlayerName },
            cancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<WalletBalance>(
            cancellationToken: cancellationToken))!;
    }

    public async Task<WalletBalance?> BalanceAsync(
        string playerId,
        CancellationToken cancellationToken)
    {
        using var response = await factory.CreateClient("wallet").GetAsync(
            $"api/accounts/{Uri.EscapeDataString(playerId)}/balance",
            cancellationToken);
        return response.IsSuccessStatusCode
            ? await response.Content.ReadFromJsonAsync<WalletBalance>(cancellationToken: cancellationToken)
            : null;
    }

    public async Task<WalletBalance> TopUpAsync(
        string playerId,
        CancellationToken cancellationToken)
    {
        using var response = await factory.CreateClient("wallet").PostAsync(
            $"api/accounts/{Uri.EscapeDataString(playerId)}/topup",
            null,
            cancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<WalletBalance>(
            cancellationToken: cancellationToken))!;
    }

    public async Task<WalletReservation?> ReserveAsync(
        string betId,
        string playerId,
        int amount,
        string roundId,
        CancellationToken cancellationToken)
    {
        using var response = await factory.CreateClient("wallet").PostAsJsonAsync(
            "api/reservations",
            new { betId, playerId, amount, roundId },
            cancellationToken);
        if (response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<WalletReservation>(
            cancellationToken: cancellationToken);
    }

    public async Task ReleaseAsync(string betId, CancellationToken cancellationToken)
    {
        using var response = await factory.CreateClient("wallet").PostAsync(
            $"api/reservations/{Uri.EscapeDataString(betId)}/release",
            null,
            cancellationToken);
        if (response.StatusCode != HttpStatusCode.NotFound)
        {
            response.EnsureSuccessStatusCode();
        }
    }

    public async Task<bool> BookAsync(
        string entryId,
        string playerId,
        int amount,
        string type,
        string roundId,
        string betId,
        CancellationToken cancellationToken)
    {
        using var response = await factory.CreateClient("wallet").PostAsJsonAsync(
            "api/ledger",
            new { entryId, playerId, amount, type, roundId, betId },
            cancellationToken);
        return response.IsSuccessStatusCode;
    }

    public async Task<IReadOnlyList<WalletLedgerEntry>> LedgerAsync(
        string playerId,
        CancellationToken cancellationToken)
    {
        using var response = await factory.CreateClient("wallet").GetAsync(
            $"api/accounts/{Uri.EscapeDataString(playerId)}/ledger",
            cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<IReadOnlyList<WalletLedgerEntry>>(
            cancellationToken: cancellationToken) ?? [];
    }
}

public sealed class LeaderboardClient(IHttpClientFactory factory)
{
    public async Task<bool> ReportAsync(
        string roundId,
        IReadOnlyList<object> results,
        CancellationToken cancellationToken)
    {
        try
        {
            using var response = await factory.CreateClient("leaderboard").PostAsJsonAsync(
                "api/results",
                new { roundId, results },
                cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            return false;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    public async Task<HttpResponseMessage?> GetAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await factory.CreateClient("leaderboard").GetAsync(
                "api/leaderboard",
                cancellationToken);
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }
}
