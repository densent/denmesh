using System.Globalization;
using denmesh.Models;

namespace denmesh.Services
{
    public sealed record WeekScheduleResult(
        DateOnly WeekStart,
        IReadOnlyDictionary<DateOnly, List<Lesson>> Days,
        bool FromCache,
        string? Error,
        string? Warning);

    /// <summary>
    /// Загружает расписание на неделю напрямую через API school.mos.ru
    /// и сохраняет его в week_lessons.json.
    /// </summary>
    public static class ScheduleService
    {
        public static DateOnly GetWeekStart(DateOnly date) =>
            date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

        /// <summary>
        /// Возвращает неделю из кэша, если в нём уже есть все семь дней.
        /// </summary>
        public static WeekScheduleResult? TryGetCachedWeek(DateOnly anyDateInWeek)
        {
            var weekStart = GetWeekStart(anyDateInWeek);
            var days = WeekScheduleCache.Load();

            if (!WeekScheduleCache.IsCompleteWeek(days, weekStart))
                return null;

            return new WeekScheduleResult(
                weekStart,
                ExtractWeek(days, weekStart),
                true,
                null,
                null);
        }

        public static async Task<WeekScheduleResult> LoadWeekAsync(
            DateOnly anyDateInWeek,
            bool forceRefresh,
            CancellationToken cancellationToken = default)
        {
            var weekStart = GetWeekStart(anyDateInWeek);
            var cachedDays = WeekScheduleCache.Load();
            var hasCachedWeek = WeekScheduleCache.IsCompleteWeek(cachedDays, weekStart);

            if (hasCachedWeek && !forceRefresh)
            {
                return new WeekScheduleResult(
                    weekStart,
                    ExtractWeek(cachedDays, weekStart),
                    true,
                    null,
                    null);
            }

            if (!UserProfileService.TryLoad(out var profile) || profile is null)
            {
                return hasCachedWeek
                    ? new WeekScheduleResult(
                        weekStart,
                        ExtractWeek(cachedDays, weekStart),
                        true,
                        null,
                        "Профиль не настроен. Показаны сохранённые данные.")
                    : new WeekScheduleResult(
                        weekStart,
                        EmptyWeek(weekStart),
                        false,
                        "Профиль не настроен. Заполните token.",
                        null);
            }

            try
            {
                var mosProfile = await MosApiClient.GetProfileAsync(
                    profile.Token,
                    cancellationToken);

                var fromDate = weekStart;
                var toDate = weekStart.AddDays(6);

                var eventsTask = MosApiClient.GetEventsAsync(
                    profile.Token,
                    mosProfile.StudentId,
                    mosProfile.ContingentGuid,
                    fromDate,
                    toDate,
                    cancellationToken);

                var homeworksTask = MosApiClient.GetHomeworksAsync(
                    profile.Token,
                    mosProfile.StudentId,
                    fromDate,
                    toDate,
                    cancellationToken);

                var marksTask = LoadMarksSafeAsync(
                    profile.Token,
                    mosProfile.StudentId,
                    fromDate,
                    toDate,
                    cancellationToken);

                await Task.WhenAll(eventsTask, homeworksTask, marksTask);

                var weekDays = BuildWeek(
                    weekStart,
                    await eventsTask,
                    await homeworksTask,
                    await marksTask);

                WeekScheduleCache.MergeWeek(weekStart, weekDays);

                return new WeekScheduleResult(
                    weekStart,
                    weekDays,
                    false,
                    null,
                    null);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return hasCachedWeek
                    ? new WeekScheduleResult(
                        weekStart,
                        ExtractWeek(cachedDays, weekStart),
                        true,
                        null,
                        "Обновление отменено. Показаны сохранённые данные.")
                    : new WeekScheduleResult(
                        weekStart,
                        EmptyWeek(weekStart),
                        false,
                        "Загрузка расписания отменена.",
                        null);
            }
            catch (Exception ex)
            {
                var error = DescribeException(ex);

                return hasCachedWeek
                    ? new WeekScheduleResult(
                        weekStart,
                        ExtractWeek(cachedDays, weekStart),
                        true,
                        null,
                        $"{error} Показаны сохранённые данные.")
                    : new WeekScheduleResult(
                        weekStart,
                        EmptyWeek(weekStart),
                        false,
                        error,
                        null);
            }
        }

        private static async Task<IReadOnlyList<MosMark>> LoadMarksSafeAsync(
            string token,
            long studentId,
            DateOnly fromDate,
            DateOnly toDate,
            CancellationToken cancellationToken)
        {
            try
            {
                return await MosApiClient.GetMarksAsync(
                    token,
                    studentId,
                    fromDate,
                    toDate,
                    cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // Подписи к оценкам не критичны: расписание должно загрузиться и без них.
                return Array.Empty<MosMark>();
            }
        }

        private static Dictionary<DateOnly, List<Lesson>> BuildWeek(
            DateOnly weekStart,
            IReadOnlyList<MosEvent> events,
            IReadOnlyList<MosHomework> homeworks,
            IReadOnlyList<MosMark> marks)
        {
            var homeworkIndex = new Dictionary<(DateOnly Date, long? SubjectId), MosHomework>();

            foreach (var homework in homeworks)
            {
                if (!TryParseDate(homework.Date, out var date))
                    continue;

                homeworkIndex[(date, homework.SubjectId)] = homework;
            }

            var marksIndex = new Dictionary<(DateOnly Date, long? SubjectId), List<MosMark>>();

            foreach (var mark in marks)
            {
                if (!TryParseDate(mark.Date, out var date))
                    continue;

                var key = (date, mark.SubjectId);
                if (!marksIndex.TryGetValue(key, out var subjectMarks))
                {
                    subjectMarks = new List<MosMark>();
                    marksIndex[key] = subjectMarks;
                }

                subjectMarks.Add(mark);
            }

            var eventsByDate = new Dictionary<DateOnly, List<MosEvent>>();

            foreach (var lesson in events)
            {
                var date = TryGetEventDate(lesson.StartAt);
                if (date is null)
                    continue;

                if (!eventsByDate.TryGetValue(date.Value, out var dayEvents))
                {
                    dayEvents = new List<MosEvent>();
                    eventsByDate[date.Value] = dayEvents;
                }

                dayEvents.Add(lesson);
            }

            var week = new Dictionary<DateOnly, List<Lesson>>();

            for (var i = 0; i < 7; i++)
            {
                var date = weekStart.AddDays(i);
                var lessons = new List<Lesson>();

                if (eventsByDate.TryGetValue(date, out var dayEvents))
                {
                    dayEvents.Sort((left, right) => string.Compare(
                        left.StartAt ?? string.Empty,
                        right.StartAt ?? string.Empty,
                        StringComparison.Ordinal));

                    foreach (var lesson in dayEvents)
                    {
                        homeworkIndex.TryGetValue((date, lesson.SubjectId), out var homework);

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
                            IsDone = homework?.IsDone ?? false,
                            Marks = lesson.Marks
                                .Select(mark => new LessonMark
                                {
                                    Value = mark.Value,
                                    Comment = mark.Comment,
                                    Weight = mark.Weight,
                                    ControlFormName = TakeControlForm(
                                        marksIndex,
                                        date,
                                        lesson.SubjectId,
                                        mark)
                                })
                                .ToList()
                        });
                    }
                }

                week[date] = lessons;
            }

            return week;
        }

        /// <summary>
        /// Подбирает форму контроля для оценки урока из списка оценок за день.
        /// Оценки из API событий уже привязаны к конкретному уроку, поэтому
        /// здесь только дополняем их подписью, не создавая дублей.
        /// </summary>
        private static string? TakeControlForm(
            Dictionary<(DateOnly Date, long? SubjectId), List<MosMark>> marksIndex,
            DateOnly date,
            long? subjectId,
            MosMark eventMark)
        {
            if (!marksIndex.TryGetValue((date, subjectId), out var candidates)
                || candidates.Count == 0)
            {
                return null;
            }

            var value = eventMark.Value?.Trim();
            var comment = eventMark.Comment?.Trim();

            var match = candidates.FindIndex(candidate =>
                string.Equals(candidate.Value?.Trim(), value, StringComparison.Ordinal)
                && string.Equals(candidate.Comment?.Trim(), comment, StringComparison.Ordinal));

            if (match < 0)
            {
                match = candidates.FindIndex(candidate =>
                    string.Equals(candidate.Value?.Trim(), value, StringComparison.Ordinal));
            }

            if (match < 0)
                return null;

            var controlForm = candidates[match].ControlFormName;
            candidates.RemoveAt(match);
            return controlForm;
        }

        private static Dictionary<DateOnly, List<Lesson>> ExtractWeek(
            IReadOnlyDictionary<DateOnly, List<Lesson>> days,
            DateOnly weekStart)
        {
            var week = new Dictionary<DateOnly, List<Lesson>>();

            for (var i = 0; i < 7; i++)
            {
                var date = weekStart.AddDays(i);
                week[date] = days.TryGetValue(date, out var lessons)
                    ? lessons.ToList()
                    : new List<Lesson>();
            }

            return week;
        }

        private static Dictionary<DateOnly, List<Lesson>> EmptyWeek(DateOnly weekStart)
        {
            var week = new Dictionary<DateOnly, List<Lesson>>();

            for (var i = 0; i < 7; i++)
                week[weekStart.AddDays(i)] = new List<Lesson>();

            return week;
        }

        private static bool TryParseDate(string? value, out DateOnly date)
        {
            date = default;

            if (string.IsNullOrWhiteSpace(value))
                return false;

            var trimmed = value.Trim();
            if (trimmed.Length >= 10
                && DateOnly.TryParseExact(
                    trimmed[..10],
                    "yyyy-MM-dd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out date))
            {
                return true;
            }

            return DateOnly.TryParse(
                trimmed,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out date);
        }

        private static DateOnly? TryGetEventDate(string? startAt)
        {
            if (string.IsNullOrWhiteSpace(startAt))
                return null;

            var value = startAt.Trim();
            if (value.Length >= 10
                && DateOnly.TryParseExact(
                    value[..10],
                    "yyyy-MM-dd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var date))
            {
                return date;
            }

            if (DateTimeOffset.TryParse(
                    value,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var parsed))
            {
                return DateOnly.FromDateTime(parsed.DateTime);
            }

            return null;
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
    }
}
