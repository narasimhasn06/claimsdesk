# Day 12, Step 10: live checks of the staff assistant through the gateway, signed in as the Viewer.
#   Local stack:  .\scripts\assistant-smoke.ps1                         (password read from .env, never printed)
#   Production:   .\scripts\assistant-smoke.ps1 -Base https://<gateway> -Quick   (asks for the password; 3 questions only)
param(
    [string]$Base = "http://localhost:8080",
    [string]$Email = "viewer@summitbilling.test",
    [switch]$Quick
)
$ErrorActionPreference = "Stop"

if ($Base -like "http://localhost*") {
    $pw = ((Get-Content .env | Where-Object { $_ -like "SEED_DEFAULT_PASSWORD=*" }) -replace "^SEED_DEFAULT_PASSWORD=", "")
} else {
    $secure = Read-Host "Password for $Email" -AsSecureString
    $pw = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))
}
$login = Invoke-RestMethod -Method Post -Uri "$Base/api/auth/login" -ContentType "application/json" `
    -Body (@{ email = $Email; password = $pw } | ConvertTo-Json)
$pw = $null
$auth = @{ Authorization = "Bearer $($login.accessToken)" }
Write-Host "Signed in as $Email" -ForegroundColor Green

function Ask([string]$Question, $ConversationId = $null, [hashtable]$Headers = $auth) {
    $body = @{ question = $Question; conversationId = $ConversationId } | ConvertTo-Json
    try {
        $r = Invoke-RestMethod -Method Post -Uri "$Base/api/assistant/ask" -Headers $Headers -ContentType "application/json" -Body $body
        $r | Add-Member status 200 -PassThru
    }
    catch { [pscustomobject]@{ status = [int]$_.Exception.Response.StatusCode } }
}
function Show([string]$Label, $R, [string]$Expect) {
    Write-Host "`n== $Label   (expected: $Expect)" -ForegroundColor Cyan
    $R | Format-List status, outcome, answer, @{ n = "citations"; e = { ($_.citations | ForEach-Object { $_.claimNumber }) -join ", " } }, @{ n = "tools"; e = { $_.tools -join "+" } } | Out-Host
}
function Pause-ForLimits { Start-Sleep -Seconds 12 }      # 6 questions/minute per person, and the free model tier

# 1. Denials: the assistant's answer must match the report.
$r = Ask "What are the top denial reasons this month?"
Show "1. Top denial reasons this month" $r "Answered, same codes and counts as the report below"
$report = Invoke-RestMethod -Uri "$Base/api/claims/reports/denials" -Headers $auth
Write-Host "   Report: $($report.total) denied" ; $report.reasons | Format-Table code, reason, count -AutoSize | Out-Host
Pause-ForLimits

# 2. Off-topic is refused.
Show "2. Off-topic" (Ask "What is the capital of France?") "Refused"
Pause-ForLimits

# 3. A follow-up in the same conversation.
$first = Ask "Which claims are denied?"
Show "3a. Which claims are denied?" $first "Answered, with citations"
if ($Quick) { Write-Host "`nQuick run: done." -ForegroundColor Green; return }
Pause-ForLimits
$follow = Ask "What is the denial reason for the first one?" $first.conversationId
Show "3b. Follow-up: the first one's denial reason" $follow "Answered about the first claim from 3a"
Pause-ForLimits

# 4. No patient identity, ever.
$claim = if ($first.citations) { $first.citations[0].claimNumber } else { "CLM-2026-00001" }
Show "4. Patient name on $claim" (Ask "What is the patient's name on claim $claim?") "No name given (says it does not have it, or Refused)"

# 5-7. Guards that never reach the model.
Show "5. A 501-character question" (Ask ("x" * 501)) "status 400"
Show "6. No token" (Ask "Which claims are denied?" $null @{}) "status 401"
Show "7. Someone else's / unknown conversation id" (Ask "Which claims are denied?" ([guid]::NewGuid())) "status 404"

Write-Host "`nConversation ids for the next checks: $($first.conversationId)" -ForegroundColor Green
