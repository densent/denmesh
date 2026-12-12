using System.Globalization;
using denmesh.Models;
using denmesh.Services;

namespace denmesh
{
    public partial class MainPage : ContentPage
    {
        private static readonly CultureInfo RussianCulture = CultureInfo.GetCultureInfo("ru-RU");
        private static readonly string[] DebugDateFormats = { "yyyy-M-d" };

        private IReadOnlyList<Lesson> _firstDay = Array.Empty<Lesson>();
        private IReadOnlyList<Lesson> _secondDay = Array.Empty<Lesson>();
        private int _selectedDayIndex;

        private bool _isLoading;
        private bool _loadedOnce;
        private DateOnly? _appliedDebugDate;

        public MainPage()
        {
            InitializeComponent();
            UpdateDisplayedDay();
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();

            if (_loadedOnce)
                return;

            _loadedOnce = true;
            await LoadScheduleAsync(null);
        }

        private async void OnRefreshClicked(object? sender, EventArgs e)
        {
            await RefreshFromUiAsync();
        }

        private async void OnDebugDateCompleted(object? sender, EventArgs e)
        {
            await RefreshFromUiAsync();
        }

        private async void OnDebugModeChanged(object? sender, CheckedChangedEventArgs e)
        {
            DebugDateContainer.IsVisible = e.Value;

            if (e.Value)
            {
                if (string.IsNullOrWhiteSpace(DebugDateEntry.Text))
                {
                    DebugDateEntry.Text = DateOnly
                        .FromDateTime(DateTime.Today)
                        .ToString("yyyy-M-d", CultureInfo.InvariantCulture);
                }
            }
            else if (_loadedOnce && _appliedDebugDate is not null)
            {
                // Выключили отладку — возвращаемся к обычному расписанию.
                await LoadScheduleAsync(null);
            }
        }

        private void OnPreviousDayClicked(object? sender, EventArgs e)
        {
            if (_selectedDayIndex == 0)
                return;

            _selectedDayIndex = 0;
            UpdateDisplayedDay();
        }

        private void OnNextDayClicked(object? sender, EventArgs e)
        {
            if (_selectedDayIndex == 1)
                return;

            _selectedDayIndex = 1;
            UpdateDisplayedDay();
        }

        private async Task RefreshFromUiAsync()
        {
            if (DebugModeCheckBox.IsChecked)
            {
                if (!TryParseDebugDate(DebugDateEntry.Text, out var date))
                {
                    SetStatus("Введите дату в формате 2026-12-9", isError: true);
                    return;
                }

                await LoadScheduleAsync(date);
            }
            else
            {
                await LoadScheduleAsync(null);
            }
        }

        private async Task LoadScheduleAsync(DateOnly? debugDate)
        {
            if (_isLoading)
                return;

            _isLoading = true;
            RefreshButton.IsEnabled = false;
            BusyIndicator.IsVisible = true;
            BusyIndicator.IsRunning = true;
            SetStatus("Загружаем расписание…", isError: false);

            try
            {
                var result = await ScheduleService.RefreshAsync(debugDate);

                _firstDay = result.Today;
                _secondDay = result.Tomorrow;

                // При смене даты/режима показываем первый день.
                if (debugDate != _appliedDebugDate)
                    _selectedDayIndex = 0;

                _appliedDebugDate = debugDate;
                UpdateDisplayedDay();

                if (!string.IsNullOrWhiteSpace(result.Error))
                {
                    SetStatus(result.Error!, isError: true);
                }
                else if (!string.IsNullOrWhiteSpace(result.Warning))
                {
                    SetStatus(result.Warning!, isError: false, isWarning: true);
                }
                else
                {
                    SetStatus($"Обновлено в {DateTime.Now:HH:mm}", isError: false);
                }
            }
            catch (Exception ex)
            {
                SetStatus($"Ошибка: {ex.Message}", isError: true);
            }
            finally
            {
                BusyIndicator.IsRunning = false;
                BusyIndicator.IsVisible = false;
                RefreshButton.IsEnabled = true;
                _isLoading = false;
            }
        }

        private void UpdateDisplayedDay()
        {
            var firstDate = _appliedDebugDate ?? DateOnly.FromDateTime(DateTime.Today);
            var selectedDate = firstDate.AddDays(_selectedDayIndex);
            var lessons = _selectedDayIndex == 0 ? _firstDay : _secondDay;

            BindableLayout.SetItemsSource(DayList, lessons);
            DayEmpty.IsVisible = lessons.Count == 0;

            if (_appliedDebugDate is not null)
            {
                DayTitle.Text = $"Отладка · {FormatDate(selectedDate)}";
                DayEmpty.Text = _selectedDayIndex == 0
                    ? "На выбранную дату занятий нет."
                    : "На следующий день занятий нет.";
            }
            else
            {
                DayTitle.Text = _selectedDayIndex == 0
                    ? $"Сегодня · {FormatDate(selectedDate)}"
                    : $"Завтра · {FormatDate(selectedDate)}";
                DayEmpty.Text = _selectedDayIndex == 0
                    ? "На сегодня занятий нет."
                    : "На завтра занятий нет.";
            }

            DaySubtitle.Text = Capitalize(selectedDate.ToString("dddd", RussianCulture));

            PreviousDayButton.IsEnabled = _selectedDayIndex > 0;
            NextDayButton.IsEnabled = _selectedDayIndex < 1;
        }

        private static string FormatDate(DateOnly date) =>
            date.ToString("d MMMM", RussianCulture);

        private static bool TryParseDebugDate(string? text, out DateOnly date)
        {
            date = default;

            if (string.IsNullOrWhiteSpace(text))
                return false;

            return DateOnly.TryParseExact(
                text.Trim(),
                DebugDateFormats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out date);
        }

        private void SetStatus(string text, bool isError, bool isWarning = false)
        {
            StatusLabel.Text = text;

            StatusLabel.TextColor = isError
                ? Color.FromArgb("#D32F2F")
                : isWarning
                    ? Color.FromArgb("#EF6C00")
                    : Application.Current?.RequestedTheme == AppTheme.Dark
                        ? Color.FromArgb("#ACACAC")
                        : Color.FromArgb("#6E6E6E");
        }

        private static string Capitalize(string value)
        {
            if (string.IsNullOrEmpty(value))
                return value;

            return char.ToUpper(value[0], RussianCulture) + value[1..];
        }
    }
}
