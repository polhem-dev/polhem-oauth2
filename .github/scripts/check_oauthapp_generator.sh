#!/usr/bin/env bash
# Checks the generator that writes the settings OAuthMaui and OAuthBrowser carry (samples/Shared/build/GenerateOAuthApp.cs):
# settings with a client secret in every client section must produce output without one, and a copy of the generator
# whose allowlist lets ClientSecret through must fail instead of writing it. Run it from the repository root.
set -euo pipefail

generator=samples/Shared/build/GenerateOAuthApp.cs
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

cat > "$work/config.json" <<'JSON'
{
  "Providers": {
    "Okta": {
      "Domain": "dev-1.okta.com",
      "Desktop": { "ClientId": "desktop", "ClientSecret": "secret-1", "RedirectUri": "http://127.0.0.1:0/callback" },
      "Web": { "ClientId": "web", "ClientSecret": "secret-2", "RedirectUri": "https://localhost:7032/auth/callback" },
      "iOS": { "ClientId": "ios", "ClientSecret": "secret-3", "RedirectUri": "dev.example:/oauth2redirect" },
      "Android": { "ClientId": "android", "ClientSecret": "secret-4", "RedirectUri": "dev.example:/oauth2redirect" },
      "Browser": { "ClientId": "browser", "ClientSecret": "secret-6", "RedirectUri": "https://localhost:7280/_content/Polhem.OAuth2.Wasm/callback.html" }
    }
  },
  "AppRelay": { "BackendUrl": "https://localhost:7032", "RedirectUri": "dev.example:/relay", "ClientSecret": "secret-5" }
}
JSON

dotnet run "$generator" -- "$work/config.json" "$work/out" iOS,Android,Desktop,Web dev.example
dotnet run "$generator" -- "$work/config.json" "$work/out-browser" Browser
for out in "$work/out" "$work/out-browser"; do
  if grep -qi secret "$out/OAuthApp.json"; then
    echo "error: the generator packaged a secret:" >&2
    cat "$out/OAuthApp.json" >&2
    exit 1
  fi
done
if ! grep -q '"browser"' "$work/out-browser/OAuthApp.json" || grep -q '"ios"' "$work/out-browser/OAuthApp.json"; then
  echo "error: the generator did not copy only the Browser client:" >&2
  cat "$work/out-browser/OAuthApp.json" >&2
  exit 1
fi

sed 's/"UsePkce" };/"UsePkce", "ClientSecret" };/' "$generator" > "$work/Loosened.cs"
if cmp -s "$generator" "$work/Loosened.cs"; then
  echo "error: the allowlist line of the generator changed, so this script cannot loosen it. Update the sed expression." >&2
  exit 1
fi
if dotnet run "$work/Loosened.cs" -- "$work/config.json" "$work/out-loosened" iOS,Android,Desktop,Web dev.example; then
  echo "error: the generator wrote settings with a secret instead of failing." >&2
  exit 1
fi

echo "The settings generator of the application samples keeps secrets out, and fails when its allowlist would let one through."
