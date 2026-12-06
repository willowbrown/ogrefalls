# Wraps the macOS publish output (publish-mac\<rid>) into OgreFalls.app bundles and packs each into a
# .tar.gz that keeps the program's "executable" permission (a zip made on Windows loses it).
# Run after:  dotnet publish OgreFalls/OgreFalls.csproj -c Release -r osx-arm64 --self-contained true -p:PublishSingleFile=true -o publish-mac\osx-arm64
#        and the same with osx-x64.
param([string]$Version = "3.7")
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$out = Join-Path $root "publish-mac"

# The app icon: an .icns holding the 256x256 PNG.
$png = [IO.File]::ReadAllBytes((Join-Path $root "OgreFalls\icon.png"))
function Get-BigEndian([int]$n) { [byte[]]$b = [BitConverter]::GetBytes($n); [Array]::Reverse($b); , $b }
$icns = New-Object System.Collections.Generic.List[byte]
$icns.AddRange([byte[]][Text.Encoding]::ASCII.GetBytes("icns")); $icns.AddRange([byte[]](Get-BigEndian (16 + $png.Length)))
$icns.AddRange([byte[]][Text.Encoding]::ASCII.GetBytes("ic08")); $icns.AddRange([byte[]](Get-BigEndian (8 + $png.Length)))
$icns.AddRange($png)

$plist = @"
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleName</key><string>OgreFalls</string>
    <key>CFBundleDisplayName</key><string>OgreFalls</string>
    <key>CFBundleIdentifier</key><string>com.ogrefalls.game</string>
    <key>CFBundleExecutable</key><string>OgreFalls</string>
    <key>CFBundleIconFile</key><string>OgreFalls</string>
    <key>CFBundlePackageType</key><string>APPL</string>
    <key>CFBundleShortVersionString</key><string>$Version</string>
    <key>CFBundleVersion</key><string>$Version</string>
    <key>LSApplicationCategoryType</key><string>public.app-category.role-playing-games</string>
    <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
"@

foreach ($pair in @(@("osx-arm64", "AppleSilicon"), @("osx-x64", "Intel")))
{
    $rid = $pair[0]; $label = $pair[1]
    $src = Join-Path $out $rid
    if (-not (Test-Path (Join-Path $src "OgreFalls"))) { throw "Missing $src\OgreFalls - publish for $rid first." }
    $stage = Join-Path $out "stage-$rid"
    if (Test-Path $stage) { Remove-Item -Recurse -Force $stage -Confirm:$false }
    $app = Join-Path $stage "OgreFalls.app"
    $macos = Join-Path $app "Contents\MacOS"; $res = Join-Path $app "Contents\Resources"
    New-Item -ItemType Directory -Force $macos, $res | Out-Null
    # The game finds libraylib.dylib and icon.png beside its executable.
    foreach ($f in "OgreFalls", "libraylib.dylib", "icon.png") { Copy-Item (Join-Path $src $f) $macos }
    [IO.File]::WriteAllBytes((Join-Path $res "OgreFalls.icns"), $icns.ToArray())
    [IO.File]::WriteAllText((Join-Path $app "Contents\Info.plist"), $plist, (New-Object Text.UTF8Encoding($false)))

    # An mtree list tells tar each entry's permissions: the program 0755, everything else 0644.
    $lines = @("#mtree")
    $lines += "./OgreFalls.app type=dir mode=0755"
    $lines += "./OgreFalls.app/Contents type=dir mode=0755"
    $lines += "./OgreFalls.app/Contents/MacOS type=dir mode=0755"
    $lines += "./OgreFalls.app/Contents/Resources type=dir mode=0755"
    foreach ($f in Get-ChildItem -Recurse -File $app)
    {
        $rel = "./" + $f.FullName.Substring($stage.Length + 1).Replace('\', '/')
        $mode = if ($f.Name -eq "OgreFalls") { "0755" } else { "0644" }
        $lines += "$rel type=file mode=$mode contents=$rel"
    }
    $spec = Join-Path $stage "files.mtree"
    [IO.File]::WriteAllLines($spec, $lines, (New-Object Text.UTF8Encoding($false)))
    $tgz = Join-Path $out "OgreFalls-$Version-macOS-$label.tar.gz"
    Push-Location $stage
    try { & tar.exe -czf $tgz "@files.mtree"; if ($LASTEXITCODE -ne 0) { throw "tar failed" } } finally { Pop-Location }
    Write-Output "$tgz"
}
