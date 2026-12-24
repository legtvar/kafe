using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Npgsql;

namespace Kafe.Benchmarks;

public static class ProjectionComparisonValidation
{
    public static void ValidateIdenticalDocuments()
    {
        using var entity = new NpgsqlConnection(ProjectionComparisonHost.ConnectionString(ProjectionComparisonHost.Entity));
        using var trickling = new NpgsqlConnection(ProjectionComparisonHost.ConnectionString(ProjectionComparisonHost.Trickling));
        entity.Open();
        trickling.Open();
        foreach (var table in new[]
        {
            "mt_doc_entitypermissioninfo",
            "mt_doc_rolemembersinfo",
            "mt_doc_entitypermissionredirectinfo"
        })
        {
            var expected = ReadDocuments(entity, table);
            var actual = ReadDocuments(trickling, table);
            if (expected.Count != actual.Count)
            {
                throw new InvalidOperationException(
                    $"{table}: expected {expected.Count} documents, got {actual.Count}.");
            }
            foreach (var (id, expectedJson) in expected)
            {
                if (!actual.TryGetValue(id, out var actualJson)
                    || Canonical(expectedJson) != Canonical(actualJson))
                {
                    throw new InvalidOperationException($"{table}: document '{id}' differs.");
                }
            }
            Console.WriteLine($"{table}: {expected.Count} identical documents.");
        }
    }

    private static IReadOnlyDictionary<string, JsonNode> ReadDocuments(NpgsqlConnection connection, string table)
    {
        using var command = new NpgsqlCommand($"SELECT id, data FROM public.{table} ORDER BY id", connection);
        using var reader = command.ExecuteReader();
        var documents = new Dictionary<string, JsonNode>();
        while (reader.Read())
        {
            documents.Add(
                reader.GetString(0),
                JsonNode.Parse(reader.GetString(1))
                    ?? throw new InvalidOperationException($"Null JSONB document in {table}."));
        }
        return documents;
    }

    private static string Canonical(JsonNode? node)
    {
        if (node is JsonObject obj)
        {
            return "{" + string.Join(",", obj
                .OrderBy(property => property.Key, StringComparer.Ordinal)
                .Select(property => JsonSerializer.Serialize(property.Key) + ":" + Canonical(property.Value)))
                + "}";
        }
        if (node is JsonArray array)
        {
            return "[" + string.Join(",", array
                .Select(Canonical)
                .OrderBy(item => item, StringComparer.Ordinal))
                + "]";
        }
        return node?.ToJsonString() ?? "null";
    }
}
