using System.Globalization;
using denmesh.Services;

namespace denmesh
{
    public partial class MainPage : ContentPage
    {
        private static readonly CultureInfo RussianCulture = CultureInfo.GetCultureInfo("ru-RU");
        private static readonly string[] DebugDateFormats = { "yyyy-M-d" };

        private bool _isLoading;
        private bool _loadedOnce;
        private DateOnly? _appliedDebugDate;

        public MainPage()
        {
            InitializeComponent();
            UpdateSectionTitles(null);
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
                var result = await PythonScheduleService.RefreshAsync(debugDate);

                BindableLayout.SetItemsSource(TodayList, result.Today);
                BindableLayout.SetItemsSource(TomorrowList, result.Tomorrow);

                TodayEmpty.IsVisible = result.Today.Count == 0;
                TomorrowEmpty.IsVisible = result.Tomorrow.Count == 0;

                UpdateSectionTitles(debugDate);
                _appliedDebugDate = debugDate;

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

        private void UpdateSectionTitles(DateOnly? debugDate)
        {
            var firstDate = debugDate ?? DateOnly.FromDateTime(DateTime.Today);
            var secondDate = firstDate.AddDays(1);

            if (debugDate is not null)
            {
                TodayTitle.Text = $"Отладка · {FormatDate(firstDate)}";
                TomorrowTitle.Text = $"Отладка · {FormatDate(secondDate)}";
                TodayEmpty.Text = "На выбранную дату занятий нет.";
                TomorrowEmpty.Text = "На следующий день занятий нет.";
            }
            else
            {
                TodayTitle.Text = $"Сегодня · {FormatDate(firstDate)}";
                TomorrowTitle.Text = $"Завтра · {FormatDate(secondDate)}";
                TodayEmpty.Text = "На сегодня занятий нет.";
                TomorrowEmpty.Text = "На завтра занятий нет.";
            }

            TodaySubtitle.Text = Capitalize(firstDate.ToString("dddd", RussianCulture));
            TomorrowSubtitle.Text = Capitalize(secondDate.ToString("dddd", RussianCulture));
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
