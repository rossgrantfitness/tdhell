# Serves the browser build (Builds/WebGL) at http://127.0.0.1:8090/ for local testing.
# Usage:  powershell -ExecutionPolicy Bypass -File Tools\serve-webgl.ps1 [-Port 8090] [-Root Builds\WebGL-artifact]
param([int]$Port = 8090, [string]$Root = (Join-Path $PSScriptRoot '..\Builds\WebGL'))
$root = (Resolve-Path $Root).Path
$types = @{ '.html'='text/html; charset=utf-8'; '.js'='application/javascript'; '.wasm'='application/wasm'; '.unityweb'='application/octet-stream';
            '.data'='application/octet-stream'; '.css'='text/css'; '.png'='image/png'; '.ico'='image/x-icon'; '.json'='application/json'; '.txt'='text/plain; charset=utf-8' }
$l = New-Object System.Net.HttpListener
$l.Prefixes.Add("http://127.0.0.1:$Port/")
$l.Start()
Write-Host "Serving $root at http://127.0.0.1:$Port/  (Ctrl+C to stop)"
while ($l.IsListening) {
    $ctx = $l.GetContext()
    $rel = [Uri]::UnescapeDataString($ctx.Request.Url.AbsolutePath.TrimStart('/'))
    if ($rel -eq '') { $rel = 'index.html' }
    $path = [IO.Path]::GetFullPath((Join-Path $root $rel))
    if ($path.StartsWith($root) -and (Test-Path $path -PathType Leaf)) {
        $bytes = [IO.File]::ReadAllBytes($path)
        $ext = [IO.Path]::GetExtension($path).ToLower()
        $ctx.Response.ContentType = if ($types.ContainsKey($ext)) { $types[$ext] } else { 'application/octet-stream' }
        $ctx.Response.Headers.Add('Cache-Control', 'no-cache')
        $ctx.Response.ContentLength64 = $bytes.Length
        $ctx.Response.OutputStream.Write($bytes, 0, $bytes.Length)
    } else { $ctx.Response.StatusCode = 404 }
    $ctx.Response.Close()
}
