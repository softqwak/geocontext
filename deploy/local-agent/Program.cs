using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;

namespace GeoContext.FriendAgent;

internal static class Program
{
    private const string DefaultKitUrl =
        "https://media.githubusercontent.com/media/softqwak/geocontext-distribution/main/dist/geocontext-agent-friend.zip";
    private const string DefaultShaUrl =
        "https://raw.githubusercontent.com/softqwak/geocontext-distribution/main/dist/geocontext-agent-friend.zip.sha256";
    private const string EmbeddedKitSha256 =
        "e8b3bda4395b9784b6716f4c02441abb23fd2e0e57f9731df4f07385a7f139f5";
    private const string DockerInstallerUrl =
        "https://desktop.docker.com/win/main/amd64/Docker%20Desktop%20Installer.exe";
    private const string DockerDesktopExe = @"C:\Program Files\Docker\Docker\Docker Desktop.exe";
    private const string DockerBin = @"C:\Program Files\Docker\Docker\resources\bin\docker.exe";

    private sealed class Options
    {
        public string? KitPath;
        public string? Sha256;
        public string? WorkDir;
        public bool NoPause;
        public bool NoRun;
        public bool SkipDockerInstall;
        public bool Help;
        public List<string> OriginalArgs = new();
    }

    private static async Task<int> Main(string[] args)
    {
        try
        {
            Console.OutputEncoding = new UTF8Encoding(false);
        }
        catch
        {
            // В перенаправленном выводе смена кодировки может быть недоступна.
        }

        Options options;
        try
        {
            options = ParseArgs(args);
        }
        catch (Exception ex)
        {
            Error(ex.Message);
            return 2;
        }

        if (options.Help)
        {
            PrintHelp();
            return 0;
        }

        try
        {
            return await RunAsync(options);
        }
        catch (Exception ex)
        {
            Error(ex.Message);
            Pause(options);
            return 1;
        }
    }

    private static Options ParseArgs(string[] args)
    {
        var options = new Options { OriginalArgs = args.ToList() };
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--help":
                case "-h":
                case "/?":
                    options.Help = true;
                    break;
                case "--kit":
                    options.KitPath = Next(args, ref i, arg);
                    break;
                case "--sha256":
                    options.Sha256 = NormalizeSha(Next(args, ref i, arg));
                    break;
                case "--workdir":
                    options.WorkDir = Next(args, ref i, arg);
                    break;
                case "--no-pause":
                    options.NoPause = true;
                    break;
                case "--no-run":
                    options.NoRun = true;
                    break;
                case "--skip-docker-install":
                    options.SkipDockerInstall = true;
                    break;
                default:
                    throw new ArgumentException($"Неизвестный параметр: {arg}. Используйте --help.");
            }
        }
        return options;
    }

    private static string Next(string[] args, ref int index, string name)
    {
        if (index + 1 >= args.Length)
            throw new ArgumentException($"Параметр {name} требует значения.");
        return args[++index];
    }

    private static string NormalizeSha(string value)
    {
        var sha = value.Trim().ToLowerInvariant();
        if (!Regex.IsMatch(sha, "^[0-9a-f]{64}$"))
            throw new ArgumentException("--sha256: нужны 64 шестнадцатеричных символа.");
        return sha;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("GeocontextAgent — запуск локального агента Cybercore для app.geocontext.ru");
        Console.WriteLine();
        Console.WriteLine("Параметры:");
        Console.WriteLine("  --kit <zip>          локальный архив набора (для отладки)");
        Console.WriteLine("  --sha256 <hash>      ожидаемый SHA-256 архива");
        Console.WriteLine("  --workdir <dir>      каталог установки (по умолчанию %LOCALAPPDATA%\\GeoContext\\FriendAgent)");
        Console.WriteLine("  --no-run             только скачать и распаковать набор");
        Console.WriteLine("  --no-pause           не ждать нажатия клавиши в конце");
        Console.WriteLine("  --skip-docker-install  не пытаться устанавливать Docker Desktop");
        Console.WriteLine("  --help               эта справка");
    }

    private static async Task<int> RunAsync(Options options)
    {
        Step("Проверка Docker");
        var docker = FindDocker();
        var dockerReady = docker is not null && await DockerInfoOkAsync(docker);
        if (!dockerReady)
        {
            if (docker is null && options.SkipDockerInstall)
                throw new InvalidOperationException("Docker не установлен, а установка отключена параметром --skip-docker-install.");

            if (docker is null && !IsAdministrator())
            {
                // Установка Docker Desktop требует прав администратора: перезапускаем весь
                // сценарий в повышенном процессе. Пользователь увидит отдельное окно UAC.
                Info("Для установки Docker Desktop нужны права администратора. Запускаю повышенный процесс...");
                return StartElevated(options.OriginalArgs);
            }

            docker = await EnsureDockerAsync(docker);
            dockerReady = docker is not null && await DockerInfoOkAsync(docker);
            if (!dockerReady)
                throw new InvalidOperationException("Docker Desktop установлен, но движок Docker не запустился. Запустите Docker Desktop вручную и повторите.");
        }
        Info("Docker готов.");

        var workDir = string.IsNullOrWhiteSpace(options.WorkDir)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GeoContext", "FriendAgent")
            : Path.GetFullPath(options.WorkDir);
        Directory.CreateDirectory(workDir);
        Info($"Каталог агента: {workDir}");

        var zipPath = await ObtainKitAsync(options);
        var expectedSha = await ResolveExpectedShaAsync(options, zipPath);
        if (expectedSha is not null)
        {
            Step("Проверка SHA-256 архива");
            var actual = await Sha256Async(zipPath);
            if (!string.Equals(actual, expectedSha, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"SHA-256 архива не совпадает. Ожидалось {expectedSha}, получено {actual}. Скачивание прервано.");
            }
            Info("SHA-256 совпадает.");
        }
        else
        {
            Warn("Локальный архив передан без --sha256: проверка целостности пропущена.");
        }

        Step("Распаковка набора");
        ExtractKit(zipPath, workDir);
        Info("Набор распакован (каталоги .local и data сохранены).");

        if (options.NoRun)
        {
            Info("Параметр --no-run: запуск агента пропущен.");
            return 0;
        }

        Step("Запуск локального агента и HTTPS-шлюза");
        var script = Path.Combine(workDir, "start.ps1");
        if (!File.Exists(script))
            throw new InvalidOperationException("В архиве нет start.ps1.");
        var code = RunInteractive(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe"),
            $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\"",
            workDir);
        if (code != 0)
            Warn("Скрипт запуска агента завершился с ошибкой. Смотрите сообщение выше.");

        Pause(options);
        return code;
    }

    private static string? FindDocker()
    {
        if (File.Exists(DockerBin))
            return DockerBin;

        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var candidate = Path.Combine(programFiles, "Docker", "Docker", "resources", "bin", "docker.exe");
        if (File.Exists(candidate))
            return candidate;

        try
        {
            var (code, output, _) = RunCaptureAsync("docker", "--version", TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
            if (code == 0 && !string.IsNullOrWhiteSpace(output))
                return "docker";
        }
        catch
        {
            // Docker CLI не найден в PATH.
        }
        return null;
    }

    private static async Task<bool> DockerInfoOkAsync(string docker)
    {
        try
        {
            var (code, output, _) = await RunCaptureAsync(docker, "info --format \"{{.ServerVersion}}\"", TimeSpan.FromSeconds(15));
            return code == 0 && !string.IsNullOrWhiteSpace(output);
        }
        catch
        {
            return false;
        }
    }

    private static async Task<string?> EnsureDockerAsync(string? docker)
    {
        var desktopExists = File.Exists(DockerDesktopExe);
        if (desktopExists)
        {
            Step("Запуск Docker Desktop");
            Info("Docker установлен, но движок не запущен. Запускаю Docker Desktop...");
            try
            {
                Process.Start(new ProcessStartInfo { FileName = DockerDesktopExe, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Не удалось запустить Docker Desktop: " + ex.Message);
            }
            if (await WaitDockerAsync(docker ?? await LocateDockerAfterStartAsync(), TimeSpan.FromMinutes(5)))
            {
                return FindDocker();
            }
            throw new InvalidOperationException(
                "Docker Desktop не запустился за 5 минут. Запустите его вручную, дождитесь надписи Engine running и повторите запуск.");
        }

        if (docker is not null && !desktopExists)
            throw new InvalidOperationException("Найден только Docker CLI без Docker Desktop. Установите Docker Desktop и повторите запуск.");

        Step("Установка Docker Desktop");
        Info("Docker Desktop не найден. Скачиваю официальный установщик Docker...");
        var installer = Path.Combine(Path.GetTempPath(), "DockerDesktopInstaller.exe");
        await DownloadFileAsync(DockerInstallerUrl, installer);
        VerifyDockerInstaller(installer);

        Info("Установка Docker Desktop (тихий режим, backend WSL 2). Это может занять несколько минут...");
        var (installCode, installOutput, installError) = await RunCaptureAsync(
            installer, "install --quiet --accept-license --backend=wsl-2", TimeSpan.FromMinutes(20));
        if (installCode != 0 && installCode != 3010)
        {
            var details = (installOutput + "\n" + installError).Trim();
            if (details.Length > 1200) details = details[^1200..];
            throw new InvalidOperationException(
                $"Установщик Docker Desktop завершился с кодом {installCode}. {details}");
        }
        try { File.Delete(installer); } catch { /* не критично */ }

        if (installCode == 3010)
            throw new InvalidOperationException(
                "Docker Desktop установлен, но Windows требует перезагрузку. Перезагрузите компьютер и запустите GeocontextAgent.exe ещё раз.");

        Step("Первый запуск Docker Desktop");
        try
        {
            Process.Start(new ProcessStartInfo { FileName = DockerDesktopExe, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("Docker Desktop установлен, но не удалось его запустить: " + ex.Message);
        }

        var located = FindDocker() ?? await LocateDockerAfterStartAsync();
        if (await WaitDockerAsync(located, TimeSpan.FromMinutes(6)))
            return FindDocker();

        throw new InvalidOperationException(
            "Docker Desktop установлен, но движок не начал отвечать за 6 минут. Возможно, нужна перезагрузка Windows или первый запуск Docker Desktop с принятием лицензии. Запустите Docker Desktop вручную, дождитесь Engine running и повторите запуск GeocontextAgent.exe.");
    }

    private static async Task<string?> LocateDockerAfterStartAsync()
    {
        for (var i = 0; i < 30; i++)
        {
            var found = FindDocker();
            if (found is not null) return found;
            await Task.Delay(2000);
        }
        return null;
    }

    private static async Task<bool> WaitDockerAsync(string? docker, TimeSpan timeout)
    {
        if (docker is null) return false;
        var deadline = DateTime.UtcNow + timeout;
        var nextNotice = DateTime.UtcNow;
        while (DateTime.UtcNow < deadline)
        {
            if (await DockerInfoOkAsync(docker)) return true;
            if (DateTime.UtcNow >= nextNotice)
            {
                var left = Math.Max(0, (int)(deadline - DateTime.UtcNow).TotalSeconds);
                Info($"Ожидание движка Docker... осталось ~{left} с");
                nextNotice = DateTime.UtcNow.AddSeconds(15);
            }
            await Task.Delay(3000);
        }
        return false;
    }

    private static void VerifyDockerInstaller(string path)
    {
        if (!File.Exists(path) || new FileInfo(path).Length < 50_000_000)
            throw new InvalidOperationException("Скачанный установщик Docker слишком мал или отсутствует.");
        try
        {
#pragma warning disable SYSLIB0057
            var cert = X509Certificate.CreateFromSignedFile(path);
#pragma warning restore SYSLIB0057
            var subject = cert.Subject;
            if (string.IsNullOrWhiteSpace(subject) || !subject.Contains("Docker", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Установщик Docker не подписан Docker Inc. Установка остановлена.");
        }
        catch (InvalidOperationException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("Не удалось проверить подпись установщика Docker: " + ex.Message);
        }
    }

    private static async Task<string> ObtainKitAsync(Options options)
    {
        if (!string.IsNullOrWhiteSpace(options.KitPath))
        {
            var path = Path.GetFullPath(options.KitPath);
            if (!File.Exists(path))
                throw new InvalidOperationException("Не найден локальный архив: " + path);
            Step("Используется локальный архив");
            Info(path);
            return path;
        }

        Step("Скачивание набора агента");
        var target = Path.Combine(Path.GetTempPath(), "geocontext-agent-friend.zip");
        Info("Архив: " + DefaultKitUrl);
        await DownloadFileAsync(DefaultKitUrl, target);
        return target;
    }

    private static async Task<string?> ResolveExpectedShaAsync(Options options, string zipPath)
    {
        if (!string.IsNullOrWhiteSpace(options.Sha256))
            return options.Sha256;

        if (!string.IsNullOrWhiteSpace(options.KitPath))
            return null;

        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            var text = await client.GetStringAsync(DefaultShaUrl);
            var match = Regex.Match(text, "[0-9a-fA-F]{64}");
            if (match.Success)
                return match.Value.ToLowerInvariant();
        }
        catch
        {
            // Если файл контрольной суммы недоступен, используем зашитую в exe сумму.
        }
        return EmbeddedKitSha256;
    }

    private static async Task DownloadFileAsync(string url, string destination)
    {
        using var handler = new SocketsHttpHandler { AllowAutoRedirect = true, AutomaticDecompression = DecompressionMethods.All };
        using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;
        var temp = destination + ".download";
        if (File.Exists(temp)) File.Delete(temp);
        await using (var source = await response.Content.ReadAsStreamAsync())
        await using (var target = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 1024, useAsync: true))
        {
            var buffer = new byte[1024 * 1024];
            long received = 0;
            var nextReport = 0L;
            int read;
            while ((read = await source.ReadAsync(buffer)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read));
                received += read;
                if (total is > 0 && received >= nextReport)
                {
                    var percent = (int)(received * 100 / total.Value);
                    Console.WriteLine($"  {percent,3}%  {received / 1048576.0:F1} / {total.Value / 1048576.0:F1} МБ");
                    nextReport = received + Math.Max(total.Value / 10, 1);
                }
            }
        }
        if (File.Exists(destination)) File.Delete(destination);
        File.Move(temp, destination);
        var size = new FileInfo(destination).Length;
        if (size == 0) throw new InvalidOperationException("Скачанный файл пуст: " + url);
        Info($"Скачано: {size / 1048576.0:F1} МБ");
    }

    private static async Task<string> Sha256Async(string path)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024, useAsync: true);
        var hash = await SHA256.HashDataAsync(stream);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static void ExtractKit(string zipPath, string workDir)
    {
        var temp = Path.Combine(Path.GetTempPath(), "geocontext-agent-extract-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            ZipFile.ExtractToDirectory(zipPath, temp, overwriteFiles: true);
            var dirs = Directory.GetDirectories(temp);
            string sourceRoot;
            if (dirs.Length == 1 && Directory.GetFiles(temp).Length == 0)
                sourceRoot = dirs[0];
            else if (File.Exists(Path.Combine(temp, "start.ps1")))
                sourceRoot = temp;
            else
                throw new InvalidOperationException("Архив не похож на набор агента: не найден start.ps1.");

            var root = Path.GetFullPath(workDir);
            if (!root.EndsWith(Path.DirectorySeparatorChar)) root += Path.DirectorySeparatorChar;
            foreach (var file in Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(sourceRoot, file);
                var first = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
                if (first.Equals(".local", StringComparison.OrdinalIgnoreCase)
                    || first.Equals("data", StringComparison.OrdinalIgnoreCase))
                    continue;
                var destination = Path.GetFullPath(Path.Combine(workDir, relative));
                if (!destination.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Недопустимый путь в архиве: " + relative);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file, destination, overwrite: true);
            }
        }
        finally
        {
            try { Directory.Delete(temp, recursive: true); } catch { /* не критично */ }
        }
    }

    private static bool IsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    private static int StartElevated(List<string> originalArgs)
    {
        var exe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe))
            throw new InvalidOperationException("Не удалось определить путь к исполняемому файлу для повышения прав.");
        var args = string.Join(" ", originalArgs.Select(QuoteArgument));
        try
        {
            var child = Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = args,
                UseShellExecute = true,
                Verb = "runas"
            });
            if (child is null)
                throw new InvalidOperationException("Не удалось запустить процесс с правами администратора.");
            child.WaitForExit();
            return child.ExitCode;
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            throw new InvalidOperationException("Установка Docker Desktop отменена: нужны права администратора (окно UAC).");
        }
    }

    private static string QuoteArgument(string arg)
    {
        if (arg.Length > 0 && arg.All(c => !char.IsWhiteSpace(c) && c != '"'))
            return arg;
        return "\"" + arg.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }

    private static int RunInteractive(string fileName, string arguments, string workingDirectory)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false
        };
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Не удалось запустить " + fileName);
        process.WaitForExit();
        return process.ExitCode;
    }

    private static async Task<(int Code, string StdOut, string StdErr)> RunCaptureAsync(
        string fileName, string arguments, TimeSpan timeout)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        using var process = new Process { StartInfo = psi };
        if (!process.Start())
            throw new InvalidOperationException("Не удалось запустить процесс: " + fileName);
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        using var cts = new CancellationTokenSource(timeout);
        try
        {
            await process.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { /* процесс уже завершён */ }
            throw new TimeoutException($"Команда превысила лимит времени ({timeout.TotalSeconds:F0} с): {fileName} {arguments}");
        }
        return (process.ExitCode, await stdoutTask, await stderrTask);
    }

    private static void Step(string text)
    {
        Console.WriteLine();
        Console.WriteLine("== " + text);
    }

    private static void Info(string text) => Console.WriteLine(text);

    private static void Warn(string text)
    {
        var old = Console.ForegroundColor;
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine(text);
        Console.ForegroundColor = old;
    }

    private static void Error(string text)
    {
        var old = Console.ForegroundColor;
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine();
        Console.WriteLine("ОШИБКА: " + text);
        Console.ForegroundColor = old;
    }

    private static void Pause(Options options)
    {
        if (options.NoPause || Console.IsInputRedirected) return;
        Console.WriteLine();
        Console.Write("Нажмите любую клавишу для выхода . . .");
        try { Console.ReadKey(intercept: true); } catch { /* нет консоли */ }
        Console.WriteLine();
    }
}
