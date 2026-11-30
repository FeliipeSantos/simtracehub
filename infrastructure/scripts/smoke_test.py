#!/usr/bin/env python3
"""
End-to-end smoke test against a running SimTraceHub API (standard library only).

  python infrastructure/scripts/smoke_test.py [--api http://localhost:5080]

Creates a throwaway user, registers a device, uploads a SYNTHETIC test batch (clearly labelled
simulator "smoke-test"), checks idempotency and waits for the worker to process it.
The data is test data: never present it as real telemetry.
"""
import argparse
import gzip
import hashlib
import json
import math
import sys
import time
import urllib.error
import urllib.request
import uuid
from datetime import datetime, timedelta, timezone


def parse(text):
    try:
        return json.loads(text) if text else None
    except json.JSONDecodeError:
        return text


def call(api, method, path, body=None, token=None, device_key=None, raw=None, headers=None):
    data = raw if raw is not None else (json.dumps(body).encode() if body is not None else None)
    req = urllib.request.Request(api + path, data=data, method=method)
    req.add_header("Content-Type", "application/json")
    if token:
        req.add_header("Authorization", f"Bearer {token}")
    if device_key:
        req.add_header("Authorization", f"Device {device_key}")
    for k, v in (headers or {}).items():
        req.add_header(k, v)
    try:
        with urllib.request.urlopen(req, timeout=30) as r:
            text = r.read().decode()
            return r.status, parse(text)
    except urllib.error.HTTPError as e:
        text = e.read().decode()
        return e.code, parse(text)


def check(cond, msg):
    print(("  OK   " if cond else "  FAIL ") + msg)
    if not cond:
        sys.exit(1)


def synthetic_batch(lap_count=2, hz=20, lap_seconds=60):
    start = datetime.now(timezone.utc) - timedelta(minutes=10)
    samples, laps = [], []
    track_len = 3000.0
    for lap in range(1, lap_count + 1):
        lap_time = lap_seconds + lap * 0.7
        lap_start = start + timedelta(seconds=(lap - 1) * lap_seconds * 1.02)
        n = int(lap_time * hz)
        for i in range(n):
            f = i / n
            speed = 120 + 80 * math.sin(f * 2 * math.pi * 3)
            samples.append({
                "t": (lap_start + timedelta(seconds=i / hz)).isoformat(),
                "lap": lap,
                "distance": round(f * track_len, 2),
                "speed": round(speed, 2),
                "throttle": round(max(0.0, min(1.0, 0.5 + 0.5 * math.sin(f * 6 * math.pi))), 3),
                "brake": round(max(0.0, -math.sin(f * 6 * math.pi)) * 0.8, 3),
                "rpm": round(4000 + speed * 25, 1),
                "gear": int(2 + speed // 50),
                "steering": round(30 * math.sin(f * 10 * math.pi), 2),
                "tyreTemp": {"fl": 80.0, "fr": 81.0, "rl": 78.5, "rr": 79.0},
                "extra": {"fuel": round(40 - lap * 1.2 - f, 3)},
            })
        third = int(lap_time * 1000 / 3)
        laps.append({"lapNumber": lap, "lapTimeMs": int(lap_time * 1000), "isValid": True,
                     "startedAt": lap_start.isoformat(), "sectorTimesMs": [third, third, int(lap_time * 1000) - 2 * third]})
    return {
        "batchId": str(uuid.uuid4()),
        "schemaVersion": 1,
        "session": {"clientSessionId": f"smoke-{uuid.uuid4()}", "simulator": "smoke-test", "track": "test-oval",
                    "car": "test-car", "sessionType": "practice", "startedAt": start.isoformat()},
        "laps": laps,
        "samples": samples,
        "sessionCompleted": True,
    }


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--api", default="http://localhost:5080")
    api = p.parse_args().api.rstrip("/")

    print("Health")
    s, _ = call(api, "GET", "/health/ready")
    check(s == 200, "API ready")

    print("Identity")
    email = f"smoke-{uuid.uuid4().hex[:10]}@example.test"
    s, auth = call(api, "POST", "/api/v1/auth/register", {"email": email, "password": "SmokeTest123", "displayName": "Smoke Test"})
    check(s == 201, f"register -> {s}")
    token = auth["accessToken"]
    s, _ = call(api, "POST", "/api/v1/auth/login", {"email": email, "password": "wrong-password-1"})
    check(s == 401, "wrong password rejected")
    s, refreshed = call(api, "POST", "/api/v1/auth/refresh", {"refreshToken": auth["refreshToken"]})
    check(s == 200 and refreshed["refreshToken"] != auth["refreshToken"], "refresh rotates token")
    # Reuse detection (revoking the token family) is covered by the integration tests with the grace period disabled;
    # here, an immediate parallel refresh falls inside Auth:RefreshReuseGraceSeconds and is accepted.
    s, _ = call(api, "POST", "/api/v1/auth/refresh", {"refreshToken": auth["refreshToken"]})
    check(s == 200, "concurrent refresh within grace period accepted")
    s, _ = call(api, "POST", "/api/v1/auth/logout", {"refreshToken": refreshed["refreshToken"]})
    s, _ = call(api, "POST", "/api/v1/auth/refresh", {"refreshToken": refreshed["refreshToken"]})
    check(s == 401, "refresh after logout rejected")

    print("Devices")
    s, dev = call(api, "POST", "/api/v1/devices/register", {"name": "Smoke rig", "appVersion": "0.0.0-smoke", "platform": "test"},
                  token=token)
    check(s == 201 and dev["deviceKey"].startswith("sth_dev_"), "device registered")
    key = dev["deviceKey"]

    print("Ingestion")
    batch = synthetic_batch()
    body = json.dumps(batch).encode()
    sha = hashlib.sha256(body).hexdigest()
    s, receipt = call(api, "POST", "/api/v1/ingestion/batches", device_key=key, raw=gzip.compress(body),
                      headers={"Content-Encoding": "gzip", "X-Content-SHA256": sha})
    check(s == 201, f"gzip batch accepted -> {s} {receipt if s != 201 else ''}")
    check(receipt["samplesInserted"] == len(batch["samples"]), f"{receipt['samplesInserted']} samples persisted")

    s, again = call(api, "POST", "/api/v1/ingestion/batches", device_key=key, raw=body, headers={"X-Content-SHA256": sha})
    check(s == 200 and again["duplicate"] and again["sessionId"] == receipt["sessionId"], "retry is idempotent")

    tampered = dict(batch, sessionCompleted=False)
    s, _ = call(api, "POST", "/api/v1/ingestion/batches", device_key=key, body=tampered)
    check(s == 409, "same batchId with different payload -> 409")

    s, _ = call(api, "POST", "/api/v1/ingestion/batches", device_key=key, raw=body, headers={"X-Content-SHA256": "0" * 64})
    check(s == 400, "integrity mismatch -> 400")

    print("Worker")
    for _ in range(30):
        s, st = call(api, "GET", f"/api/v1/ingestion/batches/{batch['batchId']}", device_key=key)
        if st and st["status"] == "processed":
            break
        time.sleep(1)
    check(st["status"] == "processed", "batch processed by worker")

    session_id = receipt["sessionId"]
    s, analytics = call(api, "GET", f"/api/v1/analytics/sessions/{session_id}", token=token)
    check(s == 200 and analytics["bestLapMs"] is not None and analytics["maxSpeedKph"] is not None, "session analytics computed")
    s, tel = call(api, "GET", f"/api/v1/sessions/{session_id}/telemetry?lap=1&channels=speed,throttle,brake&maxPoints=200",
                  token=token)
    check(s == 200 and tel["returnedSamples"] <= 200 and tel["totalSamples"] > 200, "telemetry query down-sampled")
    s, laps = call(api, "GET", f"/api/v1/sessions/{session_id}/laps", token=token)
    s, cmp_ = call(api, "GET", f"/api/v1/comparison/laps?lapIds={laps[0]['id']},{laps[1]['id']}&points=100", token=token)
    check(s == 200 and cmp_["axis"] == "distance", "lap comparison")

    print("Isolation")
    s, other = call(api, "POST", "/api/v1/auth/register",
                    {"email": f"smoke-{uuid.uuid4().hex[:10]}@example.test", "password": "SmokeTest123", "displayName": "Other"})
    s, _ = call(api, "GET", f"/api/v1/sessions/{session_id}", token=other["accessToken"])
    check(s == 404, "other user cannot read the session")

    print("Revocation")
    call(api, "POST", f"/api/v1/devices/{dev['device']['id']}/revoke", token=token)
    s, _ = call(api, "POST", "/api/v1/ingestion/batches", device_key=key, body=synthetic_batch(1))
    check(s == 401, "revoked device rejected")

    print("\nAll smoke checks passed.")


if __name__ == "__main__":
    main()
