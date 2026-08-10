# Prints a JSON activity to paste into Agents Playground > Mock an Activity > Custom activity.
# The Playground chat box produces neither mention entities nor file attachments, so the
# @mention trigger and attachment path can only be exercised through a custom activity.
param(
    [switch]$WithAttachments,
    [string]$Text = 'please file this',
    [string]$Author = 'Dana Whitfield',
    [string]$AuthorId = 'user-id-0'
)

# Must match bot.id in .m365agentsplayground.yml, otherwise the mention check fails.
$botId = '00000000-0000-0000-0000-000000000011'
$teamId = '19:playground-team@thread.tacv2'

$attachments = @()
if ($WithAttachments) {
    foreach ($f in 'screenshot-error.png', 'diagnostics.log') {
        $attachments += @{
            contentType = 'application/vnd.microsoft.teams.file.download.info'
            name        = $f
            content     = @{
                downloadUrl = "http://localhost:8111/$f"
                uniqueId    = [guid]::NewGuid().ToString()
                fileType    = [IO.Path]::GetExtension($f).TrimStart('.')
            }
        }
    }
}

$activity = [ordered]@{
    type         = 'message'
    id           = [guid]::NewGuid().ToString()
    timestamp    = (Get-Date).ToUniversalTime().ToString('o')
    serviceUrl   = 'http://localhost:56150/_connector'
    channelId    = 'msteams'
    from         = @{ id = $AuthorId; name = $Author; aadObjectId = '00000000-0000-0000-0000-000000000020' }
    recipient    = @{ id = $botId; name = 'TicketBot' }
    conversation = @{
        isGroup          = $true
        conversationType = 'channel'
        tenantId         = '00000000-0000-0000-0000-000000000001'
        id               = $teamId
    }
    channelData  = @{
        tenant  = @{ id = '00000000-0000-0000-0000-000000000001' }
        team    = @{ id = $teamId; name = 'Product Support' }
        channel = @{ id = $teamId }
    }
    text         = "<at>TicketBot</at> $Text"
    textFormat   = 'plain'
    entities     = @(
        @{ type = 'mention'; text = '<at>TicketBot</at>'; mentioned = @{ id = $botId; name = 'TicketBot' } }
    )
    attachments  = $attachments
    locale       = 'en-US'
}

$activity | ConvertTo-Json -Depth 12
