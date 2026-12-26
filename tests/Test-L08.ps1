param(
    [string] $Materials = "$PSScriptRoot/../../ked-launcher/docs/L08",
    [string] $Cli = "$PSScriptRoot/../src/St.Cli/bin/Debug/net10.0/st.exe",
    [string] $Director
)
$ErrorActionPreference = 'Stop'
$work = [IO.Directory]::CreateTempSubdirectory('L08 한글 작품 ').FullName
"Copy: $work"
function Assert-Result($condition, $message) {
    if (!$condition) { throw $message }
}
function Invoke-Tools($verb, $target, $expected = 0) {
    $output = & $Cli $verb $target --json --utf8 2> "$work/error.txt"
    Assert-Result ($LASTEXITCODE -eq $expected) "$verb $target $output $(Get-Content "$work/error.txt")"
    if ($output) { $output | ConvertFrom-Json }
}
function Get-Digest($file) { (Get-FileHash $file).Hash.ToLowerInvariant() }
foreach ($name in 'classic','dialogue','cycle','empty') {
    Copy-Item "$Materials/fixtures/$name" "$work/$name" -Recurse -Force
}
$root = "$work/classic"
$stage = "$root/story/staging"
$game = "$root/game/script"
$file = 'z_depart_room.yarn'
$record = "$stage/.composed.json"
$dialogue = "$root/story/exported/yarn/$file"
$manifest = "$root/story/project.vnproject.json"
$hash = Get-Digest "$root/ked-project.json"
$first = Invoke-Tools compose $stage
Assert-Result ($first.scenes -eq 2 -and $first.owner -eq 'Tools') 'classic'
Assert-Result ((Select-String -Path "$game/$file" -Pattern '^<<').Count -eq 2) 'commands'
Assert-Result ((Get-Digest "$game/a_arrive_room.yarn") -eq (Get-Digest "$root/story/exported/yarn/a_arrive_room.yarn")) 'dialogue only'
Assert-Result (!(Test-Path "$stage/a_arrive_room.yarn")) 'unwanted staging'
if ($Director) {
    [void][Reflection.Assembly]::LoadFrom((Resolve-Path $Director).Path)
    $chapter = "$root/story/chapters/sf_00000001.vnstory.json"
    $text = [IO.File]::ReadAllText($chapter)
    [IO.File]::WriteAllText($chapter, $text.Replace('두 장','세 장'))
    $project = [Vn.Authoring.Serialization.ProjectStore]::Load($manifest).Project
    [void][Vn.Authoring.Serialization.DirectorSave]::ExportCopy($manifest, $project, $hash, $false)
} else {
    [IO.File]::WriteAllText($dialogue, [IO.File]::ReadAllText($dialogue).Replace('두 장','세 장'))
}
$second = Invoke-Tools compose $stage
Assert-Result ((Select-String -Path "$game/$file" -Pattern '^<<').Count -eq 2 -and
    [IO.File]::ReadAllText("$game/$file").Contains('세 장')) 'edited dialogue'
$files = (Get-Content $record -Raw | ConvertFrom-Json -AsHashtable).files
Assert-Result ($files.Count -eq 2) 'ownership'
foreach ($key in $files.Keys) {
    Assert-Result ((Get-Digest "$game/$key") -eq $files[$key]) $key
    "$key $($files[$key])"
}
".composed.json $(Get-Digest $record)"
$last = Get-Digest $record
$source = [IO.File]::ReadAllText("$stage/$file")
[IO.File]::WriteAllText("$stage/$file", $source.Replace('demo_001','missing'))
$bad = Invoke-Tools compose $stage 1
Assert-Result ($bad.errors -match 'missing') 'missing line'
[IO.File]::WriteAllText("$stage/$file", $source)
$original = [IO.File]::ReadAllBytes("$game/$file")
[IO.File]::AppendAllText("$game/$file", "// external")
$bad = Invoke-Tools compose $stage 1
Assert-Result ($bad.files.change -contains 'held' -and (Get-Digest $record) -eq $last -and
    [IO.File]::ReadAllText("$game/$file").EndsWith('// external')) 'external'
[IO.File]::WriteAllBytes("$game/$file", $original)
Move-Item "$stage/$file" "$work/removed.yarn"
$archive = "$stage/z_depart_room.retired.yarn"
[IO.File]::WriteAllText($archive, $source)
$archived = Get-Digest $archive
$bad = Invoke-Tools compose $stage 1
Assert-Result ((Get-Digest $record) -eq $last -and $bad.errors -match 'Director') 'unconfirmed removal'
if ($Director) {
    [void][Vn.Authoring.Serialization.DirectorSave]::Save($manifest, $project, $hash, $false, $true, $null)
    $owned = (Get-Content "$root/story/exported/.delivered.json" -Raw | ConvertFrom-Json).files
    Assert-Result (!(Test-Path $record) -and @($owned | Where-Object format -eq 'DialogueYarn').Count -eq 2) 'return to Director'
    $skip = Invoke-Tools compose $stage
    Assert-Result ($skip.owner -eq 'Director' -and (Get-Digest $archive) -eq $archived -and !(Test-Path $record)) 'archive retained'
    'PASS Director export and confirmed removal with retired Yarn'
}
$empty = New-Item "$work/dialogue/story/staging" -ItemType Directory
$skip = Invoke-Tools compose $empty.FullName
Assert-Result ($skip.owner -eq 'Director' -and !(Get-ChildItem $empty.FullName -Force)) 'empty staging'
foreach ($name in 'classic','dialogue','cycle') {
    $uses = Invoke-Tools assets "$work/$name"
    Assert-Result ($uses.ok -and $uses.format -eq 'st-assets/2') $name
}
$failed = Invoke-Tools assets "$work/empty" 1
Assert-Result (!$failed.ok -and !(Get-ChildItem "$work/empty" -Directory)) 'empty'
[IO.File]::WriteAllText("$game/$file", [IO.File]::ReadAllText("$game/$file").Replace('---', "---`n<<at start bgm audio/night>>"))
$uses = Invoke-Tools assets $root
Assert-Result ($uses.uses[0].name -eq 'audio/night' -and $uses.uses[0].line -eq 'demo_001') 'usage'
$uses.uses | ConvertTo-Json -Compress
foreach ($case in 'duplicate','missing','escape','schedule') {
    $fixture = if ($case -eq 'schedule') { 'cycle' } else { 'classic' }
    $copy = "$work/$case"
    Copy-Item "$Materials/fixtures/$fixture" $copy -Recurse -Force
    $scriptDir = "$copy/game/script"
    switch ($case) {
        duplicate {
            $path = "$scriptDir/a_arrive_room.yarn"
            [IO.File]::WriteAllText($path, [IO.File]::ReadAllText($path).Replace('demo_002','demo_001'))
        }
        missing { Move-Item "$scriptDir/$file" "$work/missing.yarn" }
        escape {
            $path = "$scriptDir/index.json"
            [IO.File]::WriteAllText($path, [IO.File]::ReadAllText($path).Replace('z_depart.progression','../z_depart.progression'))
        }
        schedule {
            $path = "$copy/game/cycle/schedule.json"
            [IO.File]::WriteAllText($path, [IO.File]::ReadAllText($path).Replace('ch_open','missing'))
        }
    }
    $failed = Invoke-Tools assets $copy 1
    Assert-Result ($failed.ok -eq $false -and $failed.message) $case
    "PASS invalid $case"
}
'PASS L08 Story Tools'
