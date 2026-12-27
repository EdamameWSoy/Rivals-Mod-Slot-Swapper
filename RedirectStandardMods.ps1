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
    '1052'='Iron Fist'; '1053'='Emma Frost'; '1054'='Phoenix'; '1055'='Blade'
    '1056'='Angela'; '1057'='Daredevil'; '1058'='Gambit'; '1060'='White Fox'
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

$RetocExe = Get-ChildItem -Path @($ScriptDir, 'C:\Modding', "$env:USERPROFILE\Downloads") -Recurse -Filter 'retoc.exe' -ErrorAction SilentlyContinue |
    Select-Object -First 1 -ExpandProperty FullName
if (-not $RetocExe -or -not (Test-Path $RetocExe)) {
    Write-Host "`nCould not find retoc.exe automatically." -ForegroundColor Yellow
    $RetocExe = (Read-Host "Paste the full path to retoc.exe here").Trim('"').Trim()
}
if (-not (Test-Path $RetocExe)) { throw "retoc.exe not found." }

$PaksDir       = Join-Path $GameRoot 'MarvelGame\Marvel\Content\Paks'
$ModsDir       = Join-Path $PaksDir '~mods'
$BackupRootDir = Join-Path $ScriptDir 'standard_backups'
$SkinNamesPath = Join-Path $ScriptDir 'skin_names.json'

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
    $modBakDir = Join-Path $BackupRootDir $ModObj.Name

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
        $baseId   = ([int]$heroId * 1000 + 1).ToString()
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
        Write-Host "  Marvel Rivals - Standard (Non-Galacta) Mod Skin Redirector" -ForegroundColor Cyan
        Write-Host "============================================================================" -ForegroundColor Cyan
        Write-Host "  [1] Redirect a Standard Mod in ~mods to a Different Skin"
        Write-Host "  [2] Restore a Standard Mod From Backup"
        Write-Host "  [3] Exit"
        $choice = (Read-Host "`nEnter 1, 2, or 3").Trim()
        if ($choice -eq '3') { break }

        if ($choice -eq '1') {
            $mods = @(Get-StandardMods)
            if ($mods.Count -eq 0) { Write-Host "`nNo standard .utoc mods found in ~mods." -ForegroundColor Yellow; Read-Host "Press Enter"; continue }
            Write-Host "`nStandard Mods in ~mods:" -ForegroundColor Yellow
            for ($i = 0; $i -lt $mods.Count; $i++) {
                Write-Host ("  [{0}] {1} ({2} MB)" -f ($i + 1), $mods[$i].Label, $mods[$i].SizeMB)
            }
            $mPick = (Read-Host "`nSelect mod number to redirect (or 0 to cancel)").Trim()
            if ($mPick -eq '0' -or $mPick -notmatch '^\d+$') { continue }
            $mIdx = [int]$mPick - 1
            if ($mIdx -lt 0 -or $mIdx -ge $mods.Count) { continue }

            Invoke-RedirectStandardMod -ModObj $mods[$mIdx]
            Read-Host "`nPress Enter to return to menu"
        }

        if ($choice -eq '2') {
            if (-not (Test-Path $BackupRootDir)) { Write-Host "`nNo backups found yet." -ForegroundColor Yellow; Read-Host "Press Enter"; continue }
            $baks = @(Get-ChildItem -Path $BackupRootDir -Directory)
            if ($baks.Count -eq 0) { Write-Host "`nNo backups found yet." -ForegroundColor Yellow; Read-Host "Press Enter"; continue }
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

