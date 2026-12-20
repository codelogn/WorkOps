#!/usr/bin/env bash
# Supplemental Linux proof: exact production peer + SQLite/SyncService sources, no mocks.
# WPF, Credential Manager, firewall, multicast reachability need Windows/real LAN validation.
set -euo pipefail
DOTNET_BIN="${DOTNET_BIN:-/tmp/dotnet/dotnet}"
ROOT="$PWD"
if [[ ! -d "$ROOT/apps/desktop/WinWork.Core/PeerSync" ]]; then
  echo "Peer sync sources/tests absent at base (0 peer tests). Run bridge-portable-tests.sh for baseline regression proof."
  exit 0
fi
MODELS="$(find "$ROOT/apps/desktop/WinWork.Models/bin/Debug" -name WinWork.Models.dll -print -quit 2>/dev/null || true)"
if [[ ! -x "$DOTNET_BIN" ]]; then echo 'Missing SDK. Fix: set DOTNET_BIN to .NET 9 dotnet.'; exit 1; fi
if [[ -z "$MODELS" ]]; then
  "$DOTNET_BIN" build apps/desktop/WinWork.Models/WinWork.Models.csproj -p:EnableWindowsTargeting=true --verbosity quiet
  MODELS="$(find "$ROOT/apps/desktop/WinWork.Models/bin/Debug" -name WinWork.Models.dll -print -quit)"
fi
OUT="$(mktemp -d /tmp/workops-peer-tests.XXXXXX)"
trap 'rm -rf "$OUT"' EXIT
cat > "$OUT/PeerTests.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><TargetFramework>net9.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><IsTestProject>true</IsTestProject><NoWarn>CA1416</NoWarn></PropertyGroup>
<ItemGroup>
<FrameworkReference Include="Microsoft.AspNetCore.App" />
<PackageReference Include="Microsoft.EntityFrameworkCore.Sqlite" Version="9.0.9" />
<PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.12.0" />
<PackageReference Include="xunit" Version="2.9.2" /><PackageReference Include="xunit.runner.visualstudio" Version="2.8.2" />
<Reference Include="WinWork.Models"><HintPath>$MODELS</HintPath></Reference>
<Compile Include="$ROOT/apps/desktop/WinWork.Core/PeerSync/*.cs" />
<Compile Include="$ROOT/apps/desktop/WinWork.Core/Remote/SyncService.cs" />
<Compile Include="$ROOT/apps/desktop/WinWork.Core/Remote/WinWorkApiClient.cs" />
<Compile Include="$ROOT/apps/desktop/WinWork.Core/Interfaces/IRemoteApiClient.cs" />
<Compile Include="$ROOT/apps/desktop/WinWork.Core/Interfaces/IStorageConfiguration.cs" />
<Compile Include="$ROOT/apps/desktop/WinWork.Core/Interfaces/ISyncService.cs" />
<Compile Include="$ROOT/apps/desktop/WinWork.Core/Interfaces/ISecretStorage.cs" />
<Compile Include="$ROOT/apps/desktop/WinWork.Core/Services/ISettingsService.cs" />
<Compile Include="$ROOT/apps/desktop/WinWork.Data/WinWorkDbContext.cs" />
<Compile Include="$ROOT/apps/desktop/WinWork.Data/PeerSyncSchema.cs" />
<Compile Include="$ROOT/apps/desktop/WinWork.Data/Repositories/ISyncTrackingRepository.cs" />
<Compile Include="$ROOT/apps/desktop/WinWork.Data/Repositories/SyncTrackingRepository.cs" />
<Compile Include="$ROOT/tests/WinWork.Core.Tests/PeerSync/*.cs" />
<Using Include="Xunit" />
</ItemGroup></Project>
EOF
echo 'Testing exact production PeerSync, real SQLite, HTTPS Kestrel, API client and SyncService as net9.0.'
"$DOTNET_BIN" test "$OUT/PeerTests.csproj" --verbosity minimal "$@"
