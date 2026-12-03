#requires -Version 7.0
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$')]
    [string]$Version
)

$ErrorActionPreference = 'Stop'
$root = (Get-Item -LiteralPath (Join-Path $PSScriptRoot '..')).FullName
Push-Location -LiteralPath $root
try {
    function Invoke-Dotnet([string[]]$Arguments) {
        & dotnet @Arguments
        if ($LASTEXITCODE -ne 0) { throw "dotnet $($Arguments[0]) failed ($LASTEXITCODE)." }
    }

    $rid = 'win-x64'
    $project = 'src/Barbarian.Desktop/Barbarian.Desktop.csproj'
    # Keep release assets between runs so Velopack can generate deltas for a newer version.
    $releases = Join-Path $root 'artifacts/releases'
    $publish = Join-Path $root ('artifacts/publish/' + $Version + '/' + [guid]::NewGuid().ToString('N'))
    Invoke-Dotnet @('tool','restore')
    Invoke-Dotnet @('publish',$project,'-c','Release','-r',$rid,'--self-contained','true',
        '-p:DebugType=None','-p:DebugSymbols=false',('-p:Version=' + $Version),'-o',$publish)
    $licenses = Join-Path $publish 'licenses'
    [void][IO.Directory]::CreateDirectory($licenses)
    Get-ChildItem -LiteralPath 'docs/licenses' -File | Copy-Item -Destination $licenses
    Copy-Item -LiteralPath 'docs/ThirdParty.md' -Destination $publish
    $assets = Get-Content -Raw 'src/Barbarian.Desktop/obj/project.assets.json' | ConvertFrom-Json -AsHashtable
    $deps = Get-Content -Raw (Join-Path $publish 'Barbarian.deps.json') | ConvertFrom-Json -AsHashtable
    foreach ($library in $deps.libraries.Keys) {
        $parts = $library.Split('/', 2)
        $packageName = $parts[0] -replace '^runtimepack\.', ''
        foreach ($cache in $assets.packageFolders.Keys) {
            $packageDir = Join-Path $cache $packageName.ToLowerInvariant() $parts[1]
            if (-not (Test-Path -LiteralPath $packageDir -PathType Container)) { continue }
            $notices = Get-ChildItem -LiteralPath $packageDir -File | Where-Object { $_.Name -match '^(LICENSE|LICENCE|THIRD-PARTY-NOTICES|NOTICE)(\..*)?$' }
            if ($notices) {
                $destination = Join-Path $licenses $packageName
                [void][IO.Directory]::CreateDirectory($destination)
                $notices | Copy-Item -Destination $destination
            }
            break
        }
    }

    Invoke-Dotnet @('tool','run','vpk','--','pack','--packId','Barbarian','--packTitle','Barbarian',
        '--packVersion',$Version,'--packAuthors','attixray','--packDir',$publish,'--mainExe','Barbarian.exe',
        '--runtime',$rid,'--icon','src/Barbarian.Desktop/Assets/Barbarian.ico','--channel','win',
        '--shortcuts','StartMenuRoot','--outputDir',$releases)
    Write-Output "Windows release assets: $releases"
}
finally { Pop-Location }
