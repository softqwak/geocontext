[CmdletBinding()]
param(
    [int]$GeoPort = 7443,
    [int]$AgentPort = 7444,
    [switch]$NoBrowser
)

$ErrorActionPreference = 'Stop'
$Root = $PSScriptRoot
$RuntimeDir = Join-Path $Root 'runtime'
$DotnetExe = Join-Path $RuntimeDir 'dotnet.exe'
$GeoDll = Join-Path $Root 'app\geocontext\GeoContext.Web.dll'
$AgentDll = Join-Path $Root 'app\agent\CyberCore.API.dll'
$DataDir = Join-Path $Root 'data'
$GeoData = Join-Path $DataDir 'geocontext'
$AgentData = Join-Path $DataDir 'agent'
$RunDir = Join-Path $DataDir 'run'
$CertDir = Join-Path $Root 'certs'
$LogDir = Join-Path $Root 'logs'
$CredentialsPath = Join-Path $DataDir 'credentials.txt'
$GeoPidPath = Join-Path $RunDir 'geocontext.pid'
$AgentPidPath = Join-Path $RunDir 'agent.pid'

function Write-Utf8NoBom {
    param([string]$Path, [string]$Text)
    [System.IO.File]::WriteAllText($Path, $Text, (New-Object System.Text.UTF8Encoding($false)))
}

function New-Secret {
    param([int]$Bytes = 24)
    $buffer = New-Object byte[] $Bytes
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($buffer) } finally { $rng.Dispose() }
    return [Convert]::ToBase64String($buffer).Replace('+', '-').Replace('/', '_').TrimEnd('=')
}

function Ensure-Certificate {
    $pfxPath = Join-Path $CertDir 'portable.pfx'
    $cerPath = Join-Path $CertDir 'portable.cer'
    $passwordPath = Join-Path $CertDir 'portable-password.txt'
    $certPassword = $null
    $valid = $false

    if ((Test-Path -LiteralPath $pfxPath -PathType Leaf) -and
        (Test-Path -LiteralPath $cerPath -PathType Leaf) -and
        (Test-Path -LiteralPath $passwordPath -PathType Leaf)) {
        $existing = ([System.IO.File]::ReadAllText($passwordPath)).Trim()
        if ($existing) {
            try {
                $probe = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($pfxPath, $existing)
                try { $valid = $probe.HasPrivateKey } finally { $probe.Dispose() }
                if ($valid) { $certPassword = $existing }
            } catch {
                $valid = $false
            }
        }
    }

    if (-not $valid) {
        Write-Host 'Создаём локальный HTTPS-сертификат для localhost...'
        $certPassword = New-Secret 24
        $rsa = [System.Security.Cryptography.RSA]::Create(2048)
        $cert = $null
        try {
            $request = New-Object System.Security.Cryptography.X509Certificates.CertificateRequest(
                'CN=GeoContext Local',
                $rsa,
                [System.Security.Cryptography.HashAlgorithmName]::SHA256,
                [System.Security.Cryptography.RSASignaturePadding]::Pkcs1)
            $san = New-Object System.Security.Cryptography.X509Certificates.SubjectAlternativeNameBuilder
            $san.AddDnsName('localhost')
            $san.AddDnsName('geocontext.localhost')
            $san.AddDnsName('agent.localhost')
            $san.AddIpAddress([System.Net.IPAddress]::Loopback)
            $request.CertificateExtensions.Add($san.Build($false))
            $request.CertificateExtensions.Add((New-Object System.Security.Cryptography.X509Certificates.X509BasicConstraintsExtension($false, $false, 0, $true)))
            $usage = [System.Security.Cryptography.X509Certificates.X509KeyUsageFlags]::DigitalSignature -bor
                     [System.Security.Cryptography.X509Certificates.X509KeyUsageFlags]::KeyEncipherment
            $request.CertificateExtensions.Add((New-Object System.Security.Cryptography.X509Certificates.X509KeyUsageExtension($usage, $true)))
            $oids = New-Object System.Security.Cryptography.OidCollection
            $null = $oids.Add((New-Object System.Security.Cryptography.Oid('1.3.6.1.5.5.7.3.1')))
            $request.CertificateExtensions.Add((New-Object System.Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension($oids, $false)))
            $cert = $request.CreateSelfSigned([DateTimeOffset]::UtcNow.AddDays(-1), [DateTimeOffset]::UtcNow.AddYears(5))
            $pfxBytes = $cert.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Pfx, $certPassword)
            $cerBytes = $cert.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Cert)
            [System.IO.File]::WriteAllBytes($pfxPath, $pfxBytes)
            [System.IO.File]::WriteAllBytes($cerPath, $cerBytes)
            Write-Utf8NoBom $passwordPath $certPassword
        } finally {
            if ($cert) { $cert.Dispose() }
            $rsa.Dispose()
        }
    }

    $trusted = $false
    try {
        $publicBytes = [System.IO.File]::ReadAllBytes($cerPath)
        $publicCert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2(, $publicBytes)
        try {
            $store = New-Object System.Security.Cryptography.X509Certificates.X509Store('Root', 'CurrentUser')
            $store.Open([System.Security.Cryptography.X509Certificates.OpenFlags]::ReadWrite)
            try {
                $present = $false
                foreach ($item in $store.Certificates) {
                    if ($item.Thumbprint -eq $publicCert.Thumbprint) { $present = $true; break }
                }
                if (-not $present) {
                    $store.Add($publicCert)
                    Write-Host 'Сертификат localhost добавлен в доверенные для текущего пользователя.'
                }
                $trusted = $true
            } finally {
                $store.Close()
            }
        } finally {
            $publicCert.Dispose()
        }
    } catch {
        Write-Warning ('Не удалось добавить сертификат в доверенные: ' + $_.Exception.Message)
        Write-Warning ('Импортируйте ' + $cerPath + ' в хранилище «Доверенные корневые центры сертификации» текущего пользователя.')
    }

    return [pscustomobject]@{
        Pfx = $pfxPath
        Password = $certPassword
        Cer = $cerPath
        Trusted = $trusted
    }
}

function Get-HttpResponse {
    param([string]$Url, [int]$TimeoutSeconds = 3)
    try {
        $request = [System.Net.HttpWebRequest]::Create($Url)
        $request.Method = 'GET'
        $request.Timeout = $TimeoutSeconds * 1000
        $request.ReadWriteTimeout = $TimeoutSeconds * 1000
        $request.AllowAutoRedirect = $false
        $request.Proxy = $null
        $request.ServerCertificateValidationCallback = [System.Net.Security.RemoteCertificateValidationCallback]{
            param($sender, $certificate, $chain, $errors)
            return $true
        }
        $response = $request.GetResponse()
        try {
            $reader = New-Object System.IO.StreamReader($response.GetResponseStream(), [System.Text.Encoding]::UTF8)
            try { $body = $reader.ReadToEnd() } finally { $reader.Dispose() }
            return [pscustomobject]@{ Status = [int]$response.StatusCode; Body = $body }
        } finally {
            $response.Close()
        }
    } catch [System.Net.WebException] {
        if ($_.Exception.Response) {
            $status = [int]$_.Exception.Response.StatusCode
            $_.Exception.Response.Close()
            return [pscustomobject]@{ Status = $status; Body = '' }
        }
        return [pscustomobject]@{ Status = 0; Body = '' }
    } catch {
        return [pscustomobject]@{ Status = 0; Body = '' }
    }
}

function Wait-Health {
    param([string]$Url, [System.Diagnostics.Process]$Process, [string]$Label, [int]$TimeoutSeconds = 120)
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        if ($Process.HasExited) {
            throw ($Label + ' завершился при запуске. Смотрите журнал в каталоге logs.')
        }
        $response = Get-HttpResponse -Url $Url -TimeoutSeconds 2
        if ($response.Status -eq 200) { return }
        Start-Sleep -Milliseconds 300
    }
    throw ('Не удалось дождаться готовности: ' + $Label + '. Смотрите журнал в каталоге logs.')
}

function Get-RecordedProcess {
    param([string]$PidPath, [string]$ExePath)
    if (-not (Test-Path -LiteralPath $PidPath -PathType Leaf)) { return $null }
    $text = ([System.IO.File]::ReadAllText($PidPath)).Trim()
    $processId = 0
    if (-not [int]::TryParse($text, [ref]$processId)) { return $null }
    if ($processId -le 0) { return $null }
    $process = Get-Process -Id $processId -ErrorAction SilentlyContinue
    if (-not $process) { return $null }
    try {
        if ($process.Path -and ([System.IO.Path]::GetFullPath($process.Path) -ieq [System.IO.Path]::GetFullPath($ExePath))) {
            return $process
        }
    } catch { }
    return $null
}

function Stop-RecordedProcess {
    param([string]$PidPath, [string]$ExePath)
    $process = Get-RecordedProcess -PidPath $PidPath -ExePath $ExePath
    if ($process) {
        try { Stop-Process -Id $process.Id -Force -ErrorAction Stop } catch { }
    }
    if (Test-Path -LiteralPath $PidPath) { Remove-Item -LiteralPath $PidPath -Force -ErrorAction SilentlyContinue }
}

function Assert-PortFree {
    param([int]$Port, [string]$Label)
    $listeners = @(Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue)
    if ($listeners.Count -gt 0) {
        throw ($Label + ': порт ' + $Port + ' уже занят другим приложением. Закройте его или запустите команду с другими портами -GeoPort и -AgentPort.')
    }
}

function Start-PortableProcess {
    param(
        [string]$Exe,
        [string]$Arguments,
        [string]$WorkingDirectory,
        [hashtable]$Variables,
        [string]$OutLog,
        [string]$ErrLog
    )
    if (-not (Test-Path -LiteralPath $Exe -PathType Leaf)) {
        throw ('Не найден файл ' + $Exe + '. Распакуйте архив целиком.')
    }
    $previous = @{}
    foreach ($key in $Variables.Keys) {
        $previous[$key] = [Environment]::GetEnvironmentVariable($key, 'Process')
        [Environment]::SetEnvironmentVariable($key, [string]$Variables[$key], 'Process')
    }
    try {
        $process = Start-Process -FilePath $Exe -ArgumentList ('"' + $Arguments + '"') -WorkingDirectory $WorkingDirectory -WindowStyle Hidden -PassThru `
            -RedirectStandardOutput $OutLog -RedirectStandardError $ErrLog
    } finally {
        foreach ($key in $previous.Keys) {
            [Environment]::SetEnvironmentVariable($key, $previous[$key], 'Process')
        }
    }
    return $process
}

function Get-AgentPassword {
    $passwordPath = Join-Path $AgentData 'password.txt'
    if (Test-Path -LiteralPath $passwordPath -PathType Leaf) {
        $existing = ([System.IO.File]::ReadAllText($passwordPath)).Trim()
        if ($existing) { return $existing }
    }
    if (Test-Path -LiteralPath (Join-Path $AgentData 'agent.db') -PathType Leaf) {
        throw ('База агента уже существует, но файл с паролем не найден: ' + $passwordPath + '. Восстановите файл пароля или удалите каталог data для нового стенда.')
    }
    $password = New-Secret 24
    Write-Utf8NoBom $passwordPath $password
    return $password
}

function Write-Credentials {
    param([string]$Password, [string]$Did)
    $lines = @(
        ('Геоконтекст: https://localhost:' + $GeoPort),
        ('Агент: https://localhost:' + $AgentPort),
        ('Пароль агента: ' + $Password),
        ('DID агента: ' + $Did),
        ('Данные стенда: ' + $DataDir),
        '',
        ('Откройте https://localhost:' + $GeoPort + '/ — встроенный интерфейс для вопросов и просмотра исследований. Проверка API: /health. Вход выполняется через агента.'),
        'Не публикуйте этот файл и каталог data: пароль, ключи и базы не зашифрованы.'
    )
    Write-Utf8NoBom $CredentialsPath (($lines -join "`r`n") + "`r`n")
}

function Open-Browser {
    if (-not $NoBrowser) {
        try { Start-Process ("https://localhost:" + $GeoPort + "/") | Out-Null } catch { }
    }
}

if ($GeoPort -lt 1024 -or $GeoPort -gt 65535 -or $AgentPort -lt 1024 -or $AgentPort -gt 65535 -or $GeoPort -eq $AgentPort) {
    throw 'Укажите разные свободные порты больше 1023.'
}
if (-not (Test-Path -LiteralPath $DotnetExe -PathType Leaf) -or
    -not (Test-Path -LiteralPath $GeoDll -PathType Leaf) -or
    -not (Test-Path -LiteralPath $AgentDll -PathType Leaf)) {
    throw 'Не найдены файлы приложения. Распакуйте архив целиком в отдельный каталог.'
}

foreach ($directory in @($DataDir, $GeoData, $AgentData, $RunDir, $CertDir, $LogDir,
        (Join-Path $AgentData 'files'), (Join-Path $GeoData 'data'), (Join-Path $GeoData 'keys'), (Join-Path $GeoData 'audit'))) {
    New-Item -ItemType Directory -Force -Path $directory | Out-Null
}

$existingAgent = Get-RecordedProcess -PidPath $AgentPidPath -ExePath $DotnetExe
$existingGeo = Get-RecordedProcess -PidPath $GeoPidPath -ExePath $DotnetExe
if ($existingAgent -and $existingGeo) {
    $agentHealth = Get-HttpResponse ('https://localhost:' + $AgentPort + '/health') 2
    $geoHealth = Get-HttpResponse ('https://localhost:' + $GeoPort + '/health') 2
    if ($agentHealth.Status -eq 200 -and $geoHealth.Status -eq 200) {
        Write-Host ('Геоконтекст уже запущен: https://localhost:' + $GeoPort)
        Write-Host ('Пароль агента сохранён в ' + $CredentialsPath)
        Open-Browser
        exit 0
    }
}
if ($existingAgent -or $existingGeo) {
    Stop-RecordedProcess -PidPath $AgentPidPath -ExePath $DotnetExe
    Stop-RecordedProcess -PidPath $GeoPidPath -ExePath $DotnetExe
    Start-Sleep -Milliseconds 500
}

Assert-PortFree -Port $GeoPort -Label 'Геоконтекст'
Assert-PortFree -Port $AgentPort -Label 'Агент'

$agentPassword = Get-AgentPassword
$certificate = Ensure-Certificate

$agentVariables = @{
    'ASPNETCORE_ENVIRONMENT' = 'Production'
    'ASPNETCORE_URLS' = 'https://localhost:' + $AgentPort
    'ASPNETCORE_Kestrel__Certificates__Default__Path' = $certificate.Pfx
    'ASPNETCORE_Kestrel__Certificates__Default__Password' = $certificate.Password
    'BaseUrl' = 'https://localhost:' + $AgentPort
    'CYBERCORE_DB_PATH' = Join-Path $AgentData 'agent.db'
    'CYBERCORE_FILES_ROOT' = Join-Path $AgentData 'files'
    'CYBERCORE_AGENT_NAME' = 'Локальный агент'
    'CYBERCORE_AGENT_TYPE' = 'person'
    'CYBERCORE_AGENT_PASSWORD' = $agentPassword
    'CYBERCORE_ENABLE_TEST_API' = 'false'
    'Applications__Path' = Join-Path $AgentData 'applications.json'
    'Leads__Path' = Join-Path $AgentData 'leads.json'
    'Logging__LogLevel__Default' = 'Warning'
    'DOTNET_CLI_TELEMETRY_OPTOUT' = '1'
}

$geoVariables = @{
    'ASPNETCORE_ENVIRONMENT' = 'Production'
    'ASPNETCORE_URLS' = 'https://localhost:' + $GeoPort
    'ASPNETCORE_Kestrel__Certificates__Default__Path' = $certificate.Pfx
    'ASPNETCORE_Kestrel__Certificates__Default__Password' = $certificate.Password
    'DeploymentMode' = 'Local'
    'AuthenticationMode' = 'LocalTest'
    'LocalOrigin' = 'https://localhost:' + $GeoPort
    'AllowedHosts' = 'localhost;geocontext.localhost'
    'GEOCONTEXT_DATA_ROOT' = $GeoData
    'LocalAgents__0__Name' = 'Локальный агент'
    'LocalAgents__0__Url' = 'https://localhost:' + $AgentPort
    'Logging__LogLevel__Default' = 'Warning'
    'DOTNET_CLI_TELEMETRY_OPTOUT' = '1'
}

$agentProcess = $null
$geoProcess = $null
try {
    Write-Host 'Запускаем локального агента...'
    $agentProcess = Start-PortableProcess -Exe $DotnetExe -Arguments $AgentDll -WorkingDirectory (Split-Path -Parent $AgentDll) `
        -Variables $agentVariables -OutLog (Join-Path $LogDir 'agent.out.log') -ErrLog (Join-Path $LogDir 'agent.err.log')
    Write-Utf8NoBom $AgentPidPath ([string]$agentProcess.Id)
    Wait-Health -Url ('https://localhost:' + $AgentPort + '/health') -Process $agentProcess -Label 'Агент'

    Write-Host 'Запускаем Геоконтекст...'
    $geoProcess = Start-PortableProcess -Exe $DotnetExe -Arguments $GeoDll -WorkingDirectory (Split-Path -Parent $GeoDll) `
        -Variables $geoVariables -OutLog (Join-Path $LogDir 'geocontext.out.log') -ErrLog (Join-Path $LogDir 'geocontext.err.log')
    Write-Utf8NoBom $GeoPidPath ([string]$geoProcess.Id)
    Wait-Health -Url ('https://localhost:' + $GeoPort + '/health') -Process $geoProcess -Label 'Геоконтекст'

    $did = ''
    try {
        $agentsResponse = Get-HttpResponse ('https://localhost:' + $AgentPort + '/api/agents') 5
        if ($agentsResponse.Status -eq 200 -and $agentsResponse.Body) {
            $parsed = $agentsResponse.Body | ConvertFrom-Json
            $items = @($parsed.items)
            if ($items.Count -gt 0 -and $items[0].did) { $did = [string]$items[0].did }
        }
    } catch { }
    Write-Credentials -Password $agentPassword -Did $did

    Write-Host ''
    Write-Host ('Геоконтекст: https://localhost:' + $GeoPort)
    Write-Host ('Агент:        https://localhost:' + $AgentPort)
    Write-Host ('Пароль и данные входа: ' + $CredentialsPath)
    Write-Host 'Для остановки нажмите Ctrl+C в этом окне или запустите Stop.cmd.'
    Write-Host ''
    Open-Browser

    while (-not $agentProcess.HasExited -and -not $geoProcess.HasExited) {
        Start-Sleep -Milliseconds 500
    }
    if ($geoProcess.HasExited) {
        Write-Host 'Геоконтекст остановился. Смотрите logs\geocontext.err.log.'
    }
    if ($agentProcess.HasExited) {
        Write-Host 'Агент остановился. Смотрите logs\agent.err.log.'
    }
    exit 1
} finally {
    if ($geoProcess -and -not $geoProcess.HasExited) { try { Stop-Process -Id $geoProcess.Id -Force -ErrorAction SilentlyContinue } catch { } }
    if ($agentProcess -and -not $agentProcess.HasExited) { try { Stop-Process -Id $agentProcess.Id -Force -ErrorAction SilentlyContinue } catch { } }
    Remove-Item -LiteralPath $GeoPidPath -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $AgentPidPath -Force -ErrorAction SilentlyContinue
}
