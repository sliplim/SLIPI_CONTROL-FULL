$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
Push-Location $repo
try {
    cargo build --release -p norbanner
    Push-Location (Join-Path $repo 'apps\slipi')
    try {
        pnpm install --frozen-lockfile
        pnpm build
    } finally { Pop-Location }
    cargo build --release -p slipi-control
} finally { Pop-Location }
