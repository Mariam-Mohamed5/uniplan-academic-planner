# Configures the mailbox UniPlan uses to send password-reset codes (OTP) to users.
# The address and App Password are stored with "dotnet user-secrets" (outside the project folder, never in code).
#
# Run from the solution folder (where UniPlan.sln is):
#   powershell -ExecutionPolicy Bypass -File scripts\setup-email.ps1
#
# Gmail needs 2-Step Verification and an App Password: https://myaccount.google.com/apppasswords

$ErrorActionPreference = "Stop"
$api = Join-Path $PSScriptRoot "..\src\UniPlan.API"
if (-not (Test-Path (Join-Path $api "UniPlan.API.csproj"))) {
    Write-Host "Cannot find src\UniPlan.API. Run this script from the UniPlan solution folder." -ForegroundColor Red
    exit 1
}

Write-Host ""
Write-Host "UniPlan email setup" -ForegroundColor Cyan
Write-Host "1) Gmail   2) Outlook / Office 365   3) Other SMTP server"
$choice = Read-Host "Choose 1, 2 or 3 (default 1)"

switch ($choice) {
    "2"     { $smtpHost = "smtp.office365.com"; $port = "587"; $security = "StartTls" }
    "3"     {
              $smtpHost = Read-Host "SMTP host"
              $port = Read-Host "Port (usually 587)"
              $security = Read-Host "Security: StartTls, SslOnConnect or None (usually StartTls)"
            }
    default { $smtpHost = "smtp.gmail.com"; $port = "587"; $security = "StartTls" }
}

$address = Read-Host "Sender email address (e.g. yourname@gmail.com)"
if ($address -notmatch "^\S+@\S+\.\S+$") { Write-Host "That is not a valid email address." -ForegroundColor Red; exit 1 }

$secure = Read-Host "App Password (16 letters for Gmail; input is hidden)" -AsSecureString
$plain = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))
$plain = $plain -replace "\s", ""
if ([string]::IsNullOrWhiteSpace($plain)) { Write-Host "The password is empty." -ForegroundColor Red; exit 1 }

Push-Location $api
try {
    dotnet user-secrets set "Email:Host" $smtpHost | Out-Null
    dotnet user-secrets set "Email:Port" $port | Out-Null
    dotnet user-secrets set "Email:Security" $security | Out-Null
    dotnet user-secrets set "Email:Username" $address | Out-Null
    dotnet user-secrets set "Email:Password" $plain | Out-Null
    dotnet user-secrets set "Email:FromAddress" $address | Out-Null
} finally {
    Pop-Location
    $plain = $null
}

Write-Host ""
Write-Host "Saved. Restart the API (dotnet run --project src/UniPlan.API)." -ForegroundColor Green
Write-Host "Then log in as admin and press 'Send test email' on the 'Semester and rules' page."
