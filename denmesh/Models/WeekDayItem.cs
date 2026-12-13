namespace denmesh.Models
{
    /// <summary>
    /// Один день в полосе выбора даты.
    /// </summary>
    public sealed record WeekDayItem(
        DateOnly Date,
        string DayName,
        string DayNumber,
        bool IsSelected,
        bool IsToday)
    {
        public string AccessibilityText => $"{DayName}, {DayNumber}";

        public bool IsWeekend =>
            Date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
    }
}
