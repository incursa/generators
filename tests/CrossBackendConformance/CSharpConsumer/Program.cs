using System.Text.Json;
using Examples;

if (args.Length != 1) throw new ArgumentException("Expected one output path.", nameof(args));

static object ParseCatalog(string input)
{
    var success = PortableCode.TryParse(input, out var value);
    return new { input, success, canonical = success ? value.Value : null };
}

var customJson = JsonSerializer.Serialize(PortableCode.Custom);
var decimalValue = AreaValue.Create(12345678901234567890.125m);
var sequence = IntegerSequence.Create(9007199254740993L);
var pair = PortablePair.Create(" kind~one ", 9007199254740993UL, "");

PortableCode.TryResolveHistorical("x-alpha", out var historical);
PortableCode.TryResolveAuthorityIdentity("example", "code", "001", out var authority);

var report = new
{
    contractVersion = "1.0",
    catalog = new
    {
        defaultIsDefined = default(PortableCode).IsDefined,
        identities = PortableCode.AllValues.Select(static value => value.Value).ToArray(),
        parse = new[] { ParseCatalog(" alpha "), ParseCatalog("example:credits"), ParseCatalog("X-ALPHA"), ParseCatalog("undeclared") },
        historicalIdentity = historical.Value,
        authorityIdentity = authority.Value,
        searchIdentity = PortableCode.Search("primary").Single().Value,
        orderedIdentities = PortableCode.AllValues.Order().Select(static value => value.Value).ToArray(),
        customSerializedScalar = customJson,
        metadata = new
        {
            identity = PortableCode.Alpha.Value,
            displayName = PortableCode.Alpha.DisplayName,
            numericCode = PortableCode.Alpha.NumericCode.ToString(System.Globalization.CultureInfo.InvariantCulture),
            minorUnit = PortableCode.Alpha.MinorUnit.ToString(System.Globalization.CultureInfo.InvariantCulture),
            standard = PortableCode.Alpha.Standard,
            authority = PortableCode.Alpha.Authority,
            source = PortableCode.Alpha.Sources.Select(static item => new { sourceId = item.SourceId, recordId = item.RecordId, edition = item.Edition, pointer = item.Pointer }).Single(),
            legacyDeprecated = PortableCode.Legacy.IsDeprecated,
            legacyReplacement = PortableCode.Legacy.Replacement!.Value.Value,
            unknown = PortableCode.Unknown.IsUnknown,
        },
    },
    atomic = new
    {
        defaultIsDefined = default(PortableValue).IsDefined,
        normalizedString = PortableValue.Create(" abc ").Value,
        invalidStringAccepted = PortableValue.TryCreate("1", out _),
        orderedStrings = new[] { PortableValue.Create("XYZ"), PortableValue.Create("ABC") }.Order().Select(static value => value.Value).ToArray(),
        exactDecimal = decimalValue.ToString(),
        negativeDecimalAccepted = AreaValue.TryCreate(-1m, out _),
        wideInteger = sequence.ToString(),
        zeroIntegerAccepted = IntegerSequence.TryCreate(0L, out _),
        boolean = BooleanFlag.Create(true).ToString().ToLowerInvariant(),
        guid = GuidToken.Parse("12345678-1234-1234-1234-123456789abc").ToString(),
        duration = DurationValue.Parse("01:02:03").ToString(),
    },
    composite = new
    {
        defaultIsDefined = default(PortablePair).IsDefined,
        canonical = pair.Value,
        kind = pair.Kind,
        sequence = pair.Sequence.ToString(System.Globalization.CultureInfo.InvariantCulture),
        qualifier = pair.Qualifier,
        roundTrip = PortablePair.Parse(pair.Value) == pair,
        invalidAccepted = PortablePair.TryParse("not-canonical", out _),
        serializedScalar = JsonSerializer.Serialize(pair),
    },
};

var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
var output = Path.GetFullPath(args[0]);
Directory.CreateDirectory(Path.GetDirectoryName(output)!);
File.WriteAllText(output, json.Replace("\r\n", "\n") + "\n", new System.Text.UTF8Encoding(false));
