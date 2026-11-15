# Opens Claude Code in this project with the dev-pipeline toolkit loaded.
# Works on any computer: it looks for the toolkit in DEV_PIPELINE_TOOLKIT, the path used when the project was created,
# and next to the projects folder. If it is not found, install the plugin (see the toolkit README) and use plain claude.
Set-Location -LiteralPath $PSScriptRoot
$candidates = @($env:DEV_PIPELINE_TOOLKIT, 'F:\AndroidProjects\KalageeProject\multi-agent-setup', (Join-Path $PSScriptRoot '..\..\multi-agent-setup'), (Join-Path $PSScriptRoot '..\multi-agent-setup'))
$toolkit = $candidates | Where-Object { $_ -and (Test-Path -LiteralPath (Join-Path $_ '.claude-plugin\plugin.json')) } | Select-Object -First 1
$m = @(); if ($env:DEV_PIPELINE_MODEL) { $m = @('--model', $env:DEV_PIPELINE_MODEL) }
if ($toolkit) { claude --plugin-dir $toolkit @m }
else { Write-Host 'Toolkit folder not found. Set DEV_PIPELINE_TOOLKIT to its path, or install the dev-pipeline plugin.' -ForegroundColor Yellow; claude @m }
