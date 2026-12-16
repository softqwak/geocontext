Set-Location "$PSScriptRoot/.."
docker compose --profile docs config -q
docker compose --profile docs ps -a
foreach ($site in 'geocontext') {
    curl.exe --ssl-revoke-best-effort --noproxy '*' --cacert ../cybercore-gateway/.local/root.crt --resolve "${site}.localhost:443:127.0.0.1" -fsS -o NUL -w "$site %{http_code}\n" "https://$site.localhost/health"
    if ($LASTEXITCODE) { $failed = $true }
}
if ($failed) { exit 1 }
