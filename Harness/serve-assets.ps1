# Serves Harness/assets over HTTP to stand in for Teams pre-signed download URLs.
$assets = Join-Path $PSScriptRoot 'assets'
$listener = [System.Net.HttpListener]::new()
$listener.Prefixes.Add('http://localhost:8111/')
$listener.Start()
Write-Host "Serving $assets on http://localhost:8111/"

$types = @{ '.png' = 'image/png'; '.jpg' = 'image/jpeg'; '.log' = 'text/plain'; '.txt' = 'text/plain'; '.html' = 'text/html' }

try {
    while ($listener.IsListening) {
        $ctx = $listener.GetContext()
        $name = [IO.Path]::GetFileName($ctx.Request.Url.LocalPath)
        $path = Join-Path $assets $name

        if ($name -and (Test-Path -LiteralPath $path -PathType Leaf)) {
            $bytes = [IO.File]::ReadAllBytes($path)
            $ext = [IO.Path]::GetExtension($name).ToLowerInvariant()
            $ctx.Response.ContentType = if ($types.ContainsKey($ext)) { $types[$ext] } else { 'application/octet-stream' }
            $ctx.Response.ContentLength64 = $bytes.Length
            $ctx.Response.OutputStream.Write($bytes, 0, $bytes.Length)
            Write-Host "200 $name ($($bytes.Length) bytes)"
        }
        else {
            $ctx.Response.StatusCode = 404
            Write-Host "404 $name"
        }

        $ctx.Response.Close()
    }
}
finally {
    $listener.Stop()
}
