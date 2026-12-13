using System.Globalization;
using denmesh.Models;
using denmesh.Pages;
using denmesh.Services;

namespace denmesh
{
    public partial class MainPage : ContentPage
    {
        private static readonly CultureInfo RussianCulture = CultureInfo.GetCultureInfo("ru-RU");

        private DateOnly _today;
        private DateOnly _weekStart;
        private DateOnly _selectedDate;

        private IReadOnlyDictionary<DateOnly, List<Lesson>> _weekDays =
            new Dictionary<DateOnly, List<Lesson>>();

        private bool _loadedOnce;
        private CancellationTokenSource? _loadCts;
        private int _loadVersion;

        public MainPage()
        {
            InitializeComponent();

            _today = DateOnly.FromDateTime(DateTime.Today);
            _weekStart = ScheduleService.GetWeekStart(_today);
            _selectedDate = _today;

            UpdateWeekUi();
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();

            if (_loadedOnce)
                return;

            _loadedOnce = true;
            await ShowWeekAsync(_weekStart, selectedOffset: null);
        }

        private async void OnPreviousWeekClicked(object? sender, EventArgs e)
        {
            await ShowWeekAsync(
                _weekStart.AddDays(-7),
                selectedOffset: GetSelectedOffset());
        }

        private async void OnNextWeekClicked(object? sender, EventArgs e)
        {
            await ShowWeekAsync(
                _weekStart.AddDays(7),
                selectedOffset: GetSelectedOffset());
        }

        private async void OnRefreshClicked(object? sender, EventArgs e)
        {
            _loadCts?.Cancel();
            WeekScheduleCache.Clear();

            // Пока загружается свежая неделя, старые данные не показываем.
            _weekDays = new Dictionary<DateOnly, List<Lesson>>();
            UpdateWeekUi();
            DayEmpty.IsVisible = false;

            await RefreshWeekAsync(_weekStart, showBusy: true);
        }

        private void OnChangeTokenClicked(object? sender, EventArgs e)
        {
            _loadCts?.Cancel();
            _loadCts = null;
            _loadVersion++;
            SetBusy(false);

            if (!UserProfileService.TryDelete())
            {
                SetStatus("Не удалось удалить файл токена.", isError: true);
                return;
            }

            if (Window is not null)
                Window.Page = new NavigationPage(new ProfileSetupPage());
        }

        private void OnDayClicked(object? sender, EventArgs e)
        {
            if (sender is not Button { CommandParameter: DateOnly date })
                return;

            if (date < _weekStart || date > _weekStart.AddDays(6))
                return;

            if (_selectedDate == date)
                return;

            _selectedDate = date;
            UpdateWeekUi();
        }

        private async void OnLessonClicked(object? sender, EventArgs e)
        {
            if (sender is not Button { CommandParameter: Lesson lesson })
                return;

            await Navigation.PushModalAsync(new LessonDetailsPage(lesson));
        }

        private int GetSelectedOffset()
        {
            var offset = _selectedDate.DayNumber - _weekStart.DayNumber;
            return offset is >= 0 and <= 6 ? offset : 0;
        }

        private async Task ShowWeekAsync(
            DateOnly weekStart,
            int? selectedOffset = null)
        {
            var offset = selectedOffset ?? GetSelectedOffset();

            _weekStart = ScheduleService.GetWeekStart(weekStart);
            _selectedDate = _weekStart.AddDays(offset);

            var cached = ScheduleService.TryGetCachedWeek(_weekStart);

            if (cached is not null)
            {
                // Неделя уже загружалась ранее — берём её из файла без повторного запроса.
                _loadCts?.Cancel();
                _loadCts = null;
                _loadVersion++;
                SetBusy(false);

                ApplyWeek(cached);
                SetStatus("Показано из кэша", isError: false);
                return;
            }

            // Сразу показываем выбранную неделю, пока данные загружаются.
            _weekDays = new Dictionary<DateOnly, List<Lesson>>();
            UpdateWeekUi();
            DayEmpty.IsVisible = false;

            await RefreshWeekAsync(_weekStart, showBusy: true);
        }

        private async Task RefreshWeekAsync(DateOnly weekStart, bool showBusy)
        {
            _loadCts?.Cancel();

            var cts = new CancellationTokenSource();
            _loadCts = cts;
            var version = ++_loadVersion;

            if (showBusy)
                SetBusy(true, "Загружаем неделю…");
            else
                SetBusy(false);

            try
            {
                var result = await ScheduleService.LoadWeekAsync(
                    weekStart,
                    forceRefresh: true,
                    cts.Token);

                if (version != _loadVersion || _weekStart != weekStart)
                    return;

                ApplyWeek(result);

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
            catch (OperationCanceledException)
            {
                // Новый запрос уже заменил текущий.
            }
            catch (Exception ex)
            {
                if (version == _loadVersion)
                    SetStatus($"Ошибка: {ex.Message}", isError: true);
            }
            finally
            {
                if (ReferenceEquals(_loadCts, cts))
                {
                    _loadCts = null;

                    if (showBusy)
                        SetBusy(false);
                }

                cts.Dispose();
            }
        }

        private void ApplyWeek(WeekScheduleResult result)
        {
            _weekDays = result.Days;
            UpdateWeekUi();
        }

        private void UpdateWeekUi()
        {
            WeekRangeLabel.Text = FormatWeekRange(
                _weekStart,
                _weekStart.AddDays(6));

            var days = new List<WeekDayItem>(7);

            for (var i = 0; i < 7; i++)
            {
                var date = _weekStart.AddDays(i);

                days.Add(new WeekDayItem(
                    date,
                    Capitalize(date.ToString("ddd", RussianCulture)),
                    date.Day.ToString(CultureInfo.InvariantCulture),
                    date == _selectedDate,
                    date == _today));
            }

            BindableLayout.SetItemsSource(DayStrip, days);

            var lessons = _weekDays.TryGetValue(_selectedDate, out var dayLessons)
                ? dayLessons
                : new List<Lesson>();

            BindableLayout.SetItemsSource(DayList, lessons);

            DayEmpty.IsVisible = lessons.Count == 0;
            DayEmpty.Text = _selectedDate == _today
                ? "На сегодня занятий нет."
                : "На выбранную дату занятий нет.";

            DayTitle.Text = _selectedDate == _today
                ? $"Сегодня · {FormatDate(_selectedDate)}"
                : FormatDate(_selectedDate);

            DaySubtitle.Text = Capitalize(
                _selectedDate.ToString("dddd", RussianCulture));
        }

        private void SetBusy(bool isBusy, string? status = null)
        {
            BusyIndicator.IsRunning = isBusy;
            BusyIndicator.IsVisible = isBusy;
            RefreshButton.IsEnabled = !isBusy;

            if (isBusy && !string.IsNullOrWhiteSpace(status))
                SetStatus(status!, isError: false);
        }

        private static string FormatDate(DateOnly date) =>
            date.ToString("d MMMM", RussianCulture);

        private static string FormatWeekRange(DateOnly start, DateOnly end)
        {
            if (start.Year != end.Year)
            {
                return $"{start.ToString("d MMMM yyyy", RussianCulture)} — " +
                       end.ToString("d MMMM yyyy", RussianCulture);
            }

            if (start.Month != end.Month)
            {
                return $"{start.ToString("d MMMM", RussianCulture)} — " +
                       end.ToString("d MMMM yyyy", RussianCulture);
            }

            return $"{start.Day}–{end.ToString("d MMMM yyyy", RussianCulture)}";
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
