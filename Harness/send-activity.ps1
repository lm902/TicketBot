# Posts simulated Teams channel activities at a locally running TicketBot.
param(
    [string]$Endpoint = 'http://localhost:3978/api/messages',
    [string]$ConversationId = '19:testchannel@thread.tacv2;messageid=1759881511856'
)

$botId = '28:ticketbot-app-id'
$script:seq = 0

function Send-Activity {
    param(
        [string]$Author,
        [string]$AuthorId,
        [string]$Text,
        [switch]$MentionBot,
        [array]$Attachments = @()
    )

    $script:seq++
    $entities = @()

    if ($MentionBot) {
        $Text = "<at>TicketBot</at> $Text"
        $entities += @{
            type     = 'mention'
            text     = '<at>TicketBot</at>'
            mentioned = @{ id = $botId; name = 'TicketBot' }
        }
    }

    $activity = @{
        type         = 'message'
        id           = "msg-$script:seq"
        timestamp    = (Get-Date).ToUniversalTime().ToString('o')
        serviceUrl   = 'http://localhost:3979/'
        channelId    = 'msteams'
        from         = @{ id = $AuthorId; name = $Author }
        recipient    = @{ id = $botId; name = 'TicketBot' }
        conversation = @{
            id               = $ConversationId
            conversationType = 'channel'
            isGroup          = $true
            tenantId         = 'tenant-abc'
        }
        channelData  = @{
            teamsTeamId    = '19:team@thread.tacv2'
            teamsChannelId = '19:testchannel@thread.tacv2'
            tenant         = @{ id = 'tenant-abc' }
        }
        text         = $Text
        textFormat   = 'plain'
        entities     = $entities
        attachments  = $Attachments
    }

    $body = $activity | ConvertTo-Json -Depth 12 -Compress
    $response = Invoke-WebRequest -Uri $Endpoint -Method Post -ContentType 'application/json' -Body $body -ErrorAction Stop
    Write-Host "[$script:seq] $Author -> HTTP $($response.StatusCode)"
}

function New-FileAttachment {
    param([string]$Name, [string]$DownloadUrl)

    @{
        contentType = 'application/vnd.microsoft.teams.file.download.info'
        name        = $Name
        content     = @{ downloadUrl = $DownloadUrl; uniqueId = [guid]::NewGuid().ToString(); fileType = [IO.Path]::GetExtension($Name).TrimStart('.') }
    }
}
