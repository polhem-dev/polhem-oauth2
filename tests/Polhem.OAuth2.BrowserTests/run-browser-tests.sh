#!/usr/bin/env bash
# Runs the browser tests: publishes the test application, starts the fake provider, which serves the application on a
# second port, and runs the Playwright tests against both. Arguments are passed to `dotnet test`, for example
# --filter "FullyQualifiedName~SignIn_ProviderDeclines".
#
# Environment: PROVIDER_PORT (default 7443) and APP_PORT (default 7444).
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
provider_port="${PROVIDER_PORT:-7443}"
app_port="${APP_PORT:-7444}"
work="$(mktemp -d)"
log="$work/fake-provider.log"

dotnet publish "$root/tests/Polhem.OAuth2.BrowserTests.App/Polhem.OAuth2.BrowserTests.App.csproj" -c Release -o "$work/app" -v quiet
dotnet build "$root/tests/Polhem.OAuth2.FakeProvider/Polhem.OAuth2.FakeProvider.csproj" -c Release -v quiet
dotnet build "$root/tests/Polhem.OAuth2.BrowserTests/Polhem.OAuth2.BrowserTests.csproj" -c Release -v quiet

dotnet run --project "$root/tests/Polhem.OAuth2.FakeProvider/Polhem.OAuth2.FakeProvider.csproj" -c Release --no-build -- \
    --port "$provider_port" --ca-certificate "$work/ca.pem" \
    --browser-app "$work/app/wwwroot" --browser-port "$app_port" > "$log" 2>&1 &
provider=$!
trap 'kill "$provider" 2>/dev/null || true; wait "$provider" 2>/dev/null || true' EXIT

# The fake provider writes the CA certificate once it listens.
for _ in $(seq 1 120); do
    [ -f "$work/ca.pem" ] && break
    kill -0 "$provider" 2>/dev/null || { cat "$log"; exit 1; }
    sleep 1
done
[ -f "$work/ca.pem" ] || { echo "The fake provider did not start."; cat "$log"; exit 1; }

status=0
FAKE_PROVIDER_URL="https://localhost:$provider_port" BROWSER_TEST_APP_URL="https://localhost:$app_port/" \
    dotnet test "$root/tests/Polhem.OAuth2.BrowserTests/Polhem.OAuth2.BrowserTests.csproj" -c Release --no-build "$@" || status=$?

if [ "$status" -ne 0 ]; then
    echo "The log of the fake provider follows."
    cat "$log"
fi
exit "$status"
