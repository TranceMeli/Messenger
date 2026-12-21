# Startet WeeOo lokal (API + Web) auf den naechsten freien Ports und oeffnet den Browser.
# Laeuft WeeOo schon (Port steht in %TEMP%\weeoo-port.txt), wird nur der Browser geoeffnet.
$root = Split-Path -Parent $PSScriptRoot
$stateFile = Join-Path $env:TEMP 'weeoo-port.txt'

function Test-Weeoo($port) {
  try { (Invoke-WebRequest "http://localhost:$port/" -UseBasicParsing -TimeoutSec 2).Content -match 'WeeOo' } catch { $false }
}
function Get-FreePort($start, $skip = @()) {
  $used = (Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue).LocalPort
  $p = $start
  while ($used -contains $p -or $skip -contains $p) { $p++ }
  $p
}

if (Test-Path $stateFile) {
  $known = [int](Get-Content $stateFile -First 1)
  if (Test-Weeoo $known) { Start-Process "http://localhost:$known"; exit }
}

$api = Get-FreePort 5272
$web = Get-FreePort 5173 @($api)
Set-Content $stateFile $web
$env:API_PORT = $api
$env:WEB_PORT = $web
$env:Account__PublicUrl = "http://localhost:$web"
Start-Process -FilePath 'cmd.exe' -ArgumentList '/k', 'title WeeOo && npm run dev' -WorkingDirectory $root
for ($i = 0; $i -lt 120 -and -not (Test-Weeoo $web); $i++) { Start-Sleep -Seconds 1 }
Start-Process "http://localhost:$web"
