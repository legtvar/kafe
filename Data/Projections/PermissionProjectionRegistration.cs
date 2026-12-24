using JasperFx.Events.Projections;
using Kafe.Data.Documents;
using Marten;
using Marten.Events.Projections;

namespace Kafe.Data.Projections;

public static class PermissionProjectionRegistration
{
    /// <summary>
    /// Replaces the normal permission projection with the old "trickling" that used to process events one by one
    /// instead of in batches.
    /// </summary>
    public static void UseTricklingProjection(StoreOptions options)
    {
        options.Projections.All.RemoveAll(
            projection => projection.Name == typeof(EntityPermissionEventProjection).FullName);
        options.Projections.Add<TricklingPermissionEventProjection>(ProjectionLifecycle.Async,
            ao =>
            {
                ao.EnableDocumentTrackingByIdentity = true;
                ao.BatchSize = 1;
                ao.TeardownDataOnRebuild = true;
                ao.DeleteViewTypeOnTeardown<EntityPermissionInfo>();
                ao.DeleteViewTypeOnTeardown<EntityPermissionRedirectInfo>();
                ao.DeleteViewTypeOnTeardown<RoleMembersInfo>();
            });
    }
}
