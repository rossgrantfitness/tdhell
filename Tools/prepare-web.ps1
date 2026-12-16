# Post-build step for the browser build (run after TDFH -> Build Web).
# Unity's loader starts the game code from a blob: URL, which strict hosts (a Content-Security-Policy
# without blob: scripts, such as Claude artifacts) refuse. This writes an uncompressed copy of the
# framework script next to the build and points the loader's <script> tag at that real file instead.
# Harmless on ordinary hosts. Safe to run more than once.
$ErrorActionPreference = 'Stop'
$build = (Resolve-Path (Join-Path $PSScriptRoot '..\Builds\WebGL')).Path
$bd = Join-Path $build 'Build'

$gz = Get-ChildItem $bd -Filter '*.framework.js.unityweb' | Select-Object -First 1
if (-not $gz) { $gz = Get-ChildItem $bd -Filter '*.framework.js.gz' | Select-Object -First 1 }
if (-not $gz) { throw "No compressed framework file in $bd" }
$plainName = $gz.Name -replace '\.(unityweb|gz)$', ''
$plainPath = Join-Path $bd $plainName

$in = [IO.File]::OpenRead($gz.FullName)
try {
    $z = New-Object IO.Compression.GZipStream($in, [IO.Compression.CompressionMode]::Decompress)
    $out = [IO.File]::Create($plainPath)
    try { $z.CopyTo($out) } finally { $out.Dispose(); $z.Dispose() }
} finally { $in.Dispose() }

$loader = Get-ChildItem $bd -Filter '*.loader.js' | Select-Object -First 1
$js = [IO.File]::ReadAllText($loader.FullName)
$needle = 'a.src=s,'
if ($js.Contains('window.__tdfhFramework')) { Write-Host 'Loader already patched.' }
elseif ($js.Contains($needle)) {
    $js = $js.Replace($needle, 'a.src=window.__tdfhFramework||s,')
    [IO.File]::WriteAllText($loader.FullName, $js, (New-Object Text.UTF8Encoding $false))
    Write-Host 'Loader patched.'
} else { throw "Loader layout changed: '$needle' not found in $($loader.Name). Update Tools/prepare-web.ps1." }

$index = Join-Path $build 'index.html'
$html = [IO.File]::ReadAllText($index)
$tag = "<script>window.__tdfhFramework = 'Build/$plainName';</script>"
if (-not $html.Contains('__tdfhFramework')) {
    $html = $html.Replace('<script src="Build/', "$tag`n<script src=`"Build/")
    [IO.File]::WriteAllText($index, $html, (New-Object Text.UTF8Encoding $false))
}
Write-Host "Ready: $build (framework copy: Build/$plainName, $([math]::Round((Get-Item $plainPath).Length / 1KB)) KB)"
