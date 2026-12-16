Set-Location "$PSScriptRoot/.."
docker compose --profile demo config -q
docker compose --profile demo ps -a
foreach ($site in 'geocontext','agent1','agent2') {
    curl.exe --ssl-revoke-best-effort --noproxy '*' --cacert .local/root.crt --resolve "${site}.localhost:443:127.0.0.1" -fsS -o NUL -w "$site %{http_code}\n" "https://$site.localhost/health"
    if ($LASTEXITCODE) { $failed = $true }
}
if ($failed) { exit 1 }
