using System.Globalization;
using System.Text.Json.Serialization;

namespace denmesh.Models
{
    /// <summary>
    /// Один урок из today.json / tomorrow.json.
    /// </summary>
    public class Lesson
    {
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

        [JsonIgnore]
        public string TimeText => $"{FormatTime(Start)}–{FormatTime(Finish)}";

        [JsonIgnore]
        public string RoomText =>
            string.IsNullOrWhiteSpace(Room) || Room == "-" ? string.Empty : $"каб. {Room}";

        [JsonIgnore]
        public bool HasRoom => !string.IsNullOrEmpty(RoomText);

        [JsonIgnore]
        public string HomeworkText =>
            string.IsNullOrWhiteSpace(Homework) ? string.Empty : $"ДЗ: {Homework}";

        [JsonIgnore]
        public bool HasHomework => !string.IsNullOrEmpty(HomeworkText);

        [JsonIgnore]
        public string LessonTypeText => LessonType ?? string.Empty;

        [JsonIgnore]
        public bool HasLessonType => !string.IsNullOrWhiteSpace(LessonTypeText);

        [JsonIgnore]
        public double RowOpacity => Cancelled ? 0.55 : 1;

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
