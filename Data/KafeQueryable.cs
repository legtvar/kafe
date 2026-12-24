using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Data.Common;
using System.Linq;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using JasperFx.Events;
using Kafe.Data.Aggregates;
using Kafe.Data.Documents;
using Kafe.Data.Metadata;
using Marten;
using Marten.Linq;
using Marten.Linq.MatchesSql;

namespace Kafe.Data;

public static class KafeQueryable
{
    public static Task<IReadOnlyList<(T, EntityPermissionInfo)>> GetEntitiesWithPermission<T>(
        IQuerySession db,
        Permission requiredPermission,
        Hrib accountId,
        CancellationToken token = default
    ) where T : IEntity
    {
        EnsureValidPermission(requiredPermission);
        EnsureValidAccountId(accountId);

        var schema = db.DocumentStore.Options.Schema;
        return db.AdvancedSql.QueryAsync<T, EntityPermissionInfo>(
            $"""
            SELECT
                ROW(entity.data, entity.id, entity.mt_version),
                ROW(perms.data, perms.id, perms.mt_version)
            FROM
                {schema.For<T>()} AS entity
            LEFT JOIN
                {schema.For<EntityPermissionRedirectInfo>()} AS redirect
            ON
                entity.id = redirect.id
            INNER JOIN
                {schema.For<EntityPermissionInfo>()} AS perms
            ON
                perms.id = COALESCE(redirect.data ->> 'TargetId', entity.id)
            WHERE
                (
                    (
                        COALESCE((perms.data -> 'AccountEntries' -> ? -> 'EffectivePermission')::int, 0)
                        | COALESCE((perms.data -> 'GlobalPermission' -> 'EffectivePermission')::int, 0)
                    )
                    & ?
                ) = ?
            """,
            token,
            accountId.ToString(),
            (int)requiredPermission,
            (int)requiredPermission
        );
    }

    public static IQueryable<T> WhereAccountHasPermission<T>(
        this IQueryable<T> query,
        IDocumentSchemaResolver schema,
        Permission requiredPermission,
        Hrib accountId
    ) where T : IEntity
    {
        EnsureValidPermission(requiredPermission);
        EnsureValidAccountId(accountId);

        var permissionTargetSql = $"COALESCE((SELECT redirect.data ->> 'TargetId' FROM {schema.For<EntityPermissionRedirectInfo>()} AS redirect WHERE redirect.id = d.id), d.id)";

        // NB: Anonymous users
        if (accountId.IsEmpty)
        {
            var anonSql =
            $"""
            (
                SELECT (perms.data -> 'GlobalPermission' -> 'EffectivePermission')::int
                FROM {schema.For<EntityPermissionInfo>()} AS perms
                WHERE perms.id = {permissionTargetSql}
            )::int & ? = ?
            """;

            return query.Where(e => e.MatchesSql(
                anonSql,
                (int)requiredPermission,
                (int)requiredPermission));
        }

        var sql = $"""
        (
            SELECT
                COALESCE((perms.data -> 'AccountEntries' -> ? -> 'EffectivePermission')::int, 0)
                    | COALESCE((perms.data -> 'GlobalPermission' -> 'EffectivePermission')::int, 0)
            FROM {schema.For<EntityPermissionInfo>()} AS perms
            WHERE perms.id = {permissionTargetSql}
        )::int & ? = ?
        """;
        return query.Where(e => e.MatchesSql(
            sql,
            accountId.ToString(),
            (int)requiredPermission,
            (int)requiredPermission));
    }

    public static IQueryable<T> WhereContainsLocalized<T>(
        this IQueryable<T> query,
        string fieldName,
        LocalizedString value
    )
        where T : IEntity
    {
        var dictName = (ImmutableDictionary<string, string>)value;
        query = query.Where(e => e.MatchesSql(
                $"data -> {fieldName} @> (?)::jsonb",
                dictName));
        return query;
    }

    public static IQueryable<T> OrderBySortString<T>(
        this IQueryable<T> query,
        EntityMetadataProvider metadataProvider,
        string sortString,
        bool isDescending = false
    ) where T : IEntity
    {
        var sortableMetadata = metadataProvider.GetSortableMetadata(typeof(T));
        if (!sortableMetadata.SortExpressions.TryGetValue(sortString, out var sortExpression))
        {
            throw new ArgumentException(
                $"Sort string '{sortString}' is not a valid sort string for '{typeof(T).Name}'.",
                nameof(sortString));
        }

        var isNaturalNameSort = typeof(T) == typeof(ProjectInfo) || typeof(T) == typeof(ProjectDetail)
            || typeof(T) == typeof(ProjectGroupInfo)
            || typeof(T) == typeof(PlaylistInfo);
        isNaturalNameSort &= sortString == "name" || sortString.StartsWith("name.", StringComparison.Ordinal);
        if (isNaturalNameSort)
        {
            sortExpression += $" COLLATE {NaturalSortCollation.QualifiedName}";
        }

        return query.OrderBySql(isDescending ? sortExpression + " DESC" : sortExpression);
    }

    private static void EnsureValidPermission(Permission requiredPermission)
    {
        if (requiredPermission == Permission.None)
        {
            throw new ArgumentException("The required permission must not be None.", nameof(requiredPermission));
        }
    }

    private static void EnsureValidAccountId(Hrib accountId)
    {
        if (accountId.IsInvalid)
        {
            throw new ArgumentException("The account id must be a valid HRIB.", nameof(accountId));
        }
    }
}
