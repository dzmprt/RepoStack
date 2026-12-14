#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../tests/Integration/TestAll.Aspire"
export REPOSTACK_TEST_ONCE=1
export ASPIRE_ALLOW_UNSECURED_TRANSPORT=true
export ASPNETCORE_URLS=http://127.0.0.1:0
export ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL=http://127.0.0.1:0
report=../TestAll.Tests/TestResults/integration.trx
rm -f "$report"
status=0
dotnet run --no-build || status=$?
test -s "$report"
python3 - "$report" <<'PY'
import sys
import xml.etree.ElementTree as ET
root = ET.parse(sys.argv[1])
counts = root.find('.//{*}Counters').attrib
print('Integration tests:', counts['passed'], '/', counts['total'])
for case in root.findall('.//{*}UnitTestResult'):
    if case.get('outcome') != 'Passed':
        print(case.get('testName'), case.findtext('.//{*}Message'))
if int(counts['total']) == 0 or counts['passed'] != counts['total']:
    sys.exit(1)
PY
exit "$status"
