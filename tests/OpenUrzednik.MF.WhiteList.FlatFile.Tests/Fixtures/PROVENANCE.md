# Flat-file fixtures: provenance

The 7z archives in this folder are test fixtures of `OpenUrzednik.MF.WhiteList.FlatFile` (issue #449, ADR-0024, ADR-0027). They are built by `generate_archives.py` from one file the Ministry of Finance publishes for testing, except `large-unsorted.7z`, whose JSON the script makes up.

## Source

| | |
|---|---|
| File | `20191121.json`, kept byte for byte (`.gitattributes` turns off line-ending conversion; the file mixes CRLF and LF) |
| Published on | the ministry's flat-file page, <https://www.gov.pl/web/kas/plik-plaski>, attachment "20191121.json" |
| URL | <https://www.gov.pl/attachment/048438fc-c7e7-4cf5-94b1-45eb86958427> |
| Fetched | 2026-12-13 |
| Size | 2,818 bytes |
| SHA-256 | `1b8a04a2fb033992a0c1f176089d2746890cac804863d00d605ed8dee761afd9` (the generator checks it) |
| Content | header date `20191121`, `liczbaTransformacji` `"5000"`, 15 active and 2 exempt hashes, 1 mask (`XX10205561YYYYXXXXXXXXXXXX`) |

The page also publishes the 17 test pairs (`dane_testowe.txt`, <https://www.gov.pl/attachment/7c2ce944-fc0c-4785-bf4b-59649be6f84d>) and a copy of the same JSON named `20260930.json` (<https://www.gov.pl/attachment/5c659533-5642-40bb-93f5-86b94153ddf9>), whose lists and mask are identical but whose header says `20260907`. Checked on 2026-12-13 with the hash chain of ADR-0027 (`date + NIP + account`, 5,000 rounds of lowercase hex SHA-512): 14 of the 17 pairs give a hash of `20191121.json` with the date `20191121` (12 active, 2 exempt), none with `20260907` or `20260930`. The other three are accounts at bank `10205561`, the bank of the file's one mask; whether the mask matches them wasn't checked here. So the fixtures use `20191121.json` and its date, as ADR-0027 says.

The 17 pairs aren't kept as a file: `MinistryTestPairs.cs` (in the test project's root) lists them with the status each one gets, checked on 2026-12-23 (#322). The three pairs at bank `10205561` match the file's mask (the mask's `Y` digits taken from the account, its `X` kept): all three are active through a virtual account. Their account numbers fail the NRB check-digit test, so `WhiteListFlatFileVerifier` checks only an account's format (26 digits, ADR-0027), and the tests check all 17 pairs end to end through the verifier, as well as through the mask candidates and the hash chain.

## Archives

Made with 7-Zip 26.06 (x64, 2026-11-06) on Windows, with the switches of the ministry's archive (ADR-0024): `7z a -t7z -m0=LZMA2 -md=32m -ms=on -mhc=on`. Each input file gets the modification time 2019-11-21 00:00:00 UTC, so the same 7-Zip version writes the same bytes again. On inputs this small 7-Zip shrinks the dictionary to fit (`LZMA2:12` in `7z l -slt`); the real archive keeps 32 MB.

7-Zip stores entries sorted by name, so the JSON comes before its `.sha512sum`. The archives that need another order are made with temporary names in that order and renamed with `7z rn`, which keeps the order; the generator checks each archive's order with `7z l -slt`. The order inside the ministry's real archive wasn't checked: its server ignores range requests, so reading the file list means downloading all 250 MB. The decoder accepts either order.

| Archive | Entries (in archive order) | What it tests |
|---|---|---|
| `valid.7z` | `20191121.json`, `20191121.json.sha512sum` | the ministry's layout |
| `checksum-first.7z` | the same, `.sha512sum` first | the other order |
| `unsorted.7z` | the JSON with its first two active hashes swapped, its checksum | a list out of order |
| `duplicate.7z` | the JSON with its second active hash replaced by the first, its checksum | a duplicate |
| `malformed-json.7z` | the JSON's first 1,000 bytes, their checksum | JSON that can't be read |
| `checksum-missing.7z` | the JSON alone | no `.sha512sum` |
| `checksum-wrong.7z`, `checksum-first-wrong.7z` | the JSON, the checksum of `not the flat file's JSON` (in both orders) | a checksum mismatch |
| `checksum-malformed.7z` | the JSON, `not a checksum` | a `.sha512sum` without a checksum |
| `checksum-first-malformed.7z` | `not a checksum`, then the JSON | a `.sha512sum` without a checksum before the JSON, which isn't decoded then |
| `checksum-empty.7z` | an empty `.sha512sum`, the JSON (7-Zip stores an empty file first) | an empty `.sha512sum` |
| `checksum-1024.7z`, `checksum-1025.7z` | the JSON, its checksum line padded with spaces to 1,024 or 1,025 bytes | the 1 KiB limit |
| `extra-entry.7z` | the JSON, its checksum, `readme.txt` | a third entry |
| `two-json.7z` | `20191121.json`, `20191121.json.json` | a second entry that isn't the checksum |
| `wrong-names.7z` | `20191121.text`, `20191121.text.sha512sum` | names of 13 characters without `.json` |
| `only-other.7z` | `readme.txt` | no JSON |
| `invalid-date-name.7z` | `20191321.json`, its `.sha512sum` | a name that isn't a date |
| `long-name.7z` | `020191121.json`, its `.sha512sum` | a name with nine digits |
| `another-day.7z` | `20191122.json`, its `.sha512sum` (the same JSON) | an archive of another day |
| `plain-header.7z` | as `valid.7z`, but made with `-mhc=off` | a file list that isn't packed, which the layout check refuses (#576); a seed for the fuzz tests, which pack its changed file list again so it reaches SharpCompress's header parser |
| `large-unsorted.7z` | a synthetic JSON of 1 MB (8,000 active hashes, each the SHA-512 of `large-<i>`, not the ministry's data; the first two swapped), its checksum | an error early in a JSON that spans several LZMA2 chunks (541 KB packed): the decoder stops without decompressing the rest |

The archives of other layouts (#576) hold the entries of `valid.7z` packed with other switches instead of `-m0=LZMA2 -md=32m` (the rest as above). The decoder refuses them unless `WhiteListFlatFileOptions.AcceptOtherArchiveLayouts` is set (`ArchiveDecoderTest.DecodeAsync_OtherLayout`):

| Archive | Switches | What it tests |
|---|---|---|
| `lzma.7z` | `-m0=LZMA` | LZMA instead of LZMA2, accepted |
| `ppmd.7z`, `bzip2.7z`, `deflate.7z` | `-m0=PPMd`, `-m0=BZip2`, `-m0=Deflate` | data packed with another method |
| `copy.7z` | `-m0=Copy` | a packed stream per entry |
| `bcj-lzma.7z` | `-m0=BCJ -m1=LZMA` | a folder of two coders |
| `aes.7z` | `-m0=LZMA2 -pfixture -mhe=off` | encrypted data (AES and LZMA2, two coders) |
| `header-encrypted.7z` | `-m0=LZMA2 -pfixture -mhe=on` | an encrypted file list: a packed header of two coders, an error whatever the options |

`aes.7z` and `header-encrypted.7z` differ on each run: 7-Zip draws a new AES salt and IV.

Truncated archives and other damage are made by the tests from `valid.7z` and `plain-header.7z` (`ArchiveDecoderTest`).

## The ministry's archive headers

`real-day-headers.bin` (195 bytes) holds the headers of the ministry's archive of 14.12.2026, without its data, for the layout check's tests (#576, `RealDayArchive`): the start header (32 bytes), the packed file list (127 bytes) and the next header (36 bytes). The tests put them back at their offsets in a stream of the archive's length, zeros elsewhere.

| | |
|---|---|
| Source | `20261214.7z`, the ministry's flat file of 14.12.2026, from `https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z`, kept in the benchmarks' real cache (`prepare --real`, `benchmarks/README.md`) |
| Fetched | 2026-12-14 |
| Archive size | 249,743,096 bytes; 7z version 0.4 |
| Written by | `generate_archives.py --real-day PATH` |
| SHA-256 | `aaea4211a4aad6e000aa2011ba00fe2cf6cf5ea00fed66008ffe8ad65d13d797` |
| Content | the file list names the two entries (`20261214.json`, `20261214.json.sha512sum`) and holds their sizes, times, attributes and CRC-32s; no SHA-512 hash of the flat file's data |

## Regenerating

```bash
uv run tests/OpenUrzednik.MF.WhiteList.FlatFile.Tests/Fixtures/generate_archives.py [--seven-zip PATH] [--real-day PATH]
```

Another 7-Zip version may write other bytes. The tests that change bytes at fixed positions (`DecodeAsync_DamagedData…`, `DecodeAsync_DamagedHeader…`, `DecodeAsync_Pipelined_DamagedChecksumEntry…`) then need new positions: fuzz the new fixture as `DecodeAsync_RandomlyDamaged…` does and pick a change that ends in each pinned exception. `DecodeAsync_EntryCrcMismatch…` flips the entries' CRCs in `plain-header.7z`'s file list: the two 4-byte values after `kCRC` (`0A 01`) in its `kSubStreamsInfo`.

## SHA-512 test vectors

`SHA512-CAVP-subset.rsp` holds 23 of NIST's CAVP SHA-512 test vectors for byte-oriented implementations, for the managed SHA-512 of the hash chain (`FusedSha512`, #477; `FusedSha512Test`) and the multi-buffer one of the mask candidates (`MultiBufferSha512`, #478; `MultiBufferSha512Test`, the messages of up to 111 bytes). The entries are copied unchanged, line endings aside.

| | |
|---|---|
| Source | NIST, Cryptographic Algorithm Validation Program, Secure Hashing: <https://csrc.nist.gov/projects/cryptographic-algorithm-validation-program/secure-hashing> |
| URL | <https://csrc.nist.gov/CSRC/media/Projects/Cryptographic-Algorithm-Validation-Program/documents/shs/shabytetestvectors.zip> |
| Fetched | 2026-12-26 |
| SHA-256 of the zip | `929ef80b7b3418aca026643f6f248815913b60e01741a44bba9e118067f4c9b8` |
| Files | `SHA512ShortMsg.rsp` and `SHA512LongMsg.rsp` (CAVS 11.0, generated on 15.03.2011) |
| License | a work of the US government, not subject to copyright in the United States (17 U.S.C. § 105; [NIST's copyright notice](https://www.nist.gov/oism/copyrights)) |

The subset covers each side of the places where SHA-512 code goes wrong: from `SHA512ShortMsg.rsp` the messages of 0, 1, 2, 3, 55, 56, 63, 64, 65, 110, 111, 112, 113, 119, 120, 126, 127 and 128 bytes (up to 111 bytes the padding fits the last block, from 112 on it takes a second one); from `SHA512LongMsg.rsp` those of 227, 623, 1,019, 1,910 and 2,801 bytes, several blocks with a last part of 99, 111, 123, 118 and 113 bytes. The tests also run FIPS 180-4's examples and compare the implementation with the BCL's SHA-512 on random messages and on the block boundaries.
