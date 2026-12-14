using System;

namespace Kafe;

[StaticKafeType(typeof(DateTimeOffset))]
internal interface IDateTime : IScalar
{
    static string IKafeTypeMetadata.Moniker => "date-time";

    static LocalizedString IKafeTypeMetadata.Title => LocalizedString.Create(
        (Const.InvariantCulture, "Date-time"),
        (Const.CzechCulture, "Datum/čas")
    );
}

[StaticKafeType(typeof(string))]
internal interface IString : IScalar
{
    static string IKafeTypeMetadata.Moniker => "string";

    static LocalizedString IKafeTypeMetadata.Title => LocalizedString.Create(
        (Const.InvariantCulture, "String"),
        (Const.CzechCulture, "Řetězec")
    );
}

[StaticKafeType(typeof(decimal))]
internal interface INumber : IScalar
{
    static string IKafeTypeMetadata.Moniker => "number";

    static LocalizedString IKafeTypeMetadata.Title => LocalizedString.Create(
        (Const.InvariantCulture, "Number"),
        (Const.CzechCulture, "Číslo")
    );
}

[StaticKafeType(typeof(bool))]
internal interface IBoolean : IScalar
{
    static string IKafeTypeMetadata.Moniker => "boolean";

    static LocalizedString IKafeTypeMetadata.Title => LocalizedString.Create(
        (Const.InvariantCulture, "Boolean"),
        (Const.CzechCulture, "Pravdivostní hodnota")
    );
}
