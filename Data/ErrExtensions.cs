using Kafe.Diagnostics;

namespace Kafe.Data;

public static class ErrExtensions
{
    extension<T>(Err<T> err) where T : IEntity
    {
        public Err<T> HandleExistingEntity(ExistingEntityHandling mode)
        {
            return mode switch
            {
                ExistingEntityHandling.Insert when err.HasValue
                    => Err.Fail<T>(new EntityAlreadyExistsDiagnostic(typeof(T), [err.Value.Id])),
                ExistingEntityHandling.Update when err.HasError
                    => err,
                ExistingEntityHandling.Upsert or ExistingEntityHandling.Insert when err is
                        { HasError: true, Diagnostic.Payload: EntityNotFoundDiagnostic nfd }
                    => Err.Fail(new EntityNotCreatedDiagnostic(nfd.EntityType, nfd.Ids)),
                _ => err
            };
        }
    }
}
