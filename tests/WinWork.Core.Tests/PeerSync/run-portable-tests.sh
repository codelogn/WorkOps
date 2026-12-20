#!/usr/bin/env bash
# Compile the unchanged production PeerSync/*.cs and committed xUnit tests on plain net9.0.
set -euo pipefail
root="$(cd "$(dirname "$0")/../../.." && pwd)"
temp="$(mktemp -d)"
trap 'rm -rf "$temp"' EXIT
cat > "$temp/PeerSync.Portable.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net9.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <IsPackable>false</IsPackable>
    <AssemblyName>WinWork.Core.Tests</AssemblyName>
  </PropertyGroup>
  <ItemGroup>
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.12.0" />
    <PackageReference Include="xunit" Version="2.9.2" />
    <PackageReference Include="xunit.runner.visualstudio" Version="2.8.2" />
    <Using Include="Xunit" />
    <Compile Include="$root/apps/desktop/WinWork.Core/PeerSync/*.cs" />
    <Compile Include="$root/tests/WinWork.Core.Tests/PeerSync/*.cs" />
  </ItemGroup>
</Project>
EOF
"${DOTNET_BIN:-dotnet}" test "$temp/PeerSync.Portable.csproj" "$@"
