<#
.SYNOPSIS
  Sets up PostgreSQL for local development on Windows (no Docker).

.DESCRIPTION
  Creates roles sacco_owner (migrations), sacco_app (application) and sacco_system (worker only,
  cross-tenant infrastructure), databases sacco_dev and
  sacco_test, applies schema security to both databases, then runs the RLS isolation test.

.EXAMPLE
  .\scripts\setup-db.ps1
  .\scripts\setup-db.ps1 -PgHost localhost -PgPort 5432 -PgUser postgres

.NOTES
  Requires PostgreSQL 18 with psql.exe on PATH (e.g. C:\Program Files\PostgreSQL\18\bin).
  The postgres superuser password is asked for by psql itself (or set $env:PGPASSWORD).
#>
[CmdletBinding()]
param(
    [string]$PgHost = 'localhost',
    [int]$PgPort = 5432,
    [string]$PgUser = 'postgres'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

if (-not (Get-Command psql -ErrorAction SilentlyContinue)) {
    throw 'psql not found. Install PostgreSQL 18 and add its bin folder to PATH.'
}

function Read-Secret([string]$EnvName, [string]$Prompt) {
    $value = [Environment]::GetEnvironmentVariable($EnvName)
    if ([string]::IsNullOrEmpty($value)) {
        $secure = Read-Host -Prompt $Prompt -AsSecureString
        $value = [Runtime.InteropServices.Marshal]::PtrToStringBSTR(
            [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))
    }
    if ($value.Length -lt 12) { throw "Password for $EnvName must be at least 12 characters." }
    return $value
}

$ownerPw = Read-Secret 'SACCO_OWNER_PASSWORD' 'Password for sacco_owner (migrations)'
$appPw   = Read-Secret 'SACCO_APP_PASSWORD'   'Password for sacco_app (application)'
$systemPw = Read-Secret 'SACCO_SYSTEM_PASSWORD' 'Password for sacco_system (worker, cross-tenant)'

$common = @('-X', '-q', '-v', 'ON_ERROR_STOP=1', '-h', $PgHost, '-p', $PgPort, '-U', $PgUser)

function Invoke-Psql([string[]]$Arguments) {
    & psql @common @Arguments
    if ($LASTEXITCODE -ne 0) { throw "psql failed with exit code $LASTEXITCODE" }
}

Write-Host '==> Creating roles and databases'
Invoke-Psql @('-d', 'postgres', '-v', "owner_password=$ownerPw", '-v', "app_password=$appPw", '-v', "system_password=$systemPw",
              '-f', (Join-Path $root 'db/setup/00-roles-and-databases.sql'))

foreach ($db in 'sacco_dev', 'sacco_test') {
    Write-Host "==> Applying schema security to $db"
    Invoke-Psql @('-d', $db, '-f', (Join-Path $root 'db/setup/01-database-security.sql'))
}

Write-Host '==> Running RLS isolation test on sacco_test'
Invoke-Psql @('-d', 'sacco_test', '-f', (Join-Path $root 'db/tests/rls-isolation-test.sql'))

Write-Host ''
Write-Host 'Done. Put these connection strings in your user secrets (never in source control):'
Write-Host "  Migrations (owner): Host=$PgHost;Port=$PgPort;Database=sacco_dev;Username=sacco_owner;Password=<owner password>"
Write-Host "  Application (app):  Host=$PgHost;Port=$PgPort;Database=sacco_dev;Username=sacco_app;Password=<app password>"
Write-Host "  Worker (system):    Host=$PgHost;Port=$PgPort;Database=sacco_dev;Username=sacco_system;Password=<system password>"
