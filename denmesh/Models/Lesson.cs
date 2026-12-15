using System.Globalization;
using System.Text.Json.Serialization;

namespace denmesh.Models
{
    /// <summary>
    /// Один урок расписания.
    /// </summary>
    /// 
    public class Lesson
    {
        private static readonly CultureInfo RussianCulture = CultureInfo.GetCultureInfo("ru-RU");

        [JsonPropertyName("subject")]
        public string Subject { get; set; } = "-";

        [JsonPropertyName("start")]
        public string? Start { get; set; }

        [JsonPropertyName("finish")]
        public string? Finish { get; set; }

        [JsonPropertyName("room")]
        public string? Room { get; set; }

        [JsonPropertyName("cancelled")]
        public bool Cancelled { get; set; }

        [JsonPropertyName("replaced")]
        public bool Replaced { get; set; }

        [JsonPropertyName("lesson_type")]
        public string? LessonType { get; set; }

        [JsonPropertyName("homework")]
        public string? Homework { get; set; }

        [JsonPropertyName("has_cdz")]
        public bool HasCdz { get; set; }

        [JsonPropertyName("has_attachments")]
        public bool HasAttachments { get; set; }

        [JsonPropertyName("is_done")]
        public bool IsDone { get; set; }

        [JsonPropertyName("marks")]
        public List<LessonMark> Marks { get; set; } = new();

        [JsonIgnore]
        public string TimeText => $"{FormatTime(Start)}–{FormatTime(Finish)}";

        [JsonIgnore]
        public string RoomText
        {
            get
            {
                var raw = (Room ?? string.Empty).Trim();

                if (raw.Length == 0 || raw == "-")
                    return string.Empty;

                // «Универсальный учебный кабинет (205)» → «каб. 205»,
                // «Спортзал (220)» → «Спортзал · 220».
                var close = raw.LastIndexOf(')');
                var open = close > 0 ? raw.LastIndexOf('(', close) : -1;

                if (open > 0 && close == raw.Length - 1)
                {
                    var number = raw[(open + 1)..close].Trim();
                    var name = raw[..open].Trim();

                    if (number.Length > 0 && number.All(char.IsDigit))
                    {
                        if (name.Length == 0 || name.Contains("кабинет", StringComparison.OrdinalIgnoreCase))
                            return $"каб. {number}";

                        return $"{name} · {number}";
                    }
                }

                return raw.StartsWith("каб", StringComparison.OrdinalIgnoreCase)
                    ? raw
                    : $"каб. {raw}";
            }
        }

        [JsonIgnore]
        public bool HasRoom => !string.IsNullOrEmpty(RoomText);

        [JsonIgnore]
        public string HomeworkText =>
            string.IsNullOrWhiteSpace(Homework) ? string.Empty : $"ДЗ: {Homework}";

        [JsonIgnore]
        public bool HasHomework => !string.IsNullOrEmpty(HomeworkText);

        [JsonIgnore]
        public bool HasRealHomework =>
            !string.IsNullOrWhiteSpace(Homework)
            && !string.Equals(Homework.Trim(), "не задано", StringComparison.OrdinalIgnoreCase);

        [JsonIgnore]
        public string LessonTypeText =>
            string.IsNullOrWhiteSpace(LessonType)
                || string.Equals(LessonType, "NORMAL", StringComparison.OrdinalIgnoreCase)
                    ? string.Empty
                    : LessonType;

        [JsonIgnore]
        public bool HasLessonType => !string.IsNullOrEmpty(LessonTypeText);

        [JsonIgnore]
        public double RowOpacity => Cancelled ? 0.55 : 1;

        [JsonIgnore]
        public bool HasMarks => Marks.Count > 0;

        [JsonIgnore]
        public string MarksSummaryText =>
            string.Join(" · ", Marks.Select(FormatMark));

        [JsonIgnore]
        public string MarksAccessibilityText =>
            $"Оценки: {string.Join(", ", Marks.Select(FormatMark))}";

        private static string FormatMark(LessonMark mark) =>
            mark.HasSignificantWeight
                ? $"{mark.DisplayValue} (вес {mark.WeightValueText})"
                : mark.DisplayValue;

        [JsonIgnore]
        public string DetailsTypeText =>
            Cancelled
                ? "Отменено"
                : Replaced
                    ? "Замена"
                    : string.IsNullOrWhiteSpace(LessonType)
                      || string.Equals(LessonType, "NORMAL", StringComparison.OrdinalIgnoreCase)
                        ? "Урок"
                        : LessonType;

        [JsonIgnore]
        public DateTimeOffset? StartMoment => ParseMoment(Start);

        [JsonIgnore]
        public DateTimeOffset? FinishMoment => ParseMoment(Finish);

        [JsonIgnore]
        public bool IsPast =>
            (FinishMoment ?? StartMoment) is { } moment && moment < DateTimeOffset.Now;

        [JsonIgnore]
        public string DetailsHeaderText
        {
            get
            {
                var time = $"{FormatTime(Start)} – {FormatTime(Finish)}";

                return StartMoment is { } start
                    ? $"{start.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)} · {time}"
                    : time;
            }
        }

        [JsonIgnore]
        public string DetailsWhenText
        {
            get
            {
                var time = $"{FormatTime(Start)} – {FormatTime(Finish)}";

                return StartMoment is { } start
                    ? $"{start.ToString("d MMMM yyyy", RussianCulture)}, {time}"
                    : time;
            }
        }

        [JsonIgnore]
        public string HomeworkDetailsText =>
            string.IsNullOrWhiteSpace(Homework) || Homework == "не задано"
                ? "Не задано."
                : Homework;

        [JsonIgnore]
        public string DetailsAccessibilityText => $"Подробнее: {Subject}";

        private static DateTimeOffset? ParseMoment(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;

            var trimmed = value.Trim();

            if (DateTimeOffset.TryParse(
                    trimmed,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var moment))
            {
                return moment;
            }

            if (DateTime.TryParse(
                    trimmed,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var plain))
            {
                return new DateTimeOffset(plain);
            }

            return null;
        }

        private static string FormatTime(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return "--:--";

            if (DateTimeOffset.TryParse(
                    value,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,
                    out var withOffset))
            {
                return withOffset.DateTime.ToString("HH:mm", CultureInfo.InvariantCulture);
            }

            if (DateTime.TryParse(
                    value,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var plain))
            {
                return plain.ToString("HH:mm", CultureInfo.InvariantCulture);
            }

            return value;
        }
    }
}
