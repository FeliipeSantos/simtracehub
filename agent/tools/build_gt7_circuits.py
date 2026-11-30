"""Builds src/SimTraceHub.Agent.Core/Sources/Gt7/circuits.bin from the circuit files of zetetos/gt-telemetry (MIT).

    python build_gt7_circuits.py <folder with data/circuits/*.json> <output file>

Format (little-endian): int32 count; per circuit: byte name length, UTF-8 name, uint16 points, points × (int16 x, int16 z)
in half metres, about 10 m apart, in driving order.
"""
import glob
import json
import math
import struct
import sys

SPACING = 10
# Spelling fixes and shorter names.
NAMES = {
    "24 Heures du Mans race track": "Circuit de la Sarthe",
    "24 Heures du Mans race track, no chicane": "Circuit de la Sarthe - No Chicane",
    "Circuit Giles-Villeneuve": "Circuit Gilles-Villeneuve",
    "Autodromo Nazionale Monza No Chicane": "Autodromo Nazionale Monza - No Chicane",
    "BB Raceway": "Broad Bean Raceway",
    "Circuit de Barcelona-Catalunya GP Layout": "Circuit de Barcelona-Catalunya - GP",
    "Circuit de Barcelona-Catalunya GP Layout No Chicane": "Circuit de Barcelona-Catalunya - GP No Chicane",
    "Circuit de Barcelona-Catalunya National Layout": "Circuit de Barcelona-Catalunya - National",
    "Circuit de Barcelona-Catalunya Rallycross Layout": "Circuit de Barcelona-Catalunya - Rallycross",
    "Circuit de Saint-Croix - A": "Circuit de Sainte-Croix - A",
    "Circuit de Saint-Croix - B": "Circuit de Sainte-Croix - B",
    "Circuit de Saint-Croix - C": "Circuit de Sainte-Croix - C",
    "Fishermans Ranch": "Fisherman's Ranch",
    "Nürburgring Nordeschleife": "Nürburgring Nordschleife",
    "Spa 24h layout": "Circuit de Spa-Francorchamps - 24h",
    "Willow Springs International Raceway: Big Willow": "Willow Springs - Big Willow",
    "Willow Springs International Raceway: Horse Thief Mile": "Willow Springs - Horse Thief Mile",
    "Willow Springs International Raceway: Streets of Willow Springs": "Willow Springs - Streets of Willow Springs",
}


def load(folder):
    out = []
    for f in sorted(glob.glob(folder + "/*.json")):
        d = json.load(open(f, encoding="utf-8"))
        pts, last = [], None
        for p in d["coordinates"]["circuit"]:
            q = (p["x"], p["z"])
            if last is None or math.dist(last, q) >= SPACING:
                pts.append(q)
                last = q
        out.append((NAMES.get(d["variationName"], d["variationName"]), pts))
    return sorted(out)


def main(folder, target):
    circuits = load(folder)
    assert len({n for n, _ in circuits}) == len(circuits)
    with open(target, "wb") as o:
        o.write(struct.pack("<i", len(circuits)))
        for name, pts in circuits:
            raw = name.encode()
            o.write(struct.pack("<B", len(raw)) + raw + struct.pack("<H", len(pts)))
            for x, z in pts:
                o.write(struct.pack("<hh", round(x * 2), round(z * 2)))
    print(f"{len(circuits)} circuits, {sum(len(p) for _, p in circuits)} points")


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
