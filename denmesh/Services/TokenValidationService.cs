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
    /// Проверяет токен запросом к API school.mos.ru до сохранения профиля.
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

            try
            {
                await MosApiClient.CheckTokenAsync(trimmedToken, cancellationToken);
                return TokenValidationResult.Valid();
            }
            catch (MosApiException ex)
            {
                return FromApiError(ex);
            }
            catch (TimeoutException)
            {
                return TokenValidationResult.Invalid(
                    "TIMEOUT",
                    null,
                    "Сервер не отвечает",
                    "Превышено время ожидания проверки токена. Попробуйте ещё раз.");
            }
            catch (HttpRequestException ex)
            {
                return TokenValidationResult.Invalid(
                    "NETWORK",
                    null,
                    "Нет связи с сервером",
                    $"Не удалось подключиться к school.mos.ru: {ex.Message}");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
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

        private static TokenValidationResult FromApiError(MosApiException exception)
        {
            return exception.StatusCode switch
            {
                401 => TokenValidationResult.Invalid(
                    "AUTH",
                    401,
                    "Ошибка авторизации",
                    "Токен недействителен или истёк. Получите новый токен и попробуйте снова."),
                403 => TokenValidationResult.Invalid(
                    "FORBIDDEN",
                    403,
                    "Доступ запрещён",
                    "Сервер отклонил запрос. Проверьте, что токен получен для роли ученика."),
                404 => TokenValidationResult.Invalid(
                    "NOT_FOUND",
                    404,
                    "Профиль не найден",
                    "Сервер не нашёл профиль по указанному токену."),
                >= 500 => TokenValidationResult.Invalid(
                    "SERVER",
                    exception.StatusCode,
                    "Ошибка сервера",
                    "Сервер school.mos.ru временно недоступен. Попробуйте позже."),
                200 => TokenValidationResult.Invalid(
                    "INVALID_RESPONSE",
                    200,
                    "Некорректный ответ сервера",
                    "Сервер вернул ответ в неожиданном формате."),
                _ => TokenValidationResult.Invalid(
                    "HTTP",
                    exception.StatusCode,
                    $"Ошибка запроса ({exception.StatusCode})",
                    DescribeBody(exception.ResponseBody))
            };
        }

        private static string DescribeBody(string? body)
        {
            var details = body?.Trim() ?? string.Empty;
            if (details.Length > 300)
                details = details[..300] + "…";

            return details.Length > 0
                ? details
                : "Сервер вернул неожиданный ответ.";
        }
    }
}
