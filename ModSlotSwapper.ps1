$ErrorActionPreference = 'Stop'

$ScriptDir = if ($PSScriptRoot) { $PSScriptRoot } else { (Get-Location).Path }
$AesKey    = '0x0C263D8C22DCB085894899C3A3796383E9BF9DE0CBFB08C9BF2DEF2E84F29D74'
$Iso       = [System.Text.Encoding]::GetEncoding('iso-8859-1')
$Ascii     = [System.Text.Encoding]::ASCII

$HeroMap = @{
    '1011'='Hulk'; '1014'='Punisher'; '1015'='Storm'; '1016'='Loki'; '1017'='Human Torch'
    '1018'='Doctor Strange'; '1020'='Mantis'; '1021'='Hawkeye'; '1022'='Captain America'
    '1023'='Rocket Raccoon'; '1024'='Hela'; '1025'='Cloak & Dagger'; '1026'='Black Panther'
    '1027'='Groot'; '1029'='Magik'; '1030'='Moon Knight'; '1031'='Luna Snow'
    '1032'='Squirrel Girl'; '1033'='Black Widow'; '1034'='Iron Man'; '1035'='Venom'
    '1036'='Spider-Man'; '1037'='Magneto'; '1038'='Scarlet Witch'; '1039'='Thor'
    '1040'='Mister Fantastic'; '1041'='Winter Soldier'; '1042'='Peni Parker'
    '1043'='Star-Lord'; '1045'='Namor'; '1046'='Adam Warlock'; '1047'='Jeff the Land Shark'
    '1048'='Psylocke'; '1049'='Wolverine'; '1050'='Invisible Woman'; '1051'='The Thing'
    '1052'='Iron Fist'; '1053'='Emma Frost'; '1054'='Phoenix'; '1055'='Daredevil'
    '1056'='Angela'; '1057'='Deadpool'; '1058'='Gambit'; '1059'='Elsa Bloodstone'
    '1060'='White Fox'; '1061'='Black Cat'; '1062'='Devil Dinosaur'; '1063'='Cyclops'
    '1064'='Jubilee'; '1065'='Rogue'; '1066'='The Hood'; '1067'='Gorr'
    '1068'='Nightcrawler'; '1071'='Dracula'
}

$GameRoot = $null
$dirInfo = New-Object System.IO.DirectoryInfo($ScriptDir)
while ($null -ne $dirInfo) {
    if (Test-Path (Join-Path $dirInfo.FullName 'MarvelGame\Marvel\Content\Paks')) { $GameRoot = $dirInfo.FullName; break }
    $dirInfo = $dirInfo.Parent
}
if (-not $GameRoot) {
    $candidates = @(
        'C:\Program Files (x86)\Steam\steamapps\common\MarvelRivals',
        'D:\SteamLibrary\steamapps\common\MarvelRivals',
        'E:\SteamLibrary\steamapps\common\MarvelRivals',
        'C:\Program Files\Epic Games\MarvelRivals',
        'C:\Games\Loading Bay\Marvel Rivals'
    )
    $GameRoot = $candidates | Where-Object { Test-Path "$_\MarvelGame\Marvel\Content\Paks" } | Select-Object -First 1
}
if (-not $GameRoot) { $GameRoot = (Read-Host "Enter your Marvel Rivals install folder path (containing MarvelGame)").Trim('"').Trim() }
if (-not (Test-Path (Join-Path $GameRoot 'MarvelGame\Marvel\Content\Paks'))) { throw "Could not locate MarvelGame\Marvel\Content\Paks under '$GameRoot'." }

$RetocExe = Get-ChildItem -Path @($ScriptDir, (Split-Path $ScriptDir), 'C:\Modding', "$env:USERPROFILE\Downloads") -Recurse -Filter 'retoc.exe' -ErrorAction SilentlyContinue |
    Select-Object -First 1 -ExpandProperty FullName
if (-not $RetocExe -or -not (Test-Path $RetocExe)) {
    Write-Host "`nCould not find retoc.exe automatically." -ForegroundColor Yellow
    $RetocExe = (Read-Host "Paste the full path to retoc.exe here").Trim('"').Trim()
$RetocExe = Join-Path $ScriptDir 'retoc.exe'
if (-not (Test-Path $RetocExe)) {
    Write-Host "`nretoc.exe not found in script folder. Downloading latest release..." -ForegroundColor Yellow
    $zipUrl  = 'https://github.com/trumank/retoc/releases/latest/download/retoc_cli-x86_64-pc-windows-msvc.zip'
    $shaUrl  = "$zipUrl.sha256"
    $tmpZip  = Join-Path $env:TEMP ("retoc_" + [Guid]::NewGuid().ToString('N').Substring(0, 8) + '.zip')
    $tmpDir  = Join-Path $env:TEMP ("retoc_" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    try {
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        Invoke-WebRequest -Uri $zipUrl -OutFile $tmpZip -UseBasicParsing
        $shaRaw   = (Invoke-WebRequest -Uri $shaUrl -UseBasicParsing).Content
        $shaText  = if ($shaRaw -is [byte[]]) { [System.Text.Encoding]::UTF8.GetString($shaRaw) } else { [string]$shaRaw }
        $expected = ($shaText.Trim() -split '\s+')[0].ToLowerInvariant()
        $actual   = (Get-FileHash -Path $tmpZip -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($expected -and $actual -ne $expected) { throw "SHA-256 mismatch for retoc zip ($actual != $expected)." }
        Expand-Archive -Path $tmpZip -DestinationPath $tmpDir -Force
        $found = Get-ChildItem -Path $tmpDir -Filter 'retoc.exe' -Recurse -File | Select-Object -First 1
        if (-not $found) { throw "retoc.exe missing inside downloaded archive." }
        Move-Item -Path $found.FullName -Destination $RetocExe -Force
        Write-Host "Downloaded retoc.exe to $RetocExe" -ForegroundColor Green
    }
    catch {
        Write-Host "Auto-download failed: $($_.Exception.Message)" -ForegroundColor Red
        $RetocExe = (Read-Host "Paste the full path to retoc.exe here").Trim('"').Trim()
    }
    finally {
        Remove-Item $tmpZip, $tmpDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
if (-not (Test-Path $RetocExe)) { throw "retoc.exe not found." }


$PaksDir             = Join-Path $GameRoot 'MarvelGame\Marvel\Content\Paks'
$ModsDir             = Join-Path $PaksDir '~mods'
$GalactaConvertedDir = Join-Path $ModsDir 'GalactaConverted'
$ManifestDir         = Join-Path $GameRoot 'MarvelGame\Marvel\Content\Marvel\ProjectGalacta'
$GalactaManifestPath = Join-Path $ManifestDir 'skins.galacta'
$TxtManifestPath     = Join-Path $ManifestDir 'skins.txt'
$PgBackupRoot        = Join-Path $ScriptDir 'pg_backups'
$StdBackupRoot       = Join-Path $ScriptDir 'standard_backups'
$SkinNamesPath       = Join-Path $ScriptDir 'skin_names.json'

$SkinNames = @{}
if (Test-Path $SkinNamesPath) {
    $parsedNames = Get-Content $SkinNamesPath -Raw | ConvertFrom-Json
    foreach ($prop in $parsedNames.PSObject.Properties) { $SkinNames[$prop.Name] = $prop.Value }
}

function Get-SkinLabel {
    param([string]$HeroId, [string]$SkinId)
    $baseId = ([int]$HeroId * 1000 + 1).ToString()
    if ($SkinId -eq $baseId -or $SkinId -match "^${HeroId}0+1$") { return "Default ($SkinId)" }
    if ($SkinNames.ContainsKey($SkinId)) { return "$($SkinNames[$SkinId]) ($SkinId)" }
    return "Skin $SkinId"
}

function Get-HeroSkinOptions {
    param([string]$HeroId)
    $options = [System.Collections.Generic.List[PSCustomObject]]::new()
    $baseId = ([int]$HeroId * 1000 + 1).ToString()
    $options.Add([PSCustomObject]@{ Id = $baseId; Label = "Default ($baseId)" })
    foreach ($kv in $SkinNames.GetEnumerator()) {
        $id = $kv.Key
        if ($id -match "^$HeroId(\d{3,})$") {
            $tail = $matches[1]
            if ($tail -eq '000' -or $id -eq $baseId) { continue }
            if ($tail.Length -eq 3 -and $tail.StartsWith('4')) { continue }
            $options.Add([PSCustomObject]@{ Id = $id; Label = "$($kv.Value) ($id)" })
        }
    }
    return $options | Sort-Object Id -Unique
}

function Patch-UassetStringsLengthSafe {
    param([string]$FilePath, [hashtable]$Replacements)
    $bytes = [System.IO.File]::ReadAllBytes($FilePath)

    foreach ($kv in $Replacements.GetEnumerator()) {
        $oldStr = $kv.Key; $newStr = $kv.Value
        if ($oldStr -eq $newStr) { continue }
        $oldBytes = $Ascii.GetBytes($oldStr)
        $newBytes = $Ascii.GetBytes($newStr)

        if ($oldBytes.Length -eq $newBytes.Length) {
            $text = $Iso.GetString($bytes).Replace($oldStr, $newStr)
            $bytes = $Iso.GetBytes($text)
            continue
        }

        $delta = $newBytes.Length - $oldBytes.Length
        $ms = New-Object System.IO.MemoryStream
        $i = 0
        while ($i -lt $bytes.Length) {
            $match = $false
            if ($i + $oldBytes.Length -le $bytes.Length) {
                $match = $true
                for ($j = 0; $j -lt $oldBytes.Length; $j++) {
                    if ($bytes[$i + $j] -ne $oldBytes[$j]) { $match = $false; break }
                }
            }
            if ($match) {
                $searchBack = [Math]::Max(0, $ms.Position - 160)
                $buf = $ms.ToArray()
                for ($p = $buf.Length - 6; $p -ge $searchBack; $p--) {
                    if ($buf[$p + 4] -eq 0x2F -and $buf[$p + 5] -eq 0x47 -and $buf[$p + 6] -eq 0x61) {
                        $curLen = [BitConverter]::ToInt32($buf, $p)
                        if ($curLen -gt 10 -and $curLen -lt 512) {
                            $updatedLen = [BitConverter]::GetBytes($curLen + $delta)
                            $ms.Position = $p
                            $ms.Write($updatedLen, 0, 4)
                            $ms.Position = $ms.Length
                        }
                        break
                    }
                }
                $ms.Write($newBytes, 0, $newBytes.Length)
                $i += $oldBytes.Length
            } else {
                $ms.WriteByte($bytes[$i])
                $i++
            }
        }
        $bytes = $ms.ToArray()
        $ms.Dispose()
    }
    [System.IO.File]::WriteAllBytes($FilePath, $bytes)
}

function Find-ConvertedBundle {
    param([string]$SubFolder)
    if (-not (Test-Path $GalactaConvertedDir)) { return $null }
    $utoc = Get-ChildItem -Path $GalactaConvertedDir -Filter "*$SubFolder*.utoc" -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($utoc) { return Join-Path $utoc.DirectoryName $utoc.BaseName }
    return $null
}

function Get-InstalledGalactaMods {
    if (-not (Test-Path $GalactaManifestPath)) {
        throw "Could not find '$GalactaManifestPath'. Open Project Galacta Companion and click 'Write to game' first."
    }
    $lines = [System.IO.File]::ReadAllLines($GalactaManifestPath) |
        ForEach-Object { $_.Trim([char]0xFEFF) } |
        Where-Object { -not [string]::IsNullOrWhiteSpace($_) }

    $entries = [System.Collections.Generic.List[PSCustomObject]]::new()
    for ($idx = 0; $idx -lt $lines.Count; $idx++) {
        $rawLine = $lines[$idx]
        $cols = $rawLine.Split('|')
        if ($cols.Count -lt 5) { continue }
        $subFolder = ''
        if ($cols[2] -match '/ProjectGalacta/Meshes/\d+/[^/]+/([^/]+)/') { $subFolder = $matches[1] }
        if ([string]::IsNullOrWhiteSpace($subFolder) -or -not (Find-ConvertedBundle -SubFolder $subFolder)) { continue }

        $entries.Add([PSCustomObject]@{
            LineIndex  = $idx
            RawLine    = $rawLine
            HeroId     = $cols[0]
            HeroName   = if ($HeroMap.ContainsKey($cols[0])) { $HeroMap[$cols[0]] } else { "Hero $($cols[0])" }
            SkinId     = $cols[1]
            SubFolder  = $subFolder
            InGameSoft = $cols[2]
            Display    = $cols[3]
            Author     = $cols[4]
            SculptId   = if ($cols.Count -gt 5) { $cols[5] } else { '0' }
            LobbySoft  = if ($cols.Count -gt 6) { $cols[6] } else { '' }
            Portrait   = if ($cols.Count -gt 7) { $cols[7] } else { '' }
        })
    }
    return ($entries | Group-Object -Property { $_.HeroId + '|' + $_.SubFolder })
}

function Invoke-RedirectGalactaMod {
    param([array]$ModEntries, [hashtable]$TargetMap, [bool]$UpdatePortrait)
    $first      = $ModEntries[0]
    $heroId     = $first.HeroId
    $subFolder  = $first.SubFolder
    $bundleBase = Find-ConvertedBundle -SubFolder $subFolder
    if (-not $bundleBase -or -not (Test-Path "$bundleBase.utoc")) {
        throw "Could not find converted .utoc bundle for '$subFolder' inside '$GalactaConvertedDir'."
    }

    $modBakDir = Join-Path $PgBackupRoot $subFolder
    if (-not (Test-Path $modBakDir)) {
        New-Item -ItemType Directory -Force -Path $modBakDir | Out-Null
        Copy-Item "$bundleBase.*" $modBakDir -Force
        Set-Content (Join-Path $modBakDir '_display.txt') "$($first.Display) ($($first.HeroName))" -Encoding UTF8
        $origLines = ($ModEntries | ForEach-Object { $_.RawLine }) -join "`r`n"
        [System.IO.File]::WriteAllBytes((Join-Path $modBakDir '_orig_lines.txt'), $Ascii.GetBytes($origLines + "`r`n"))
    }

    $tempWork  = Join-Path $env:TEMP ("PG_Redirect_" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    $pakBackup = Join-Path $env:TEMP ("PG_PakBak_" + [Guid]::NewGuid().ToString('N').Substring(0, 8) + ".pak")

    try {
        Copy-Item "$bundleBase.pak" $pakBackup -Force
        Write-Host "`n[1/4] Unpacking Project Galacta mod bundle..." -ForegroundColor Cyan
        $bundleName = [System.IO.Path]::GetFileName($bundleBase)
        Copy-Item "$bundleBase.*" $PaksDir -Force
        & $RetocExe --aes-key $AesKey to-legacy $PaksDir $tempWork --filter $subFolder
        Remove-Item (Join-Path $PaksDir "$bundleName.*") -Force -ErrorAction SilentlyContinue

        $meshesHeroDir = Join-Path $tempWork "Marvel\Content\Marvel\ProjectGalacta\Meshes\$heroId"
        if (-not (Test-Path $meshesHeroDir)) { throw "Extracted bundle missing expected path: $meshesHeroDir" }

        Write-Host "[2/4] Re-anchoring meshes & patching internal .uasset paths..." -ForegroundColor Cyan
        foreach ($kv in $TargetMap.GetEnumerator()) {
            $oldId = $kv.Key; $newId = $kv.Value
            if ($oldId -eq $newId) { continue }
            $oldDir = Join-Path $meshesHeroDir "$oldId\$subFolder"
            $newDir = Join-Path $meshesHeroDir "$newId\$subFolder"

            if (Test-Path $oldDir) {
                New-Item -ItemType Directory -Force -Path $newDir | Out-Null
                foreach ($f in Get-ChildItem $oldDir -Recurse -File) {
                    $rel  = $f.FullName.Substring($oldDir.Length).TrimStart('\')
                    $dest = Join-Path $newDir $rel
                    New-Item -ItemType Directory -Force -Path (Split-Path $dest) | Out-Null
                    Copy-Item $f.FullName $dest -Force
                    if ($f.Extension -eq '.uasset') {
                        Patch-UassetStringsLengthSafe -FilePath $dest -Replacements @{ "/Meshes/$heroId/$oldId/" = "/Meshes/$heroId/$newId/" }
                    }
                }
                Remove-Item $oldDir -Recurse -Force -ErrorAction SilentlyContinue
                $parentOld = Join-Path $meshesHeroDir $oldId
                if ((Test-Path $parentOld) -and @(Get-ChildItem $parentOld).Count -eq 0) {
                    Remove-Item $parentOld -Force -ErrorAction SilentlyContinue
                }
            }
        }

        Write-Host "[3/4] Repacking modified Zen bundle..." -ForegroundColor Cyan
        Remove-Item "$bundleBase.*" -Force -ErrorAction SilentlyContinue
        & $RetocExe to-zen --version UE5_3 $tempWork "$bundleBase.utoc"
        Copy-Item $pakBackup "$bundleBase.pak" -Force

        Write-Host "[4/4] Updating skins.galacta & skins.txt..." -ForegroundColor Cyan
        $rawLines = [System.IO.File]::ReadAllLines($GalactaManifestPath) | ForEach-Object { $_.Trim([char]0xFEFF) }
        $allLines = [System.Collections.Generic.List[string]]::new([string[]]$rawLines)

        foreach ($entry in $ModEntries) {
            $oldId = $entry.SkinId
            $newId = if ($TargetMap.ContainsKey($oldId)) { $TargetMap[$oldId] } else { $oldId }
            $newInGame   = $entry.InGameSoft.Replace("/Meshes/$heroId/$oldId/", "/Meshes/$heroId/$newId/")
            $newLobby    = if ($entry.LobbySoft) { $entry.LobbySoft.Replace("/Meshes/$heroId/$oldId/", "/Meshes/$heroId/$newId/") } else { '' }
            $newPortrait = if ($UpdatePortrait) { "/Game/Marvel/UI/Textures/Show/Skin/img_skin_$newId.img_skin_$newId" } else { $entry.Portrait }
            $allLines[$entry.LineIndex] = "$heroId|$newId|$newInGame|$($entry.Display)|$($entry.Author)|$($entry.SculptId)|$newLobby|$newPortrait"
        }

        $cleanLines = $allLines | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }
        $finalText  = ($cleanLines -join "`r`n") + "`r`n"
        [System.IO.File]::WriteAllBytes($GalactaManifestPath, $Ascii.GetBytes($finalText))
        [System.IO.File]::WriteAllBytes($TxtManifestPath, $Ascii.GetBytes($finalText))
    }
    finally {
        Remove-Item $tempWork, $pakBackup -Recurse -Force -ErrorAction SilentlyContinue
    }
}

function Get-StandardMods {
    if (-not (Test-Path $ModsDir)) { throw "Could not find '~mods' folder at '$ModsDir'." }
    $list = [System.Collections.Generic.List[PSCustomObject]]::new()
    foreach ($u in Get-ChildItem -Path $ModsDir -Filter '*.utoc' -File -Recurse -ErrorAction SilentlyContinue) {
        if ($u.Name -match '^(PG_|!ProjectGalacta|RuntimeProportionsConfigurator|zzzz_Redirect_)') { continue }
        if ($u.FullName -match '\\GalactaConverted\\') { continue }
        $relDir = $u.DirectoryName.Substring($ModsDir.Length).TrimStart('\')
        $label  = if ($relDir) { "$relDir\$($u.BaseName)" } else { $u.BaseName }
        $list.Add([PSCustomObject]@{
            Name          = $u.BaseName
            Label         = $label
            DirectoryName = $u.DirectoryName
            BasePath      = Join-Path $u.DirectoryName $u.BaseName
            SizeMB        = [Math]::Round($u.Length / 1MB, 2)
        })
    }
    return $list
}

function Invoke-RedirectStandardMod {
    param([PSCustomObject]$ModObj)

    $id        = [Guid]::NewGuid().ToString('N').Substring(0, 8)
    $tempRaw   = Join-Path $env:TEMP "StdRaw_$id"
    $linkDir   = Join-Path $env:TEMP "StdLinks_$id"
    $tempLeg   = Join-Path $env:TEMP "StdLeg_$id"
    $tempStage = Join-Path $env:TEMP "StdStage_$id"
    $modBakDir = Join-Path $StdBackupRoot $ModObj.Name

    try {
        Write-Host "`n[1/4] Inspecting mod assets in '$($ModObj.Name)'..." -ForegroundColor Cyan
        & $RetocExe unpack-raw "$($ModObj.BasePath).utoc" $tempRaw | Out-Null

        $manifest = Get-Content (Join-Path $tempRaw 'manifest.json') -Raw | ConvertFrom-Json
        $chunkProps = @($manifest.chunk_paths.PSObject.Properties)

        $meshEntries = [System.Collections.Generic.List[PSCustomObject]]::new()
        $allAssetFilters = [System.Collections.Generic.HashSet[string]]::new()

        foreach ($prop in $chunkProps) {
            $rel = $prop.Value -replace '^\.\./\.\./\.\./Marvel/Content/', '' -replace '\.uasset$', ''
            if ($rel) { [void]$allAssetFilters.Add($rel) }

            if ($prop.Value -match '/Characters/(\d{4})/(\d{7,})/Meshes/(SK_[^/]+)\.uasset$') {
                $meshEntries.Add([PSCustomObject]@{
                    HeroId    = $matches[1]
                    HeroName  = if ($HeroMap.ContainsKey($matches[1])) { $HeroMap[$matches[1]] } else { "Hero $($matches[1])" }
                    SkinId    = $matches[2]
                    AssetName = $matches[3]
                })
            }
        }
        if ($meshEntries.Count -eq 0) { throw "No character skeletal meshes found inside '$($ModObj.Name)'." }

        $heroId   = $meshEntries[0].HeroId
        $heroName = $meshEntries[0].HeroName
        $uniqueSkinIds = @($meshEntries | Select-Object -ExpandProperty SkinId -Unique)

        Write-Host "`nAvailable Target Skins for $heroName ($heroId):" -ForegroundColor Yellow
        $skinOptions = @(Get-HeroSkinOptions -HeroId $heroId)
        for ($s = 0; $s -lt $skinOptions.Count; $s++) {
            Write-Host ("  [{0}] {1}" -f ($s + 1), $skinOptions[$s].Label)
        }
        Write-Host "  [C] Enter a custom 7-to-9 digit target Skin/Form ID manually"

        $targetMap = @{}
        foreach ($oldSkin in $uniqueSkinIds) {
            $curLabel = Get-SkinLabel -HeroId $heroId -SkinId $oldSkin
            $pick = (Read-Host "`nTarget for '$curLabel' (enter skin # or exact ID)").Trim()
            if ($pick -match '^\d{7,}$') { $newId = $pick }
            elseif ($pick.ToUpper() -eq 'C') { $newId = (Read-Host "Enter exact target Skin/Form ID").Trim() }
            elseif ($pick -match '^\d+$' -and [int]$pick -ge 1 -and [int]$pick -le $skinOptions.Count) { $newId = $skinOptions[[int]$pick - 1].Id }
            else { $newId = $oldSkin }
            if ($newId -notmatch '^\d{7,}$') { throw "Invalid Skin ID '$newId'." }
            $targetMap[$oldSkin] = $newId
        }

        if (-not (Test-Path $modBakDir)) {
            New-Item -ItemType Directory -Force -Path $modBakDir | Out-Null
            Copy-Item "$($ModObj.BasePath).*" $modBakDir -Force
            Set-Content (Join-Path $modBakDir '_orig_path.txt') $ModObj.DirectoryName -Encoding UTF8
        }

        Write-Host "`n[2/4] Extracting mod assets with priority hardlink resolution..." -ForegroundColor Cyan
        New-Item -ItemType Directory -Force -Path $linkDir | Out-Null
        foreach ($gf in Get-ChildItem $PaksDir -File) {
            if ($gf.Name -match '^(global|pakchunkCharacter)') {
                $prefix = if ($gf.Name -match '^global') { $gf.Name } else { "0000_" + $gf.Name }
                New-Item -ItemType HardLink -Path (Join-Path $linkDir $prefix) -Target $gf.FullName | Out-Null
            }
        }
        Copy-Item "$($ModObj.BasePath).utoc" (Join-Path $linkDir 'zzzz_mod_9999999_P.utoc') -Force
        Copy-Item "$($ModObj.BasePath).ucas" (Join-Path $linkDir 'zzzz_mod_9999999_P.ucas') -Force
        if (Test-Path "$($ModObj.BasePath).pak") {
            Copy-Item "$($ModObj.BasePath).pak" (Join-Path $linkDir 'zzzz_mod_9999999_P.pak') -Force
        }

        foreach ($flt in $allAssetFilters) {
            & $RetocExe --aes-key $AesKey to-legacy $linkDir $tempLeg --filter $flt | Out-Null
        }

        Write-Host "[3/4] Moving meshes to target skin & removing old skin override..." -ForegroundColor Cyan
        $meshOnlyMap = @{}
        foreach ($kv in $targetMap.GetEnumerator()) {
            if ($kv.Key -ne $kv.Value) {
                $meshOnlyMap["/$heroId/$($kv.Key)/Meshes"] = "/$heroId/$($kv.Value)/Meshes"
                $meshOnlyMap["SK_${heroId}_$($kv.Key)"]    = "SK_${heroId}_$($kv.Value)"
            }
        }

        $legContent = Join-Path $tempLeg 'Marvel\Content'
        foreach ($f in Get-ChildItem $legContent -Recurse -File) {
            $rel = $f.FullName.Substring($tempLeg.Length).TrimStart('\')
            $isMeshFile = ($rel -match '\\Meshes\\')
            if ($isMeshFile) {
                foreach ($kv in $targetMap.GetEnumerator()) {
                    if ($kv.Key -ne $kv.Value) {
                        $rel = $rel.Replace("\$heroId\$($kv.Key)\", "\$heroId\$($kv.Value)\")
                        $rel = $rel.Replace("_$($kv.Key)", "_$($kv.Value)")
                    }
                }
            }
            $dest = Join-Path $tempStage $rel
            New-Item -ItemType Directory -Force -Path (Split-Path $dest) | Out-Null
            Copy-Item $f.FullName $dest -Force
            if ($isMeshFile -and $f.Extension -eq '.uasset' -and $meshOnlyMap.Count -gt 0) {
                Patch-UassetStringsLengthSafe -FilePath $dest -Replacements $meshOnlyMap
            }
        }

        Write-Host "[4/4] Repacking single clean mod bundle..." -ForegroundColor Cyan
        $pakFile = "$($ModObj.BasePath).pak"
        $pakBak  = Join-Path $env:TEMP "StdPak_$id.pak"
        if (Test-Path $pakFile) { Copy-Item $pakFile $pakBak -Force }

        Remove-Item "$($ModObj.BasePath).*" -Force -ErrorAction SilentlyContinue
        & $RetocExe to-zen --version UE5_3 $tempStage "$($ModObj.BasePath).utoc" | Out-Null
        if (Test-Path $pakBak) { Copy-Item $pakBak $pakFile -Force; Remove-Item $pakBak -Force }

        Write-Host "SUCCESS! '$($ModObj.Name)' now affects ONLY your target skin!" -ForegroundColor Green
    }
    finally {
        Remove-Item $tempRaw, $linkDir, $tempLeg, $tempStage -Recurse -Force -ErrorAction SilentlyContinue
    }
}

try {
    while ($true) {
        Clear-Host
        Write-Host "============================================================================" -ForegroundColor Cyan
        Write-Host "  Marvel Rivals - Mod Slot Swapper" -ForegroundColor Cyan
        Write-Host "============================================================================" -ForegroundColor Cyan
        Write-Host "  [1] Swap a Project Galacta Mod to a Different Skin"
        Write-Host "  [2] Restore a Project Galacta Mod From Backup"
        Write-Host "  [3] Swap a Standard (~mods) Mod to a Different Skin"
        Write-Host "  [4] Restore a Standard Mod From Backup"
        Write-Host "  [5] Exit"
        $choice = (Read-Host "`nEnter 1, 2, 3, 4, or 5").Trim()
        if ($choice -eq '5') { break }

        if ($choice -eq '1') {
            $groups = @(Get-InstalledGalactaMods)
            if ($groups.Count -eq 0) { Write-Host "`nNo converted mods found in GalactaConverted." -ForegroundColor Yellow; Read-Host "Press Enter"; continue }
            Write-Host "`nInstalled Project Galacta Mods:" -ForegroundColor Yellow
            for ($i = 0; $i -lt $groups.Count; $i++) {
                $g = $groups[$i].Group; $first = $g[0]
                $formTag  = if ($g.Count -gt 1) { " [$($g.Count) forms]" } else { "" }
                $curSkins = ($g | ForEach-Object { Get-SkinLabel -HeroId $_.HeroId -SkinId $_.SkinId }) -join ', '
                Write-Host ("  [{0}] {1} ({2}{3}) -> Currently on: {4}" -f ($i + 1), $first.Display, $first.HeroName, $formTag, $curSkins)
            }
            $pickRaw = (Read-Host "`nSelect mod number to swap (or 0 to cancel)").Trim()
            if ($pickRaw -eq '0' -or $pickRaw -notmatch '^\d+$') { continue }
            $pickIdx = [int]$pickRaw - 1
            if ($pickIdx -lt 0 -or $pickIdx -ge $groups.Count) { continue }

            $selectedGroup = $groups[$pickIdx].Group
            $heroId = $selectedGroup[0].HeroId; $heroName = $selectedGroup[0].HeroName
            Write-Host "`nAvailable Target Skins for $heroName ($heroId):" -ForegroundColor Yellow
            $skinOptions = @(Get-HeroSkinOptions -HeroId $heroId)
            for ($s = 0; $s -lt $skinOptions.Count; $s++) { Write-Host ("  [{0}] {1}" -f ($s + 1), $skinOptions[$s].Label) }
            Write-Host "  [C] Enter a custom 7-to-9 digit target Skin/Form ID manually"

            $targetMap = @{}
            foreach ($formEntry in $selectedGroup) {
                $oldSkin = $formEntry.SkinId
                $curLabel = Get-SkinLabel -HeroId $heroId -SkinId $oldSkin
                $sPick = (Read-Host "`nTarget for '$($formEntry.Display) [$curLabel]' (enter skin # or exact ID)").Trim()
                if ($sPick -match '^\d{7,}$') { $newSkin = $sPick }
                elseif ($sPick.ToUpper() -eq 'C') { $newSkin = (Read-Host "Enter exact target Skin/Form ID").Trim() }
                elseif ($sPick -match '^\d+$' -and [int]$sPick -ge 1 -and [int]$sPick -le $skinOptions.Count) { $newSkin = $skinOptions[[int]$sPick - 1].Id }
                else { $newSkin = $oldSkin }
                if ($newSkin -notmatch '^\d{7,}$') { throw "Invalid Skin ID '$newSkin'." }
                $targetMap[$oldSkin] = $newSkin
            }

            $updatePortrait = ((Read-Host "`nUpdate UI portrait icon to match new skin? [y/N]").Trim().ToLower() -eq 'y')
            Invoke-RedirectGalactaMod -ModEntries $selectedGroup -TargetMap $targetMap -UpdatePortrait $updatePortrait
            Write-Host "`nSUCCESS! Swapped '$($selectedGroup[0].Display)' (backup saved to other\pg_backups\$($selectedGroup[0].SubFolder))." -ForegroundColor Green
            Read-Host "Press Enter to return to menu"
        }

        if ($choice -eq '2') {
            if (-not (Test-Path $PgBackupRoot)) { Write-Host "`nNo Project Galacta backups found yet." -ForegroundColor Yellow; Read-Host "Press Enter"; continue }
            $baks = @(Get-ChildItem -Path $PgBackupRoot -Directory)
            if ($baks.Count -eq 0) { Write-Host "`nNo Project Galacta backups found yet." -ForegroundColor Yellow; Read-Host "Press Enter"; continue }
            Write-Host "`nBacked-Up Project Galacta Mods:" -ForegroundColor Yellow
            for ($i = 0; $i -lt $baks.Count; $i++) {
                $dispFile = Join-Path $baks[$i].FullName '_display.txt'
                $label = if (Test-Path $dispFile) { (Get-Content $dispFile -Raw).Trim() } else { $baks[$i].Name }
                Write-Host ("  [{0}] {1}" -f ($i + 1), $label)
            }
            $rPick = (Read-Host "`nSelect mod number to restore (or 0 to cancel)").Trim()
            if ($rPick -eq '0' -or $rPick -notmatch '^\d+$') { continue }
            $rIdx = [int]$rPick - 1
            if ($rIdx -lt 0 -or $rIdx -ge $baks.Count) { continue }

            $selBak = $baks[$rIdx]
            $subFolder = $selBak.Name
            $curBundle = Find-ConvertedBundle -SubFolder $subFolder
            if ($curBundle) { Remove-Item "$curBundle.*" -Force -ErrorAction SilentlyContinue }
            New-Item -ItemType Directory -Force -Path $GalactaConvertedDir | Out-Null
            foreach ($bf in Get-ChildItem $selBak.FullName -File) {
                if ($bf.Name -notin @('_orig_lines.txt', '_display.txt')) { Copy-Item $bf.FullName $GalactaConvertedDir -Force }
            }

            $origLinesFile = Join-Path $selBak.FullName '_orig_lines.txt'
            if ((Test-Path $origLinesFile) -and (Test-Path $GalactaManifestPath)) {
                $keptLines = [System.IO.File]::ReadAllLines($GalactaManifestPath) | ForEach-Object { $_.Trim([char]0xFEFF) } |
                    Where-Object { -not [string]::IsNullOrWhiteSpace($_) -and $_ -notmatch "/$subFolder/" }
                $restoredLines = [System.IO.File]::ReadAllLines($origLinesFile) | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }
                $finalText = ((@($keptLines) + @($restoredLines)) -join "`r`n") + "`r`n"
                [System.IO.File]::WriteAllBytes($GalactaManifestPath, $Ascii.GetBytes($finalText))
                [System.IO.File]::WriteAllBytes($TxtManifestPath, $Ascii.GetBytes($finalText))
            }

            Remove-Item $selBak.FullName -Recurse -Force
            Write-Host "`nSUCCESS! Restored '$subFolder' from other\pg_backups." -ForegroundColor Green
            Read-Host "Press Enter to return to menu"
        }

        if ($choice -eq '3') {
            $mods = @(Get-StandardMods)
            if ($mods.Count -eq 0) { Write-Host "`nNo standard .utoc mods found in ~mods." -ForegroundColor Yellow; Read-Host "Press Enter"; continue }
            Write-Host "`nStandard Mods in ~mods:" -ForegroundColor Yellow
            for ($i = 0; $i -lt $mods.Count; $i++) {
                Write-Host ("  [{0}] {1} ({2} MB)" -f ($i + 1), $mods[$i].Label, $mods[$i].SizeMB)
            }
            $mPick = (Read-Host "`nSelect mod number to swap (or 0 to cancel)").Trim()
            if ($mPick -eq '0' -or $mPick -notmatch '^\d+$') { continue }
            $mIdx = [int]$mPick - 1
            if ($mIdx -lt 0 -or $mIdx -ge $mods.Count) { continue }

            Invoke-RedirectStandardMod -ModObj $mods[$mIdx]
            Read-Host "`nPress Enter to return to menu"
        }

        if ($choice -eq '4') {
            if (-not (Test-Path $StdBackupRoot)) { Write-Host "`nNo standard mod backups found yet." -ForegroundColor Yellow; Read-Host "Press Enter"; continue }
            $baks = @(Get-ChildItem -Path $StdBackupRoot -Directory)
            if ($baks.Count -eq 0) { Write-Host "`nNo standard mod backups found yet." -ForegroundColor Yellow; Read-Host "Press Enter"; continue }
            Write-Host "`nBacked-Up Standard Mods:" -ForegroundColor Yellow
            for ($i = 0; $i -lt $baks.Count; $i++) { Write-Host ("  [{0}] {1}" -f ($i + 1), $baks[$i].Name) }
            $bPick = (Read-Host "`nSelect mod number to restore (or 0 to cancel)").Trim()
            if ($bPick -eq '0' -or $bPick -notmatch '^\d+$') { continue }
            $bIdx = [int]$bPick - 1
            if ($bIdx -lt 0 -or $bIdx -ge $baks.Count) { continue }

            $selBak = $baks[$bIdx]
            $origDirFile = Join-Path $selBak.FullName '_orig_path.txt'
            $targetRestoreDir = if (Test-Path $origDirFile) { (Get-Content $origDirFile -Raw).Trim() } else { $ModsDir }
            Remove-Item (Join-Path $targetRestoreDir "$($selBak.Name).*") -Force -ErrorAction SilentlyContinue
            New-Item -ItemType Directory -Force -Path $targetRestoreDir | Out-Null
            foreach ($bf in Get-ChildItem $selBak.FullName -File) {
                if ($bf.Name -ne '_orig_path.txt') { Copy-Item $bf.FullName $targetRestoreDir -Force }
            }
            Remove-Item $selBak.FullName -Recurse -Force
            Write-Host "`nSUCCESS! Restored '$($selBak.Name)' to its original files." -ForegroundColor Green
            Read-Host "Press Enter to return to menu"
        }
    }
}
catch {
    Write-Host "`nERROR: $($_.Exception.Message)" -ForegroundColor Red
    Read-Host "`nPress Enter to exit"
}
