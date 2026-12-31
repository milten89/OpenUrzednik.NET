# /// script
# requires-python = ">=3.12"
# ///
"""Builds the 7z fixtures of the flat-file tests from the ministry's test JSON (PROVENANCE.md).

Usage: uv run tests/OpenUrzednik.MF.WhiteList.FlatFile.Tests/Fixtures/generate_archives.py [--seven-zip PATH] [--real-day PATH]

Every archive is made by 7-Zip with the switches of the ministry's archive (ADR-0024): `a -t7z -m0=LZMA2 -md=32m -ms=on -mhc=on`,
except `plain-header.7z` (`-mhc=off`, for the fuzz tests) and the archives of other layouts (OTHER_LAYOUTS, #576), which hold the
entries of `valid.7z` packed in other ways. `--real-day` also writes `real-day-headers.bin` from a ministry archive (see
`real_day_headers`).
7-Zip stores the entries sorted by name (the JSON before its `.sha512sum`); an archive that needs another order is made with
temporary names in that order and renamed with `7z rn`, which keeps the order. Each input file gets a fixed modification time, so
the same 7-Zip version writes the same bytes again. Run it from any directory; it writes next to itself and prints each archive's
SHA-256.
"""

import argparse
import hashlib
import os
import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
SOURCE = HERE / "20191121.json"
SOURCE_SHA256 = "1b8a04a2fb033992a0c1f176089d2746890cac804863d00d605ed8dee761afd9"
SWITCHES = ["-t7z", "-m0=LZMA2", "-md=32m", "-ms=on", "-mhc=on"]
# 2019-11-21 00:00:00 UTC, the day of the test data: a fixed time makes the archives reproducible.
MTIME = 1574294400
DAY = "20191121"


def sha512sum(data: bytes, name: str) -> bytes:
    """A line in the format of GNU sha512sum: 128 lowercase hex digits, two spaces, the name."""
    return f"{hashlib.sha512(data).hexdigest()}  {name}\n".encode("ascii")


def active_hashes(json: bytes) -> list[re.Match[bytes]]:
    block = re.search(rb'"skrotyPodatnikowCzynnych"\s*:\s*\[(.*?)\]', json, re.DOTALL)
    if block is None:
        sys.exit("the test JSON has no list of active taxpayers")
    return list(re.finditer(rb'"([0-9a-f]{128})"', block.group(0)))


def replace_active(json: bytes, first: bytes, second: bytes) -> bytes:
    """The JSON with its first two active hashes replaced (same lengths, so offsets stay)."""
    block = re.search(rb'"skrotyPodatnikowCzynnych"\s*:\s*\[', json)
    hashes = active_hashes(json)
    start = block.start()
    out = bytearray(json)
    for match, value in ((hashes[0], first), (hashes[1], second)):
        out[start + match.start(1):start + match.end(1)] = value
    return bytes(out)


# The one archive with other switches: its file list isn't packed, so the fuzz tests change the list itself, not LZMA data.
PLAIN_HEADER = "plain-header"

# The archives of other layouts than the ministry's (#576): valid.7z's entries with these switches instead of `-m0=LZMA2 -md=32m`.
# Only `lzma` has a layout the decoder accepts; the others are refused before SharpCompress reads them.
FIXTURE_PASSWORD = "fixture"
OTHER_LAYOUTS = {
    "lzma": ["-m0=LZMA"],
    "ppmd": ["-m0=PPMd"],
    "bzip2": ["-m0=BZip2"],
    "deflate": ["-m0=Deflate"],
    "copy": ["-m0=Copy"],
    "bcj-lzma": ["-m0=BCJ", "-m1=LZMA"],
    "aes": ["-m0=LZMA2", f"-p{FIXTURE_PASSWORD}", "-mhe=off"],
    "header-encrypted": ["-m0=LZMA2", f"-p{FIXTURE_PASSWORD}", "-mhe=on"],
}

# Synthetic hashes (the SHA-512 of "large-<i>", not the ministry's): enough that the packed JSON spans several LZMA2 chunks.
LARGE_COUNT = 8000


def large_unsorted_json() -> bytes:
    """A JSON in the ministry's layout with LARGE_COUNT active hashes, the first two swapped: the decoder stops at the start."""
    hashes = sorted(hashlib.sha512(f"large-{i}".encode("ascii")).hexdigest() for i in range(LARGE_COUNT))
    hashes[0], hashes[1] = hashes[1], hashes[0]
    active = ",".join(f'"{h}"' for h in hashes)
    return (
        f'{{"naglowek":{{"dataGenerowaniaDanych":"{DAY}","liczbaTransformacji":"5000"}},'
        f'"skrotyPodatnikowCzynnych":[{active}],"skrotyPodatnikowZwolnionych":[],"maski":["XX10205561YYYYXXXXXXXXXXXX"]}}'
    ).encode("ascii")


def variants(json: bytes) -> dict[str, list[tuple[str, bytes]]]:
    """The archives to build: each a list of (entry name, content) in archive order."""
    name = f"{DAY}.json"
    sums = f"{name}.sha512sum"
    hashes = active_hashes(json)
    first, second = hashes[0].group(1), hashes[1].group(1)
    unsorted = replace_active(json, second, first)
    duplicate = replace_active(json, first, first)
    malformed = json[:1000]
    good_sum = sha512sum(json, name)
    wrong_sum = sha512sum(b"not the flat file's JSON", name)
    padded_1024 = good_sum.rstrip(b"\n").ljust(1023, b" ") + b"\n"
    padded_1025 = good_sum.rstrip(b"\n").ljust(1024, b" ") + b"\n"
    other_day = "20191122.json"
    large = large_unsorted_json()
    return {
        "valid": [(name, json), (sums, good_sum)],
        "checksum-first": [(sums, good_sum), (name, json)],
        "unsorted": [(name, unsorted), (sums, sha512sum(unsorted, name))],
        "duplicate": [(name, duplicate), (sums, sha512sum(duplicate, name))],
        "malformed-json": [(name, malformed), (sums, sha512sum(malformed, name))],
        "checksum-missing": [(name, json)],
        "checksum-wrong": [(name, json), (sums, wrong_sum)],
        "checksum-first-wrong": [(sums, wrong_sum), (name, json)],
        "checksum-malformed": [(name, json), (sums, b"not a checksum\n")],
        "checksum-first-malformed": [(sums, b"not a checksum\n"), (name, json)],
        # 7-Zip stores an empty file before the others.
        "checksum-empty": [(sums, b""), (name, json)],
        "checksum-1024": [(name, json), (sums, padded_1024)],
        "checksum-1025": [(name, json), (sums, padded_1025)],
        "extra-entry": [(name, json), (sums, good_sum), ("readme.txt", b"An entry the ministry's archive doesn't have.\n")],
        "two-json": [(name, json), (f"{DAY}.json.json", json)],
        # 13 characters, as long as the JSON's name.
        "wrong-names": [(f"{DAY}.text", json), (f"{DAY}.text.sha512sum", sha512sum(json, f"{DAY}.text"))],
        "only-other": [("readme.txt", b"An entry the ministry's archive doesn't have.\n")],
        "invalid-date-name": [("20191321.json", json), ("20191321.json.sha512sum", sha512sum(json, "20191321.json"))],
        "long-name": [(f"0{DAY}.json", json), (f"0{DAY}.json.sha512sum", sha512sum(json, f"0{DAY}.json"))],
        "another-day": [(other_day, json), (f"{other_day}.sha512sum", sha512sum(json, other_day))],
        PLAIN_HEADER: [(name, json), (sums, good_sum)],
        "large-unsorted": [(name, large), (sums, sha512sum(large, name))],
        **{layout: [(name, json), (sums, good_sum)] for layout in OTHER_LAYOUTS},
    }


def switches_of(variant: str) -> list[str]:
    if variant == PLAIN_HEADER:
        return [*SWITCHES[:-1], "-mhc=off"]
    if variant in OTHER_LAYOUTS:
        return ["-t7z", *OTHER_LAYOUTS[variant], "-ms=on", "-mhc=on"]
    return SWITCHES


def real_day_headers(archive: Path, target: Path) -> None:
    """The headers of a ministry archive without its data: the start header, the packed file list and the next header.

    The file list names the two entries and holds their sizes, times, attributes and CRC-32s; no hash of the JSON. The tests put the
    three parts back at their offsets in a stream of the archive's length (zeros elsewhere), so the layout checks read them as they
    read the real archive.
    """
    with archive.open("rb") as file:
        start = file.read(32)
        next_offset, next_size = int.from_bytes(start[12:20], "little"), int.from_bytes(start[20:28], "little")
        file.seek(32 + next_offset)
        next_header = file.read(next_size)
        if next_header[:2] != b"\x17\x06":
            sys.exit(f"{archive.name}: the next header isn't packed")
        # kEncodedHeader, kPackInfo, the packed stream's position, one stream, kSize, its size.
        position, index = read_number(next_header, 2)
        if next_header[index:index + 2] != b"\x01\x09":
            sys.exit(f"{archive.name}: the next header has more than one packed stream")
        packed_size, _ = read_number(next_header, index + 2)
        file.seek(32 + position)
        packed = file.read(packed_size)
    if position + packed_size != next_offset:
        sys.exit(f"{archive.name}: the packed file list doesn't end where the next header starts")
    target.write_bytes(start + packed + next_header)


def read_number(data: bytes, index: int) -> tuple[int, int]:
    """A 7z number at index: the first byte's leading 1 bits count the bytes that follow (low bytes first); returns it and the next index."""
    first = data[index]
    index += 1
    value = 0
    mask = 0x80
    for count in range(8):
        if first & mask == 0:
            return value | ((first & (mask - 1)) << (8 * count)), index
        value |= data[index] << (8 * count)
        index += 1
        mask >>= 1
    return value, index


def run(seven_zip: str, *args: str, cwd: Path) -> None:
    subprocess.run([seven_zip, *args], cwd=cwd, check=True, stdout=subprocess.DEVNULL, stdin=subprocess.DEVNULL)


def build(seven_zip: str, entries: list[tuple[str, bytes]], target: Path, switches: list[str]) -> None:
    names = [entry_name for entry_name, _ in entries]
    in_order = names == sorted(names)
    with tempfile.TemporaryDirectory() as work:
        work_dir = Path(work)
        # Temporary names that sort in the wanted order, when 7-Zip's own order differs from it.
        files = names if in_order else [f"{i:02d}" for i in range(len(entries))]
        for file, (_, content) in zip(files, entries, strict=True):
            path = work_dir / file
            path.write_bytes(content)
            os.utime(path, (MTIME, MTIME))
        archive = work_dir / "out.7z"
        run(seven_zip, "a", *switches, str(archive), *files, cwd=work_dir)
        if not in_order:
            renames = [part for pair in zip(files, names, strict=True) for part in pair]
            run(seven_zip, "rn", str(archive), *renames, cwd=work_dir)
        # The password of an archive with an encrypted file list, which 7-Zip would otherwise ask for; stdin closed, so it never waits.
        password = [switch for switch in switches if switch.startswith("-p")]
        listing = subprocess.run([seven_zip, "l", "-slt", *password, str(archive)], cwd=work_dir, check=True, capture_output=True, text=True,
                                 stdin=subprocess.DEVNULL).stdout
        # The first "Path = " line is the archive itself.
        stored = [line.removeprefix("Path = ") for line in listing.splitlines() if line.startswith("Path = ")][1:]
        if stored != names:
            sys.exit(f"{target.name}: 7-Zip stored {stored}, expected {names}")
        shutil.copyfile(archive, target)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--seven-zip", default=shutil.which("7z") or r"C:\Program Files\7-Zip\7z.exe", help="the 7-Zip executable")
    parser.add_argument("--real-day", type=Path, help="a ministry archive (yyyymmdd.7z) to write real-day-headers.bin from")
    args = parser.parse_args()
    json = SOURCE.read_bytes()
    if hashlib.sha256(json).hexdigest() != SOURCE_SHA256:
        sys.exit(f"{SOURCE.name} isn't the ministry's file (SHA-256 differs; check .gitattributes keeps it byte for byte)")
    for variant, entries in variants(json).items():
        target = HERE / f"{variant}.7z"
        build(args.seven_zip, entries, target, switches_of(variant))
        print(f"{hashlib.sha256(target.read_bytes()).hexdigest()}  {target.name}")
    if args.real_day is not None:
        target = HERE / "real-day-headers.bin"
        real_day_headers(args.real_day, target)
        print(f"{hashlib.sha256(target.read_bytes()).hexdigest()}  {target.name}")


if __name__ == "__main__":
    main()
