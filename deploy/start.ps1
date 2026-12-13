# API 와 웹 서버를 켠다. 이 창을 닫거나 Ctrl+C 를 누르면 함께 꺼진다.
$api = Start-Process (Join-Path $PSScriptRoot 'Api\MiniMes.Api.exe') -NoNewWindow -PassThru
$web = Start-Process (Join-Path $PSScriptRoot 'Web\MiniMes.Web.exe') -NoNewWindow -PassThru
try { Wait-Process -Id $api.Id, $web.Id }
finally { $api, $web | Where-Object { -not $_.HasExited } | Stop-Process }
