#!/usr/bin/env bash
# Installs the gitleaks that CI and the publish workflow scan for secrets with, on a Linux x64 runner, and puts it on the
# PATH of the steps that follow. The binary is run directly, not through gitleaks/gitleaks-action, because that action
# needs a licence key for an organisation's repositories. It is pinned by version and checked against the SHA-256 kept
# here, so a substituted download is refused. Bump both by hand, from the release's `gitleaks_<version>_checksums.txt`;
# Dependabot does not see them.
set -euo pipefail

VERSION=8.30.1
SHA256=551f6fc83ea457d62a0d98237cbad105af8d557003051f41f3e7ca7b3f2470eb

archive="gitleaks_${VERSION}_linux_x64.tar.gz"
directory="${RUNNER_TEMP:?RUNNER_TEMP is not set}/gitleaks"

mkdir -p "$directory"
curl --fail --silent --show-error --location --retry 3 --output "$directory/$archive" \
  "https://github.com/gitleaks/gitleaks/releases/download/v${VERSION}/${archive}"
echo "${SHA256}  ${directory}/${archive}" | sha256sum --check --strict
tar --extract --gzip --file "$directory/$archive" --directory "$directory" gitleaks
echo "$directory" >> "${GITHUB_PATH:?GITHUB_PATH is not set}"
"$directory/gitleaks" version
