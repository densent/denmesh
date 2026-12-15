namespace denmesh.Models
{
    /// <summary>
    /// Один день с домашними заданиями в разделе «Домашние задания».
    /// </summary>
    public sealed class HomeworkDay
    {
        public HomeworkDay(
            DateOnly date,
            string title,
            string subtitle,
            string countText,
            IReadOnlyList<Lesson> lessons)
        {
            Date = date;
            Title = title;
            Subtitle = subtitle;
            CountText = countText;
            Lessons = lessons;
        }

        public DateOnly Date { get; }

        public string Title { get; }

        public string Subtitle { get; }

        public string CountText { get; }

        public IReadOnlyList<Lesson> Lessons { get; }

        public string AccessibilityText => $"{Title}, {Subtitle}: {CountText}";
    }
}
