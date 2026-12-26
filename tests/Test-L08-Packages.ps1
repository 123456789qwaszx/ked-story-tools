param(
    [string]$Classic = "$PSScriptRoot/../../ked-template-classic/Builds/L08-final/templates/ked-template-classic/0.7.2/ked-template-classic-v0.7.2-win-x64.zip",
    [string]$Cycle = "$PSScriptRoot/../../ked-template-cycle/Builds/L08/templates/ked-template-cycle/0.7.2/ked-template-cycle-v0.7.2-win-x64.zip",
    [string]$Cli = "$PSScriptRoot/../src/St.Cli/bin/Debug/net10.0/st.exe"
)
$ErrorActionPreference = 'Stop'
$work = [IO.Directory]::CreateTempSubdirectory('L08 실물 검사 ').FullName
"Copies: $work"
function Assert-Check($ok, $message) {
    if (!$ok) { throw $message }
}
function Get-Digest($path) { (Get-FileHash -LiteralPath $path).Hash.ToLowerInvariant() }
function Invoke-Check($verb, $target) {
    $output = & $Cli $verb $target --json --utf8 2> "$work/error.txt"
    Assert-Check ($LASTEXITCODE -eq 0) "$verb $target $(Get-Content "$work/error.txt") $output"
    $output | ConvertFrom-Json
}

$failures = @()
foreach ($package in @($Classic, $Cycle)) {
    $archive = [IO.Compression.ZipFile]::OpenRead((Resolve-Path $package).Path)
    try {
        $manifest = Join-Path $work 'ked-template.json'
        [IO.Compression.ZipFileExtensions]::ExtractToFile($archive.GetEntry('ked-template.json'), $manifest, $true)
        $template = Get-Content $manifest -Raw | ConvertFrom-Json
        $id = $template.templateId
        Assert-Check ($template.version -eq '0.7.2' -and $id -eq $(if ($package -eq $Cycle) {'ked-template-cycle'} else {'ked-template-classic'})) $package
        "$id $($template.version) zip=$(Get-Digest $package) manifest=$(Get-Digest $manifest)"
        foreach ($kind in 'Starter','sample-project') {
            $root = Join-Path $work "$id $kind"
            try {
                foreach ($item in $template.files) {
                    if (!$item.path.StartsWith("$kind/", [StringComparison]::Ordinal)) { continue }
                    $relative = $item.path.Substring($kind.Length + 1)
                    Assert-Check ($relative -notmatch '(^|/)\.\.?(/|$)|[:\\]|^/') $relative
                    $path = Join-Path $root $relative
                    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
                    [IO.Compression.ZipFileExtensions]::ExtractToFile($archive.GetEntry($item.path), $path)
                    Assert-Check ((Get-Digest $path) -ceq $item.sha256) $relative
                }
                @{
                    format = 'ked-project/2'
                    projectId = [Guid]::NewGuid().ToString('N')
                    name = "$id $kind"
                    template = @{
                        id = $id
                        version = $template.version
                        fingerprint = Get-Digest $manifest
                        contentVersion = $template.contentVersion
                        saveVersion = $template.saveVersion
                    }
                } | ConvertTo-Json | Set-Content "$root/ked-project.json" -Encoding utf8NoBOM
                $game = "$root/game/script"
                $stage = "$root/story/staging"
                $entries = @(Get-ChildItem $game -Filter '*.progression.json' | ForEach-Object { (Get-Content $_ -Raw | ConvertFrom-Json).Nodes.DialogueEntryId })
                $original = @{}
                Get-ChildItem $game -Filter '*.yarn' | ForEach-Object { $original[$_.Name] = Get-Digest $_ }
                $titles = @(Select-String -Path "$game/*.yarn" -Pattern '^title:')
                $edges = @(Select-String -Path "$game/*.yarn" -Pattern '^\s*<<(jump|detour)\s')
                if ($package -eq $Cycle) {
                    Assert-Check ($entries.Count -eq 11 -and $titles.Count -eq 17 -and $edges.Count -eq 6) 'Cycle graph'
                }
                $result = Invoke-Check compose $stage
                Assert-Check ($result.owner -eq 'Tools' -and $result.scenes -eq $original.Count) 'owner or scene count'
                $record = Get-Content "$stage/.composed.json" -Raw | ConvertFrom-Json -AsHashtable
                Assert-Check ($record.files.Count -eq $original.Count) 'ownership'
                foreach ($name in $original.Keys) {
                    Assert-Check ((Get-Digest "$game/$name") -eq $original[$name] -and $record.files[$name] -eq $original[$name]) $name
                }
                $again = Invoke-Check compose $stage
                Assert-Check ($again.files.Count -eq 0) 'unstable second composition'
                $assets = Invoke-Check assets $root
                Assert-Check ($assets.ok -and $assets.format -eq 'st-assets/2' -and $assets.uses.Count -gt 0) 'assets'
                # 실제 분기 안의 대사도 연출을 보존한 채 바뀌고, 되돌리면 원래 바이트가 된다.
                $line = if ($package -eq $Cycle) { 'cy_meet_101' } else { 'sf01_001' }
                $match = Select-String -Path "$root/story/exported/yarn/*.yarn" -SimpleMatch "#line:$line"
                Assert-Check (@($match).Count -eq 1) $line
                $target = Join-Path $game $match.Filename
                $text = [IO.File]::ReadAllText($match.Path)
                [IO.File]::WriteAllText($match.Path, $text.Replace("#line:$line", "재합성 시험 #line:$line"))
                [void](Invoke-Check compose $stage)
                Assert-Check ([IO.File]::ReadAllText($target).Contains("재합성 시험 #line:$line")) $line
                [IO.File]::WriteAllText($match.Path, $text)
                [void](Invoke-Check compose $stage)
                Assert-Check ((Get-Digest $target) -eq $original[$match.Filename]) "restore $line"
                "PASS $id $kind entries=$($entries.Count) titles=$($titles.Count) edges=$($edges.Count) scenes=$($result.scenes) lines=$($result.lines) uses=$($assets.uses.Count) record=$(Get-Digest "$stage/.composed.json")"
            } catch {
                $failures += "$id $kind $($_.Exception.Message)"
            }
        }
    } finally { $archive.Dispose() }
}
if ($failures.Count) {
    foreach ($failure in $failures) { [Console]::Error.WriteLine($failure) }
    exit 1
}
'PASS L08 packages 4/4'
