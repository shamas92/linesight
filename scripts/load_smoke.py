#!/usr/bin/env python3
"""Load smoke test for ProcessLens (standard library only).

Sends a bounded number of GET requests at a fixed concurrency and reports
status counts, latency percentiles and throughput. Exits non-zero when the
error rate exceeds 1% or p95 latency exceeds the threshold. This is a smoke
test, not a benchmark: it catches gross regressions, nothing more.
"""

from __future__ import annotations

import argparse
import math
import sys
import time
import urllib.error
import urllib.request
from collections import Counter
from concurrent.futures import ThreadPoolExecutor

DEFAULT_PATH = (
    "/api/dashboard?equipmentId=all&lotId=all&scenario=normal"
    "&recipe=all&shift=all"
)


def percentile(sorted_values: list[float], pct: float) -> float:
    if not sorted_values:
        return 0.0
    rank = max(1, math.ceil(pct / 100.0 * len(sorted_values)))
    return sorted_values[min(rank, len(sorted_values)) - 1]


def fetch(url: str, timeout: float) -> tuple[int, float]:
    start = time.perf_counter()
    try:
        request = urllib.request.Request(url, headers={"Accept": "application/json"})
        with urllib.request.urlopen(request, timeout=timeout) as response:
            response.read()
            status = response.status
    except urllib.error.HTTPError as error:
        status = error.code
    except Exception:
        status = 0  # connection error / timeout
    return status, (time.perf_counter() - start) * 1000.0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--base-url", default="http://127.0.0.1:5080")
    parser.add_argument("--path", default=DEFAULT_PATH)
    parser.add_argument("--requests", type=int, default=200)
    parser.add_argument("--concurrency", type=int, default=10)
    parser.add_argument("--timeout", type=float, default=10.0)
    parser.add_argument("--p95-threshold-ms", type=float, default=2000.0)
    parser.add_argument("--max-error-rate", type=float, default=0.01)
    args = parser.parse_args()

    if args.requests < 1 or args.concurrency < 1:
        parser.error("--requests and --concurrency must be at least 1")

    url = args.base_url.rstrip("/") + "/" + args.path.lstrip("/")
    started = time.perf_counter()
    with ThreadPoolExecutor(max_workers=args.concurrency) as pool:
        results = list(pool.map(lambda _: fetch(url, args.timeout), range(args.requests)))
    elapsed = time.perf_counter() - started

    statuses = Counter(status for status, _ in results)
    latencies = sorted(latency for _, latency in results)
    errors = sum(count for status, count in statuses.items() if status == 0 or status >= 400)
    error_rate = errors / len(results)
    p50 = percentile(latencies, 50)
    p95 = percentile(latencies, 95)
    slowest = latencies[-1] if latencies else 0.0
    throughput = len(results) / elapsed if elapsed > 0 else 0.0

    print(f"URL: {url}")
    print(f"Requests: {len(results)}  Concurrency: {args.concurrency}")
    print("Status counts: " + ", ".join(
        f"{status or 'conn-error'}={count}" for status, count in sorted(statuses.items())))
    print(f"Latency ms: p50={p50:.1f} p95={p95:.1f} max={slowest:.1f}")
    print(f"Throughput: {throughput:.1f} req/s over {elapsed:.2f}s")
    print(f"Error rate: {error_rate:.2%} (allowed {args.max_error_rate:.2%})")

    failed = False
    if error_rate > args.max_error_rate:
        print("FAIL: error rate above threshold", file=sys.stderr)
        failed = True
    if p95 > args.p95_threshold_ms:
        print(f"FAIL: p95 {p95:.1f}ms above {args.p95_threshold_ms:.0f}ms", file=sys.stderr)
        failed = True
    if not failed:
        print("PASS")
    return 1 if failed else 0


if __name__ == "__main__":
    raise SystemExit(main())
