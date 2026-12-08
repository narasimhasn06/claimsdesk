param(
  [Parameter(Mandatory)][string]$LinkId,        # plink_... from the payment_links table
  [Parameter(Mandatory)][decimal]$Amount,       # in major units, e.g. 25.00
  [string]$PaymentId = "pay_sim_$(Get-Random)",
  [string]$EventId = "evt_sim_$(Get-Random)",
  [string]$Currency = "USD",
  [string]$Url = "http://localhost:8080/api/payments/webhook"
)
$secret = Read-Host "Webhook secret (RAZORPAY_WEBHOOK_SECRET)" -AsSecureString
$plain  = [System.Net.NetworkCredential]::new("", $secret).Password
$minor  = [long][math]::Round($Amount * 100)
$body = '{"event":"payment_link.paid","payload":{"payment_link":{"entity":{"id":"' + $LinkId + '"}},"payment":{"entity":{"id":"' + $PaymentId + '","amount":' + $minor + ',"currency":"' + $Currency + '"}}}}'
$bytes = [Text.Encoding]::UTF8.GetBytes($body)
$hmac  = [Security.Cryptography.HMACSHA256]::new([Text.Encoding]::UTF8.GetBytes($plain))
$sig   = ([BitConverter]::ToString($hmac.ComputeHash($bytes))).Replace("-", "").ToLower()
try {
  Invoke-RestMethod -Method Post -Uri $Url -Body $bytes -ContentType "application/json" `
    -Headers @{ "X-Razorpay-Signature" = $sig; "X-Razorpay-Event-Id" = $EventId }
} catch { "HTTP $($_.Exception.Response.StatusCode.value__)" }