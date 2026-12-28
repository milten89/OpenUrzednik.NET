# 2026-12-28: the block table's hash and the validator's checksum

The run behind two choices of [#506](https://github.com/milten89/OpenUrzednik.NET/issues/506) in [ADR-0027](../../adr/0027-white-list-flat-file-storage-and-lookup.md). The block table uses XXH3-64, not CRC-32C, and the binary day file's checksum is XXH128, not SHA-256 ([#486](https://github.com/milten89/OpenUrzednik.NET/issues/486)). The benchmark project and its commands are described in [`benchmarks/README.md`](../../../benchmarks/README.md).

## Environment

- Machine: AMD Ryzen AI 9 HX 370 (Zen 5: AVX2 and AVX-512), 12 cores, 24 logical processors. No other benchmark or build ran during the runs.
- Windows 11 (10.0.26300.10253), .NET SDK 11.0.101, .NET 10.0.16.
- Data: the real day 2026-12-14, as in the [#362 run](../2026-12-14-flat-file-storage/README.md). The binary day file is 237.7 MB with #506's block table and 237.3 MB without it. The data set stays in the local cache and isn't committed.
- Code: branch `feature/506-block-checksums` at `de4491a`, and `develop` at `52fc176` for the validator before #506.

## Files

- `OpenUrzednik.Benchmarks.Alternatives.Integrity.BlockHashAlternatives-report-github.md` and `-report-full-compressed.json`: the hashes of one block, at 4, 16 and 64 KiB.
- `OpenUrzednik.Benchmarks.Benchmarks.BinaryValidatorBenchmarks-report-github.md`: `BinaryDayValidator` over the whole file on the branch (XXH128 and the block table).
- `develop/OpenUrzednik.Benchmarks.Benchmarks.BinaryValidatorBenchmarks-report-github.md`: the same on `develop` (SHA-256).

## Commands

From `benchmarks/`, with the .NET 11 SDK (`benchmarks/global.json`), on 28.12.2026. Each worktree used its own cache, prepared from the same archive (`prepare --real --date 2026-12-14 --cache <dir>`), because the two versions write different day files.

```bash
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --data real --job short \
  --exporters json markdown --filter '*BlockHashAlternatives*' '*BinaryValidatorBenchmarks*'    # the branch
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --data real --job short \
  --exporters json markdown --filter '*BinaryValidatorBenchmarks*'                               # develop
```

`--job short` is one launch of 3 iterations after 3 warm-ups, so the error columns are wide; the numbers are for a choice, not to publish as the package's speed (`--job medium` for that). Times are means.

## Block hash, per block (.NET 10)

| Hash | 4 KiB | 16 KiB | 64 KiB | MB/s at 4 KiB |
|---|--:|--:|--:|--:|
| XXH3-64 (`XxHash3.HashToUInt64`, the table's) | 141 ns | 438 ns | 1,592 ns | 29,040 |
| XXH128 (`XxHash128`) | 130 ns | 441 ns | 1,311 ns | 31,563 |
| CRC-32C (`Crc32.HashToUInt32(Crc32ParameterSet.Crc32C, …)`, System.IO.Hashing 11) | 256 ns | 943 ns | 3,909 ns | 16,006 |
| CRC-32C (`BitOperations.Crc32C`, the #505 prototype) | 344 ns | 1,453 ns | 5,946 ns | 11,893 |
| CRC-32 (`Crc32.HashToUInt32`) | 248 ns | 971 ns | 4,097 ns | 16,522 |

XXH3-64 checks a 4 KiB block in about 55% of the time of System.IO.Hashing's CRC-32C, and its 64 bits let less random damage through than CRC-32C's 32. The 4 bytes CRC-32C saves per block would shrink the table from about 0.45 MB to 0.23 MB in a 237 MB file. XXH128 is as fast, but its 16 bytes per block would double the table for no gain at this size. The table stays XXH3-64.

## Whole check of a binary day file (`BinaryDayValidator`, .NET 10)

| Version | Unbuffered | 80 KiB buffer |
|---|--:|--:|
| `develop` (SHA-256 of the content) | 232.0 ms | 250.3 ms |
| #506 (XXH3-64 per block and XXH128 of the header and the table) | 61.9 ms | 63.6 ms |

The whole check (header, both lists' sort order, both indexes, masks, checksums) takes about a quarter of its time on `develop`. The checksum is unkeyed in both versions, so it shows corruption and not a deliberate change (ADR-0027): SHA-256 bought nothing here that XXH128 doesn't.
