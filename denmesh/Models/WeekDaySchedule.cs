using System.Text.Json.Serialization;

namespace denmesh.Models
{
    /// <summary>
    /// Один день в файле week_lessons.json.
    /// </summary>
    public sealed class WeekDaySchedule
    {
        [JsonPropertyName("date")]
        public DateOnly Date { get; set; }

        [JsonPropertyName("lessons")]
        public List<Lesson> Lessons { get; set; } = new();
    }
}
