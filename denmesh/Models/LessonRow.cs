using System.Globalization;

namespace denmesh.Models
{
    /// <summary>
    /// Урок, подготовленный для строки списка: номер, признак «сейчас»
    /// и короткие подписи, которые нужны шаблону интерфейса.
    /// </summary>
    public sealed class LessonRow
    {
        public LessonRow(Lesson lesson, int number, bool isCurrent)
        {
            Lesson = lesson;
            Number = number;
            IsCurrent = isCurrent;
        }

        public Lesson Lesson { get; }

        public int Number { get; }

        public bool IsCurrent { get; }

        public string NumberText => Number.ToString("00", CultureInfo.InvariantCulture);

        public string Subject => Lesson.Subject;

        public string TimeText => Lesson.TimeText;

        public string RoomText => Lesson.RoomText;

        public bool HasRoom => Lesson.HasRoom;

        public string LessonTypeText => Lesson.LessonTypeText;

        public bool HasLessonType => Lesson.HasLessonType;

        public bool Cancelled => Lesson.Cancelled;

        public bool Replaced => Lesson.Replaced;

        public bool HasCdz => Lesson.HasCdz;

        public bool HasAttachments => Lesson.HasAttachments;

        public bool IsDone => Lesson.IsDone;

        public bool HasRealHomework => Lesson.HasRealHomework;

        public bool HasMarks => Lesson.HasMarks;

        public string MarksSummaryText => Lesson.MarksSummaryText;

        public string MarksAccessibilityText => Lesson.MarksAccessibilityText;

        public double RowOpacity => Lesson.RowOpacity;

        public bool HasAnyBadge =>
            Cancelled || Replaced || HasCdz || HasAttachments || HasRealHomework;

        public bool ShowChevron => !IsCurrent;

        public string DetailsAccessibilityText => Lesson.DetailsAccessibilityText;
    }
}
