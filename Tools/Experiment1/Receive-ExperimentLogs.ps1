param(
    [Parameter(Mandatory = $true)] [string] $TargetAddress,
    [ValidateRange(1024, 65535)] [int] $Port = 5056,
    [string] $OutputDirectory
)
$ErrorActionPreference = 'Stop'
# Resolve paths after parameter binding: PSScriptRoot can be empty in a param default.
$receiverScriptPath = $MyInvocation.MyCommand.Path
if ([string]::IsNullOrWhiteSpace($receiverScriptPath)) {
    throw 'Run this script with -File; do not paste its contents into PowerShell.'
}
$receiverScriptDirectory = [System.IO.Path]::GetDirectoryName([System.IO.Path]::GetFullPath($receiverScriptPath))
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = [System.IO.Path]::GetFullPath((Join-Path $receiverScriptDirectory '..\..\Logs\Experiment1PC'))
}
if (-not (Get-Command python -ErrorAction SilentlyContinue)) {
    throw 'Python 3 is required. Install Python and ensure python is available in PowerShell.'
}
& python -u (Join-Path $receiverScriptDirectory 'receive_experiment_logs.py') --target-address $TargetAddress --port $Port --output-directory $OutputDirectory
if ($LASTEXITCODE -ne 0) { throw "Log receiver exited with code $LASTEXITCODE" }
