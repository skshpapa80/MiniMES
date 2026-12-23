# 배포 폴더(dist)를 만든다.
# 사용법: powershell -ExecutionPolicy Bypass -File deploy\publish.ps1
param([string] $Out = (Join-Path $PSScriptRoot '..\dist'))
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '..\src'

if (Test-Path $Out) { throw "이미 있는 폴더입니다. 옮기거나 다른 이름을 지정하세요: $Out" }

foreach ($name in 'Api', 'Web', 'Wpf', 'Simulator') {
    dotnet publish (Join-Path $src "MiniMes.$name") -c Release -o (Join-Path $Out $name) -nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "배포 실패: $name" }
}
Copy-Item (Join-Path $PSScriptRoot '*.ps1') $Out -Exclude 'publish.ps1'
Write-Output "완료: $((Resolve-Path $Out).Path)"
