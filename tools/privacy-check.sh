#!/usr/bin/env sh
# SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
# SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
# Fails when a tracked file names a private word you list (a customer, a host name or IP, a person).
# The words come from MW_PRIVATE_WORDS
# ("a|b|c", case-insensitive): a CI secret in this repo, or the owner's shell. Without it only the generic checks run.
set -u
cd "$(dirname "$0")/.." || exit 1
fail=0
words=$(printf '%s' "${MW_PRIVATE_WORDS:-}" | tr '\r\n' '||' | sed 's/||*/|/g; s/^|//; s/|$//')
if [ -n "$words" ]; then
  hits=$(git ls-files -z | xargs -0 grep -I -n -i -E "$words" -- 2>/dev/null | grep -v '^tools/privacy-check.sh:')
  if [ -n "$hits" ]; then echo "$hits" | cut -d: -f1,2 | head -20; echo "privacy-check: private names found (file:line above)"; fail=1; fi
else
  echo "privacy-check: MW_PRIVATE_WORDS not set, private-name scan skipped"
fi
# Generic: no tokens and no Windows user folders in tracked files.
hits=$(git ls-files -z | xargs -0 grep -I -n -E 'gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{30,}|C:\\Users\\[A-Za-z0-9]+\\' -- 2>/dev/null | grep -v '^tools/privacy-check.sh:')
if [ -n "$hits" ]; then echo "$hits" | cut -d: -f1,2 | head -20; echo "privacy-check: token or user folder found (file:line above)"; fail=1; fi
# Generic: no Tailscale names or addresses (*.ts.net, 100.64.0.0/10) and no personal mail addresses.
hits=$(git ls-files -z | xargs -0 grep -I -n -i -E '[a-z0-9-]+\.ts\.net|(^|[^0-9.])100\.(6[4-9]|[7-9][0-9]|1[01][0-9]|12[0-7])\.[0-9]{1,3}\.[0-9]{1,3}([^0-9]|$)|[a-z0-9._%+-]+@(gmail|googlemail|hotmail|outlook|live|yahoo|icloud|proton)\.[a-z.]+' -- 2>/dev/null | grep -v '^tools/privacy-check.sh:')
if [ -n "$hits" ]; then echo "$hits" | cut -d: -f1,2 | head -20; echo "privacy-check: Tailscale name or address, or a personal e-mail, found (file:line above)"; fail=1; fi
[ "$fail" -eq 0 ] && echo "privacy-check: clean, $(git ls-files | wc -l | tr -d ' ') tracked files"
exit $fail
