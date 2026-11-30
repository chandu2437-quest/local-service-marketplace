#!/usr/bin/env bash
# Source this file to put the .NET 10 SDK on PATH for the current shell:
#   source scripts/dev-env.sh
# Uses the user-local install in ~/.dotnet when present; otherwise leaves the
# environment alone (for example in CI, where the SDK is installed system-wide).
if [ -x "$HOME/.dotnet/dotnet" ]; then
  export DOTNET_ROOT="$HOME/.dotnet"
  export PATH="$HOME/.dotnet:$PATH"
fi
export DOTNET_CLI_TELEMETRY_OPTOUT=1
