import fs from "node:fs";
import path from "node:path";
import * as Catalog from "./generated/Examples/PortableCode.catalog.g.mjs";
import * as TextValue from "./generated/Examples/PortableValue.atomic.g.mjs";
import * as DecimalValue from "./generated/Examples/AreaValue.atomic.g.mjs";
import * as Sequence from "./generated/Examples/IntegerSequence.atomic.g.mjs";
import * as BooleanValue from "./generated/Examples/BooleanFlag.atomic.g.mjs";
import * as GuidValue from "./generated/Examples/GuidToken.atomic.g.mjs";
import * as DurationValue from "./generated/Examples/DurationValue.atomic.g.mjs";
import * as Pair from "./generated/Examples/PortablePair.composite.g.mjs";

if (process.argv.length !== 3) throw new Error("Expected one output path.");

const parseCatalog = input => {
  const value = Catalog.tryParse(input);
  return { input, success: value !== undefined, canonical: value?.value ?? null };
};

const decimalValue = DecimalValue.create("12345678901234567890.125");
const sequence = Sequence.create("9007199254740993");
const pair = Pair.create({ kind: " kind~one ", sequence, qualifier: "" });
const report = {
  contractVersion: "1.0",
  catalog: {
    defaultIsDefined: Catalog.isDefined(undefined),
    identities: Catalog.allValues.map(value => value.value),
    parse: [parseCatalog(" alpha "), parseCatalog("example:credits"), parseCatalog("X-ALPHA"), parseCatalog("undeclared")],
    historicalIdentity: Catalog.tryResolveHistorical("x-alpha").value,
    authorityIdentity: Catalog.tryResolveAuthorityIdentity("example", "code", "001").value,
    searchIdentity: Catalog.search("primary")[0].value,
    orderedIdentities: [...Catalog.allValues].sort(Catalog.compare).map(value => value.value),
    customSerializedScalar: Catalog.toJSONText(Catalog.Custom),
    metadata: {
      identity: Catalog.Alpha.value,
      displayName: Catalog.Alpha.displayName,
      numericCode: String(Catalog.Alpha.numericCode),
      minorUnit: String(Catalog.Alpha.minorUnit),
      standard: Catalog.Alpha.standard,
      authority: Catalog.Alpha.authority,
      source: Catalog.Alpha.sources[0],
      legacyDeprecated: Catalog.Legacy.isDeprecated,
      legacyReplacement: Catalog.replacementOf(Catalog.Legacy).value,
      unknown: Catalog.Unknown.isUnknown,
    },
  },
  atomic: {
    defaultIsDefined: TextValue.defaultValue !== undefined,
    normalizedString: TextValue.create(" abc "),
    invalidStringAccepted: TextValue.tryCreate("1") !== undefined,
    orderedStrings: [TextValue.create("XYZ"), TextValue.create("ABC")].sort(TextValue.compare),
    exactDecimal: DecimalValue.format(decimalValue),
    negativeDecimalAccepted: DecimalValue.tryCreate("-1") !== undefined,
    wideInteger: Sequence.format(sequence),
    zeroIntegerAccepted: Sequence.tryCreate(0n) !== undefined,
    boolean: BooleanValue.format(BooleanValue.create(true)),
    guid: GuidValue.format(GuidValue.parse("12345678-1234-1234-1234-123456789abc")),
    duration: DurationValue.format(DurationValue.parse("01:02:03")),
  },
  composite: {
    defaultIsDefined: Pair.tryParse(undefined) !== undefined,
    canonical: pair.value,
    kind: pair.parts.kind,
    sequence: String(pair.parts.sequence),
    qualifier: pair.parts.qualifier,
    roundTrip: Pair.equals(Pair.parse(pair.value), pair),
    invalidAccepted: Pair.tryParse("not-canonical") !== undefined,
    serializedScalar: Pair.toJSONText(pair),
  },
};

const output = path.resolve(process.argv[2]);
fs.mkdirSync(path.dirname(output), { recursive: true });
fs.writeFileSync(output, JSON.stringify(report, null, 2) + "\n", "utf8");
