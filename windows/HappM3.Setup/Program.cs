using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using Microsoft.Win32;

namespace HappM3.Setup;

internal static class Program
{
    private const string AppName = "Happ M3";
    private static readonly string AppVersion = GetAppVersion();
    private const string ExeName = "HappM3.exe";
    private const string ResourceName = "HappM3.exe.gz";
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\HappM3";

    private const string UninstallScript = """
        $ErrorActionPreference = 'SilentlyContinue'
        $installDir = Split-Path -Parent $MyInvocation.MyCommand.Path
        $programs = [Environment]::GetFolderPath('Programs')
        $desktop = [Environment]::GetFolderPath('Desktop')
        Remove-Item -LiteralPath (Join-Path $programs 'Happ M3.lnk') -Force
        Remove-Item -LiteralPath (Join-Path $desktop 'Happ M3.lnk') -Force
        Remove-Item -LiteralPath 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\HappM3' -Recurse -Force
        Remove-Item -LiteralPath (Join-Path $env:APPDATA 'HappM3') -Recurse -Force
        Remove-Item -LiteralPath (Join-Path $env:LOCALAPPDATA 'HappM3') -Recurse -Force
        $escaped = $installDir.Replace("'", "''")
        $cleanup = "Start-Sleep -Seconds 2; Remove-Item -LiteralPath '$escaped' -Recurse -Force -ErrorAction SilentlyContinue"
        Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile','-ExecutionPolicy','Bypass','-WindowStyle','Hidden','-Command',$cleanup) -WindowStyle Hidden
        """;

    private static int Main(string[] args)
    {
        var options = Options.Parse(args);
        if (options.ShowHelp)
        {
            PrintHelp();
            return 0;
        }

        try
        {
            if (!options.Silent)
            {
                PrintHeader();
            }

            string installDir = Path.GetFullPath(options.InstallDir
                ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "HappM3"));
            string exePath = Path.Combine(installDir, ExeName);

            Directory.CreateDirectory(installDir);
            if (!options.Silent)
            {
                Console.WriteLine("Папка установки: " + installDir);
                Console.WriteLine("Распаковка Happ M3...");
            }

            if (!Extract(exePath, options.Silent))
            {
                return 1;
            }

            WriteUninstallScript(installDir);
            CreateShortcuts(installDir, exePath);
            RegisterUninstall(installDir, exePath);

            if (!options.Silent)
            {
                Console.WriteLine();
                Console.WriteLine("Готово! Happ M3 установлен:");
                Console.WriteLine("  " + exePath);
                Console.WriteLine("Ярлыки созданы на Рабочем столе и в меню «Пуск».");
                Console.WriteLine("Удаление: Параметры → Приложения → Установленные приложения → Happ M3.");
                Console.WriteLine("Подписки и настройки в %APPDATA%\\HappM3 не затрагиваются.");
            }

            if (!options.NoLaunch)
            {
                if (!options.Silent)
                {
                    Console.WriteLine();
                    Console.WriteLine("Запускаю Happ M3...");
                }

                try
                {
                    Process.Start(new ProcessStartInfo(exePath)
                    {
                        WorkingDirectory = installDir,
                        UseShellExecute = true
                    });
                }
                catch (Exception ex)
                {
                    if (!options.Silent)
                    {
                        Console.WriteLine("Не удалось запустить Happ M3: " + ex.Message);
                        Pause();
                    }
                }
            }
            else if (!options.Silent)
            {
                Pause();
            }

            return 0;
        }
        catch (Exception ex)
        {
            return Fail("Ошибка установки: " + ex.Message, options.Silent);
        }
    }

    private static string GetAppVersion()
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version;
        if (version == null) return "1.0.0";
        return $"{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}";
    }

    private static void PrintHeader()
    {
        Console.WriteLine(AppName + " — установщик " + AppVersion);
        Console.WriteLine("----------------------------------------");
    }

    private static void PrintHelp()
    {
        Console.WriteLine(AppName + " Setup " + AppVersion);
        Console.WriteLine("Использование: HappM3-Setup.exe [/S] [/NOLAUNCH] [/DIR=<папка>]");
        Console.WriteLine("  /S, /SILENT   тихая установка без вопросов и без запуска приложения");
        Console.WriteLine("  /NOLAUNCH     не запускать Happ M3 после установки");
        Console.WriteLine("  /DIR=<папка>  установить в указанную папку");
    }

    private static bool Extract(string exePath, bool silent)
    {
        string tempPath = exePath + ".new";

        while (true)
        {
            try
            {
                using (var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
                    ?? throw new InvalidOperationException("В установщике отсутствуют данные приложения."))
                using (var gzip = new GZipStream(resource, CompressionMode.Decompress))
                using (var output = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    gzip.CopyTo(output);
                }

                File.Move(tempPath, exePath, overwrite: true);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                TryDelete(tempPath);
                if (silent)
                {
                    Console.Error.WriteLine("Не удалось записать " + exePath + ": " + ex.Message);
                    Console.Error.WriteLine("Закройте запущенный Happ M3 и повторите установку.");
                    return false;
                }

                Console.WriteLine();
                Console.WriteLine("Файл " + exePath + " занят — вероятно, Happ M3 сейчас запущен.");
                Console.WriteLine("Закройте окно Happ M3 (при необходимости отключите VPN) и нажмите любую клавишу для повтора.");
                Console.WriteLine("Esc — отмена.");
                if (Console.IsInputRedirected)
                {
                    return false;
                }

                var key = Console.ReadKey(intercept: true);
                if (key.Key == ConsoleKey.Escape)
                {
                    return false;
                }
            }
        }
    }

    private static void WriteUninstallScript(string installDir)
    {
        string path = Path.Combine(installDir, "uninstall.ps1");
        File.WriteAllText(path, UninstallScript, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    private static void CreateShortcuts(string installDir, string exePath)
    {
        string desktopLink = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk");
        string programsLink = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk");
        string iconLocation = exePath + ",0";
        string description = "Happ M3 — VPN-клиент на ядре Xray";

        var script = new StringBuilder();
        script.AppendLine("$ErrorActionPreference = 'Stop'");
        script.AppendLine("$ws = New-Object -ComObject WScript.Shell");
        AppendShortcutScript(script, desktopLink, exePath, installDir, iconLocation, description);
        AppendShortcutScript(script, programsLink, exePath, installDir, iconLocation, description);

        RunPowerShell(script.ToString());
    }

    private static void AppendShortcutScript(StringBuilder script, string linkPath, string targetPath, string workingDirectory, string iconLocation, string description)
    {
        script.Append("$s = $ws.CreateShortcut(").Append(PsQuote(linkPath)).AppendLine(")");
        script.Append("$s.TargetPath = ").Append(PsQuote(targetPath)).AppendLine();
        script.Append("$s.WorkingDirectory = ").Append(PsQuote(workingDirectory)).AppendLine();
        script.Append("$s.IconLocation = ").Append(PsQuote(iconLocation)).AppendLine();
        script.Append("$s.Description = ").Append(PsQuote(description)).AppendLine();
        script.AppendLine("$s.Save()");
    }

    private static string PsQuote(string value) => "'" + value.Replace("'", "''") + "'";

    private static void RunPowerShell(string script)
    {
        string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand " + encoded,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        };

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Не удалось запустить powershell.exe.");
        string error = process.StandardError.ReadToEnd();
        if (!process.WaitForExit(30000))
        {
            try { process.Kill(); } catch { }
            throw new InvalidOperationException("powershell.exe не завершился вовремя.");
        }

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException("Не удалось создать ярлыки: " + error.Trim());
        }
    }

    private static void RegisterUninstall(string installDir, string exePath)
    {
        string uninstallPath = Path.Combine(installDir, "uninstall.ps1");
        string command = "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + uninstallPath + "\"";

        using var key = Registry.CurrentUser.CreateSubKey(UninstallKey, writable: true)
            ?? throw new InvalidOperationException("Не удалось открыть раздел реестра для записи.");

        key.SetValue("DisplayName", AppName, RegistryValueKind.String);
        key.SetValue("DisplayVersion", AppVersion, RegistryValueKind.String);
        key.SetValue("Publisher", AppName, RegistryValueKind.String);
        key.SetValue("DisplayIcon", exePath + ",0", RegistryValueKind.String);
        key.SetValue("InstallLocation", installDir, RegistryValueKind.String);
        key.SetValue("UninstallString", command, RegistryValueKind.String);
        key.SetValue("QuietUninstallString", command, RegistryValueKind.String);
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"), RegistryValueKind.String);
        key.SetValue("EstimatedSize", (int)Math.Min(int.MaxValue, Math.Max(1L, (long)Math.Ceiling(new FileInfo(exePath).Length / 1024.0))), RegistryValueKind.DWord);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
        }
    }

    private static void Pause()
    {
        if (Console.IsInputRedirected)
        {
            return;
        }

        Console.WriteLine();
        Console.WriteLine("Нажмите любую клавишу для выхода...");
        try { Console.ReadKey(intercept: true); } catch { }
    }

    private static int Fail(string message, bool silent)
    {
        Console.Error.WriteLine(message);
        if (!silent)
        {
            Pause();
        }

        return 1;
    }

    private sealed class Options
    {
        public bool Silent { get; private set; }
        public bool NoLaunch { get; private set; }
        public bool ShowHelp { get; private set; }
        public string? InstallDir { get; private set; }

        public static Options Parse(string[] args)
        {
            var options = new Options();
            foreach (string raw in args)
            {
                string arg = raw.Trim();
                if (arg.Equals("/S", StringComparison.OrdinalIgnoreCase) || arg.Equals("/SILENT", StringComparison.OrdinalIgnoreCase))
                {
                    options.Silent = true;
                }
                else if (arg.Equals("/NOLAUNCH", StringComparison.OrdinalIgnoreCase))
                {
                    options.NoLaunch = true;
                }
                else if (arg.Equals("/?", StringComparison.OrdinalIgnoreCase) || arg.Equals("/H", StringComparison.OrdinalIgnoreCase) || arg.Equals("--help", StringComparison.OrdinalIgnoreCase))
                {
                    options.ShowHelp = true;
                }
                else if (arg.StartsWith("/DIR=", StringComparison.OrdinalIgnoreCase))
                {
                    string value = arg[5..].Trim().Trim('"');
                    if (value.Length > 0)
                    {
                        options.InstallDir = value;
                    }
                }
            }

            if (options.Silent)
            {
                options.NoLaunch = true;
            }

            return options;
        }
    }
}
