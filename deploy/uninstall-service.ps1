# Mini-MES 서비스를 지운다. 데이터와 로그, 설정은 지우지 않는다. (EP17)
#Requires -RunAsAdministrator
$ErrorActionPreference = 'Stop'
foreach ($name in 'MiniMesWeb', 'MiniMesApi') {
    if (-not (Get-Service $name -ErrorAction SilentlyContinue)) { continue }
    Stop-Service $name
    sc.exe delete $name | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "서비스를 지우지 못했습니다: $name" }
}
Write-Output "프로그램: $env:ProgramFiles\MiniMES"
Write-Output "데이터와 로그: $env:ProgramData\MiniMES"
Write-Output '필요 없으면 백업한 뒤 직접 지우세요.'
