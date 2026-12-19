using System.Globalization;

namespace Klinkby.Booqr.Infrastructure.Repositories;

[QueryFields("email", "passwordhash", "role", "name", "phone")]
internal sealed partial class UserRepository(IConnectionProvider connectionProvider, TimeProvider timeProvider)
    : AuditRepository<User>(timeProvider), IUserRepository
{
    private const string TableName = "users";

    public async IAsyncEnumerable<User> Find(string? query, string? role, IReadOnlyCollection<int>? ids,
        IPageQuery pageQuery,
        [EnumeratorCancellation] CancellationToken cancellation = default)
    {
        // Ids travel as one comma-separated text parameter: Dapper.AOT binds an int[] member via
        // SqlMapper.PackListParameters, which roots reflection-based Dapper and breaks the AOT
        // publish (see ServiceParameters). The values are typed ints, so the text is digits/commas only.
        string? idList = ids is { Count: > 0 }
            ? string.Join(',', ids.Select(id => id.ToString(CultureInfo.InvariantCulture)))
            : null;
        // Only all-digit queries can match a phone number; otherwise phonePrefix is null and the SQL guard
        // skips the per-row bigint->text cast entirely.
        string? phonePrefix = query is { Length: > 0 } && query.All(char.IsAsciiDigit) ? query : null;
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        IAsyncEnumerable<User> result = connection.QueryUnbufferedAsync<User>(
            $"""
             SELECT id,{CommaSeparated},created,modified
             FROM {TableName}
             WHERE deleted IS NULL
               AND (@query IS NULL OR email ILIKE '%' || @query || '%' OR name ILIKE '%' || @query || '%'
                    OR (@phonePrefix::text IS NOT NULL
                        AND (starts_with(phone::text, @phonePrefix::text)
                             OR starts_with(substr(phone::text, 3), @phonePrefix::text))))
               AND (@role IS NULL OR role = @role OR (@role = 'Employee' AND role = 'Admin'))
               AND (@idList::text IS NULL OR id = ANY(string_to_array(@idList::text, ',')::integer[]))
             ORDER BY created DESC, id DESC
             LIMIT @Num OFFSET @Start
             """, new { query, phonePrefix, role, idList, pageQuery.Start, pageQuery.Num });

        await foreach (User user in result.WithCancellation(cancellation))
        {
            yield return user;
        }
    }

    public async Task<User?> GetByEmail(string email, CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        return await connection.QueryFirstOrDefaultAsync<User>(
            $"""
             SELECT id,{CommaSeparated},created,modified
             FROM {TableName}
             WHERE deleted IS NULL AND email = @email
             """,
            new { email });
    }


    public async Task<User?> GetByIdForUpdate(int id, CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        return await connection.QuerySingleOrDefaultAsync<User>(
            $"""
             SELECT id,{CommaSeparated},created,modified,deleted
             FROM {TableName}
             WHERE deleted IS NULL AND id=@id
             FOR UPDATE
             """, new { id });
    }

    public async Task<IReadOnlyList<int>> LockAdmins(CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        IEnumerable<int> ids = await connection.QueryAsync<int>(
            $"""
             SELECT id
             FROM {TableName}
             WHERE role=@role AND deleted IS NULL
             ORDER BY id
             FOR UPDATE
             """, new { role = UserRole.Admin });
        return ids.ToList();
    }

    #region IRepository

    /// <inheritdoc />
    public async IAsyncEnumerable<User> GetAll(IPageQuery pageQuery,
        [EnumeratorCancellation] CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        IAsyncEnumerable<User> query = connection.QueryUnbufferedAsync<User>($"{GetAllQuery}", pageQuery);
        await foreach (User item in query.WithCancellation(cancellation))
        {
            yield return item;
        }
    }

    /// <inheritdoc />
    public async Task<User?> GetById(int id, CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        return await connection.QuerySingleOrDefaultAsync<User>($"{GetByIdQuery}", new GetByIdParameters(id));
    }

    public async Task<int> Add(User newItem, CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        var result = await connection.ExecuteScalarAsync($"{InsertQuery}", WithCreated(newItem));
        Debug.Assert(result is int);
        return (int)result;
    }

    public async Task<bool> Update(User item, CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        return 1 == await connection.ExecuteAsync($"{UpdateQuery}", WithModified(item));
    }

    public async Task<bool> Patch(PartialUser item, CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        return 1 == await connection.ExecuteAsync($"{PatchQuery}", WithModified(item));
    }

    public async Task<bool> UpdateProfile(PartialUser item, CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        return 1 == await connection.ExecuteAsync(
            $"""
             UPDATE {TableName}
             SET name = COALESCE(@Name, name), phone = @Phone, modified = @Modified
             WHERE deleted IS NULL AND id = @Id AND (@Version IS NULL OR modified = @Version)
             """, WithModified(item));
    }

    public async Task<bool> Delete(int id, CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        return 1 == await connection.ExecuteAsync($"{DeleteQuery}", new DeleteParameters(id, new DateTimeOffset(Now)));
    }

    public async Task<bool> Undelete(int id, CancellationToken cancellation = default)
    {
        DbConnection connection = await connectionProvider.GetConnection(cancellation);
        return 1 == await connection.ExecuteAsync($"{UndeleteQuery}", new UndeleteParameters(id));
    }

    #endregion
}
