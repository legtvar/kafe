using System;
using System.Linq;
using System.Threading.Tasks;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Kafe.Media;
using Marten;

namespace Kafe.Tests;

public static class EntityPermissionSnapshotSeedData
{
    private static readonly DateTimeOffset EventTimestamp = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
    public static async Task PopulateAsync(IDocumentStore store)
    {
        await using var session = store.LightweightSession();

        for (var organization = 1; organization <= 2; organization++)
        {
            var id = Id("snaporg", organization);
            session.Events.StartStream<OrganizationInfo>(
                id,
                new OrganizationCreated(
                    id,
                    CreationMethod.Manual,
                    LocalizedString.CreateInvariant($"Snapshot Organization {organization}"))
            );
            session.Events.Append(
                id,
                new OrganizationGlobalPermissionsChanged(id, organization == 1
                    ? Permission.Read
                    : Permission.Read | Permission.Inspect));
        }

        for (var group = 1; group <= 4; group++)
        {
            var id = Id("snapgrp", group);
            var organizationId = Id("snaporg", (group - 1) / 2 + 1);
            session.Events.StartStream<ProjectGroupInfo>(
                id,
                new ProjectGroupCreated(
                    id,
                    CreationMethod.Manual,
                    organizationId,
                    LocalizedString.CreateInvariant($"Snapshot Group {group}"),
                    BlueprintId: null
                )
            );
            session.Events.Append(
                id,
                new ProjectGroupGlobalPermissionsChanged(
                    id,
                    group % 2 == 0 ? Permission.Inspect : Permission.None));
        }

        for (var project = 1; project <= 16; project++)
        {
            var id = Id("snapprj", project);
            var groupId = Id("snapgrp", (project - 1) / 4 + 1);
            session.Events.StartStream<ProjectInfo>(
                id,
                new ProjectCreated(
                    id,
                    TestSeedData.UserHrib,
                    CreationMethod.Manual,
                    groupId,
                    null)
            );
        }

        for (var artifact = 1; artifact <= 16; artifact++)
        {
            var id = Id("snapart", artifact);
            session.Events.StartStream<ArtifactInfo>(
                id,
                new ArtifactCreated(
                    id,
                    CreationMethod.Manual,
                    LocalizedString.CreateInvariant($"Snapshot Artifact {artifact}"),
                    EventTimestamp)
            );

            for (var shard = 1; shard <= 2; shard++)
            {
                var shardNumber = (artifact - 1) * 2 + shard;
                var shardId = Id("snapshd", shardNumber);
                session.Events.StartStream<ShardInfo>(
                    shardId,
                    new ShardCreated(
                        shardId,
                        $"{shardId}.png",
                        CreationMethod.Manual,
                        1,
                        "image/png",
                        new KafeObject(
                            MediaMod.Types.Shard.Image,
                            new ImageInfo(".png", "image/png", "png", shardNumber, shardNumber + 1)))
                );
            }
        }

        // Existing project streams can link to artifacts only after those artifact streams are saved.
        await session.SaveChangesAsync();
        for (var artifact = 1; artifact <= 16; artifact++)
        {
            var projectId = Id("snapprj", artifact);
            var artifactId = Id("snapart", artifact);
            session.Events.Append(projectId, new ProjectArtifactSet(projectId, artifactId));
        }

        for (var role = 1; role <= 2; role++)
        {
            var id = Id("snaprol", role);
            var organizationId = Id("snaporg", role);
            session.Events.StartStream<RoleInfo>(
                id,
                new RoleCreated(
                    id,
                    CreationMethod.Manual,
                    organizationId,
                    LocalizedString.CreateInvariant($"Snapshot Role {role}")),
                new RolePermissionSet(
                    id,
                    organizationId,
                    role == 1 ? Permission.Inspect : Permission.Write),
                new RolePermissionSet(
                    id,
                    Id("snapprj", role),
                    Permission.Read | Permission.Review));
        }

        await session.SaveChangesAsync();

        // Existing account streams must be appended only after all entities and roles above exist.
        session.Events.Append(
            TestSeedData.UserHrib,
            new AccountPermissionSet(TestSeedData.UserHrib, Id("snaporg", 2), Permission.Inspect),
            new AccountRoleSet(TestSeedData.UserHrib, Id("snaprol", 1)),
            new AccountRoleSet(TestSeedData.UserHrib, Id("snaprol", 2)));
        session.Events.Append(
            TestSeedData.AdminHrib,
            new AccountRoleSet(TestSeedData.AdminHrib, Id("snaprol", 2)));

        // Rebuilding below uses these timestamps for every GrantedAt value, including seed data.
        session.QueueSqlCommand(
            $"UPDATE {store.Options.Events.DatabaseSchemaName}.mt_events SET timestamp = ?",
            EventTimestamp);
        await session.SaveChangesAsync();
    }

    private static string Id(string prefix, int number) => $"{prefix}{number:0000}";
}
