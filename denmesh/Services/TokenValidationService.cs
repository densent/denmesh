using System.Text.Json;

namespace denmesh.Services
{
    public sealed record TokenValidationResult(
        bool IsValid,
        string Code,
        int? StatusCode,
        string Title,
        string Message)
    {
        public static TokenValidationResult Valid() =>
            new(true, "OK", 200, "Токен действителен", string.Empty);

        public static TokenValidationResult Invalid(
            string code,
            int? statusCode,
            string title,
            string message) =>
            new(false, code, statusCode, title, message);
    }

    /// <summary>
    /// Проверяет токен через error_checker.py до сохранения профиля.
    /// </summary>
    public static class TokenValidationService
    {
        public static async Task<TokenValidationResult> ValidateAsync(
            string? token,
            CancellationToken cancellationToken = default)
        {
            var trimmedToken = token?.Trim() ?? string.Empty;
            if (trimmedToken.Length == 0)
            {
                return TokenValidationResult.Invalid(
                    "NO_TOKEN",
                    null,
                    "Токен не указан",
                    "Введите токен, чтобы продолжить.");
            }

            // На мобильных платформах нельзя запустить Python, поэтому не блокируем сохранение.
            if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS())
                return TokenValidationResult.Valid();

            try
            {
                var (python, prepareError) = await PythonScheduleService
                    .EnsurePythonReadyAsync(cancellationToken);

                if (python is null)
                {
                    return TokenValidationResult.Invalid(
                        "PYTHON",
                        null,
                        "Python недоступен",
                        prepareError ?? "Не удалось подготовить Python для проверки токена.");
                }

                if (!File.Exists(SchedulePaths.ErrorCheckerFile))
                {
                    return TokenValidationResult.Invalid(
                        "SCRIPT",
                        null,
                        "Скрипт проверки не найден",
                        $"Файл не найден: {SchedulePaths.ErrorCheckerFile}");
                }

                var run = await PythonScheduleService.RunProcessAsync(
                    python,
                    new[] { SchedulePaths.ErrorCheckerFile },
                    SchedulePaths.WorkingDirectory,
                    cancellationToken,
                    timeoutSeconds: 60,
                    environment: new Dictionary<string, string>
                    {
                        ["MOS_TOKEN"] = trimmedToken
                    });

                if (TryParseOutput(run.Output, out var payload))
                {
                    var result = FromPayload(payload);
                    if (!result.IsValid && string.IsNullOrWhiteSpace(result.Message))
                    {
                        result = result with
                        {
                            Message = PythonScheduleService.FirstMeaningfulLine(
                                run.Error,
                                run.Output)
                        };
                    }

                    return result;
                }

                if (run.ExitCode == -1)
                {
                    return TokenValidationResult.Invalid(
                        "TIMEOUT",
                        null,
                        "Сервер не отвечает",
                        "Превышено время ожидания проверки токена. Попробуйте ещё раз.");
                }

                return TokenValidationResult.Invalid(
                    "SCRIPT",
                    null,
                    "Ошибка проверки токена",
                    PythonScheduleService.FirstMeaningfulLine(run.Error, run.Output));
            }
            catch (OperationCanceledException)
            {
                return TokenValidationResult.Invalid(
                    "CANCELED",
                    null,
                    "Проверка отменена",
                    "Проверка токена была прервана.");
            }
            catch (Exception ex)
            {
                return TokenValidationResult.Invalid(
                    "UNEXPECTED",
                    null,
                    "Ошибка проверки токена",
                    $"{ex.GetType().Name}: {ex.Message}");
            }
        }

        private static bool TryParseOutput(string output, out JsonElement payload)
        {
            foreach (var line in output.Split('\n').Reverse())
            {
                var trimmed = line.Trim();
                if (trimmed.Length == 0)
                    continue;

                try
                {
                    using var document = JsonDocument.Parse(trimmed);
                    payload = document.RootElement.Clone();
                    return true;
                }
                catch (JsonException)
                {
                    // Строка не является JSON — пропускаем.
                }
            }

            payload = default;
            return false;
        }

        private static TokenValidationResult FromPayload(JsonElement payload)
        {
            var isOk = payload.TryGetProperty("ok", out var okElement)
                       && okElement.ValueKind == JsonValueKind.True;

            if (isOk)
                return TokenValidationResult.Valid();

            var code = GetString(payload, "code") ?? "UNKNOWN";
            var title = GetString(payload, "title") ?? "Ошибка проверки токена";
            var message = GetString(payload, "message") ?? string.Empty;

            int? statusCode = null;
            if (payload.TryGetProperty("status_code", out var statusElement)
                && statusElement.ValueKind == JsonValueKind.Number
                && statusElement.TryGetInt32(out var parsedStatus))
            {
                statusCode = parsedStatus;
            }

            return TokenValidationResult.Invalid(code, statusCode, title, message);
        }

        private static string? GetString(JsonElement element, string propertyName)
        {
            return element.TryGetProperty(propertyName, out var property)
                   && property.ValueKind == JsonValueKind.String
                ? property.GetString()
                : null;
        }
    }
}
