<#
Simulates Twilio's inbound-SMS webhook so STOP and START can be tested without a phone
(Twilio lists two-way SMS as unsupported for India). The signing key is your Twilio Auth Token,
read from the TWILIO_AUTH_TOKEN environment variable. Never hard-code it.
Usage: .\scripts\simulate-stop.ps1 -From +919876543210            (sends STOP)
       .\scripts\simulate-stop.ps1 -From +919876543210 -Body START
       .\scripts\simulate-stop.ps1 -From +919876543210 -BadSignature   (must answer 403)
#>
param(
    [Parameter(Mandatory)] [string]$From,
    [string]$Body = 'STOP',
    [string]$Url = 'http://localhost:8080/api/sms/inbound',   # must equal TWILIO_PUBLIC_BASE_URL + the path
    [switch]$BadSignature
)
$token = $env:TWILIO_AUTH_TOKEN
if (-not $token) { throw 'Set $env:TWILIO_AUTH_TOKEN first (see the usage notes).' }

$form = [ordered]@{ From = $From; Body = $Body; MessageSid = 'SMtest' + [guid]::NewGuid().ToString('N').Substring(0, 10) }
$keys = [string[]]$form.Keys
[Array]::Sort($keys, [StringComparer]::Ordinal)
$data = $Url
foreach ($k in $keys) { $data += $k + $form[$k] }

$hmac = New-Object System.Security.Cryptography.HMACSHA1 (, [Text.Encoding]::UTF8.GetBytes($token))
$signature = [Convert]::ToBase64String($hmac.ComputeHash([Text.Encoding]::UTF8.GetBytes($data)))
if ($BadSignature) { $signature = 'AAAA' + $signature.Substring(4) }

try {
    $r = Invoke-WebRequest -Uri $Url -Method Post -Body $form -Headers @{ 'X-Twilio-Signature' = $signature } -UseBasicParsing
    "HTTP $($r.StatusCode)"
} catch {
    "HTTP $([int]$_.Exception.Response.StatusCode)"
}