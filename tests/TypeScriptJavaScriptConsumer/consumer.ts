import * as Catalog from "./generated/Examples/PortableCode.catalog.g.mjs";
import * as Decimal from "./generated/Examples/AreaValue.atomic.g.mjs";
import * as Sequence from "./generated/Examples/IntegerSequence.atomic.g.mjs";
import * as Pair from "./generated/Examples/PortablePair.composite.g.mjs";

const alpha: Catalog.PortableCode = Catalog.parse(" alpha ");
const all: readonly Catalog.PortableCode[] = Catalog.allValues;
const exactDecimal: Decimal.AreaValue = Decimal.create("12345678901234567890.125");
const exactInteger: Sequence.IntegerSequence = Sequence.create("9007199254740993");
const pair: Pair.PortablePair = Pair.create({ kind: "kind~one", sequence: exactInteger, qualifier: "" });
const matched: string = Catalog.match(alpha, {
  Alpha: value => value.value,
  Custom: value => value.value,
  Legacy: value => value.value,
  Unknown: value => value.value,
});

if (!Catalog.isDefined(alpha) || all.length === 0) throw new Error("catalog typing");
if (Decimal.format(exactDecimal) !== "12345678901234567890.125") throw new Error("decimal typing");
if (Sequence.format(exactInteger) !== "9007199254740993") throw new Error("integer typing");
if (Pair.parse(Pair.format(pair)).parts.sequence !== exactInteger) throw new Error("composite typing");
if (matched !== "XAA") throw new Error("catalog matching typing");
