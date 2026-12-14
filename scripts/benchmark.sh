#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../tests/Integration"
export REPOSTACK_BENCHMARK=1
export ASPIRE_ALLOW_UNSECURED_TRANSPORT=true
export ASPNETCORE_URLS=http://127.0.0.1:0
export ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL=http://127.0.0.1:0
dotnet build TestAll.Benchmarks -c Release
dotnet build TestAll.Web
dotnet build TestAll.Aspire
report=TestAll.Benchmarks/bin/benchmark.md
rm -f "$report" "$report.partial"
status=0
dotnet run --project TestAll.Aspire --no-build || status=$?
if [[ -f "$report" ]]; then
    cat "$report"
else
    if [[ -f "$report.partial" ]]; then cat "$report.partial" >&2; fi
    echo "Benchmark did not finish" >&2
    exit 1
fi
exit "$status"
