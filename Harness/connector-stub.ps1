# Stands in for the Bot Framework connector so outbound bot replies can be inspected.
$listener = [System.Net.HttpListener]::new()
$listener.Prefixes.Add('http://localhost:3979/')
$listener.Start()
Write-Host 'Connector stub listening on http://localhost:3979/'

try {
    while ($listener.IsListening) {
        $ctx = $listener.GetContext()
        $reader = [IO.StreamReader]::new($ctx.Request.InputStream)
        $body = $reader.ReadToEnd()
        $reader.Dispose()

        if ($body) {
            $activity = $body | ConvertFrom-Json
            if ($activity.type -eq 'message') {
                Write-Host "`n=== BOT REPLY ===" -ForegroundColor Cyan
                Write-Host $activity.text
                Write-Host "=== END REPLY ===`n" -ForegroundColor Cyan
            }
            else {
                Write-Host "[$($activity.type)]"
            }
        }

        $payload = [Text.Encoding]::UTF8.GetBytes('{"id":"reply-' + [guid]::NewGuid().ToString('N').Substring(0, 8) + '"}')
        $ctx.Response.ContentType = 'application/json'
        $ctx.Response.ContentLength64 = $payload.Length
        $ctx.Response.OutputStream.Write($payload, 0, $payload.Length)
        $ctx.Response.Close()
    }
}
finally {
    $listener.Stop()
}
