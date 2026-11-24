param(
    [Parameter(Mandatory = $true)] [string] $TargetAddress,
    [ValidateRange(1024, 65535)] [int] $Port = 5056,
    [string] $OutputDirectory = (Join-Path $PSScriptRoot '..\..\Logs\Experiment1PC')
)
$ErrorActionPreference = 'Stop'
if (-not (Get-Command python -ErrorAction SilentlyContinue)) {
    throw 'Python 3 is required. Install Python and ensure python is available in PowerShell.'
}
& python -u (Join-Path $PSScriptRoot 'receive_experiment_logs.py') --target-address $TargetAddress --port $Port --output-directory $OutputDirectory
if ($LASTEXITCODE -ne 0) { throw "Log receiver exited with code $LASTEXITCODE" }
