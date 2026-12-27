#!/usr/bin/env python3
"""The hardware survey's table (docs/dev/hardware-survey.md): the new answers of the form, checked, added to the repository's.

    survey_table.py ANSWERS.csv docs/survey

ANSWERS.csv: the form's sheet, published as CSV: when an answer came, then the speed test's results (JSON). Anybody can write to a
form: only what a speed test can have written is kept, each value checked, and the day alone of when it came. Writes results.csv,
which holds every answer, and README.md, the table to read.
"""
import csv
import hashlib
import json
import math
import re
import sys
from datetime import datetime
from pathlib import Path

PLACES, OPTIONS = ("village", "swamp", "palace"), ("default", "fast", "hd")
TEXTS = {"triforge": 40, "system": 100, "architecture": 12, "device": 60, "processor": 80, "coreSpeeds": 80, "graphics": 160,
         "screen": 16, "window": 16, "picture": 16}
NUMBERS = {"cores": 512, "memoryGB": 4096, "mods": 1000}
MEASURES = {"fps": 1000, "speed": 1000, "slowest": 60000, "worst": 60000, "pauses": 10000, "game": 60000, "draw": 60000, "whole": 60000}
COLUMNS = ["id", "day", *TEXTS, *NUMBERS, *(f"{p}.{o}.{m}" for p in PLACES for o in OPTIONS for m in MEASURES)]


class Refused(ValueError):
    pass


def text(value, longest):
    if not isinstance(value, str) or len(value) > longest:
        raise Refused("a text")
    if re.search(r"https?:|www\.|[^\w .,;:()\[\]/@+#&'*®™°-]", value):
        raise Refused(f"what no device says: {value!r}")
    return value.strip().lstrip("=+-@")   # (a spreadsheet takes those for a formula)


def number(value, most):
    if isinstance(value, bool) or not isinstance(value, (int, float)) or not math.isfinite(value) or not 0 <= value <= most:
        raise Refused(f"a number: {value!r}")
    return value


def day_of(when):
    for form in ("%m/%d/%Y", "%Y-%m-%d", "%d/%m/%Y", "%Y/%m/%d"):
        try:
            return datetime.strptime(when.split()[0], form).strftime("%Y-%m-%d")
        except (ValueError, IndexError):
            pass
    raise Refused("a day")


def row_of(when, answer):
    if len(answer) > 16384:
        raise Refused("its size")
    try:
        a = json.loads(answer)
    except (ValueError, RecursionError):
        raise Refused("not JSON") from None
    if not isinstance(a, dict) or a.get("survey") != 1 or not isinstance(a.get("device"), dict) or not isinstance(a.get("results"), list):
        raise Refused("not a speed test")
    d = a["device"]
    row = {"id": hashlib.sha256(f"{when}\n{answer}".encode()).hexdigest()[:12], "day": day_of(when)}
    row.update({k: text(d.get(k), longest) for k, longest in TEXTS.items()})
    row.update({k: number(d.get(k), most) for k, most in NUMBERS.items()})
    seen = set()
    for r in a["results"]:
        if not isinstance(r, dict) or r.get("place") not in PLACES or r.get("options") not in OPTIONS:
            raise Refused("a part")
        part = f"{r['place']}.{r['options']}"
        seen.add(part)
        row.update({f"{part}.{m}": number(r.get(m), most) for m, most in MEASURES.items()})
    if len(seen) != len(PLACES) * len(OPTIONS):
        raise Refused("some parts only")
    return row


def verdict(row, options):
    """The game's own words (SpeedTestScreen.Verdict): a set of options is as good as its worst place."""
    def all_of(m):
        return [float(row[f"{p}.{options}.{m}"]) for p in PLACES]
    fps, speed, pauses = min(all_of("fps")), min(all_of("speed")), int(sum(all_of("pauses")))
    word = "Full speed" if fps >= 57 and speed >= 98 and pauses == 0 else "Playable" if fps >= 40 and speed >= 90 else "Too slow"
    return f"{word} ({fps:.0f}, {pauses})"


def cell(value):
    return re.sub(r"([\\|*_\[\]<>`#@])", r"\\\1", str(value))


def page(rows):
    lines = ["# Hardware survey", "",
             "How well Triforge runs on the players' devices, from the speed tests that they chose to share (options, SYSTEM).",
             "In brackets: the pictures a second in the worst place, of 60, and the long pauses. All of it: [results.csv](results.csv).", "",
             f"{len(rows)} speed test{'' if len(rows) == 1 else 's'}. Made by `tools/scripts/survey_table.py`, not by hand.", "",
             "| Device | Processor | Memory | Graphics | System | Triforge | Mods | Default options | Fast renderer | All HD effects |",
             "|---|---|---|---|---|---|---|---|---|---|"]
    for r in sorted(rows, key=lambda r: (not r["device"], r["device"].lower(), r["processor"].lower(), r["day"])):
        lines.append("| " + " | ".join(cell(x) for x in (
            r["device"] or "Computer", f"{r['processor']}, {r['cores']} cores", f"{r['memoryGB']} GB", r["graphics"], r["system"], r["triforge"], r["mods"],
            *(verdict(r, o) for o in OPTIONS))) + " |")
    return "\n".join(lines) + "\n"


def main(answers, folder):
    folder = Path(folder)
    kept = folder / "results.csv"
    rows = {}
    if kept.exists():
        with kept.open(encoding="utf-8", newline="") as f:
            rows = {r["id"]: r for r in csv.DictReader(f)}
    added = refused = 0
    csv.field_size_limit(1 << 20)
    with open(answers, encoding="utf-8", newline="") as f:
        lines = csv.reader(f)
        next(lines, None)   # (the questions)
        for line in lines:
            try:
                if len(line) < 2:
                    raise Refused("an empty line")
                row = row_of(line[0], line[1])
            except Refused as why:
                refused += 1
                print(f"refused: {why}")
                continue
            if row["id"] not in rows:
                rows[row["id"]] = row
                added += 1
    if added:
        folder.mkdir(parents=True, exist_ok=True)
        with kept.open("w", encoding="utf-8", newline="") as f:
            out = csv.DictWriter(f, COLUMNS, lineterminator="\n")
            out.writeheader()
            out.writerows(rows.values())
        (folder / "README.md").write_text(page(list(rows.values())), encoding="utf-8")
    print(f"{added} added, {refused} refused, {len(rows)} in all")


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    main(*sys.argv[1:])
