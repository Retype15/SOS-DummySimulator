param(
    [string]$RefsDir = "Refs",
    [string]$HashFile = "",
    [string]$Token = ""
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"

Add-Type -AssemblyName System.IO.Compression.FileSystem

$sosRepo = "Retype15/SOS"
$sosAssetName = "SOS.zip"
$neurotraumaRepo = "LukakoE00/Neurotrauma-CS"

$platforms = @("Windows", "Linux", "OSX")
$sosDll = "SOS.SDK.dll"
$neurotraumaDll = "Neurotrauma.dll"

if (-not $HashFile) {
    $HashFile = Join-Path $RefsDir ".refs_hash"
}

$apiHeaders = @{"Accept" = "application/vnd.github+json" }
if ($Token) {
    $apiHeaders["Authorization"] = "Bearer $Token"
}

function Get-LatestRelease {
    param([string]$Repo)

    try {
        return Invoke-RestMethod -Uri "https://api.github.com/repos/$Repo/releases/latest" -Headers $apiHeaders
    }
    catch {
        throw "Failed to fetch the latest release of '$Repo': $($_.Exception.Message)"
    }
}

function Get-ReleaseId {
    param($Release)

    return "$($Release.tag_name)|$($Release.published_at)"
}

function Get-ReleaseAsset {
    param($Release, [string]$Repo, [string]$Name = "", [string]$Suffix = "")

    if (-not $Name -and -not $Suffix) {
        throw "Get-ReleaseAsset requires -Name or -Suffix."
    }

    $asset = $Release.assets | Where-Object {
        if ($Name) { $_.name -eq $Name }
        else { $_.name.EndsWith($Suffix) }
    } | Select-Object -First 1

    if (-not $asset) {
        throw "No matching asset found in the latest '$Repo' release."
    }

    return $asset
}

function Save-ReleaseAsset {
    param($Asset, [string]$Destination)

    $headers = @{"Accept" = "application/octet-stream" }
    if ($Token) {
        $headers["Authorization"] = "Bearer $Token"
    }

    try {
        Invoke-WebRequest -Uri $Asset.url -Headers $headers -OutFile $Destination
    }
    catch {
        throw "Failed to download '$($Asset.name)': $($_.Exception.Message)"
    }
}

function Install-PlatformDll {
    param([string]$ZipPath, [string]$FileName, [string[]]$Platforms, [string]$Destination)

    $archive = [System.IO.Compression.ZipFile]::OpenRead($ZipPath)
    try {
        foreach ($platform in $Platforms) {
            $suffix = "bin/Client/$platform/$FileName"
            $entry = $archive.Entries |
                Where-Object { $_.FullName.Replace('\', '/').EndsWith($suffix) } |
                Select-Object -First 1

            if (-not $entry) {
                throw "'$FileName' for $platform not found in '$ZipPath'."
            }

            $target = Join-Path $Destination (Join-Path $platform $FileName)
            New-Item -ItemType Directory -Path (Split-Path $target -Parent) -Force | Out-Null
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $target, $true)

            Write-Host "Installed $platform/$FileName"
        }
    }
    finally {
        $archive.Dispose()
    }
}

function Test-PlatformDll {
    param([string]$FileName, [string[]]$Platforms, [string]$Root)

    foreach ($platform in $Platforms) {
        if (-not (Test-Path (Join-Path $Root (Join-Path $platform $FileName)))) {
            return $false
        }
    }

    return $true
}

function Read-State {
    param([string]$Path)

    $state = @{}
    if (Test-Path $Path) {
        foreach ($line in Get-Content $Path) {
            $parts = $line -split '=', 2
            if ($parts.Count -eq 2) {
                $state[$parts[0].Trim()] = $parts[1].Trim()
            }
        }
    }

    return $state
}

function Save-State {
    param([hashtable]$State, [string]$Path)

    $parent = Split-Path $Path -Parent
    if ($parent) {
        New-Item -ItemType Directory -Path $parent -Force | Out-Null
    }

    $lines = $State.Keys | Sort-Object | ForEach-Object { "$_=$($State[$_])" }
    Set-Content -Path $Path -Value $lines
}

$state = Read-State -Path $HashFile
$tempDir = Join-Path ([System.IO.Path]::GetTempPath()) "refs_$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory -Path $tempDir -Force | Out-Null
New-Item -ItemType Directory -Path $RefsDir -Force | Out-Null

try {
    $sosRelease = Get-LatestRelease -Repo $sosRepo
    $sosId = Get-ReleaseId -Release $sosRelease
    if ($state["sos"] -eq $sosId -and (Test-PlatformDll -FileName $sosDll -Platforms $platforms -Root $RefsDir)) {
        Write-Host "S.O.S SDK is up-to-date (release: $($sosRelease.tag_name)). Skipping."
    }
    else {
        $sosAsset = Get-ReleaseAsset -Release $sosRelease -Repo $sosRepo -Name $sosAssetName
        $zipPath = Join-Path $tempDir $sosAsset.name
        Save-ReleaseAsset -Asset $sosAsset -Destination $zipPath
        Install-PlatformDll -ZipPath $zipPath -FileName $sosDll -Platforms $platforms -Destination $RefsDir
        $state["sos"] = $sosId
        Write-Host "S.O.S SDK updated to $($sosRelease.tag_name)."
    }

    $neurotraumaRelease = Get-LatestRelease -Repo $neurotraumaRepo
    $neurotraumaId = Get-ReleaseId -Release $neurotraumaRelease
    if ($state["neurotrauma"] -eq $neurotraumaId -and
        (Test-PlatformDll -FileName $neurotraumaDll -Platforms $platforms -Root $RefsDir)) {
        Write-Host "Neurotrauma is up-to-date (release: $($neurotraumaRelease.tag_name)). Skipping."
    }
    else {
        $neurotraumaAsset = Get-ReleaseAsset -Release $neurotraumaRelease -Repo $neurotraumaRepo -Suffix ".zip"
        $zipPath = Join-Path $tempDir $neurotraumaAsset.name
        Save-ReleaseAsset -Asset $neurotraumaAsset -Destination $zipPath
        Install-PlatformDll -ZipPath $zipPath -FileName $neurotraumaDll -Platforms $platforms -Destination $RefsDir
        $state["neurotrauma"] = $neurotraumaId
        Write-Host "Neurotrauma updated to $($neurotraumaRelease.tag_name)."
    }

    Save-State -State $state -Path $HashFile
}
finally {
    Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue
}
