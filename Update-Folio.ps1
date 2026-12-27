$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $target = Join-Path $PSScriptRoot 'Folio.exe'
    $stage = Join-Path $PSScriptRoot ('Folio-' + [guid]::NewGuid().ToString('N') + '.exe')
    $backup = Join-Path $PSScriptRoot 'work\Folio.previous.bak'
    New-Item -ItemType Directory -Path 'work' -Force | Out-Null
    & .\build.cmd "/out:$stage"
    if ($LASTEXITCODE -ne 0) { throw 'Build failed. The installed copy was left unchanged.' }
    $expected = (Get-FileHash -LiteralPath $stage).Hash
    if (Test-Path -LiteralPath $target) {
        [IO.File]::Replace($stage, $target, $backup)
    } else {
        [IO.File]::Move($stage, $target)
    }
    if ((Get-FileHash -LiteralPath $target).Hash -ne $expected) {
        throw "Update verification failed. Check $backup before launching."
    }
    Write-Output "Updated $target. Restart Folio to load this build."
} finally {
    Pop-Location
}
