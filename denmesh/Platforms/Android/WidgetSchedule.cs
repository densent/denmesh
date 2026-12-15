using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace denmesh.Widgets
{
    internal sealed class WidgetDay
    {
        public DateOnly Date { get; init; }

        public List<WidgetLesson> Lessons { get; init; } = new();
    }

    internal sealed class WidgetLesson
    {
        [JsonPropertyName("subject")]
        public string? Subject { get; set; }

        [JsonPropertyName("start")]
        public string? Start { get; set; }

        [JsonPropertyName("finish")]
        public string? Finish { get; set; }

        [JsonPropertyName("room")]
        public string? Room { get; set; }

        [JsonPropertyName("cancelled")]
        public bool Cancelled { get; set; }

        [JsonPropertyName("is_done")]
        public bool IsDone { get; set; }

        [JsonIgnore]
        public DateTimeOffset? StartMoment => WidgetSchedule.ParseMoment(Start);

        [JsonIgnore]
        public DateTimeOffset? FinishMoment => WidgetSchedule.ParseMoment(Finish);

        [JsonIgnore]
        public string TimeRange => $"{WidgetSchedule.ShortTime(Start)} – {WidgetSchedule.ShortTime(Finish)}";
    }

    internal sealed class WidgetLessonRow
    {
        public int Number { get; init; }

        public string NumberText => $"{Number}.";

        public string Subject { get; init; } = string.Empty;

        public string TimeText { get; init; } = string.Empty;

        public bool IsCurrent { get; init; }

        public bool IsDone { get; init; }
    }

    internal sealed record WidgetState(
        string DateText,
        bool HasLessons,
        string EmptyText,
        string StatusText,
        string SubjectText,
        string TimeText,
        string RoomText,
        bool HasRoom,
        string MinutesText,
        string CaptionText,
        int Progress,
        IReadOnlyList<WidgetLessonRow> Lessons)
    {
        public static WidgetState Empty(DateOnly date, bool hasSchedule) => new(
            WidgetSchedule.FormatDateRu(date),
            false,
            hasSchedule
                ? "Сегодня занятий нет"
                : "Откройте приложение, чтобы загрузить расписание",
            string.Empty,
            hasSchedule ? "Свободный день" : "Нет данных",
            string.Empty,
            string.Empty,
            false,
            string.Empty,
            string.Empty,
            0,
            Array.Empty<WidgetLessonRow>());
    }

    /// <summary>
    /// Читает week_lessons.json из данных приложения и превращает сегодняшний день
    /// в данные для домашнего виджета.
    /// </summary>
    internal static class WidgetSchedule
    {
        private const string CacheFileName = "week_lessons.json";
        private const int MaxVisibleLessons = 4;
        private const int UpcomingWindowMinutes = 45;

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private static readonly string[] MonthsRu =
        {
            "ЯНВ", "ФЕВ", "МАР", "АПР", "МАЙ", "ИЮН",
            "ИЮЛ", "АВГ", "СЕН", "ОКТ", "НОЯ", "ДЕК"
        };

        public static DateTimeOffset GetNow() => DateTimeOffset.Now;

        public static WidgetDay? Load(Android.Content.Context context, DateTimeOffset now)
        {
            try
            {
                var filesDir = context.FilesDir?.AbsolutePath;
                if (string.IsNullOrEmpty(filesDir))
                    return null;

                var path = Path.Combine(filesDir, CacheFileName);
                if (!File.Exists(path))
                    return null;

                var json = File.ReadAllText(path, Encoding.UTF8);
                var days = JsonSerializer.Deserialize<List<WidgetDayFile>>(json, JsonOptions);
                if (days is null)
                    return null;

                var date = DateOnly.FromDateTime(now.Date);
                var entry = days.FirstOrDefault(day => ParseDate(day.Date) == date);
                if (entry is null)
                {
                    // Расписание загружено, но на сегодня записей нет — это свободный день.
                    return new WidgetDay { Date = date, Lessons = new List<WidgetLesson>() };
                }

                var lessons = (entry.Lessons ?? new List<WidgetLesson>())
                    .Where(lesson => !string.IsNullOrWhiteSpace(lesson.Subject))
                    .Where(lesson => !string.IsNullOrWhiteSpace(lesson.Start))
                    .OrderBy(lesson => lesson.StartMoment ?? DateTimeOffset.MaxValue)
                    .ToList();

                return new WidgetDay
                {
                    Date = date,
                    Lessons = lessons
                };
            }
            catch
            {
                // Виджет не должен падать из-за повреждённого кэша.
                return null;
            }
        }

        public static WidgetState BuildState(WidgetDay? day, DateTimeOffset now)
        {
            if (day is null)
                return WidgetState.Empty(DateOnly.FromDateTime(now.Date), hasSchedule: false);

            if (day.Lessons.Count == 0)
                return WidgetState.Empty(day.Date, hasSchedule: true);

            var lessons = day.Lessons;
            var count = lessons.Count;
            var times = lessons
                .Select(lesson => (lesson.StartMoment, lesson.FinishMoment))
                .ToList();

            var currentIndex = -1;
            var isOngoing = false;

            for (var i = 0; i < count; i++)
            {
                if (times[i].StartMoment is { } start
                    && times[i].FinishMoment is { } finish
                    && start <= now
                    && now < finish)
                {
                    currentIndex = i;
                    isOngoing = true;
                    break;
                }
            }

            if (currentIndex < 0)
            {
                for (var i = 0; i < count; i++)
                {
                    if (times[i].StartMoment is { } start && now < start)
                    {
                        currentIndex = i;
                        break;
                    }
                }
            }

            var isFinished = currentIndex < 0;
            if (isFinished)
                currentIndex = count - 1;

            var currentLesson = lessons[currentIndex];
            var (lessonStart, lessonFinish) = times[currentIndex];
            var statusText = isFinished ? "Готово" : isOngoing ? "Сейчас" : "Далее";
            var caption = isFinished ? "День завершён" : isOngoing ? "До конца урока" : "До начала урока";
            var minutesText = "0";
            var progress = 0;

            if (!isFinished && lessonStart is { } startMoment && lessonFinish is { } finishMoment)
            {
                if (isOngoing)
                {
                    var duration = (finishMoment - startMoment).TotalMinutes;
                    var elapsed = (now - startMoment).TotalMinutes;
                    progress = duration <= 0
                        ? 0
                        : (int)Math.Round(elapsed / duration * 100d);
                    minutesText = FormatMinutes((finishMoment - now).TotalMinutes);
                }
                else
                {
                    var remaining = Math.Max(0d, (startMoment - now).TotalMinutes);
                    progress = (int)Math.Round(Math.Clamp(
                        1d - (Math.Min(remaining, UpcomingWindowMinutes) / UpcomingWindowMinutes),
                        0.05d,
                        0.95d) * 100d);
                    minutesText = FormatMinutes(remaining);
                }

                progress = Math.Clamp(progress, 0, 100);
            }
            else if (isFinished)
            {
                progress = 100;
                minutesText = "0";
            }

            var startIndex = isFinished
                ? Math.Max(0, count - MaxVisibleLessons)
                : Math.Clamp(currentIndex - 1, 0, Math.Max(0, count - MaxVisibleLessons));

            var rows = new List<WidgetLessonRow>(MaxVisibleLessons);
            for (var i = startIndex; i < count && rows.Count < MaxVisibleLessons; i++)
            {
                var lesson = lessons[i];
                var finish = times[i].FinishMoment;
                var isRowCurrent = isOngoing && i == currentIndex;
                var isDone = finish is { } finishAt && finishAt <= now;

                rows.Add(new WidgetLessonRow
                {
                    Number = i + 1,
                    Subject = DisplaySubject(lesson.Subject),
                    TimeText = lesson.TimeRange,
                    IsCurrent = isRowCurrent,
                    IsDone = !isRowCurrent && (isDone || lesson.IsDone)
                });
            }

            var room = FormatRoom(currentLesson.Room);

            return new WidgetState(
                FormatDateRu(day.Date),
                true,
                string.Empty,
                statusText,
                DisplaySubject(currentLesson.Subject),
                currentLesson.TimeRange,
                room,
                !string.IsNullOrEmpty(room),
                minutesText,
                caption,
                progress,
                rows);
        }

        public static string DisplaySubject(string? subject)
        {
            var text = NormalizeSubject(subject);
            if (text.Length == 0)
                return "Урок";

            var lower = text.ToLowerInvariant();

            if (lower.Contains("русск", StringComparison.Ordinal))
                return "Русский язык";

            if (lower.Contains("литератур", StringComparison.Ordinal))
                return "Литература";

            if (lower.Contains("иностран", StringComparison.Ordinal)
                || lower.Contains("английск", StringComparison.Ordinal))
            {
                return "Английский язык";
            }

            if (lower.Contains("алгебр", StringComparison.Ordinal)
                || lower.Contains("математ", StringComparison.Ordinal))
            {
                return "Алгебра";
            }

            if (lower.Contains("геометр", StringComparison.Ordinal))
                return "Геометрия";

            if (lower.Contains("вероят", StringComparison.Ordinal)
                || lower.Contains("статистик", StringComparison.Ordinal))
            {
                return "Вероятность и статистика";
            }

            if (lower.Contains("обществ", StringComparison.Ordinal))
                return "Обществознание";

            if (lower.Contains("истор", StringComparison.Ordinal))
                return "История";

            if (lower.Contains("физкультур", StringComparison.Ordinal)
                || lower.Contains("физ-ра", StringComparison.Ordinal))
            {
                return "Физкультура";
            }

            if (lower.Contains("физик", StringComparison.Ordinal))
                return "Физика";

            if (lower.Contains("программ", StringComparison.Ordinal))
                return "Программирование";

            if (lower.Contains("информат", StringComparison.Ordinal))
                return "Информатика";

            if (lower.Contains("безопасност", StringComparison.Ordinal)
                || lower.Contains("обж", StringComparison.Ordinal)
                || lower.Contains("обзр", StringComparison.Ordinal))
            {
                return "ОБЗР";
            }

            if (lower.Contains("географ", StringComparison.Ordinal))
                return "География";

            if (lower.Contains("биолог", StringComparison.Ordinal))
                return "Биология";

            if (lower.Contains("хим", StringComparison.Ordinal))
                return "Химия";

            if (lower.Contains("изобразит", StringComparison.Ordinal)
                || lower == "изо"
                || lower.StartsWith("изо ", StringComparison.Ordinal))
            {
                return "ИЗО";
            }

            if (lower.Contains("музык", StringComparison.Ordinal))
                return "Музыка";

            if (lower.Contains("труд", StringComparison.Ordinal)
                || lower.Contains("технолог", StringComparison.Ordinal))
            {
                return "Труд";
            }

            if (lower.Contains("исследовательск", StringComparison.Ordinal)
                || lower.Contains("проектн", StringComparison.Ordinal))
            {
                return "Проектная деятельность";
            }

            if (lower.Contains("проект", StringComparison.Ordinal)
                || lower.Contains("индивидуальн", StringComparison.Ordinal))
            {
                return "Проект";
            }

            if (lower.Contains("кодиров", StringComparison.Ordinal))
                return "Кодирование";

            if (lower.Contains("введ", StringComparison.Ordinal)
                || lower.Contains("ит-специальн", StringComparison.Ordinal))
            {
                return "Введение в ИТ";
            }

            if (lower.Contains("билет", StringComparison.Ordinal))
                return "Билет в будущее";

            if (lower.StartsWith("ров", StringComparison.Ordinal)
                || lower.Contains("разговор о важн", StringComparison.Ordinal))
            {
                return "Разговоры о важном";
            }

            if (lower.Contains("родн", StringComparison.Ordinal))
                return "Родной язык";

            if (lower.Contains("астроном", StringComparison.Ordinal))
                return "Астрономия";

            if (lower.Contains("эконом", StringComparison.Ordinal))
                return "Экономика";

            if (lower.Contains("эколог", StringComparison.Ordinal))
                return "Экология";

            if (lower.Contains("право", StringComparison.Ordinal))
                return "Право";

            return text.Length > 28 ? text[..28].TrimEnd() + "…" : text;
        }

        public static string FormatRoom(string? room)
        {
            if (string.IsNullOrWhiteSpace(room))
                return string.Empty;

            var text = room.Trim();
            if (text == "-")
                return string.Empty;

            var close = text.LastIndexOf(')');
            var open = close > 0 ? text.LastIndexOf('(', close) : -1;

            if (open > 0 && close == text.Length - 1)
            {
                var number = text[(open + 1)..close].Trim();
                var name = text[..open].Trim();

                if (number.Length > 0 && number.All(char.IsDigit))
                {
                    if (name.Length == 0 || name.Contains("кабинет", StringComparison.OrdinalIgnoreCase))
                        return $"Каб. {number}";

                    if (name.Contains("спортзал", StringComparison.OrdinalIgnoreCase))
                        return "Спортзал";

                    return $"{ShortenRoomName(name)} · {number}";
                }
            }

            if (text.StartsWith("каб", StringComparison.OrdinalIgnoreCase))
                return CapitalizeFirst(text);

            if (text.All(char.IsDigit))
                return $"Каб. {text}";

            return text;
        }

        private static string ShortenRoomName(string name)
        {
            const string cabinetPrefix = "Кабинет ";

            if (name.StartsWith(cabinetPrefix, StringComparison.OrdinalIgnoreCase))
                return "Каб. " + name[cabinetPrefix.Length..].Trim();

            return name;
        }

        private static string FormatMinutes(double totalMinutes)
        {
            var minutes = Math.Max(0, (int)Math.Ceiling(totalMinutes));
            return minutes > 99
                ? "99+"
                : minutes.ToString(CultureInfo.InvariantCulture);
        }

        internal static string FormatDateRu(DateOnly date)
        {            var dow = date.DayOfWeek switch
            {
                DayOfWeek.Monday => "ПН",
                DayOfWeek.Tuesday => "ВТ",
                DayOfWeek.Wednesday => "СР",
                DayOfWeek.Thursday => "ЧТ",
                DayOfWeek.Friday => "ПТ",
                DayOfWeek.Saturday => "СБ",
                DayOfWeek.Sunday => "ВС",
                _ => "??"
            };

            return $"{dow}, {date.Day:D2} {MonthsRu[date.Month - 1]}";
        }

        private static string NormalizeSubject(string? subject)
        {
            var text = (subject ?? string.Empty).Trim();

            if (text.StartsWith("Группа ", StringComparison.OrdinalIgnoreCase))
                text = text[7..].Trim();

            var underscore = text.IndexOf('_');
            if (underscore > 0)
                text = text[..underscore].Trim();

            return text;
        }

        private static string CapitalizeFirst(string text) =>
            text.Length == 0 ? text : char.ToUpper(text[0], CultureInfo.GetCultureInfo("ru-RU")) + text[1..];

        /// <summary>
        /// HH:mm из строки начала или конца урока.
        /// </summary>
        public static string ShortTime(string? value)
        {
            var moment = ParseMoment(value);
            return moment is null
                ? "--:--"
                : moment.Value.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        private static DateOnly? ParseDate(string? value)
        {
            return DateOnly.TryParseExact(
                value,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var date)
                ? date
                : null;
        }

        internal static DateTimeOffset? ParseMoment(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;

            var trimmed = value.Trim();

            if (DateTimeOffset.TryParse(
                    trimmed,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var withOffset))
            {
                return withOffset;
            }

            if (DateTime.TryParse(
                    trimmed,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var plain))
            {
                return new DateTimeOffset(DateTime.SpecifyKind(plain, DateTimeKind.Local));
            }

            return null;
        }

        private sealed class WidgetDayFile
        {
            [JsonPropertyName("date")]
            public string? Date { get; set; }

            [JsonPropertyName("lessons")]
            public List<WidgetLesson>? Lessons { get; set; }
        }
    }
}
