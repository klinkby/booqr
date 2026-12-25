namespace Klinkby.Booqr.Infrastructure.Repositories;

internal sealed class TenantNameRepository(IConnectionProvider connectionProvider) : ITenantNameRepository
{
    private const string GetMailInfoQuery =
        """
        SELECT id, display_name as displayname, slug
        FROM public.tenants
        WHERE deleted IS NULL
        """;

    public async Task<IReadOnlyDictionary<int, string>> GetDisplayNames(CancellationToken cancellation = default)
    {
        IReadOnlyDictionary<int, TenantMailInfo> tenants = await GetMailInfo(cancellation);
        return tenants.ToDictionary(x => x.Key, x => x.Value.DisplayName);
    }

    public async Task<IReadOnlyDictionary<int, TenantMailInfo>> GetMailInfo(CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        IEnumerable<TenantMailInfo> rows = await connection.QueryAsync<TenantMailInfo>($"{GetMailInfoQuery}");
        return rows.ToDictionary(x => x.Id, x => x);
    }
}
