# Lab 4: run once on the broker's laptop, so other computers can reach both brokers.
# Right-click -> Run with PowerShell (it asks for admin), or: powershell -ExecutionPolicy Bypass -File allow_lan.ps1
# To undo:  powershell -ExecutionPolicy Bypass -File allow_lan.ps1 -Remove

param([switch]$Remove)

# Windows lets only an administrator change these two things, so ask for admin and start again.
$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $admin) {
    $arguments = "-ExecutionPolicy Bypass -NoExit -File `"$PSCommandPath`""
    if ($Remove) { $arguments += " -Remove" }
    Start-Process powershell -Verb RunAs -ArgumentList $arguments
    exit
}

$user = "$env:USERDOMAIN\$env:USERNAME"

if ($Remove) {
    netsh http delete urlacl url=http://+:8080/
    netsh advfirewall firewall delete rule name="Lab4 HTTP broker 8080"
    netsh advfirewall firewall delete rule name="Lab4 gRPC broker 50051"
    Write-Host "Removed. The HTTP broker listens on localhost only again."
    exit
}

# Part 1: HttpListener may listen on http://+:8080/ (every network card) without admin.
netsh http add urlacl url=http://+:8080/ user=$user

# Both parts: let other computers in, on any network (a phone hotspot is often a "Public" network).
netsh advfirewall firewall add rule name="Lab4 HTTP broker 8080" dir=in action=allow protocol=TCP localport=8080 profile=any
netsh advfirewall firewall add rule name="Lab4 gRPC broker 50051" dir=in action=allow protocol=TCP localport=50051 profile=any

Write-Host "Done. Start the brokers normally; they print this computer's IPs."
