#!/usr/bin/env python3
"""
Development helper: uploads SYNTHETIC test sessions with a device key, emulating SimTraceHub Desktop.

  python infrastructure/scripts/send_test_batches.py --key sth_dev_... [--api http://localhost:5080] [--sessions 2] [--laps 5]

Data is clearly labelled (simulator "smoke-test", track "test-oval") and must never be presented as real telemetry.
Each session is split into several batches (one per lap) to exercise the batching path.
"""
import argparse
import gzip
import hashlib
import json
import os
import sys
import uuid
from datetime import datetime, timedelta, timezone

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from smoke_test import call, synthetic_batch  # noqa: E402


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--api", default="http://localhost:5080")
    p.add_argument("--key", required=True, help="device key from the Devices page")
    p.add_argument("--sessions", type=int, default=2)
    p.add_argument("--laps", type=int, default=5)
    a = p.parse_args()

    for s in range(a.sessions):
        full = synthetic_batch(lap_count=a.laps)
        start = datetime.now(timezone.utc) - timedelta(days=a.sessions - s, minutes=30)
        shift = start - datetime.fromisoformat(full["session"]["startedAt"])
        full["session"]["startedAt"] = start.isoformat()
        for smp in full["samples"]:
            smp["t"] = (datetime.fromisoformat(smp["t"]) + shift).isoformat()
        for lap in full["laps"]:
            lap["startedAt"] = (datetime.fromisoformat(lap["startedAt"]) + shift).isoformat()
            # vary lap times a little so analytics have something to show
            lap["lapTimeMs"] += (hash((s, lap["lapNumber"])) % 1500) - 750
            lap["isValid"] = lap["lapNumber"] != 3

        for i, lap in enumerate(full["laps"]):
            batch = {
                "batchId": str(uuid.uuid4()),
                "schemaVersion": 1,
                "session": full["session"],
                "laps": [lap],
                "samples": [x for x in full["samples"] if x["lap"] == lap["lapNumber"]],
                "sessionCompleted": i == len(full["laps"]) - 1,
            }
            body = json.dumps(batch).encode()
            status, receipt = call(a.api, "POST", "/api/v1/ingestion/batches", device_key=a.key, raw=gzip.compress(body),
                                   headers={"Content-Encoding": "gzip", "X-Content-SHA256": hashlib.sha256(body).hexdigest(),
                                            "X-App-Version": "0.0.0-dev-script"})
            if status not in (200, 201):
                print(f"Batch failed ({status}): {receipt}")
                sys.exit(1)
        print(f"Session {s + 1}: {a.laps} laps sent -> {receipt['sessionId']}")


if __name__ == "__main__":
    main()
