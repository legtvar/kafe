[CmdletBinding()]
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [ValidateNotNullOrEmpty()]
    [string]$DumpPath,

    [Parameter(Mandatory = $true, Position = 1)]
    [ValidateNotNullOrEmpty()]
    [string]$DatabaseName,

    [Alias('Host')]
    [string]$ServerHost = 'localhost',

    [ValidateRange(1, 65535)]
    [int]$Port = 5432,

    [string]$User = 'postgres',

    [string]$Password = 'postgres'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$DumpPath = (Resolve-Path -LiteralPath $DumpPath).ProviderPath
if (-not (Test-Path -LiteralPath $DumpPath -PathType Leaf)) {
    throw "Dump file not found: $DumpPath"
}

# Identify pg_dump formats by their headers rather than relying on file extensions.
$format = 'plain'
$stream = [System.IO.File]::OpenRead($DumpPath)
try {
    $header = New-Object byte[] 5
    $bytesRead = $stream.Read($header, 0, $header.Length)

    if ($bytesRead -eq 5 -and [System.Text.Encoding]::ASCII.GetString($header) -ceq 'PGDMP') {
        $format = 'custom'
    }
    elseif ($bytesRead -ge 2 -and $header[0] -eq 0x1F -and $header[1] -eq 0x8B) {
        $format = 'directory'
    }
}
finally {
    $stream.Dispose()
}

$connectionArgs = @(
    "--host=$ServerHost"
    "--port=$Port"
    "--username=$User"
    '--no-password'
)

$temporaryDirectory = $null
$previousPgPassword = $env:PGPASSWORD

try {
    $env:PGPASSWORD = $Password
    $restorePath = $DumpPath

    if ($format -eq 'directory') {
        $temporaryDirectory = Join-Path ([System.IO.Path]::GetTempPath()) "kafe-restore-$([System.Guid]::NewGuid())"
        $null = New-Item -ItemType Directory -Path $temporaryDirectory

        & tar -xzf $DumpPath -C $temporaryDirectory
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to extract the directory dump (tar exited with code $LASTEXITCODE)."
        }

        $tocFile = Get-ChildItem -LiteralPath $temporaryDirectory -Filter 'toc.dat' -File -Recurse |
            Select-Object -First 1
        if ($null -eq $tocFile) {
            throw 'The extracted archive is not a pg_dump directory archive (toc.dat was not found).'
        }
        $restorePath = $tocFile.DirectoryName
    }

    & dropdb @connectionArgs --if-exists --force $DatabaseName
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to drop database '$DatabaseName' (dropdb exited with code $LASTEXITCODE)."
    }

    & createdb @connectionArgs $DatabaseName
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to create database '$DatabaseName' (createdb exited with code $LASTEXITCODE)."
    }

    if ($format -eq 'plain') {
        & psql @connectionArgs "--dbname=$DatabaseName" --set=ON_ERROR_STOP=on --file=$restorePath
    }
    else {
        & pg_restore @connectionArgs "--dbname=$DatabaseName" "--format=$format" --exit-on-error $restorePath
    }
    if ($LASTEXITCODE -ne 0) {
        throw "Database restore failed (exit code $LASTEXITCODE)."
    }

    Write-Host "Database '$DatabaseName' restored successfully."
}
finally {
    $env:PGPASSWORD = $previousPgPassword

    if ($null -ne $temporaryDirectory -and (Test-Path -LiteralPath $temporaryDirectory)) {
        Remove-Item -LiteralPath $temporaryDirectory -Recurse -Force
    }
}
