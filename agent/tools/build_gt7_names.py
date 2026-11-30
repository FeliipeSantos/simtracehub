"""Builds backend/SimTraceHub.Infrastructure/Persistence/gt7-names.json from zetetos/gt-telemetry (MIT).

    python build_gt7_names.py <repository folder> <output file>
"""
import glob
import json
import os
import sys
import unicodedata

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from build_gt7_circuits import load  # noqa: E402


def slug(name):
    """Same rules as Codes.Slug in the agent."""
    out = ""
    for c in unicodedata.normalize("NFD", name):
        if unicodedata.category(c) == "Mn":
            continue
        if c.isascii() and c.isalnum():
            out += c.lower()
        elif out and not out.endswith("-"):
            out += "-"
    return out.strip("-")[:64].strip("-")


def main(repo, target):
    cars = {}
    for f in glob.glob(repo + "/pkg/vehicles/inventory/*.json"):
        c = json.load(open(f, encoding="utf-8"))
        if "carId" in c:
            cars[f"car-{c['carId']}"] = f"{c['manufacturer']} {c['model']}".strip()
    tracks = {}
    for name, _ in load(repo + "/data/circuits"):
        for n in (name, name + " (Reverse)"):
            tracks[slug(n)] = n
    with open(target, "w", encoding="utf-8", newline="\n") as o:
        json.dump({"cars": dict(sorted(cars.items())), "tracks": dict(sorted(tracks.items()))}, o, ensure_ascii=False, indent=0)
        o.write("\n")
    print(len(cars), "cars,", len(tracks), "tracks; longest", max(map(len, [*cars.values(), *tracks.values()])))


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
