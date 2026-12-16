# Packs the browser build (Builds/WebGL, after Tools/prepare-web.ps1) for hosts that only serve
# standard web file types, such as a Claude artifact page:
#  - the gzip-compressed game code and data become base64 .txt files,
#  - a small fetch shim in index.html downloads them (with progress), decodes them and hands the
#    bytes to Unity's loader, which then decompresses them exactly as usual.
# Usage:  powershell -ExecutionPolicy Bypass -File Tools\pack-web-artifact.ps1 [-Out <folder>]
param([string]$Out = (Join-Path $PSScriptRoot '..\Builds\WebGL-artifact'))
$ErrorActionPreference = 'Stop'
$src = (Resolve-Path (Join-Path $PSScriptRoot '..\Builds\WebGL')).Path
if (-not (Test-Path (Join-Path $src 'Build\WebGL.framework.js'))) { throw 'Run Tools/prepare-web.ps1 first.' }
if (Test-Path $Out) { Remove-Item $Out -Recurse -Force -Confirm:$false }
New-Item -ItemType Directory -Force (Join-Path $Out 'Build') | Out-Null
New-Item -ItemType Directory -Force (Join-Path $Out 'StreamingAssets') | Out-Null
$Out = (Resolve-Path $Out).Path
$utf8 = New-Object Text.UTF8Encoding $false

Copy-Item (Join-Path $src 'Build\WebGL.framework.js') (Join-Path $Out 'Build')
Copy-Item (Join-Path $src 'StreamingAssets\*') (Join-Path $Out 'StreamingAssets') -ErrorAction SilentlyContinue

# Base64 text copies of the compressed binaries.
$sizes = @{}
foreach ($kind in 'wasm', 'data') {
    $bytes = [IO.File]::ReadAllBytes((Join-Path $src "Build\WebGL.$kind.unityweb"))
    $b64 = [Convert]::ToBase64String($bytes)
    [IO.File]::WriteAllText((Join-Path $Out "Build\WebGL.$kind.txt"), $b64, [Text.Encoding]::ASCII)
    $sizes[$kind] = $b64.Length
}

# Loader: take downloads from the shim when it is present.
$js = [IO.File]::ReadAllText((Join-Path $src 'Build\WebGL.loader.js'))
$needle = 'var e=b.fetchWithProgress,'
if (-not $js.Contains($needle)) { throw "Loader layout changed: '$needle' not found. Update Tools/pack-web-artifact.ps1." }
$js = $js.Replace($needle, 'var e=window.__tdfhFetch||b.fetchWithProgress,')
[IO.File]::WriteAllText((Join-Path $Out 'Build\WebGL.loader.js'), $js, $utf8)

$shim = @"
<script>
// Fetch shim: Unity asks for Build/*.unityweb; this host serves base64 .txt copies instead.
window.__tdfhFetch = function (url, opts) {
  var map = [[".wasm.unityweb", ".wasm.txt", $($sizes['wasm'])], [".data.unityweb", ".data.txt", $($sizes['data'])], [".framework.js.unityweb", ".framework.js", 0]];
  var target = url, b64 = false, expect = 0;
  for (var i = 0; i < map.length; i++) if (url.slice(-map[i][0].length) === map[i][0]) { target = url.slice(0, -map[i][0].length) + map[i][1]; b64 = map[i][1].slice(-4) === ".txt"; expect = map[i][2]; }
  var onProgress = (opts && opts.onProgress) || function () {};
  return fetch(target).then(async function (res) {
    if (!res.ok) throw new Error("HTTP " + res.status + " for " + target);
    var total = +res.headers.get("Content-Length") || expect, reader = res.body.getReader(), chunks = [], loaded = 0;
    for (;;) {
      var r = await reader.read(); if (r.done) break;
      chunks.push(r.value); loaded += r.value.length;
      onProgress({ type: "progress", loaded: loaded, total: Math.max(total, loaded), lengthComputable: total > 0 });
    }
    var bytes = new Uint8Array(loaded), o = 0;
    for (var c = 0; c < chunks.length; c++) { bytes.set(chunks[c], o); o += chunks[c].length; }
    if (b64) {
      var s = new TextDecoder().decode(bytes);
      if (Uint8Array.fromBase64) bytes = Uint8Array.fromBase64(s);
      else { var bin = atob(s); bytes = new Uint8Array(bin.length); for (var k = 0; k < bin.length; k++) bytes[k] = bin.charCodeAt(k); }
    }
    onProgress({ type: "load", loaded: loaded, total: loaded, lengthComputable: true });
    return { ok: true, status: 200, parsedBody: bytes };
  });
};
</script>
"@
$html = [IO.File]::ReadAllText((Join-Path $src 'index.html'))
$html = $html.Replace('<script src="Build/WebGL.loader.js">', "$shim<script src=`"Build/WebGL.loader.js`">")
$html = $html.Replace('the first visit downloads about 18 MB', 'the first visit downloads about 24 MB')
[IO.File]::WriteAllText((Join-Path $Out 'index.html'), $html, $utf8)

Get-ChildItem $Out -Recurse -File | ForEach-Object { '{0,-55} {1,8} KB' -f $_.FullName.Substring($Out.Length), [math]::Round($_.Length / 1KB) }
