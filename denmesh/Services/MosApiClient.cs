using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace denmesh.Services
{
    /// <summary>
    /// Ошибка HTTP-запроса к API school.mos.ru.
    /// </summary>
    public sealed class MosApiException : Exception
    {
        public MosApiException(
            string message,
            int statusCode,
            string? responseBody,
            Exception? innerException = null)
            : base(message, innerException)
        {
            StatusCode = statusCode;
            ResponseBody = responseBody;
        }

        public int StatusCode { get; }

        public string? ResponseBody { get; }
    }

    public sealed record MosProfile(
        string? FirstName,
        string? LastName,
        string? Email,
        long StudentId,
        string ContingentGuid);

    public sealed record MosMark(
        string? Value,
        string? Comment,
        double? Weight,
        string? ControlFormName,
        string? Date,
        long? SubjectId);

    public sealed record MosEvent(
        long? SubjectId,
        string? SubjectName,
        string? StartAt,
        string? FinishAt,
        string? RoomName,
        string? RoomNumber,
        bool Cancelled,
        bool Replaced,
        string? LessonType,
        IReadOnlyList<string> HomeworkDescriptions,
        IReadOnlyList<MosMark> Marks);

    public sealed record MosHomework(
        long? SubjectId,
        string? Date,
        bool HasCdz,
        bool HasAttachments,
        bool IsDone);

    /// <summary>
    /// Клиент API school.mos.ru. Повторяет запросы, которые делала библиотека schoolmospy.
    /// </summary>
    public static class MosApiClient
    {
        private const string BaseUrl = "https://school.mos.ru";
        private const string ProfileType = "student";
        private const int DefaultProfileId = 12345;
        private const string UserAgent = "dnevniklib/1.0 (denmesh C#)";

        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(20);

        private static readonly HttpClient Http = new HttpClient
        {
            Timeout = Timeout.InfiniteTimeSpan
        };

        /// <summary>
        /// Проверяет, что токен принимается сервером. Бросает исключение при ошибке.
        /// </summary>
        public static async Task CheckTokenAsync(string token, CancellationToken cancellationToken = default)
        {
            using var document = await GetJsonAsync(
                token,
                DefaultProfileId,
                "/api/family/web/v1/profile",
                query: null,
                extraHeaders: null,
                cancellationToken);
        }

        /// <summary>
        /// Загружает профиль и данные ребёнка.
        /// </summary>
        public static async Task<MosProfile> GetProfileAsync(
            string token,
            CancellationToken cancellationToken = default)
        {
            using var document = await GetJsonAsync(
                token,
                DefaultProfileId,
                "/api/family/web/v1/profile",
                query: null,
                extraHeaders: null,
                cancellationToken);

            var root = document.RootElement;

            var profile = TryGetObject(root, "profile");
            var children = TryGetArray(root, "children");

            if (children is null || children.Value.GetArrayLength() == 0)
                throw new InvalidOperationException("В профиле нет данных о ребёнке.");

            var child = children.Value[0];

            var studentId = GetInt64(child, "id") ?? DefaultProfileId;
            var contingentGuid = GetString(child, "contingent_guid");

            if (string.IsNullOrWhiteSpace(contingentGuid))
                throw new InvalidOperationException("В профиле отсутствует contingent_guid.");

            return new MosProfile(
                GetString(profile, "first_name"),
                GetString(profile, "last_name"),
                GetString(profile, "email"),
                studentId,
                contingentGuid);
        }

        /// <summary>
        /// Загружает события (уроки) по contingent_guid ребёнка за диапазон дат.
        /// </summary>
        public static async Task<IReadOnlyList<MosEvent>> GetEventsAsync(
            string token,
            long profileId,
            string contingentGuid,
            DateOnly fromDate,
            DateOnly toDate,
            CancellationToken cancellationToken = default)
        {
            var query = new Dictionary<string, string>
            {
                ["begin_date"] = FormatDate(fromDate),
                ["end_date"] = FormatDate(toDate),
                ["person_ids"] = contingentGuid,
                ["expand"] = "marks,homework,absence_reason_id,health_status,nonattendance_reason_id",
                ["source_types"] = "PLAN,AE,EC,EVENTS,AFISHA,ORGANIZER,OLYMPIAD,PROF"
            };

            return await GetEventsCoreAsync(token, profileId, query, cancellationToken);
        }

        private static async Task<IReadOnlyList<MosEvent>> GetEventsCoreAsync(
            string token,
            long profileId,
            IReadOnlyDictionary<string, string> query,
            CancellationToken cancellationToken)
        {
            using var document = await GetJsonAsync(
                token,
                profileId,
                "/api/eventcalendar/v1/api/events",
                query,
                new Dictionary<string, string>
                {
                    ["X-Mes-Role"] = "student"
                },
                cancellationToken);

            var root = document.RootElement;
            JsonElement? array = root.ValueKind switch
            {
                JsonValueKind.Object => TryGetArray(root, "response") ?? TryGetArray(root, "events"),
                JsonValueKind.Array => root,
                _ => null
            };

            if (array is null)
                return Array.Empty<MosEvent>();

            var events = new List<MosEvent>(array.Value.GetArrayLength());

            foreach (var element in array.Value.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object)
                    continue;

                events.Add(new MosEvent(
                    GetInt64(element, "subject_id"),
                    GetString(element, "subject_name"),
                    GetString(element, "start_at"),
                    GetString(element, "finish_at"),
                    GetString(element, "room_name"),
                    GetString(element, "room_number"),
                    GetBool(element, "cancelled"),
                    GetBool(element, "replaced"),
                    GetString(element, "lesson_type"),
                    GetHomeworkDescriptions(element),
                    GetMarks(element)));
            }

            return events;
        }

        /// <summary>
        /// Загружает домашние задания за диапазон дат.
        /// </summary>
        public static async Task<IReadOnlyList<MosHomework>> GetHomeworksAsync(
            string token,
            long studentId,
            DateOnly fromDate,
            DateOnly toDate,
            CancellationToken cancellationToken = default)
        {
            var query = CreateRangeQuery(fromDate, toDate, studentId);

            using var document = await GetJsonAsync(
                token,
                studentId,
                "/api/family/web/v1/homeworks",
                query,
                extraHeaders: null,
                cancellationToken);

            var array = GetPayloadArray(document.RootElement);

            if (array is null)
                return Array.Empty<MosHomework>();

            var homeworks = new List<MosHomework>(array.Value.GetArrayLength());

            foreach (var element in array.Value.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object)
                    continue;

                var hasCdz = false;
                var hasAttachments = false;

                if (element.TryGetProperty("materials", out var materials)
                    && materials.ValueKind == JsonValueKind.Array)
                {
                    foreach (var material in materials.EnumerateArray())
                    {
                        var type = GetString(material, "type");
                        if (string.Equals(type, "test_spec_binding", StringComparison.Ordinal))
                            hasCdz = true;
                        else if (string.Equals(type, "attachments", StringComparison.Ordinal))
                            hasAttachments = true;
                    }
                }

                homeworks.Add(new MosHomework(
                    GetInt64(element, "subject_id"),
                    GetString(element, "date"),
                    hasCdz,
                    hasAttachments,
                    GetBool(element, "is_done")));
            }

            return homeworks;
        }

        /// <summary>
        /// Загружает оценки за диапазон дат вместе с формой контроля
        /// (за что поставлена оценка: опрос, практическая работа, ЦДЗ и т. п.).
        /// </summary>
        public static async Task<IReadOnlyList<MosMark>> GetMarksAsync(
            string token,
            long studentId,
            DateOnly fromDate,
            DateOnly toDate,
            CancellationToken cancellationToken = default)
        {
            var query = CreateRangeQuery(fromDate, toDate, studentId);

            using var document = await GetJsonAsync(
                token,
                studentId,
                "/api/family/web/v1/marks",
                query,
                extraHeaders: null,
                cancellationToken);

            var array = GetPayloadArray(document.RootElement);

            if (array is null)
                return Array.Empty<MosMark>();

            var marks = new List<MosMark>(array.Value.GetArrayLength());

            foreach (var element in array.Value.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object)
                    continue;

                // Поведенческие отметки не относятся к урокам.
                if (GetBool(element, "is_behavior_mark"))
                    continue;

                // Служебные отметки вроде «См» в результатах урока не показываем.
                var value = GetMarkValue(element);
                if (value is null)
                    continue;

                marks.Add(new MosMark(
                    value,
                    GetString(element, "comment"),
                    GetDouble(element, "weight"),
                    GetString(element, "control_form_name"),
                    GetString(element, "date"),
                    GetInt64(element, "subject_id")));
            }

            return marks;
        }

        private static async Task<JsonDocument> GetJsonAsync(
            string token,
            long profileId,
            string path,
            IReadOnlyDictionary<string, string>? query,
            IReadOnlyDictionary<string, string>? extraHeaders,
            CancellationToken cancellationToken)
        {
            var accessToken = NormalizeToken(token);
            if (accessToken.Length == 0)
                throw new ArgumentException("Токен не указан.", nameof(token));

            using var request = new HttpRequestMessage(HttpMethod.Get, BuildUri(path, query));

            request.Headers.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
            request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            request.Headers.TryAddWithoutValidation("X-mes-subsystem", "familyweb");
            request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + accessToken);
            request.Headers.TryAddWithoutValidation(
                "Profile-Id",
                profileId.ToString(CultureInfo.InvariantCulture));
            request.Headers.TryAddWithoutValidation("Profile-Type", ProfileType);

            if (extraHeaders is not null)
            {
                foreach (var pair in extraHeaders)
                    request.Headers.TryAddWithoutValidation(pair.Key, pair.Value);
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(RequestTimeout);

            HttpResponseMessage response;
            string body;

            try
            {
                response = await Http.SendAsync(
                    request,
                    HttpCompletionOption.ResponseHeadersRead,
                    timeout.Token);

                using (response)
                {
                    body = await response.Content.ReadAsStringAsync(timeout.Token);

                    if (!response.IsSuccessStatusCode)
                    {
                        throw new MosApiException(
                            $"Запрос {path} вернул код {(int)response.StatusCode}.",
                            (int)response.StatusCode,
                            body);
                    }
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException(
                    $"Превышено время ожидания ответа сервера ({RequestTimeout.TotalSeconds:0} с).");
            }

            try
            {
                return JsonDocument.Parse(body);
            }
            catch (JsonException ex)
            {
                throw new MosApiException(
                    "Сервер вернул ответ в неожиданном формате.",
                    (int)HttpStatusCode.OK,
                    Truncate(body, 300),
                    ex);
            }
        }

        private static string BuildUri(
            string path,
            IReadOnlyDictionary<string, string>? query)
        {
            if (query is null || query.Count == 0)
                return BaseUrl + path;

            var builder = new StringBuilder(BaseUrl);
            builder.Append(path).Append('?');

            var first = true;
            foreach (var pair in query)
            {
                if (!first)
                    builder.Append('&');

                first = false;
                builder.Append(Uri.EscapeDataString(pair.Key))
                    .Append('=')
                    .Append(Uri.EscapeDataString(pair.Value));
            }

            return builder.ToString();
        }

        private static string NormalizeToken(string token)
        {
            var value = token.Trim();
            if (value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                value = value[7..].Trim();

            return value;
        }

        private static Dictionary<string, string> CreateRangeQuery(
            DateOnly fromDate,
            DateOnly toDate,
            long studentId) =>
            new()
            {
                ["from"] = FormatDate(fromDate),
                ["to"] = FormatDate(toDate),
                ["student_id"] = studentId.ToString(CultureInfo.InvariantCulture)
            };

        private static JsonElement? GetPayloadArray(JsonElement root) =>
            root.ValueKind == JsonValueKind.Array
                ? root
                : TryGetArray(root, "payload");

        private static string? GetMarkValue(JsonElement mark)
        {
            var value = GetString(mark, "value") ?? GetMarkOrigin(mark);

            if (string.IsNullOrWhiteSpace(value) || !value.Any(char.IsDigit))
                return null;

            return value;
        }

        private static string FormatDate(DateOnly date) =>
            date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private static IReadOnlyList<string> GetHomeworkDescriptions(JsonElement element)
        {
            if (!element.TryGetProperty("homework", out var homework)
                || homework.ValueKind != JsonValueKind.Object)
            {
                return Array.Empty<string>();
            }

            if (!homework.TryGetProperty("descriptions", out var descriptions)
                || descriptions.ValueKind != JsonValueKind.Array)
            {
                return Array.Empty<string>();
            }

            var result = new List<string>();

            foreach (var description in descriptions.EnumerateArray())
            {
                if (description.ValueKind != JsonValueKind.String)
                    continue;

                var text = description.GetString();
                if (!string.IsNullOrWhiteSpace(text))
                    result.Add(text);
            }

            return result;
        }

        private static IReadOnlyList<MosMark> GetMarks(JsonElement element)
        {
            if (!element.TryGetProperty("marks", out var marks)
                || marks.ValueKind != JsonValueKind.Array)
            {
                return Array.Empty<MosMark>();
            }

            var result = new List<MosMark>();

            foreach (var mark in marks.EnumerateArray())
            {
                if (mark.ValueKind != JsonValueKind.Object)
                    continue;

                // Показываем только настоящие оценки, а не служебные отметки вроде «См».
                var value = GetMarkValue(mark);
                if (value is null)
                    continue;

                result.Add(new MosMark(
                    value,
                    GetString(mark, "comment"),
                    GetDouble(mark, "weight"),
                    null,
                    null,
                    null));
            }

            return result;
        }

        private static string? GetMarkOrigin(JsonElement mark)
        {
            if (!mark.TryGetProperty("values", out var values)
                || values.ValueKind != JsonValueKind.Array
                || values.GetArrayLength() == 0)
            {
                return null;
            }

            var first = values[0];
            if (first.ValueKind != JsonValueKind.Object
                || !first.TryGetProperty("grade", out var grade)
                || grade.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            return GetString(grade, "origin");
        }

        private static JsonElement? TryGetObject(JsonElement element, string propertyName)
        {
            return element.ValueKind == JsonValueKind.Object
                   && element.TryGetProperty(propertyName, out var property)
                   && property.ValueKind == JsonValueKind.Object
                ? property
                : null;
        }

        private static JsonElement? TryGetArray(JsonElement element, string propertyName)
        {
            return element.ValueKind == JsonValueKind.Object
                   && element.TryGetProperty(propertyName, out var property)
                   && property.ValueKind == JsonValueKind.Array
                ? property
                : null;
        }

        private static string? GetString(JsonElement? element, string propertyName)
        {
            if (element is null
                || element.Value.ValueKind != JsonValueKind.Object
                || !element.Value.TryGetProperty(propertyName, out var property))
            {
                return null;
            }

            return property.ValueKind switch
            {
                JsonValueKind.String => property.GetString(),
                JsonValueKind.Number => property.GetRawText(),
                _ => null
            };
        }

        private static long? GetInt64(JsonElement? element, string propertyName)
        {
            if (element is null
                || element.Value.ValueKind != JsonValueKind.Object
                || !element.Value.TryGetProperty(propertyName, out var property))
            {
                return null;
            }

            if (property.ValueKind == JsonValueKind.Number && property.TryGetInt64(out var number))
                return number;

            if (property.ValueKind == JsonValueKind.String
                && long.TryParse(property.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            {
                return parsed;
            }

            return null;
        }

        private static bool GetBool(JsonElement? element, string propertyName)
        {
            return element is not null
                   && element.Value.ValueKind == JsonValueKind.Object
                   && element.Value.TryGetProperty(propertyName, out var property)
                   && property.ValueKind == JsonValueKind.True;
        }

        private static double? GetDouble(JsonElement? element, string propertyName)
        {
            if (element is null
                || element.Value.ValueKind != JsonValueKind.Object
                || !element.Value.TryGetProperty(propertyName, out var property))
            {
                return null;
            }

            if (property.ValueKind == JsonValueKind.Number && property.TryGetDouble(out var number))
                return number;

            if (property.ValueKind == JsonValueKind.String
                && double.TryParse(
                    property.GetString(),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out var parsed))
            {
                return parsed;
            }

            return null;
        }

        private static string Truncate(string value, int maxLength)
        {
            var trimmed = value.Trim();
            return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength] + "…";
        }
    }
}
