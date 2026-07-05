[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$board = Join-Path $PSScriptRoot "..\docs\tickets\board.md"
if (-not (Test-Path $board)) { Write-Output "[board] docs/tickets/board.md 없음"; exit 0 }

$lines = Get-Content $board -Encoding UTF8
$sections = @{}
$current = $null
foreach ($line in $lines) {
    if ($line -match '^## (.+)$') { $current = $Matches[1].Trim(); $sections[$current] = @() }
    elseif ($current -and $line.Trim().StartsWith('-')) { $sections[$current] += $line.Trim() }
}

Write-Output "=== 티켓 보드 요약 (docs/tickets/board.md) ==="
foreach ($name in @('Need Review', 'Blocked', 'Started', 'Backlog')) {
    $items = @($sections[$name])
    Write-Output "[$name] $($items.Count)건"
    if ($items.Count -gt 0 -and $name -ne 'Backlog') {
        $items | ForEach-Object { Write-Output "  $_" }
    }
}
if (@($sections['Need Review']).Count -gt 0) {
    Write-Output ">> need_review 티켓이 있다. CLAUDE.md 규칙상 리뷰가 최우선 작업이다."
}
if (@($sections['Blocked']).Count -gt 0) {
    Write-Output ">> blocked 티켓의 질문/에스컬레이션에 답변이 필요하다."
}
