using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using denmesh.Models;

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
    /// Загружает расписание напрямую через API school.mos.ru.
    /// Работает на всех платформах и не требует Python.
    /// </summary>
    public static class ScheduleService
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        public static async Task<ScheduleResult> RefreshAsync(
            DateOnly? debugDate = null,
            CancellationToken cancellationToken = default)
        {
            var today = new List<Lesson>();
            var tomorrow = new List<Lesson>();

            if (!UserProfileService.TryLoad(out var profile) || profile is null)
            {
                return new ScheduleResult(
                    today,
                    tomorrow,
                    "Профиль не настроен. Заполните token.",
                    null);
            }

            var firstDate = debugDate ?? DateOnly.FromDateTime(DateTime.Today);
            var secondDate = firstDate.AddDays(1);

            try
            {
                var mosProfile = await MosApiClient.GetProfileAsync(
                    profile.Token,
                    cancellationToken);

                var firstTask = BuildDayAsync(
                    profile.Token,
                    mosProfile,
                    firstDate,
                    cancellationToken);

                var secondTask = BuildDayAsync(
                    profile.Token,
                    mosProfile,
                    secondDate,
                    cancellationToken);

                var days = await Task.WhenAll(firstTask, secondTask);

                today.AddRange(days[0]);
                tomorrow.AddRange(days[1]);

                SaveJson(SchedulePaths.TodayFile, today);
                SaveJson(SchedulePaths.TomorrowFile, tomorrow);

                return new ScheduleResult(today, tomorrow, null, null);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return new ScheduleResult(
                    today,
                    tomorrow,
                    "Загрузка расписания отменена.",
                    null);
            }
            catch (Exception ex)
            {
                var error = DescribeException(ex);

                // В режиме отладки не подменяем выбранную дату старым кэшем.
                if (debugDate is not null)
                    return new ScheduleResult(today, tomorrow, error, null);

                // Если сеть недоступна, показываем последнее сохранённое расписание.
                string? readError = null;
                var todayRead = TryReadJson(SchedulePaths.TodayFile, today, ref readError);
                var tomorrowRead = TryReadJson(SchedulePaths.TomorrowFile, tomorrow, ref readError);

                if (!todayRead && !tomorrowRead)
                    return new ScheduleResult(today, tomorrow, error, null);

                return new ScheduleResult(
                    today,
                    tomorrow,
                    null,
                    $"{error} Показаны сохранённые данные.");
            }
        }

        private static async Task<List<Lesson>> BuildDayAsync(
            string token,
            MosProfile profile,
            DateOnly date,
            CancellationToken cancellationToken)
        {
            var eventsTask = MosApiClient.GetEventsAsync(
                token,
                profile.StudentId,
                profile.ContingentGuid,
                date,
                cancellationToken);

            var homeworksTask = MosApiClient.GetHomeworksAsync(
                token,
                profile.StudentId,
                date,
                cancellationToken);

            await Task.WhenAll(eventsTask, homeworksTask);

            var events = await eventsTask;
            var homeworks = await homeworksTask;

            var homeworkIndex = new Dictionary<(long? SubjectId, string Date), MosHomework>();

            foreach (var homework in homeworks)
            {
                if (homework.Date is null)
                    continue;

                homeworkIndex[(homework.SubjectId, homework.Date)] = homework;
            }

            var dateKey = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var lessons = new List<Lesson>(events.Count);

            foreach (var lesson in events)
            {
                homeworkIndex.TryGetValue((lesson.SubjectId, dateKey), out var homework);

                lessons.Add(new Lesson
                {
                    Subject = string.IsNullOrWhiteSpace(lesson.SubjectName)
                        ? "-"
                        : lesson.SubjectName,
                    Start = lesson.StartAt,
                    Finish = lesson.FinishAt,
                    Room = BuildRoom(lesson.RoomName, lesson.RoomNumber),
                    Cancelled = lesson.Cancelled,
                    Replaced = lesson.Replaced,
                    LessonType = lesson.LessonType,
                    Homework = lesson.HomeworkDescriptions.Count > 0
                        ? string.Join("; ", lesson.HomeworkDescriptions)
                        : "не задано",
                    HasCdz = homework?.HasCdz ?? false,
                    HasAttachments = homework?.HasAttachments ?? false,
                    IsDone = homework?.IsDone ?? false
                });
            }

            return lessons;
        }

        private static string BuildRoom(string? roomName, string? roomNumber)
        {
            var name = roomName?.Trim();
            var number = roomNumber?.Trim();

            if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(number))
                return $"{name} ({number})";

            if (!string.IsNullOrEmpty(name))
                return name;

            if (!string.IsNullOrEmpty(number))
                return number;

            return "-";
        }

        private static string DescribeException(Exception exception)
        {
            if (exception is MosApiException api)
            {
                var details = api.ResponseBody?.Trim() ?? string.Empty;
                if (details.Length > 200)
                    details = details[..200] + "…";

                return api.StatusCode switch
                {
                    401 => "Ошибка авторизации: токен недействителен или истёк.",
                    403 => "Доступ запрещён. Проверьте, что токен получен для роли ученика.",
                    404 => "Сервер не нашёл нужные данные.",
                    >= 500 => "Сервер school.mos.ru временно недоступен. Попробуйте позже.",
                    _ => string.IsNullOrWhiteSpace(details)
                        ? $"Ошибка запроса ({api.StatusCode})."
                        : $"Ошибка запроса ({api.StatusCode}): {details}"
                };
            }

            return exception switch
            {
                TimeoutException => "Сервер не отвечает. Проверьте подключение к интернету и попробуйте снова.",
                HttpRequestException http => $"Нет связи с сервером: {http.Message}",
                InvalidOperationException invalid => invalid.Message,
                _ => $"Не удалось загрузить расписание: {exception.Message}"
            };
        }

        private static void SaveJson(string path, IReadOnlyList<Lesson> lessons)
        {
            try
            {
                var directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                File.WriteAllText(
                    path,
                    JsonSerializer.Serialize(lessons, JsonOptions),
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            }
            catch
            {
                // Кэш не критичен для работы приложения.
            }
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
    }
}
