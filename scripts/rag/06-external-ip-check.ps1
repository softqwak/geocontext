# 06-external-ip-check.ps1 — какой у вас внешний IP, PTR-запись, провайдер и локальный адрес.
# Нужен для проверки «белого» IP, статики и DDNS (см. документ «Статичный IP (SkyNet) — план действий»).
# Ничего не меняет. Для проверки WAN-адреса роутера откройте его веб-интерфейс (обычно http://192.168.31.1).
. "$PSScriptRoot\_common.ps1"

Write-Title 'Внешний IP (ipinfo.io)'
try {
    $info = Get-Json 'https://ipinfo.io/json' 15
    Write-Ok "IP: $($info.ip)"
    Write-Info "PTR/хост: $($info.hostname)"
    Write-Info "Провайдер: $($info.org)"
    Write-Info "Город: $($info.city), $($info.region), $($info.country)"
    if ($info.hostname -match 'pool') { Write-Warn 'В имени хоста есть "pool" — адрес, скорее всего, из пула динамических (не статический)' }
    Write-Title 'Обратная DNS-запись (PTR)'
    try { (Resolve-DnsName $info.ip -Type PTR -ErrorAction Stop | Where-Object Type -eq 'PTR' | ForEach-Object { Write-Info "$($_.NameHost)" }) } catch { Write-Warn 'PTR не найден' }
} catch {
    Write-Err "не удалось получить внешний IP: $($_.Exception.Message)"
}

Write-Title 'Локальные адреса этого ПК'
Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object { $_.IPAddress -notmatch '^169\.' } | ForEach-Object { Write-Info "$($_.InterfaceAlias): $($_.IPAddress)" }
Write-Info 'Сравните внешний IP с WAN-адресом в веб-интерфейсе роутера: если совпадают — NAT провайдера нет (адрес «белый»).'
