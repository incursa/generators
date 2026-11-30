import * as Catalog from "./generated/Examples/PortableCode.catalog.g.mjs";
import * as Decimal from "./generated/Examples/AreaValue.atomic.g.mjs";
import * as Sequence from "./generated/Examples/IntegerSequence.atomic.g.mjs";
import * as Pair from "./generated/Examples/PortablePair.composite.g.mjs";

function assert(condition, message) {
  if (!condition) throw new Error(message);
}

assert(Catalog.parse(" alpha ") === Catalog.Alpha, "catalog parse and alias");
assert(Catalog.format(Catalog.Custom) === "example:CREDITS", "custom canonical identity");
assert(Catalog.tryResolveHistorical("x-alpha") === Catalog.Alpha, "historical lookup");
assert(Catalog.tryResolveAuthorityIdentity("example", "code", "001") === Catalog.Alpha, "authority lookup");
assert(Catalog.replacementOf(Catalog.Legacy) === Catalog.Alpha, "deprecation replacement");
assert(Catalog.search("primary")[0] === Catalog.Alpha, "catalog search");
assert(Catalog.search("prim").length === 0, "catalog search is exact");
assert(Catalog.equals(Catalog.Alpha, Catalog.parse("XAA")) && Catalog.compare(Catalog.Alpha, Catalog.Custom) === -1, "catalog equality and ordering");
assert(Catalog.match(Catalog.Alpha, { Alpha: value => value.value }) === "XAA", "catalog matching");
assert(Catalog.fromJSONText(Catalog.toJSONText(Catalog.Custom)) === Catalog.Custom, "catalog JSON");

const decimal = Decimal.create("12345678901234567890.125");
assert(Decimal.format(decimal) === "12345678901234567890.125", "exact decimal");
assert(Decimal.fromJSONText(Decimal.toJSONText(decimal)) === decimal, "exact decimal JSON");

const sequence = Sequence.create("9007199254740993");
assert(sequence === 9007199254740993n, "bigint lowering");
assert(Sequence.fromJSONText(Sequence.toJSONText(sequence)) === sequence, "bigint JSON");

const pair = Pair.create({ kind: " kind~one ", sequence, qualifier: "" });
assert(pair.value === "1~kind%7Eone~9007199254740993~", "composite canonicalization");
assert(pair.parts.kind === "kind~one" && pair.parts.sequence === sequence, "normalized composite parts");
assert(Pair.parse(pair.value).parts.sequence === sequence, "composite round trip");
assert(Pair.fromJSONText(Pair.toJSONText(pair)).value === pair.value, "composite JSON");

console.log("TypeScript/JavaScript package consumer passed.");
