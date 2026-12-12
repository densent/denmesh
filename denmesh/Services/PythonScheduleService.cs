using System.Globalization;
using System.Text;
using System.Text.Json;
using denmesh.Models;
#if !ANDROID && !IOS
using System.Diagnostics;
#endif

namespace denmesh.Services
{
    public sealed record ScheduleResult(
        IReadOnlyList<Lesson> Today,
        IReadOnlyList<Lesson> Tomorrow,
        string? Error,
        string? Warning)
    {
        public bool HasAnyData => Today.Count > 0 || Tomorrow.Count > 0;
    }

    /// <summary>
    /// Запускает limesh.py (при необходимости ставит schoolmospy)
    /// и читает полученные today.json / tomorrow.json.
    /// </summary>
    public static class PythonScheduleService
    {
        private static readonly string[] PythonCandidates = { "python", "py", "python3" };

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        public static async Task<ScheduleResult> RefreshAsync(
            DateOnly? debugDate = null,
            CancellationToken cancellationToken = default)
        {
            var today = new List<Lesson>();
            var tomorrow = new List<Lesson>();
            string? error = null;
            string? warning = null;

            if (!UserProfileService.HasValidProfile)
            {
                return new ScheduleResult(
                    today,
                    tomorrow,
                    "Профиль не настроен. Заполните token.",
                    null);
            }

            if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS())
            {
                // На мобильных платформах нельзя запустить обычный Python-процесс.
                TryReadJson(SchedulePaths.TodayFile, today, ref error);
                TryReadJson(SchedulePaths.TomorrowFile, tomorrow, ref error);

                return new ScheduleResult(
                    today,
                    tomorrow,
                    error ?? "Запуск Python-скрипта недоступен на этой платформе. Нужен Windows.",
                    null);
            }

            try
            {
                var (python, prepareError) = await EnsurePythonReadyAsync(cancellationToken);
                if (python is null)
                {
                    error = prepareError;
                }
                else if (!File.Exists(SchedulePaths.ScriptFile))
                {
                    error = $"Файл скрипта не найден: {SchedulePaths.ScriptFile}";
                }
                else
                {
                    var run = await RunProcessAsync(
                        python,
                        BuildScriptArguments(debugDate),
                        SchedulePaths.WorkingDirectory,
                        cancellationToken,
                        timeoutSeconds: 180);

                    if (run.ExitCode != 0)
                        warning = "Скрипт завершился с ошибкой: " +
                                  FirstMeaningfulLine(run.Error, run.Output);
                }
            }
            catch (OperationCanceledException)
            {
                error = "Загрузка расписания отменена.";
            }
            catch (Exception ex)
            {
                error = $"Не удалось запустить Python-скрипт: {ex.Message}";
            }

            // Даже если скрипт не отработал, показываем последние сохранённые данные.
            string? readError = null;
            var todayRead = TryReadJson(SchedulePaths.TodayFile, today, ref readError);
            var tomorrowRead = TryReadJson(SchedulePaths.TomorrowFile, tomorrow, ref readError);

            if (!todayRead && !tomorrowRead && error is null)
                error = readError ?? "Файлы today.json и tomorrow.json не найдены. Нажмите «Обновить».";

            // Если удалось показать сохранённые данные, ошибку запуска показываем как предупреждение.
            if (error is not null && (todayRead || tomorrowRead))
            {
                warning = warning is null ? error : $"{warning} {error}";
                error = null;
            }

            return new ScheduleResult(today, tomorrow, error, warning);
        }

        /// <summary>
        /// Находит Python и при необходимости устанавливает schoolmospy.
        /// </summary>
        internal static async Task<(string? Python, string? Error)> EnsurePythonReadyAsync(
            CancellationToken cancellationToken)
        {
            var python = await FindPythonAsync(cancellationToken);
            if (python is null)
                return (null, "Python не найден. Установите Python и добавьте его в PATH.");

            var importCheck = await RunProcessAsync(
                python,
                new[] { "-c", "import schoolmospy" },
                SchedulePaths.WorkingDirectory,
                cancellationToken,
                timeoutSeconds: 60);

            if (importCheck.ExitCode == 0)
                return (python, null);

            var install = await RunProcessAsync(
                python,
                new[] { "-m", "pip", "install", "--disable-pip-version-check", "schoolmospy" },
                SchedulePaths.WorkingDirectory,
                cancellationToken,
                timeoutSeconds: 300);

            if (install.ExitCode != 0)
            {
                return (null,
                    "Не удалось установить библиотеку schoolmospy. " +
                    FirstMeaningfulLine(install.Error, install.Output));
            }

            return (python, null);
        }

        private static bool TryReadJson(string path, List<Lesson> target, ref string? error)
        {
            try
            {
                if (!File.Exists(path))
                    return false;

                var json = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json))
                    return false;

                var lessons = JsonSerializer.Deserialize<List<Lesson>>(json, JsonOptions);
                if (lessons is null)
                    return false;

                target.AddRange(lessons);
                return true;
            }
            catch (Exception ex)
            {
                error = $"Не удалось прочитать {Path.GetFileName(path)}: {ex.Message}";
                return false;
            }
        }

        private static IReadOnlyList<string> BuildScriptArguments(DateOnly? debugDate)
        {
            var arguments = new List<string> { SchedulePaths.ScriptFile };

            if (debugDate is not null)
                arguments.Add(debugDate.Value.ToString("yyyy-M-d", CultureInfo.InvariantCulture));

            return arguments;
        }

#if ANDROID || IOS
        // На мобильных платформах запуск внешнего процесса недоступен.
        private static Task<string?> FindPythonAsync(CancellationToken cancellationToken)
            => Task.FromResult<string?>(null);

        internal static Task<ProcessResult> RunProcessAsync(
            string fileName,
            IReadOnlyList<string> arguments,
            string workingDirectory,
            CancellationToken cancellationToken,
            int timeoutSeconds,
            IReadOnlyDictionary<string, string>? environment = null)
            => throw new PlatformNotSupportedException();
#else
        private static async Task<string?> FindPythonAsync(CancellationToken cancellationToken)
        {
            foreach (var candidate in PythonCandidates)
            {
                try
                {
                    var result = await RunProcessAsync(
                        candidate,
                        new[] { "--version" },
                        SchedulePaths.WorkingDirectory,
                        cancellationToken,
                        timeoutSeconds: 15);

                    if (result.ExitCode == 0)
                        return candidate;
                }
                catch
                {
                    // Пробуем следующий вариант.
                }
            }

            return null;
        }

        internal static async Task<ProcessResult> RunProcessAsync(
            string fileName,
            IReadOnlyList<string> arguments,
            string workingDirectory,
            CancellationToken cancellationToken,
            int timeoutSeconds,
            IReadOnlyDictionary<string, string>? environment = null)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = fileName,
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            foreach (var argument in arguments)
                startInfo.ArgumentList.Add(argument);

            // Чтобы русские сообщения из Python читались корректно.
            startInfo.Environment["PYTHONIOENCODING"] = "utf-8";
            startInfo.Environment["PYTHONUTF8"] = "1";

            if (environment is not null)
            {
                foreach (var pair in environment)
                    startInfo.Environment[pair.Key] = pair.Value;
            }

            using var process = new Process { StartInfo = startInfo };
            if (!process.Start())
                throw new InvalidOperationException($"Не удалось запустить процесс {fileName}.");

            var outputTask = process.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                    // Процесс уже завершился.
                }

                if (cancellationToken.IsCancellationRequested)
                    throw;

                return new ProcessResult(
                    -1,
                    await SafeReadAsync(outputTask),
                    $"Превышено время ожидания ({timeoutSeconds} с).");
            }

            return new ProcessResult(
                process.ExitCode,
                await SafeReadAsync(outputTask),
                await SafeReadAsync(errorTask));
        }
#endif

        private static async Task<string> SafeReadAsync(Task<string> task)
        {
            try
            {
                return await task;
            }
            catch
            {
                return string.Empty;
            }
        }

        internal static string FirstMeaningfulLine(string? primary, string? fallback)
        {
            foreach (var text in new[] { primary, fallback })
            {
                if (string.IsNullOrWhiteSpace(text))
                    continue;

                foreach (var line in text.Split('\n'))
                {
                    var trimmed = line.Trim();
                    if (trimmed.Length > 0)
                        return trimmed;
                }
            }

            return "неизвестная ошибка.";
        }

        internal sealed record ProcessResult(int ExitCode, string Output, string Error);
    }
}
