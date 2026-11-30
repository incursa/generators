import assert from "node:assert/strict";
import fs from "node:fs";

if (process.argv.length !== 5) throw new Error("Expected oracle, C#, and JavaScript report paths.");
const read = value => JSON.parse(fs.readFileSync(value, "utf8"));
const expected = read(process.argv[2]);
const csharp = read(process.argv[3]);
const javascript = read(process.argv[4]);
assert.deepStrictEqual(csharp, expected, "C# result differs from the backend-neutral contract.");
assert.deepStrictEqual(javascript, expected, "JavaScript result differs from the backend-neutral contract.");
assert.deepStrictEqual(csharp, javascript, "Backend semantic results differ.");
console.log("Cross-backend semantic conformance passed (C# and JavaScript)." );
