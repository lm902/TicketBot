# End-to-end scenario: build up a thread with non-mention messages, then trigger with @TicketBot.
. (Join-Path $PSScriptRoot 'send-activity.ps1')

Write-Host '--- posting non-mention thread messages ---' -ForegroundColor Yellow

Send-Activity -Author 'Dana Whitfield' -AuthorId '29:dana' `
    -Text 'Timesheet approvals are broken since this morning. A supervisor clicks Approve on a submitted timesheet and the page just spins.' `
    -Attachments @((New-FileAttachment -Name 'screenshot-error.png' -DownloadUrl 'http://localhost:8111/screenshot-error.png'))

Send-Activity -Author 'Marco Reyes' -AuthorId '29:marco' `
    -Text 'Same here. I expected it to move to Approved, instead it stays in Submitted and the audit log shows nothing.'

Send-Activity -Author 'Dana Whitfield' -AuthorId '29:dana' `
    -Text 'Steps: open Timesheets, pick any submitted timesheet for last week, click Approve, wait. Reproduces for every supervisor. Console output attached.' `
    -Attachments @((New-FileAttachment -Name 'diagnostics.log' -DownloadUrl 'http://localhost:8111/diagnostics.log'))

Send-Activity -Author 'Priya Anand' -AuthorId '29:priya' `
    -Text 'This blocks payroll on Friday and all 40 supervisors are stuck, so we need it today.'

Write-Host '--- triggering with a mention ---' -ForegroundColor Yellow

Send-Activity -Author 'Dana Whitfield' -AuthorId '29:dana' -Text 'please file this' -MentionBot
