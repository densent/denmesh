using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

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
    }

    internal sealed record WidgetState(
        int CurrentIndex,
        string LessonNumberText,
        string SubjectText,
        string RoomText,
        bool HasRoom,
        string MinutesText,
        int Progress,
        string NextText,
        bool HasNext,
        IReadOnlyList<WidgetLesson> Lessons)
    {
        public static WidgetState Empty { get; } = new(
            -1,
            string.Empty,
            "Нет уроков",
            string.Empty,
            false,
            "—",
            0,
            string.Empty,
            false,
            Array.Empty<WidgetLesson>());
    }

    /// <summary>
    /// Читает week_lessons.json из данных приложения и превращает день в данные для виджета.
    /// </summary>
    internal static class WidgetSchedule
    {
        /// <summary>
        /// Тестовая дата и время: 15.12.2026, 12:11 — идёт 4-й урок, до конца 9 минут.
        /// Чтобы виджет показывал текущий день, замените значение на null.
        /// </summary>
        public static readonly DateTime? PreviewNow = new(2026, 12, 15, 12, 0, 0);

        private const string CacheFileName = "week_lessons.json";

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        public static WidgetDay? Load(Android.Content.Context context)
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

                var date = DateOnly.FromDateTime(PreviewNow ?? DateTime.Now);
                var entry = days.FirstOrDefault(day => ParseDate(day.Date) == date);
                if (entry is null)
                    return null;

                var lessons = (entry.Lessons ?? new List<WidgetLesson>())
                    .Where(lesson => !string.IsNullOrWhiteSpace(lesson.Subject))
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

        public static WidgetState BuildState(WidgetDay? day, DateTime now)
        {
            if (day is null || day.Lessons.Count == 0)
                return WidgetState.Empty;

            var lessons = day.Lessons;
            var times = lessons
                .Select(lesson => (Start: ParseMoment(lesson.Start), Finish: ParseMoment(lesson.Finish)))
                .ToList();

            const int modeCurrent = 0;
            const int modeBefore = 1;
            const int modeAfter = 2;

            var current = -1;
            var mode = modeAfter;

            for (var i = 0; i < times.Count; i++)
            {
                if (times[i].Start is { } start
                    && times[i].Finish is { } finish
                    && now >= start
                    && now < finish)
                {
                    current = i;
                    mode = modeCurrent;
                    break;
                }
            }

            if (current < 0)
            {
                for (var i = 0; i < times.Count; i++)
                {
                    if (times[i].Start is { } start && now < start)
                    {
                        current = i;
                        mode = modeBefore;
                        break;
                    }
                }
            }

            if (current < 0)
                current = lessons.Count - 1;

            var currentLesson = lessons[current];
            var (lessonStart, lessonFinish) = times[current];
            var minutes = "—";
            var progress = 0;

            if (lessonStart is { } startMoment && lessonFinish is { } finishMoment)
            {
                switch (mode)
                {
                    case modeCurrent:
                    {
                        var duration = (finishMoment - startMoment).TotalMinutes;
                        var elapsed = (now - startMoment).TotalMinutes;
                        progress = duration <= 0
                            ? 0
                            : (int)Math.Round(elapsed / duration * 100);
                        progress = Math.Clamp(progress, 0, 100);
                        minutes = Math.Max(
                                0,
                                (int)Math.Ceiling((finishMoment - now).TotalMinutes))
                            .ToString(CultureInfo.InvariantCulture);
                        break;
                    }
                    case modeBefore:
                    {
                        var until = Math.Max(
                            0,
                            (int)Math.Ceiling((startMoment - now).TotalMinutes));
                        minutes = until > 99
                            ? "99+"
                            : until.ToString(CultureInfo.InvariantCulture);
                        break;
                    }
                    default:
                    {
                        progress = 100;
                        minutes = "0";
                        break;
                    }
                }
            }

            var room = RoomNumber(currentLesson.Room);
            var next = current + 1 < lessons.Count ? lessons[current + 1] : null;
            var nextText = next is null ? string.Empty : BuildNextText(next);

            return new WidgetState(
                current,
                $"УРОК {current + 1}",
                DisplaySubject(currentLesson.Subject),
                string.IsNullOrEmpty(room) ? string.Empty : $"каб. {room}",
                !string.IsNullOrEmpty(room),
                minutes,
                progress,
                nextText,
                next is not null && !string.IsNullOrEmpty(nextText),
                lessons);
        }

        public static string DisplaySubject(string? subject)
        {
            var normalized = NormalizeSubject(subject);
            if (normalized.Length == 0)
                return "Урок";

            var mapped = MapSubject(normalized.ToLowerInvariant(), display: true);
            return mapped ?? FallbackSubject(normalized, display: true);
        }

        public static string ShortSubject(string? subject)
        {
            var normalized = NormalizeSubject(subject);
            if (normalized.Length == 0)
                return "Урок";

            var mapped = MapSubject(normalized.ToLowerInvariant(), display: false);
            return mapped ?? FallbackSubject(normalized, display: false);
        }

        private static string BuildNextText(WidgetLesson lesson)
        {
            var subject = ShortSubject(lesson.Subject);
            var room = RoomNumber(lesson.Room);
            return string.IsNullOrEmpty(room) ? subject : $"{subject} ({room})";
        }

        private static string? MapSubject(string lower, bool display)
        {
            if (lower.Contains("русск", StringComparison.Ordinal))
                return "Рус.яз";

            if (lower.Contains("литератур", StringComparison.Ordinal))
                return "Лит-ра";

            if (lower.Contains("иностран", StringComparison.Ordinal)
                || lower.Contains("английск", StringComparison.Ordinal))
            {
                return display ? "Английский" : "Ин.яз";
            }

            if (lower.Contains("алгебр", StringComparison.Ordinal)
                || lower.Contains("математ", StringComparison.Ordinal))
            {
                return display ? "Алгебра" : "Алг.";
            }

            if (lower.Contains("геометр", StringComparison.Ordinal))
                return display ? "Геометрия" : "Геом.";

            if (lower.Contains("вероят", StringComparison.Ordinal)
                || lower.Contains("статистик", StringComparison.Ordinal))
            {
                return display ? "Вероятность" : "Вер.ст.";
            }

            if (lower.Contains("обществ", StringComparison.Ordinal))
                return display ? "Общество" : "Общ.";

            if (lower.Contains("истор", StringComparison.Ordinal))
                return display ? "История" : "Истор.";

            if (lower.Contains("физкультур", StringComparison.Ordinal)
                || lower.Contains("физ-ра", StringComparison.Ordinal))
            {
                return display ? "Физкультура" : "Физ-ра";
            }

            if (lower.Contains("физик", StringComparison.Ordinal))
                return display ? "Физика" : "Физ.";

            if (lower.Contains("программ", StringComparison.Ordinal))
                return display ? "Программ." : "Прогр.";

            if (lower.Contains("информат", StringComparison.Ordinal))
                return display ? "Информатика" : "Инф.";

            if (lower.Contains("безопасност", StringComparison.Ordinal)
                || lower.Contains("обж", StringComparison.Ordinal)
                || lower.Contains("обзр", StringComparison.Ordinal))
            {
                return "ОБЗР";
            }

            if (lower.Contains("географ", StringComparison.Ordinal))
                return display ? "География" : "Геогр.";

            if (lower.Contains("биолог", StringComparison.Ordinal))
                return display ? "Биология" : "Биол.";

            if (lower.Contains("хим", StringComparison.Ordinal))
                return display ? "Химия" : "Хим.";

            if (lower.Contains("изобразит", StringComparison.Ordinal)
                || lower == "изо"
                || lower.StartsWith("изо ", StringComparison.Ordinal))
            {
                return "ИЗО";
            }

            if (lower.Contains("музык", StringComparison.Ordinal))
                return "Муз.";

            if (lower.Contains("труд", StringComparison.Ordinal)
                || lower.Contains("технолог", StringComparison.Ordinal))
            {
                return "Труд";
            }

            if (lower.Contains("проект", StringComparison.Ordinal)
                || lower.Contains("исследовательск", StringComparison.Ordinal)
                || lower.Contains("индивидуальн", StringComparison.Ordinal))
            {
                return "Проект";
            }

            if (lower.Contains("кодиров", StringComparison.Ordinal))
                return "Кодир.";

            if (lower.Contains("введ", StringComparison.Ordinal)
                || lower.Contains("ит-специальн", StringComparison.Ordinal))
            {
                return "ИТ";
            }

            if (lower.Contains("билет", StringComparison.Ordinal))
                return "Билет";

            if (lower.StartsWith("ров", StringComparison.Ordinal)
                || lower.Contains("разговор о важн", StringComparison.Ordinal))
            {
                return "РоВ";
            }

            if (lower.Contains("горизонт", StringComparison.Ordinal))
                return "Гориз.";

            if (lower.Contains("родн", StringComparison.Ordinal))
                return display ? "Родной язык" : "Родн.яз";

            if (lower.Contains("астроном", StringComparison.Ordinal))
                return "Астр.";

            if (lower.Contains("эконом", StringComparison.Ordinal))
                return "Экон.";

            if (lower.Contains("эколог", StringComparison.Ordinal))
                return "Экол.";

            if (lower.Contains("право", StringComparison.Ordinal))
                return "Право";

            return null;
        }

        private static string FallbackSubject(string subject, bool display)
        {
            var first = subject
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault() ?? subject;

            var maxLength = display ? 16 : 7;
            if (first.Length > maxLength)
                return first[..maxLength] + ".";

            return first;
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

        /// <summary>
        /// HH:mm из строки начала урока.
        /// </summary>
        public static string ShortTime(string? start)
        {
            var moment = ParseMoment(start);
            if (moment is null)
                return string.Empty;
            return moment.Value.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        internal static string RoomNumber(string? room)
        {
            if (string.IsNullOrWhiteSpace(room) || room.Trim() == "-")
                return string.Empty;

            var text = room.Trim();

            var match = Regex.Match(text, @"\(([^)]+)\)");
            if (match.Success)
                return match.Groups[1].Value.Trim();

            match = Regex.Match(text, @"\d+[A-Za-zА-Яа-я]?");
            return match.Success ? match.Value : text;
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

        private static DateTime? ParseMoment(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;

            if (DateTimeOffset.TryParse(
                    value,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var withOffset))
            {
                return withOffset.DateTime;
            }

            if (DateTime.TryParse(
                    value,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var plain))
            {
                return plain;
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
