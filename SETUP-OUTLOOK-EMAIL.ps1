# AI FARM - connect email to Outlook (Microsoft 365)
# Run this from the backend folder:  .\SETUP-OUTLOOK-EMAIL.ps1
# Secrets are stored with "dotnet user-secrets" (outside the project, never committed to git).
# For a real server, set the same names as environment variables instead, e.g. Email__Graph__ClientSecret.

$ErrorActionPreference = "Stop"

function Read-Secret($prompt) {
    $secure = Read-Host $prompt -AsSecureString
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
}

Write-Host ""
Write-Host "How should AI FARM send email through Outlook?" -ForegroundColor Cyan
Write-Host "  1) Microsoft Graph  - recommended for a Microsoft 365 (work/school) mailbox. Keeps working after December 2026."
Write-Host "  2) SMTP             - Microsoft 365 mailbox with SMTP AUTH enabled. Microsoft turns this off by default from end of December 2026."
Write-Host "  3) Gmail / other    - send from a Gmail address (needs a Google App Password) or any email service such as Brevo or SendGrid."
Write-Host ""
Write-Host "Note: a free personal @outlook.com / @hotmail.com address cannot be used with either option. See EMAIL-OUTLOOK-SETUP.md." -ForegroundColor Yellow
$choice = Read-Host "Choose 1, 2 or 3"

if ($choice -eq "1") {
    $tenant = Read-Host "Directory (tenant) ID"
    $client = Read-Host "Application (client) ID"
    $secret = Read-Secret "Client secret VALUE (not the secret ID)"
    $sender = Read-Host "Sender mailbox (the Microsoft 365 address emails are sent from)"

    dotnet user-secrets set "Email:Provider" "Graph" | Out-Null
    dotnet user-secrets set "Email:Graph:TenantId" $tenant | Out-Null
    dotnet user-secrets set "Email:Graph:ClientId" $client | Out-Null
    dotnet user-secrets set "Email:Graph:ClientSecret" $secret | Out-Null
    dotnet user-secrets set "Email:Graph:SenderMailbox" $sender | Out-Null
}
elseif ($choice -eq "2") {
    $user = Read-Host "Microsoft 365 mailbox address (used to sign in and as the From address)"
    $pass = Read-Secret "Mailbox password (or app password)"

    dotnet user-secrets set "Email:Provider" "Smtp" | Out-Null
    dotnet user-secrets set "Email:SmtpHost" "smtp.office365.com" | Out-Null
    dotnet user-secrets set "Email:SmtpPort" "587" | Out-Null
    dotnet user-secrets set "Email:Username" $user | Out-Null
    dotnet user-secrets set "Email:From" $user | Out-Null
    dotnet user-secrets set "Email:Password" $pass | Out-Null
}
elseif ($choice -eq "3") {
    $hostName = Read-Host "SMTP server (press Enter for Gmail: smtp.gmail.com)"
    if ([string]::IsNullOrWhiteSpace($hostName)) { $hostName = "smtp.gmail.com" }
    $port = Read-Host "Port (press Enter for 587)"
    if ([string]::IsNullOrWhiteSpace($port)) { $port = "587" }
    $user = Read-Host "Sign-in email address (also used as the From address)"
    $pass = Read-Secret "Password. For Gmail paste the 16-letter App Password (spaces are fine)"

    dotnet user-secrets set "Email:Provider" "Smtp" | Out-Null
    dotnet user-secrets set "Email:SmtpHost" $hostName | Out-Null
    dotnet user-secrets set "Email:SmtpPort" $port | Out-Null
    dotnet user-secrets set "Email:Username" $user | Out-Null
    dotnet user-secrets set "Email:From" $user | Out-Null
    dotnet user-secrets set "Email:Password" $pass | Out-Null
}
else {
    Write-Host "Nothing changed." -ForegroundColor Yellow
    exit 1
}

Write-Host ""
Write-Host "Saved. Next steps:" -ForegroundColor Green
Write-Host "  1) Restart the API (stop it, then run it again)."
Write-Host "  2) Log in as the Owner -> Settings -> Email (Outlook) -> 'Send test email to me'."
Write-Host "  3) Check your Outlook inbox (and the Junk folder)."
